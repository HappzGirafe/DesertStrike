"""Trading (1.22.11): players swap their items with each other. One makes an offer - some of their items (or Tokens) for some of
the other's - and the other accepts it or declines it.

    GET  /trades          the answer of GET /tokens (tokens.py), plus "trades": {tax_percent, max_kinds, max_count, max_tokens,
                          days, offers: [...]}: the caller's open offers, made to them and by them, the newest first, then
                          the last ones that ended. An offer, as the caller sees it: {id, nick (the other player), mine (the
                          caller made it), give: [{item, count}], get: [{item, count}], give_tokens, get_tokens, state, at,
                          ended_at, lacking}; state: open, done, declined, cancelled or expired; lacking: "" or whose items or
                          Tokens are not all there right now ("me", "them")
    GET  /trades/player?nick=   what a player has to trade: {nick, items: [{item, count}]}
    POST /trades/offer    {nick, give: [{item, count}], get: [{item, count}], give_tokens, get_tokens, instead_of}: makes an
                          offer; instead_of answers one of theirs with another (theirs is declined). Adds "offered" (its id)
    POST /trades/accept   {id}: the items (and Tokens) change hands at once; adds "traded" (the id)
    POST /trades/decline  {id}: declines an offer made to the caller, or takes back one of their own

Nothing is set aside for an offer: its items stay where they are (they can still be used, sold or traded to someone else), and
whether both sides have everything is checked in the transaction that swaps them. An item up for sale on the market is not
there until the sale is taken back. An offer must have something of the one who makes it (nobody can just ask for items), but
it need not ask for anything: that is a present. Tokens can be on one side only, and pay the market's tax (market.tax), so that a
trade is no way round it. Every step is printed in the server log ("[trade] ..."), and the offers stay in the table.
Games before 1.22.11 (X-Game-Version, or none) are told to update (426) by every endpoint here.
"""
import json
from typing import Optional

from fastapi import Depends, HTTPException, Request
from pydantic import BaseModel, Field, StrictInt, StrictStr

import market
import tokens

SCHEMA = """
CREATE TABLE IF NOT EXISTS trades (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    from_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    to_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    gives TEXT NOT NULL,
    wants TEXT NOT NULL,
    gives_tokens INTEGER NOT NULL DEFAULT 0 CHECK(gives_tokens BETWEEN 0 AND 100000),
    wants_tokens INTEGER NOT NULL DEFAULT 0 CHECK(wants_tokens BETWEEN 0 AND 100000),
    state TEXT NOT NULL DEFAULT 'open',
    made_at REAL NOT NULL,
    ended_at REAL NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS trades_to ON trades(to_id, state);
CREATE INDEX IF NOT EXISTS trades_from ON trades(from_id, state);
"""
# gives and wants: JSON, [["ak47", "Riptide", 2], ...], as the one who made the offer sees them.

TRADES_FROM = (1, 22, 11)
MAX_KINDS = 8            # different items on one side
MAX_COUNT = 20           # of one item
MAX_TOKENS = 100000      # the CHECKs in SCHEMA say the same
MAX_OPEN = 20            # open offers made by one account
MAX_OPEN_TO_ONE = 3      # of them to the same player
OFFER_DAYS = 7           # an offer nobody answered is over after that
LAST_ENDED = 10          # ended offers in an answer

OFFER = ("SELECT t.*, f.nick AS from_nick, o.nick AS to_nick FROM trades t JOIN users f ON f.id = t.from_id "
         "JOIN users o ON o.id = t.to_id")


class Stack(BaseModel):
    item: StrictStr = ""
    count: StrictInt = 1


class OfferBody(BaseModel):
    nick: StrictStr = ""
    give: list[Stack] = []
    get: list[Stack] = []
    give_tokens: StrictInt = 0
    get_tokens: StrictInt = 0
    instead_of: StrictInt = Field(0, ge=0, le=2 ** 63 - 1)


class TradeBody(BaseModel):
    id: StrictInt = Field(0, ge=0, le=2 ** 63 - 1)


def read_side(stacks: list) -> dict:
    """One side of an offer as {(kind, id): count}; the same item named twice counts together."""
    side = {}
    if len(stacks) > MAX_KINDS * MAX_COUNT:
        raise HTTPException(422, f"At most {MAX_KINDS} different items on each side.")
    for stack in stacks:
        item = market.split_item(stack.item)
        if item is None or stack.count < 1:
            raise HTTPException(422, "The request was not understood.")
        side[item] = side.get(item, 0) + stack.count
    if len(side) > MAX_KINDS:
        raise HTTPException(422, f"At most {MAX_KINDS} different items on each side.")
    if any(count > MAX_COUNT for count in side.values()):
        raise HTTPException(422, f"At most {MAX_COUNT} of one item.")
    return side


def pack(side: dict) -> str:
    return json.dumps([[kind, what, count] for (kind, what), count in side.items()])


def unpack(text: str) -> dict:
    return {(kind, what): count for kind, what, count in json.loads(text)}


def shown(side: dict) -> list:
    return [{"item": f"{kind}/{what}", "count": count} for (kind, what), count in side.items()]


def in_words(side: dict, amount: int) -> str:
    """For the server log: "ak47/Riptide, 2 sticker/A, 50 Tokens"."""
    parts = [f"{count} {kind}/{what}" if count > 1 else f"{kind}/{what}" for (kind, what), count in side.items()]
    return ", ".join(parts + ([f"{amount} Tokens"] if amount else [])) or "nothing"


def lacks(con, user_id: str, side: dict, amount: int) -> Optional[str]:
    """What the account does not have of a side of an offer: an item ("kind/id"), "tokens", or None (it has everything)."""
    for (kind, what), count in side.items():
        row = con.execute("SELECT copies FROM owned_skins WHERE user_id = ? AND weapon = ? AND skin = ?", (user_id, kind, what)).fetchone()
        if row is None or row["copies"] < count:
            return f"{kind}/{what}"
    if amount and con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user_id,)).fetchone()["halloween_tokens"] < amount:
        return "tokens"
    return None


def install(app, s, token_view):
    """Adds the routes. `s` is the server module (database, accounts, limits); token_view is tokens.py's view."""

    def check_game(request: Request) -> tuple:
        version = tokens.game_version(request)
        if version is None or version < TRADES_FROM:
            raise HTTPException(426, "Update Low Strike to trade.")
        return version

    def end_old(con):
        """Offers nobody answered in time are over."""
        con.execute("UPDATE trades SET state = 'expired', ended_at = ? WHERE state = 'open' AND made_at < ?", (s.now(), s.now() - OFFER_DAYS * 86400))

    def offer_view(con, row, user_id: str) -> dict:
        mine = row["from_id"] == user_id
        gives, wants = unpack(row["gives"]), unpack(row["wants"])
        lacking = ""
        if row["state"] == "open":
            if lacks(con, row["from_id"], gives, row["gives_tokens"]):
                lacking = "me" if mine else "them"
            # Whether the other one has the Tokens asked for is not told (the one who asks finds out by the answer).
            elif lacks(con, row["to_id"], wants, 0 if mine else row["wants_tokens"]):
                lacking = "them" if mine else "me"
        return {"id": row["id"], "nick": row["to_nick"] if mine else row["from_nick"], "mine": mine,
                "give": shown(gives if mine else wants), "get": shown(wants if mine else gives),
                "give_tokens": row["gives_tokens"] if mine else row["wants_tokens"],
                "get_tokens": row["wants_tokens"] if mine else row["gives_tokens"],
                "state": row["state"], "at": row["made_at"], "ended_at": row["ended_at"], "lacking": lacking}

    def trades_view(con, user_id: str) -> dict:
        end_old(con)
        open_ones = con.execute(OFFER + " WHERE (t.from_id = ? OR t.to_id = ?) AND t.state = 'open' ORDER BY t.id DESC LIMIT 100",
                                (user_id, user_id)).fetchall()
        ended = con.execute(OFFER + " WHERE (t.from_id = ? OR t.to_id = ?) AND t.state != 'open' ORDER BY t.ended_at DESC, t.id DESC LIMIT ?",
                            (user_id, user_id, LAST_ENDED)).fetchall()
        return {"tax_percent": market.TAX_PERCENT, "max_kinds": MAX_KINDS, "max_count": MAX_COUNT, "max_tokens": MAX_TOKENS,
                "days": OFFER_DAYS, "offers": [offer_view(con, row, user_id) for row in open_ones + ended]}

    def answer(con, user_id: str, version: tuple, **extra) -> dict:
        """The trades' answer: GET /tokens' (the balance, the items, ...) with "trades" added."""
        return dict(token_view(con, user_id, version), trades=trades_view(con, user_id), **extra)

    def waiting(con, user_id: str) -> int:
        """How many open offers wait for the account's answer (GET /presence tells the game, for its "new offer" note)."""
        return con.execute("SELECT COUNT(*) AS n FROM trades WHERE to_id = ? AND state = 'open' AND made_at > ?",
                           (user_id, s.now() - OFFER_DAYS * 86400)).fetchone()["n"]

    def made(con, user_id: str) -> int:
        """How many trades the account has made: one more tells the game that someone accepted an offer of theirs."""
        return con.execute("SELECT (SELECT COUNT(*) FROM trades WHERE to_id = ? AND state = 'done') + "
                           "(SELECT COUNT(*) FROM trades WHERE from_id = ? AND state = 'done') AS n", (user_id, user_id)).fetchone()["n"]

    def player_of(con, nick: str):
        row = con.execute("SELECT * FROM users WHERE nick_key = ?", ((nick or "").strip().lower()[:32],)).fetchone()
        if row is None:
            raise HTTPException(404, "No player has that nickname.")
        return row

    @app.get("/trades")
    def get_trades(request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        s.limit(request, "trades", 60, 60, key=user["id"])   # the game asks while its TRADE screen is open
        with s.Transaction() as con:
            return answer(con, user["id"], version)

    @app.get("/trades/player")
    def get_player(request: Request, nick: str = "", user=Depends(s.current_user)):
        check_game(request)
        s.limit(request, "trades-player", 60, 300, key=user["id"])
        with s.DB_LOCK:
            row = player_of(s.DB, nick)
            if row["id"] == user["id"]:
                raise HTTPException(422, "That is you.")
            items = s.DB.execute("SELECT weapon, skin, copies FROM owned_skins WHERE user_id = ? ORDER BY bought_at", (row["id"],)).fetchall()
        return {"nick": row["nick"], "items": [{"item": f"{r['weapon']}/{r['skin']}", "count": r["copies"]} for r in items]}

    @app.post("/trades/offer")
    def make_offer(body: OfferBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        gives, wants = read_side(body.give), read_side(body.get)
        if not 0 <= body.give_tokens <= MAX_TOKENS or not 0 <= body.get_tokens <= MAX_TOKENS:
            raise HTTPException(422, f"At most {MAX_TOKENS} Tokens in a trade.")
        if body.give_tokens and body.get_tokens:
            raise HTTPException(422, "Tokens can be on one side only.")
        if not gives and not body.give_tokens:
            raise HTTPException(422, "Put something of yours in the offer too.")
        user_id = user["id"]
        s.limit(request, "trade-offer", 40, 3600, key=user_id)
        with s.Transaction() as con:
            end_old(con)
            other = player_of(con, body.nick)
            if other["id"] == user_id:
                raise HTTPException(422, "That is you.")
            lacking = lacks(con, user_id, gives, body.give_tokens)
            if lacking is not None:
                raise HTTPException(409, "Not enough Tokens." if lacking == "tokens" else "You do not have that item.")
            if lacks(con, other["id"], wants, 0) is not None:
                raise HTTPException(409, f"{other['nick']} does not have that item any more.")
            if body.instead_of:   # another offer as the answer to theirs, which is declined by it
                con.execute("UPDATE trades SET state = 'declined', ended_at = ? WHERE id = ? AND from_id = ? AND to_id = ? AND state = 'open'",
                            (s.now(), body.instead_of, other["id"], user_id))
            mine = con.execute("SELECT to_id FROM trades WHERE from_id = ? AND state = 'open'", (user_id,)).fetchall()
            if len(mine) >= MAX_OPEN:
                raise HTTPException(409, f"You have {MAX_OPEN} open offers already. Take one back first.")
            if sum(1 for row in mine if row["to_id"] == other["id"]) >= MAX_OPEN_TO_ONE:
                raise HTTPException(409, f"{other['nick']} has {MAX_OPEN_TO_ONE} open offers from you already. Wait for an answer.")
            offered = con.execute("INSERT INTO trades (from_id, to_id, gives, wants, gives_tokens, wants_tokens, made_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                                  (user_id, other["id"], pack(gives), pack(wants), body.give_tokens, body.get_tokens, s.now())).lastrowid
            print(f"[trade] {user['nick']} offers {other['nick']} {in_words(gives, body.give_tokens)} for "
                  f"{in_words(wants, body.get_tokens)} (offer {offered})")
            return answer(con, user_id, version, offered=offered)

    @app.post("/trades/accept")
    def accept(body: TradeBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        user_id = user["id"]
        s.limit(request, "trade-accept", 60, 3600, key=user_id)
        with s.Transaction() as con:
            end_old(con)
            offer = con.execute(OFFER + " WHERE t.id = ? AND t.to_id = ? AND t.state = 'open'", (body.id, user_id)).fetchone()   # read again
            if offer is None:   # taken back, answered already, run out, or not made to them
                raise HTTPException(404, "That offer is over.")
            other = offer["from_id"]
            gives, wants = unpack(offer["gives"]), unpack(offer["wants"])
            lacking = lacks(con, other, gives, offer["gives_tokens"])
            if lacking is not None:
                raise HTTPException(409, f"{offer['from_nick']} does not have everything in this offer right now.")
            lacking = lacks(con, user_id, wants, offer["wants_tokens"])
            if lacking is not None:
                raise HTTPException(409, "Not enough Tokens." if lacking == "tokens" else "You do not have everything in this offer right now.")
            t = s.now()
            # (Checked above, inside this transaction: nobody else changes anything until it is done.)
            for giver, receiver, side, amount in ((other, user_id, gives, offer["gives_tokens"]), (user_id, other, wants, offer["wants_tokens"])):
                for item, count in side.items():
                    tokens.take_items(con, giver, item, count)
                    tokens.add_item(con, receiver, item, 0, t, count)
                if amount:
                    con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ?", (amount, giver))
                    con.execute("UPDATE users SET halloween_tokens = halloween_tokens + ? WHERE id = ?", (amount - market.tax(amount), receiver))
            con.execute("UPDATE trades SET state = 'done', ended_at = ? WHERE id = ?", (t, offer["id"]))
            print(f"[trade] {user['nick']} accepted: {offer['from_nick']} gave {in_words(gives, offer['gives_tokens'])}, "
                  f"{user['nick']} gave {in_words(wants, offer['wants_tokens'])} (offer {offer['id']})")
            return answer(con, user_id, version, traded=offer["id"])

    @app.post("/trades/decline")
    def decline(body: TradeBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        user_id = user["id"]
        s.limit(request, "trade-decline", 120, 3600, key=user_id)
        with s.Transaction() as con:
            end_old(con)
            offer = con.execute("SELECT * FROM trades WHERE id = ? AND (from_id = ? OR to_id = ?) AND state = 'open'", (body.id, user_id, user_id)).fetchone()
            if offer is None:
                raise HTTPException(404, "That offer is over.")
            state = "cancelled" if offer["from_id"] == user_id else "declined"
            con.execute("UPDATE trades SET state = ?, ended_at = ? WHERE id = ?", (state, s.now(), offer["id"]))
            print(f"[trade] {user['nick']} {'took back' if state == 'cancelled' else 'declined'} offer {offer['id']}")
            return answer(con, user_id, version)

    return {"waiting": waiting, "made": made, "view": trades_view}

"""Promo codes (1.22.19): an admin makes a code ("merryxmas") and picks what it gives, and every player who types it in gets
that, once: Tokens, an item (a skin, a knife, gloves, a character, a sticker: whatever an admin can give), or a wrap, which is
one look on every weapon at once, the knife too ("wrap/Neon Cyan"), as door 12 of the Advent calendar gives them.

    POST /promo/use           {code}: gives the account what is on the code. The answer of GET /tokens (tokens.py), plus "won"
                              ("tokens/200" or "ak47/Neon Cyan", as a case names its prize, or "wrap/Neon Cyan") and
                              "prize" (the Tokens given, else 0)
    GET  /admin/promo         {codes: [{id, code, gives, used, most, by, at}], items: ["ak47/Halloween", ...],
                              wraps: ["wrap/Neon Cyan", ...], max_tokens, max_players}: every code, the newest first, and
                              the items and the wraps a code can give
    POST /admin/promo         {code, gives: "tokens/200", an item or a wrap, most}: makes a code; most: how many players can
                              use it (0: everyone). The answer of GET /admin/promo
    POST /admin/promo/remove  {id}: ends a code. Whoever used it keeps what it gave. The answer of GET /admin/promo
The three /admin ones are for admins only (admin.py), and are kept in admin_log with who did it.

A code is MIN_CODE to MAX_CODE letters (A-Z), digits, "-" and "_": what every keyboard has, the game's own on a phone too.
Capital or small letters are the same, and spaces do not count, so "Merry Xmas" is merryxmas.
An account uses a code once (promo_uses). What it gives, the mark that it was used and the count (used) are one transaction:
two requests at the same moment give it once, and a code for ten players is never used by an eleventh. The count is kept
with the code, so an account deleted later does not make room for another. An item the player has already comes once more (a
copy, tokens.add_item). A code that was ended and is made again is a new one, which everyone can use again.
Codes cannot be found by trying many: an account has TRIES, an address ADDRESS_TRIES. Each use is printed in the server log
("[promo] ...").
"""
import re
from typing import Optional

from fastapi import Depends, HTTPException, Request
from pydantic import BaseModel

import admin
import market
import tokens

SCHEMA = """
CREATE TABLE IF NOT EXISTS promo_codes (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code TEXT NOT NULL,
    code_key TEXT NOT NULL UNIQUE,
    kind TEXT NOT NULL,
    what TEXT NOT NULL,
    most INTEGER NOT NULL DEFAULT 0 CHECK(most >= 0),
    used INTEGER NOT NULL DEFAULT 0 CHECK(used >= 0 AND (most = 0 OR used <= most)),
    made_by TEXT NOT NULL,
    made_at REAL NOT NULL
);
CREATE TABLE IF NOT EXISTS promo_uses (
    code_id INTEGER NOT NULL REFERENCES promo_codes(id) ON DELETE CASCADE,
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    used_at REAL NOT NULL,
    PRIMARY KEY (code_id, user_id)
);
CREATE INDEX IF NOT EXISTS promo_uses_user ON promo_uses(user_id);
"""
# code is as the admin typed it, code_key what it is found by (small letters). kind and what are the item ("ak47", "Neon
# Cyan"), the wrap ("wrap", "Neon Cyan") or the Tokens ("tokens", "200"). The ids never come again (AUTOINCREMENT): a panel that still shows a code that is
# over cannot end another one by mistake. made_by is the admin's nickname as it was, as in admin_log.

MIN_CODE, MAX_CODE = 3, 20
CODE = re.compile(r"[a-z0-9_-]{%d,%d}" % (MIN_CODE, MAX_CODE))
MAX_TOKENS = admin.MAX_AMOUNT   # as much as an admin gives a player at a time
WRAP = "wrap"
WRAPS = {look: [(weapon, look) for weapon in tokens.NEON_WEAPONS]   # the looks every weapon has
         for look in (*(f"Neon {colour}" for colour in tokens.NEON_COLOURS), *tokens.OLD_LOOKS, tokens.CHRISTMAS_WRAP)}
MAX_PLAYERS = 1000000
MAX_CODES = 100                 # at once
TRIES = (20, 600)               # codes an account can try: so many in so many seconds
ADDRESS_TRIES = (200, 3600)     # and an address, whatever accounts it has (many players can share one on mobile networks)


def clean(text: str) -> str:
    """A code as it was typed, without the spaces in and around it."""
    return "".join((text or "")[:200].split())


def key_of(text: str) -> Optional[str]:
    """What a code is found by ("Merry Xmas" -> "merryxmas"); None when the text cannot be one."""
    # Only A-Z become small letters: lower() alone would turn the Kelvin sign into a k.
    key = clean(text)
    key = key.lower() if key.isascii() else ""
    return key if CODE.fullmatch(key) else None


def gift(text: str) -> tuple:
    """What a code gives, as (kind, what): "tokens/0200" -> ("tokens", "200"), "ak47/Gold" -> ("ak47", "Gold"), "wrap/Gold" ->
    ("wrap", "Gold"). Refuses what no code can give."""
    item = market.split_item(text)
    if item is not None and item[0] == tokens.TOKEN_PRIZE:
        amount = int(item[1]) if item[1].isascii() and item[1].isdigit() and len(item[1]) <= 9 else 0
        if not 1 <= amount <= MAX_TOKENS:
            raise HTTPException(422, f"A promo code gives 1 to {MAX_TOKENS} Tokens.")
        return tokens.TOKEN_PRIZE, str(amount)
    if item is None or not (item in tokens.SHOP or item in tokens.GIFTS or (item[0] == WRAP and item[1] in WRAPS)):
        raise HTTPException(404, "A promo code cannot give that.")
    return item


def items_of(kind: str, what: str) -> list:
    """The items an account gets for it: of a wrap one for each weapon."""
    return WRAPS[what] if kind == WRAP else [(kind, what)]


class CodeBody(BaseModel):
    code: str = ""


class NewCodeBody(BaseModel):
    code: str = ""
    gives: str = ""
    most: int = 0


class CodeIdBody(BaseModel):
    id: int = 0


def install(app, s, token_view, admins):
    """Adds the routes. `s` is the server module (database, accounts, limits), token_view tokens.py's view, and admins what
    admin.py's install returned (who is one, and the log)."""

    def codes_view(con) -> dict:
        rows = con.execute("SELECT * FROM promo_codes ORDER BY id DESC").fetchall()
        return {"codes": [{"id": r["id"], "code": r["code"], "gives": f"{r['kind']}/{r['what']}", "used": r["used"], "most": r["most"],
                           "by": r["made_by"], "at": r["made_at"]} for r in rows],
                "items": [f"{w}/{k}" for w, k in dict.fromkeys((*tokens.SHOP, *tokens.GIFTS))], "wraps": [f"{WRAP}/{look}" for look in WRAPS],
                "max_tokens": MAX_TOKENS, "max_players": MAX_PLAYERS}

    @app.post("/promo/use")
    def use_code(body: CodeBody, request: Request, user=Depends(s.current_user)):
        s.limit(request, "promo", *TRIES, key=user["id"])
        s.limit(request, "promo-address", *ADDRESS_TRIES)
        user_id, key = user["id"], key_of(body.code)
        with s.Transaction() as con:
            code = con.execute("SELECT * FROM promo_codes WHERE code_key = ?", (key,)).fetchone() if key else None
            if code is None:
                raise HTTPException(404, "There is no such promo code.")
            if con.execute("SELECT 1 FROM promo_uses WHERE code_id = ? AND user_id = ?", (code["id"], user_id)).fetchone():
                raise HTTPException(409, "You have used this promo code already.")
            if code["most"] and code["used"] >= code["most"]:
                raise HTTPException(410, "This promo code is used up.")
            con.execute("INSERT INTO promo_uses (code_id, user_id, used_at) VALUES (?, ?, ?)", (code["id"], user_id, s.now()))
            con.execute("UPDATE promo_codes SET used = used + 1 WHERE id = ?", (code["id"],))
            prize = 0
            if code["kind"] == tokens.TOKEN_PRIZE:
                prize = int(code["what"])
                con.execute("UPDATE users SET halloween_tokens = halloween_tokens + ? WHERE id = ?", (prize, user_id))
            else:
                for item in items_of(code["kind"], code["what"]):
                    tokens.add_item(con, user_id, item, 0, s.now())
            won = f"{code['kind']}/{code['what']}"
            print(f"[promo] {user['nick']} used {code['code']}: {won}")
            return dict(token_view(con, user_id, tokens.game_version(request)), won=won, prize=prize)

    @app.get("/admin/promo")
    def get_codes(user=Depends(admins["admin"])):
        with s.DB_LOCK:
            return codes_view(s.DB)

    @app.post("/admin/promo")
    def make_code(body: NewCodeBody, user=Depends(admins["admin"])):
        name, key = clean(body.code), key_of(body.code)
        if key is None:
            raise HTTPException(422, f"A promo code has {MIN_CODE} to {MAX_CODE} letters (A-Z) or digits.")
        kind, what = gift(body.gives)
        if not 0 <= body.most <= MAX_PLAYERS:
            raise HTTPException(422, f"A promo code is for 1 to {MAX_PLAYERS} players, or for everyone.")
        with s.Transaction() as con:
            if con.execute("SELECT 1 FROM promo_codes WHERE code_key = ?", (key,)).fetchone():
                raise HTTPException(409, "There is a promo code with that name already.")
            if con.execute("SELECT COUNT(*) FROM promo_codes").fetchone()[0] >= MAX_CODES:
                raise HTTPException(409, f"There are {MAX_CODES} promo codes already. Remove one first.")
            con.execute("INSERT INTO promo_codes (code, code_key, kind, what, most, made_by, made_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        (name, key, kind, what, body.most, user["nick"], s.now()))
            given = f"{what} tokens" if kind == tokens.TOKEN_PRIZE else f"{kind}/{what}"
            players = f", for {body.most} player{'' if body.most == 1 else 's'}" if body.most else ""
            admins["log"](con, user, {"nick": name}, f"made a promo code: {given}{players}")
            return codes_view(con)

    @app.post("/admin/promo/remove")
    def remove_code(body: CodeIdBody, user=Depends(admins["admin"])):
        with s.Transaction() as con:
            code = con.execute("SELECT * FROM promo_codes WHERE id = ?", (body.id,)).fetchone() if 0 < body.id < 2 ** 63 else None
            if code is not None:   # else another admin was faster: it is gone, as asked
                con.execute("DELETE FROM promo_codes WHERE id = ?", (code["id"],))
                admins["log"](con, user, {"nick": code["code"]},
                              f"removed the promo code (used {code['used']} time{'' if code['used'] == 1 else 's'})")
            return codes_view(con)

    return {}

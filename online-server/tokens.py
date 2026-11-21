"""Tokens: the game's money, kept on the online account, for buying the skins in SHOP below.

    GET  /tokens          {tokens, owned: ["ak47/Halloween", ...], shop: [{weapon, skin, price}], cases: [{id, name, price,
                          items}], today, day_limit}
    POST /tokens/match    a match the player's own game ran (against bots, or a LAN game): {kills, won, rounds, seconds,
                          difficulty}; pays PER_KILL a kill and PER_WIN for a win, times the bots' difficulty (Easy x0,
                          Normal x1, Hard x1.5, Extreme x2); no daily limit since 1.22.5 (they count in the day's total,
                          "today"; the reports an hour and the checks that a match could have happened still apply)
    POST /tokens/buy      {weapon, skin}: buys a skin of the shop, once (not one of NOT_SOLD)
    POST /tokens/open     {case}: opens a case: one of its skins the player has not got yet, at random (the dearer a skin,
                          the rarer); the answer names it in "won"
An online room's match is reported by its game host (the heartbeat at the end, with each player's kills): the same pay,
times the room's bot difficulty, without the daily cap. The prices are kept here; the game only shows them.
"""
import math
import random
import time
from typing import Optional

from fastapi import Depends, HTTPException, Request
from pydantic import BaseModel

SCHEMA = """
ALTER TABLE users ADD COLUMN halloween_tokens INTEGER NOT NULL DEFAULT 0;
CREATE TABLE IF NOT EXISTS owned_skins (
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    weapon TEXT NOT NULL,
    skin TEXT NOT NULL,
    price INTEGER NOT NULL,
    bought_at REAL NOT NULL,
    PRIMARY KEY (user_id, weapon, skin)
);
CREATE TABLE IF NOT EXISTS token_days (
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    day TEXT NOT NULL,
    earned INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (user_id, day)
);
"""

# (weapon id, skin folder) -> price in Tokens. Skins not listed are free.
SHOP = {
    ("ak47", "Halloween"): 150,
    ("m4a1", "Halloween"): 150,
    ("knife", "Classic Halloween"): 500,
    ("knife", "karambit"): 400,
    ("knife", "Balisong"): 750,          # 1.22.5: the butterfly knife, flips open in the hand
    ("knife", "Gold Karambit"): 1000,    # 1.22.5: the karambit and the balisong in gold
    ("knife", "Gold Balisong"): 1000,
    ("awp", "AWP_1skin"): 100,           # 1.22.5: the triangles (free until then)
    ("knife", "nogektestskin"): 1000,
    ("deagle", "digle"): 750,
    ("rpg", "Web"): 400,
    ("awp", "AWPOLD"): 750,
}
# The neon wraps (1.21): four colours for every weapon, 90 Tokens each, the knife's 100.
NEON_WEAPONS = ("knife", "glock", "usp", "tec9", "m1911", "deagle", "uzi", "mp5", "shotgun", "ak47", "m4a1", "awp", "rpg", "svd")
NEON_COLOURS = ("Cyan", "Pink", "Green", "Yellow")
SHOP.update({(weapon, f"Neon {colour}"): 100 if weapon == "knife" else 90 for weapon in NEON_WEAPONS for colour in NEON_COLOURS})
# Gold and Pink Scribble (free until 1.22.5): 75 Tokens on every weapon, the knife's 100. Both are in the Old case too.
OLD_LOOKS = ("Gold", "Pink Scribble")
SHOP.update({(weapon, look): 100 if weapon == "knife" else 75 for weapon in NEON_WEAPONS for look in OLD_LOOKS})
# Skins of the shop that are not sold any more (1.22.6, 21 November 2026): the Halloween ones, the four of the Halloween
# case. They stay in SHOP: who bought them keeps them, an admin can still give or take them, and games show their price
# list; only buying them is refused. (The game marks them too: skin.json "retired", "No longer sold".)
NOT_SOLD = {("ak47", "Halloween"), ("m4a1", "Halloween"), ("knife", "Classic Halloween"), ("rpg", "Web")}
# Cases (1.22.2): each gives one of its skins the player has not got yet; the dearer the skin, the rarer. The Halloween
# case went in 1.22.5 (its skins were sold on until 1.22.6: NOT_SOLD).
CASES = {
    "neon": ("Neon case", 85, [(weapon, f"Neon {colour}") for weapon in NEON_WEAPONS for colour in NEON_COLOURS]),
    "old": ("Old case", 120, [("awp", "AWPOLD"), ("knife", "karambit"), ("knife", "nogektestskin"), ("deagle", "digle")]
            + [(weapon, look) for look in OLD_LOOKS for weapon in NEON_WEAPONS]),
}
# A match's Tokens times the bots' difficulty (rooms keep it as "Normal", "Hard" and so on).
DIFFICULTY_PAY = {"easy": 0.0, "normal": 1.0, "hard": 1.5, "extreme": 2.0}
PER_KILL = 1
PER_WIN = 5
OLD_DAY_LIMIT = 40      # the limit a day on own matches until 1.22.5; older games still say "up to 40 a day"
MAX_KILLS = 60          # in one match
# Games before 1.22.5 let everyone use Gold and Pink Scribble for free, and the Old case is mostly those now: such a game
# neither lists nor opens it (it would sell what that game already gives away).
OLD_CASE_FROM = (1, 22, 5)


def game_version(request: Optional[Request]) -> Optional[tuple]:
    """The game's version from its X-Game-Version header ("1.22.5" -> (1, 22, 5)), or None (tests, scripts)."""
    text = request.headers.get("x-game-version", "") if request is not None else ""
    return tuple(int(p) if p.isdigit() else 0 for p in text.split(".")) if text else None


def sees_case(key: str, version: Optional[tuple]) -> bool:
    return not (key == "old" and version is not None and version < OLD_CASE_FROM)


class MatchReport(BaseModel):
    kills: int = 0
    won: bool = False
    rounds: int = 0
    seconds: float = 0
    difficulty: str = "Normal"   # games before 1.22.2 do not say: as Normal


class BuyBody(BaseModel):
    weapon: str = ""
    skin: str = ""


class CaseBody(BaseModel):
    case: str = ""


def pay(kills: int, won: bool, difficulty: str = "Normal") -> int:
    base = max(0, min(kills, MAX_KILLS)) * PER_KILL + (PER_WIN if won else 0)
    return int(math.floor(base * DIFFICULTY_PAY.get((difficulty or "Normal").lower(), 1.0) + 0.5))


def install(app, s):
    def today() -> str:
        return time.strftime("%Y-%m-%d", time.gmtime())

    def view(con, user_id: str, version: Optional[tuple] = None) -> dict:
        tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user_id,)).fetchone()["halloween_tokens"]
        owned = [f"{r['weapon']}/{r['skin']}" for r in
                 con.execute("SELECT weapon, skin FROM owned_skins WHERE user_id = ? ORDER BY bought_at", (user_id,))]
        day = con.execute("SELECT earned FROM token_days WHERE user_id = ? AND day = ?", (user_id, today())).fetchone()
        # day_limit 0: no limit. Games before 1.22.5 print "up to {day_limit} a day", so they are still told 40.
        old_game = version is not None and version < OLD_CASE_FROM
        return {"tokens": tokens, "owned": owned, "today": day["earned"] if day else 0, "day_limit": OLD_DAY_LIMIT if old_game else 0,
                "shop": [{"weapon": w, "skin": k, "price": p} for (w, k), p in SHOP.items()],
                "cases": [{"id": key, "name": name, "price": price, "items": [f"{w}/{k}" for w, k in items]}
                          for key, (name, price, items) in CASES.items() if sees_case(key, version)]}

    def give(con, user_id: str, amount: int, own_match: bool) -> int:
        """Adds tokens; a player's own match also counts in the day's total ("today"). Returns how many."""
        if amount <= 0:
            return 0
        con.execute("UPDATE users SET halloween_tokens = halloween_tokens + ? WHERE id = ?", (amount, user_id))
        if own_match:
            con.execute("INSERT INTO token_days (user_id, day, earned) VALUES (?, ?, ?) "
                        "ON CONFLICT(user_id, day) DO UPDATE SET earned = earned + excluded.earned", (user_id, today(), amount))
        return amount

    @app.get("/tokens")
    def get_tokens(request: Request, user=Depends(s.current_user)):
        with s.DB_LOCK:
            return view(s.DB, user["id"], game_version(request))

    @app.post("/tokens/match")
    def own_match(body: MatchReport, request: Request, user=Depends(s.current_user)):
        if not 1 <= body.rounds <= 40 or not 0 <= body.kills <= MAX_KILLS or body.seconds < body.rounds * 15:
            raise HTTPException(422, "That match cannot have happened.")
        worth = pay(body.kills, body.won, body.difficulty)
        if worth == 0:   # Easy bots (x0), or nothing done: no need to count it towards the reports an hour
            with s.DB_LOCK:
                return dict(view(s.DB, user["id"], game_version(request)), earned=0, worth=0)
        s.limit(request, "tokens-match", 12, 3600, key=user["id"])
        with s.Transaction() as con:
            earned = give(con, user["id"], worth, own_match=True)
            return dict(view(con, user["id"], game_version(request)), earned=earned, worth=worth)

    @app.post("/tokens/buy")
    def buy(body: BuyBody, request: Request, user=Depends(s.current_user)):
        price = SHOP.get((body.weapon, body.skin))
        if price is None or (body.weapon, body.skin) in NOT_SOLD:
            raise HTTPException(404, "That skin is not for sale.")
        s.limit(request, "tokens-buy", 30, 3600, key=user["id"])
        with s.Transaction() as con:
            if con.execute("SELECT 1 FROM owned_skins WHERE user_id = ? AND weapon = ? AND skin = ?",
                           (user["id"], body.weapon, body.skin)).fetchone():
                return view(con, user["id"], game_version(request))
            tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user["id"],)).fetchone()["halloween_tokens"]
            if tokens < price:
                raise HTTPException(409, "Not enough Tokens.")
            con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ?", (price, user["id"]))
            con.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                        (user["id"], body.weapon, body.skin, price, s.now()))
            print(f"[tokens] {user['nick']} bought {body.weapon}/{body.skin} for {price}")
            return view(con, user["id"], game_version(request))

    @app.post("/tokens/open")
    def open_case(body: CaseBody, request: Request, user=Depends(s.current_user)):
        if body.case not in CASES:
            raise HTTPException(404, "There is no such case.")
        if not sees_case(body.case, game_version(request)):
            raise HTTPException(426, "Update Low Strike to open the Old case.")
        name, price, items = CASES[body.case]
        s.limit(request, "tokens-open", 60, 3600, key=user["id"])
        with s.Transaction() as con:
            owned = {(r["weapon"], r["skin"]) for r in
                     con.execute("SELECT weapon, skin FROM owned_skins WHERE user_id = ?", (user["id"],))}
            left = [item for item in items if item not in owned]
            if not left:
                raise HTTPException(409, "You have every skin of this case already.")
            tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user["id"],)).fetchone()["halloween_tokens"]
            if tokens < price:
                raise HTTPException(409, "Not enough Tokens.")
            weapon, skin = random.SystemRandom().choices(left, weights=[1.0 / SHOP[item] for item in left])[0]
            con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ?", (price, user["id"]))
            con.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                        (user["id"], weapon, skin, price, s.now()))
            print(f"[tokens] {user['nick']} opened a {name} for {price}: {weapon}/{skin}")
            return dict(view(con, user["id"], game_version(request)), won=f"{weapon}/{skin}")

    def room_match_over(con, players, terrorist_wins: int, swat_wins: int, difficulty: str = "Normal"):
        """An online room's match ended (reported once by its game host): every player is paid for it."""
        winner = "t" if terrorist_wins > swat_wins else "swat" if swat_wins > terrorist_wins else ""
        for p in players:
            if p.team in ("t", "swat") and con.execute("SELECT 1 FROM users WHERE id = ?", (p.user_id,)).fetchone():
                give(con, p.user_id, pay(p.kills, p.team == winner, difficulty), own_match=False)

    return {"room_match_over": room_match_over, "view": view}

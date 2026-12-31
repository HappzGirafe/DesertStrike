"""Tokens: the game's money, kept on the online account, for buying the skins in SHOP below.

    GET  /tokens          {tokens, owned: ["ak47/Halloween", ...], selling: [...], shop: [{weapon, skin, price}], cases:
                          [{id, name, price, items}], today, day_limit}; an odds case (games from 1.22.7) adds "odds":
                          each item's chance in percent, in the order of its items. "selling" (1.22.8): the account's items
                          up for sale on the market (market.py), out of "owned" until sold or taken back, yet still its own
    POST /tokens/match    a match the player's own game ran (against bots, or a LAN game): {kills, won, rounds, seconds,
                          difficulty}; pays PER_KILL a kill and PER_WIN for a win, times the bots' difficulty (Easy x0,
                          Normal x1, Hard x1.5, Extreme x2); no daily limit since 1.22.5 (they count in the day's total,
                          "today"; the reports an hour and the checks that a match could have happened still apply)
    POST /tokens/buy      {weapon, skin}: buys a skin of the shop, once (not one of NOT_SOLD, nor one the player has up for
                          sale on the market; the skins of NEW_SHOP only for games from 1.22.8, 426 for older ones)
    POST /tokens/open     {case}: opens a case: one of its skins the player has not got yet, at random (the dearer a skin,
                          the rarer); the answer names it in "won". The Knife box (1.22.8) is such a case, of every knife
                          model, and so is the Glove box (1.22.8), of its three pairs of gloves. The odds cases (the Ice case; the White and LS boxes, 1.22.8) give one prize at their odds
                          (a character, a skin, gloves or Tokens); one the player has already becomes Tokens. Their answer
                          adds "duplicate" (that item, else "") and "prize" (the Tokens given, else 0)
An item the player has up for sale on the market counts as theirs here too (holdings): the shop does not sell it to them,
a skin case does not give it, an odds case turns it into Tokens, and an Advent door does not give it again.
An online room's match is reported by its game host (the heartbeat at the end, with each player's kills): the same pay,
times the room's bot difficulty, without the daily cap. The prices are kept here; the game only shows them.
"""
import math
import random
import time
from datetime import datetime, timezone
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

ADVENT_SCHEMA = """
CREATE TABLE IF NOT EXISTS advent_claims (
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    season INTEGER NOT NULL,
    day INTEGER NOT NULL CHECK(day BETWEEN 1 AND 24),
    reward INTEGER NOT NULL CHECK(reward BETWEEN 10 AND 30),
    PRIMARY KEY (user_id, season, day)
);
"""

ADVENT_DAYS = 24
WRAP_DAY = 12
CHRISTMAS_WRAP = "Candy Cane"
CHRISTMAS_SHOTGUN = ("shotgun", "Candy Cane Shotgun")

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
    CHRISTMAS_SHOTGUN: 1500,
    ("character", "Santa Claus"): 3000,
    ("character", "Christmas Elf"): 3000,
    ("character", "Grinch"): 3000,
}
SHOP.update({("sticker", chr(letter)): 10 for letter in range(ord("A"), ord("Z") + 1)})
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
    # The Knife box (1.22.8): every knife model, the two red ones, the Bayonet and the Kukri only here (BOX_ITEMS); not
    # the colour wraps, nor the retired Classic Halloween knife.
    "knife": ("Knife box", 600, [("knife", "karambit"), ("knife", "Balisong"), ("knife", "Gold Karambit"),
                                 ("knife", "Gold Balisong"), ("knife", "nogektestskin"), ("knife", "Crimson Karambit"),
                                 ("knife", "Crimson Balisong"), ("knife", "Bayonet"), ("knife", "Kukri")]),
    # The Glove box (1.22.8): its three pairs, only here (BOX_ITEMS), each once, the dearer the rarer.
    "gloves": ("Glove box", 500, [("glove", "shadow"), ("glove", "skulls"), ("glove", "rider")]),
}
# The Ice case (1.22.7): each opening gives ONE prize, at these chances in percent (they add up to 100): the Ice Mummy,
# one of the three Christmas characters (10% in all, so never two), the Ice M4A1, the Ice gloves, or Tokens (54% in all).
# A Token prize ("tokens", "250") is paid at once and never kept in owned_skins. The cosmetics come only from this case
# (NOT_SOLD below), and one the player has already becomes Tokens instead (roll_prize), so it can always be opened.
TOKEN_PRIZE = "tokens"
ICE_CHARACTERS = ("Grinch", "Santa Claus", "Christmas Elf")
ODDS_CASES = {
    "ice": ("Ice case", 700, [(("character", "Ice Mummy"), 1.0)]
            + [(("character", name), 10 / 3) for name in ICE_CHARACTERS]
            + [(("m4a1", "Ice"), 20.0), (("glove", "ice"), 15.0), ((TOKEN_PRIZE, "100"), 30.0), ((TOKEN_PRIZE, "250"), 15.0),
               ((TOKEN_PRIZE, "500"), 7.0), ((TOKEN_PRIZE, "1000"), 2.0)]),
    # The White box (1.22.8): the white skins and the White gloves (64% in all), or Tokens (36%).
    "white": ("White box", 500, [(("m4a1", "Whiteout"), 12.0), (("deagle", "Whiteout"), 12.0), (("usp", "Whiteout"), 14.0),
                                 (("awp", "Whiteout"), 6.0), (("ak47", "Porcelain"), 10.0), (("glove", "white"), 10.0),
                                 ((TOKEN_PRIZE, "100"), 22.0), ((TOKEN_PRIZE, "250"), 10.0), ((TOKEN_PRIZE, "500"), 3.0),
                                 ((TOKEN_PRIZE, "1000"), 1.0)]),
    # The LS box (1.22.8): the owner's LS gloves, the Riptide AK-47 (30% in all), or Tokens (70%).
    "ls": ("LS box", 400, [(("glove", "ls"), 10.0), (("ak47", "Riptide"), 20.0), ((TOKEN_PRIZE, "100"), 38.0),
                           ((TOKEN_PRIZE, "250"), 22.0), ((TOKEN_PRIZE, "500"), 8.0), ((TOKEN_PRIZE, "1000"), 2.0)]),
}
# The Ice case's cosmetics are in SHOP not to be sold (NOT_SOLD), but so that an admin can give or take them and games
# know them as Tokens items. Their prices are nominal (the rarer, the dearer); the Christmas characters keep their 3000.
SHOP.update({("character", "Ice Mummy"): 10000, ("m4a1", "Ice"): 1500, ("glove", "ice"): 1000})
# They come only from the Ice case: the characters were sold for 3000 on the People screen until 1.22.7 (who bought one
# keeps it) and the Ice gloves were free to wear.
NOT_SOLD |= {item for item, _ in ODDS_CASES["ice"][2] if item[0] != TOKEN_PRIZE}
# The new items of the 1.22.8 boxes, the same way: nominal prices (the Knife box weighs its red knives by them), never
# sold (they come only from their box; players sell them to each other on the market, market.py). Games before 1.22.8
# do not know them: their shop list leaves them out (shop_list), so it stays what it was.
BOX_ITEMS = {("knife", "Crimson Karambit"): 1500, ("knife", "Crimson Balisong"): 1500, ("m4a1", "Whiteout"): 1200,
             ("deagle", "Whiteout"): 1000, ("usp", "Whiteout"): 900, ("awp", "Whiteout"): 1500, ("ak47", "Porcelain"): 1200,
             ("glove", "white"): 1000, ("ak47", "Riptide"): 1200, ("glove", "ls"): 1500,
             ("knife", "Bayonet"): 1200, ("knife", "Kukri"): 1200,
             ("glove", "shadow"): 1000, ("glove", "skulls"): 1200, ("glove", "rider"): 1500}
SHOP.update(BOX_ITEMS)
NOT_SOLD |= set(BOX_ITEMS)
# The shop's 1.22.8 skins, painted on the weapons' own models: sold to games from 1.22.8 only. An older game has not got
# them: its shop list leaves them out (shop_list), and buying one is refused with 426.
NEW_SHOP = {("mp5", "Indigo Paisley"): 350, ("usp", "Ink Riot"): 400, ("glock", "Deep Contour"): 300,
            ("glock", "Synthwave"): 450}
SHOP.update(NEW_SHOP)
# The odds cases' dice: os.urandom underneath, so nobody can work out the next roll. (tests/test_ice_case.py puts a
# seeded random.Random here to measure the odds.)
ROLL = random.SystemRandom()
# A match's Tokens times the bots' difficulty (rooms keep it as "Normal", "Hard" and so on).
DIFFICULTY_PAY = {"easy": 0.0, "normal": 1.0, "hard": 1.5, "extreme": 2.0}
PER_KILL = 1
PER_WIN = 5
OLD_DAY_LIMIT = 40      # the limit a day on own matches until 1.22.5; older games still say "up to 40 a day"
MAX_KILLS = 60          # in one match
# Games before 1.22.5 let everyone use Gold and Pink Scribble for free, and the Old case is mostly those now: such a game
# neither lists nor opens it (it would sell what that game already gives away).
OLD_CASE_FROM = (1, 22, 5)
# Games before 1.22.7 know only skins as a case's prizes, not characters, gloves or Tokens: they neither list nor open the
# odds cases. A request without a version (a script, an unknown game) counts as one of them.
ICE_CASE_FROM = (1, 22, 7)
# Games before 1.22.8 have neither the Knife, White, LS and Glove boxes nor their items, nor the NEW_SHOP skins: they
# neither list nor open nor buy them (and every other answer they get stays as it was). A request without a version
# counts as one of them too.
NEW_BOXES_FROM = (1, 22, 8)
NEW_BOXES = ("knife", "white", "ls", "gloves")


def parse_version(text: str) -> Optional[tuple]:
    """A game version as numbers ("1.22.5" -> (1, 22, 5)); None for none ("")."""
    # isdecimal, not isdigit: "²" is a digit that int() refuses (a 500 for a made-up header).
    return tuple(int(p) if p.isdecimal() else 0 for p in text.split(".")) if text else None


def game_version(request: Optional[Request]) -> Optional[tuple]:
    """The game's version from its X-Game-Version header ("1.22.5" -> (1, 22, 5)), or None (tests, scripts)."""
    return parse_version(request.headers.get("x-game-version", "") if request is not None else "")


def sees_case(key: str, version: Optional[tuple]) -> bool:
    if key in NEW_BOXES:
        return version is not None and version >= NEW_BOXES_FROM
    if key in ODDS_CASES:
        return version is not None and version >= ICE_CASE_FROM
    return not (key == "old" and version is not None and version < OLD_CASE_FROM)


def knows_1228(version: Optional[tuple]) -> bool:
    """A game from 1.22.8, which has the 1.22.8 boxes, their items and the NEW_SHOP skins."""
    return version is not None and version >= NEW_BOXES_FROM


def shop_list(version: Optional[tuple]) -> list:
    """The prices a game of this version is told: all of SHOP, in its order; a game before 1.22.8 (or a request without
    a version) gets the list it always got, without the 1.22.8 boxes' items and the NEW_SHOP skins."""
    new = knows_1228(version)
    return [{"weapon": w, "skin": k, "price": p} for (w, k), p in SHOP.items()
            if new or ((w, k) not in BOX_ITEMS and (w, k) not in NEW_SHOP)]


def for_sale(con, user_id: str) -> list:
    """The account's items up for sale on the market (market.py's market_listings), the oldest sale first, as (weapon,
    skin). They are out of owned_skins while they are up, but they are still the account's (holdings)."""
    return [(r["weapon"], r["skin"]) for r in
            con.execute("SELECT weapon, skin FROM market_listings WHERE seller_id = ? ORDER BY listed_at, id", (user_id,))]


def holdings(con, user_id: str) -> set:
    """Everything the account has: its items (owned_skins) and the ones it has up for sale on the market."""
    owned = {(r["weapon"], r["skin"]) for r in con.execute("SELECT weapon, skin FROM owned_skins WHERE user_id = ?", (user_id,))}
    return owned | set(for_sale(con, user_id))


def case_list(version: Optional[tuple]) -> list:
    """The cases a game of this version is offered. The skin cases look as they always did; an odds case adds "odds"."""
    return ([{"id": key, "name": name, "price": price, "items": [f"{w}/{k}" for w, k in items]}
             for key, (name, price, items) in CASES.items() if sees_case(key, version)]
            + [{"id": key, "name": name, "price": price, "items": [f"{w}/{k}" for (w, k), _ in prizes],
                "odds": [chance for _, chance in prizes]}
               for key, (name, price, prizes) in ODDS_CASES.items() if sees_case(key, version)])


def roll_prize(prizes: list, owned: set, rng) -> tuple:
    """One opening of an odds case: (the prize, and the owned item that was rolled first, or None).

    An item the player has already would be worth nothing to them, so it becomes Tokens: a second roll among the case's
    Token prizes only, at their own odds (the Ice case's 30:15:7:2)."""
    item = rng.choices([prize for prize, _ in prizes], weights=[chance for _, chance in prizes])[0]
    if item[0] == TOKEN_PRIZE or item not in owned:
        return item, None
    tokens = [(prize, chance) for prize, chance in prizes if prize[0] == TOKEN_PRIZE]
    return rng.choices([prize for prize, _ in tokens], weights=[chance for _, chance in tokens])[0], item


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


class AdventBody(BaseModel):
    season: int
    day: int


def advent_date(timestamp: float):
    date = datetime.fromtimestamp(timestamp, timezone.utc).date()
    return date.year, min(date.day, ADVENT_DAYS) if date.month == 12 else 0


def advent_items(day: int):
    if day == WRAP_DAY:
        return [(weapon, CHRISTMAS_WRAP) for weapon in NEON_WEAPONS]
    if day == ADVENT_DAYS:
        return [CHRISTMAS_SHOTGUN]
    return []


def pay(kills: int, won: bool, difficulty: str = "Normal") -> int:
    base = max(0, min(kills, MAX_KILLS)) * PER_KILL + (PER_WIN if won else 0)
    return int(math.floor(base * DIFFICULTY_PAY.get((difficulty or "Normal").lower(), 1.0) + 0.5))


def install(app, s):
    def today() -> str:
        return time.strftime("%Y-%m-%d", time.gmtime())

    def advent_view(con, user_id, date):
        season, unlocked = date
        rewards = [0] * ADVENT_DAYS
        for row in con.execute("SELECT day, reward FROM advent_claims WHERE user_id = ? AND season = ?", (user_id, season)):
            rewards[row["day"] - 1] = row["reward"]
        return {"season": season, "unlocked": unlocked, "rewards": rewards}

    def view(con, user_id: str, version: Optional[tuple] = None, date=None) -> dict:
        tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user_id,)).fetchone()["halloween_tokens"]
        owned = [f"{r['weapon']}/{r['skin']}" for r in
                 con.execute("SELECT weapon, skin FROM owned_skins WHERE user_id = ? ORDER BY bought_at", (user_id,))]
        day = con.execute("SELECT earned FROM token_days WHERE user_id = ? AND day = ?", (user_id, today())).fetchone()
        # day_limit 0: no limit. Games before 1.22.5 print "up to {day_limit} a day", so they are still told 40.
        old_game = version is not None and version < OLD_CASE_FROM
        return {"tokens": tokens, "owned": owned, "today": day["earned"] if day else 0, "day_limit": OLD_DAY_LIMIT if old_game else 0,
                "advent": advent_view(con, user_id, date if date is not None else advent_date(s.now())),
                "shop": shop_list(version), "cases": case_list(version),
                "selling": [f"{w}/{k}" for w, k in for_sale(con, user_id)]}   # older games ignore it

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
        if (body.weapon, body.skin) in NEW_SHOP and not knows_1228(game_version(request)):
            raise HTTPException(426, "Update Low Strike to buy this skin.")
        s.limit(request, "tokens-buy", 30, 3600, key=user["id"])
        with s.Transaction() as con:
            if con.execute("SELECT 1 FROM owned_skins WHERE user_id = ? AND weapon = ? AND skin = ?",
                           (user["id"], body.weapon, body.skin)).fetchone():
                return view(con, user["id"], game_version(request))
            if (body.weapon, body.skin) in for_sale(con, user["id"]):   # theirs still, on the market
                raise HTTPException(409, "You are selling that on the market. Cancel the sale to get it back.")
            tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user["id"],)).fetchone()["halloween_tokens"]
            if tokens < price:
                raise HTTPException(409, "Not enough Tokens.")
            con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ?", (price, user["id"]))
            con.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                        (user["id"], body.weapon, body.skin, price, s.now()))
            print(f"[tokens] {user['nick']} bought {body.weapon}/{body.skin} for {price}")
            return view(con, user["id"], game_version(request))

    @app.post("/tokens/advent")
    def open_advent(body: AdventBody, request: Request, user=Depends(s.current_user)):
        user_id = user["id"]
        s.limit(request, "tokens-advent", 60, 3600, key=user_id)
        with s.Transaction() as con:
            timestamp = s.now()
            date = advent_date(timestamp)
            season, unlocked = date
            if body.season != season or not 1 <= body.day <= unlocked:
                raise HTTPException(409, "That Advent door is not open yet.")
            rewards = advent_view(con, user_id, date)["rewards"]
            reward = rewards[body.day - 1]
            items = advent_items(body.day)
            if not reward:
                if any(amount == 0 for amount in rewards[:body.day - 1]):
                    raise HTTPException(409, "Open the earlier Advent doors first.")
                reward = random.SystemRandom().randint(10, 30)
                con.execute("INSERT INTO advent_claims (user_id, season, day, reward) VALUES (?, ?, ?, ?)",
                            (user_id, season, body.day, reward))
                give(con, user_id, reward, own_match=False)
                selling = set(for_sale(con, user_id))   # one up for sale on the market is the player's already
                con.executemany("INSERT OR IGNORE INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, 0, ?)",
                                [(user_id, weapon, skin, timestamp) for weapon, skin in items if (weapon, skin) not in selling])
            return dict(view(con, user_id, game_version(request), date), advent_reward=reward,
                        advent_items=[f"{weapon}/{skin}" for weapon, skin in items])

    def open_odds_case(key: str, request: Request, user) -> dict:
        """An odds case (the Ice case, the White and LS boxes): one prize at its odds. An item is kept as bought for the
        case's price; Tokens are paid at once. An item the player has up for sale on the market is a duplicate too."""
        name, price, prizes = ODDS_CASES[key]
        version = game_version(request)
        if not sees_case(key, version):
            raise HTTPException(426, f"Update Low Strike to open the {name}.")
        user_id = user["id"]
        s.limit(request, "tokens-open", 60, 3600, key=user_id)   # the same limit as the skin cases
        with s.Transaction() as con:
            tokens = con.execute("SELECT halloween_tokens FROM users WHERE id = ?", (user_id,)).fetchone()["halloween_tokens"]
            if tokens < price:
                raise HTTPException(409, "Not enough Tokens.")
            (kind, what), rolled = roll_prize(prizes, holdings(con, user_id), ROLL)
            con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ?", (price, user_id))
            prize = 0
            if kind == TOKEN_PRIZE:
                prize = give(con, user_id, int(what), own_match=False)
            else:
                con.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                            (user_id, kind, what, price, s.now()))
            won = f"{kind}/{what}"
            duplicate = f"{rolled[0]}/{rolled[1]}" if rolled else ""
            print(f"[tokens] {user['nick']} opened the {name} for {price}: {won}" + (f" (had {duplicate})" if duplicate else ""))
            return dict(view(con, user_id, version), won=won, duplicate=duplicate, prize=prize)

    @app.post("/tokens/open")
    def open_case(body: CaseBody, request: Request, user=Depends(s.current_user)):
        if body.case in ODDS_CASES:
            return open_odds_case(body.case, request, user)
        if body.case not in CASES:
            raise HTTPException(404, "There is no such case.")
        name, price, items = CASES[body.case]
        if not sees_case(body.case, game_version(request)):
            raise HTTPException(426, f"Update Low Strike to open the {name}.")   # the Old case, the Knife box
        s.limit(request, "tokens-open", 60, 3600, key=user["id"])
        with s.Transaction() as con:
            owned = holdings(con, user["id"])   # and never one the player has up for sale on the market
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

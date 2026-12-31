"""Checks the 1.22.8 boxes (the Knife box, the White box, the LS box and the Glove box) and the shop's 1.22.8 skins
against an isolated in-memory account database, without a network: the owner's prices, items and odds (they add up to
100), the version gate (games before 1.22.8 get exactly the answers they got before, and 426 when they try to open a
box or buy one of the new skins), that the Knife box and the Glove box give only what the account lacks (never one it
has up for sale on the market) and say when it has them all, that a prize the account has already becomes Tokens,
that none of the boxes' items can be bought, that the new skins can (from 1.22.8), and that an admin can give and take
them. From 1.22.10 every case has odds and Tokens in it, and a prize the account has already comes once more as a copy
(AllOddsTests), while 1.22.8 and 1.22.9 get the answers they got.

Run:  .venv/Scripts/python.exe tests/test_boxes.py      (from online-server/; prints the odds it measured)
"""
from collections import Counter
from contextlib import contextmanager, redirect_stdout
from datetime import datetime, timezone
import io
import math
from pathlib import Path
import random
import sqlite3
import sys
from threading import RLock
from types import SimpleNamespace
import unittest
from unittest import mock

from fastapi import FastAPI, HTTPException, Request

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import admin
import market
import tokens

# The owner's boxes (DESIGN.md, 2026-12-15), written out again here so that a slip in tokens.py shows.
# The second 1.22.8 request (2026-12-16): the Bayonet and the Kukri in the Knife box, the Glove box, four shop skins.
KNIVES = ["knife/karambit", "knife/Balisong", "knife/Gold Karambit", "knife/Gold Balisong", "knife/nogektestskin",
          "knife/Crimson Karambit", "knife/Crimson Balisong", "knife/Bayonet", "knife/Kukri"]
KNIFE_PRICES = {"knife/karambit": 400, "knife/Balisong": 750, "knife/Gold Karambit": 1000, "knife/Gold Balisong": 1000,
                "knife/nogektestskin": 1000, "knife/Crimson Karambit": 1500, "knife/Crimson Balisong": 1500,
                "knife/Bayonet": 1200, "knife/Kukri": 1200}
GLOVE_BOX = ["glove/shadow", "glove/skulls", "glove/rider"]
GLOVE_PRICES = {"glove/shadow": 1000, "glove/skulls": 1200, "glove/rider": 1500}
WHITE = {"m4a1/Whiteout": 12, "deagle/Whiteout": 12, "usp/Whiteout": 14, "awp/Whiteout": 6, "ak47/Porcelain": 10,
         "glove/white": 10, "tokens/100": 22, "tokens/250": 10, "tokens/500": 3, "tokens/1000": 1}
LS = {"glove/ls": 10, "ak47/Riptide": 20, "tokens/100": 38, "tokens/250": 22, "tokens/500": 8, "tokens/1000": 2}
BOXES = {"knife": ("Knife box", 600), "white": ("White box", 500), "ls": ("LS box", 400), "gloves": ("Glove box", 500)}
NEW_ITEMS = {"knife/Crimson Karambit": 1500, "knife/Crimson Balisong": 1500, "m4a1/Whiteout": 1200, "deagle/Whiteout": 1000,
             "usp/Whiteout": 900, "awp/Whiteout": 1500, "ak47/Porcelain": 1200, "glove/white": 1000, "ak47/Riptide": 1200,
             "glove/ls": 1500, "knife/Bayonet": 1200, "knife/Kukri": 1200, **GLOVE_PRICES}
NEW_SHOP = {"mp5/Indigo Paisley": 350, "usp/Ink Riot": 400, "glock/Deep Contour": 300, "glock/Synthwave": 450}
CASE_IDS = ["neon", "old", "knife", "gloves", "ice", "white", "ls"]   # as a 1.22.8 game is offered them
TOKEN_PRIZES = {"tokens/100": 100, "tokens/250": 250, "tokens/500": 500, "tokens/1000": 1000}
OLDER = (None, "1.19", "1.22.5", "1.22.7", "1.22.7.9")   # games that do not know the boxes (and a request without a version)
NEWER = ("1.22.8", "1.22.9", "1.22.10", "1.23", "2.0")
# Every case with odds, and Tokens in all of them (2026-12-28), for games from 1.22.10: the skins' chances, then the Tokens'.
NEON_WEAPONS = ["knife", "glock", "usp", "tec9", "m1911", "deagle", "uzi", "mp5", "shotgun", "ak47", "m4a1", "awp", "rpg", "svd"]
ALL_ODDS = {
    "neon": ("Neon case", 85, {**{f"{weapon}/Neon {colour}": 16 / 14 for weapon in NEON_WEAPONS for colour in ("Cyan", "Pink", "Green", "Yellow")},
                               "tokens/25": 20, "tokens/50": 10, "tokens/100": 4, "tokens/250": 2}),
    "old": ("Old case", 120, {"knife/karambit": 3, "awp/AWPOLD": 2, "deagle/digle": 2, "knife/nogektestskin": 1,
                              **{f"{weapon}/{look}": 2 for look in ("Gold", "Pink Scribble") for weapon in NEON_WEAPONS},
                              "tokens/25": 18, "tokens/50": 11, "tokens/100": 5, "tokens/250": 2}),
    "knife": ("Knife box", 600, {"knife/karambit": 16, "knife/Balisong": 8, "knife/Gold Karambit": 7, "knife/Gold Balisong": 7,
                                 "knife/nogektestskin": 6, "knife/Bayonet": 6, "knife/Kukri": 6, "knife/Crimson Karambit": 4,
                                 "knife/Crimson Balisong": 4, "tokens/100": 20, "tokens/250": 11, "tokens/500": 4, "tokens/1000": 1}),
    "gloves": ("Glove box", 500, {"glove/shadow": 26, "glove/skulls": 20, "glove/rider": 14, "tokens/100": 22, "tokens/250": 12,
                                  "tokens/500": 5, "tokens/1000": 1}),
}
WITH_ALL_ODDS = ("1.22.10", "1.22.11", "1.23", "2.0")
ROLLS = 200_000          # rolls of the dice alone, for the White and LS boxes' odds
KNIFE_OPENINGS = 6_000   # Knife box openings through the server (a skin case has no dice of its own to roll alone)
SEED = 20261215


def within(count: int, total: int, percent: float, sigmas: float = 5.0) -> bool:
    """Whether count of total is percent%, give or take a few standard deviations of such a count."""
    p = percent / 100
    return abs(count / total - p) <= sigmas * math.sqrt(p * (1 - p) / total)


def report(title: str, counts: Counter, total: int, wanted: dict):
    print(f"\n{title}, {total} openings:")
    for item, percent in wanted.items():
        print(f"  {item:<24} wanted {percent:7.3f}%   measured {100 * counts[item] / total:7.3f}%")


def items_of(key: str) -> list:
    """A box's items as "kind/id", in its order."""
    if key in tokens.CASES:
        return [f"{w}/{k}" for w, k in tokens.CASES[key][2]]
    return [f"{w}/{k}" for (w, k), _ in tokens.ODDS_CASES[key][2]]


class BoxTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:", isolation_level=None)
        self.db.row_factory = sqlite3.Row
        self.db.execute("PRAGMA foreign_keys = ON")
        self.db.execute("CREATE TABLE users (id TEXT PRIMARY KEY, nick TEXT NOT NULL, nick_key TEXT NOT NULL, "
                        "created_at REAL NOT NULL DEFAULT 0, played_seconds REAL NOT NULL DEFAULT 0)")
        self.db.executescript(tokens.SCHEMA + tokens.ADVENT_SCHEMA + admin.SCHEMA + market.SCHEMA + market.COPIES_SCHEMA)
        self.db.execute("INSERT INTO users (id, nick, nick_key) VALUES ('player', 'Player', 'player'), ('boss', 'Boss', 'boss')")
        self.limits = []

        @contextmanager
        def transaction():
            self.db.execute("BEGIN IMMEDIATE")
            try:
                yield self.db
            except BaseException:
                self.db.execute("ROLLBACK")
                raise
            else:
                self.db.execute("COMMIT")

        def limit(request, name, count, seconds, key=None):
            self.limits.append((name, count, seconds, key))

        app = FastAPI()
        service = SimpleNamespace(DB=self.db, DB_LOCK=RLock(), Transaction=transaction, current_user=lambda: None,
                                  now=lambda: datetime(2026, 12, 16, tzinfo=timezone.utc).timestamp(), limit=limit,
                                  CONFIG=SimpleNamespace(admin_nicks={"boss"}))
        view = tokens.install(app, service)["view"]
        admin.install(app, service, tokens, view)
        market.install(app, service, view)
        self.routes = {route.path: route.endpoint for route in app.routes}
        seeded = mock.patch.object(tokens, "ROLL", random.Random(SEED))   # the same openings on every run
        seeded.start()
        self.addCleanup(seeded.stop)

    def tearDown(self):
        self.db.close()

    @staticmethod
    def request(version=None):
        return Request({"type": "http", "headers": [(b"x-game-version", version.encode())] if version else []})

    def get(self, version="1.22.8"):
        return self.routes["/tokens"](self.request(version), {"id": "player", "nick": "Player"})

    def open(self, case, version="1.22.8"):
        with redirect_stdout(io.StringIO()):   # the server's log line for each opening
            return self.routes["/tokens/open"](tokens.CaseBody(case=case), self.request(version), {"id": "player", "nick": "Player"})

    def buy(self, item, version="1.22.8"):
        weapon, skin = item.split("/", 1)
        with redirect_stdout(io.StringIO()):
            return self.routes["/tokens/buy"](tokens.BuyBody(weapon=weapon, skin=skin), self.request(version),
                                              {"id": "player", "nick": "Player"})

    def sell(self, item, price=500):
        with redirect_stdout(io.StringIO()):
            return self.routes["/market/sell"](market.SellBody(item=item, price=price), self.request("1.22.8"),
                                               {"id": "player", "nick": "Player"})

    def admin_skin(self, item, owned=True):
        weapon, skin = item.split("/", 1)
        with redirect_stdout(io.StringIO()):
            return self.routes["/admin/skins"](admin.SkinBody(nick="Player", weapon=weapon, skin=skin, owned=owned),
                                               self.request("1.22.8"), {"id": "boss", "nick": "Boss"})

    def give(self, *items):
        """The player has these (as an admin gives them, but without the log)."""
        self.db.executemany("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES ('player', ?, ?, 0, 0)",
                            [tuple(item.split("/", 1)) for item in items])

    def set_tokens(self, amount):
        self.db.execute("UPDATE users SET halloween_tokens = ? WHERE id = 'player'", (amount,))

    def balance(self):
        return self.db.execute("SELECT halloween_tokens FROM users WHERE id = 'player'").fetchone()[0]

    def stored(self):
        """The player's owned_skins rows: "weapon/skin" -> the price kept with it."""
        return {f"{r['weapon']}/{r['skin']}": r["price"] for r in
                self.db.execute("SELECT weapon, skin, price FROM owned_skins WHERE user_id = 'player'")}

    def copies(self):
        """How many the player has of each item: "weapon/skin" -> copies."""
        return {f"{r['weapon']}/{r['skin']}": r["copies"] for r in
                self.db.execute("SELECT weapon, skin, copies FROM owned_skins WHERE user_id = 'player'")}

    def refused(self, call, status):
        with self.assertRaises(HTTPException) as caught:
            call()
        self.assertEqual(caught.exception.status_code, status)
        return caught.exception.detail

    def test_the_boxes_are_the_owners(self):
        self.assertEqual(tokens.NEW_BOXES_FROM, (1, 22, 8))
        self.assertEqual(set(tokens.NEW_BOXES), set(BOXES))
        self.assertEqual((tokens.CASES["knife"][0], tokens.CASES["knife"][1], items_of("knife")), ("Knife box", 600, KNIVES))
        self.assertEqual((tokens.CASES["gloves"][0], tokens.CASES["gloves"][1], items_of("gloves")), ("Glove box", 500, GLOVE_BOX))
        self.assertEqual({item: tokens.SHOP[tuple(item.split("/", 1))] for item in GLOVE_BOX}, GLOVE_PRICES)
        self.assertEqual({f"{w}/{k}": p for (w, k), p in tokens.NEW_SHOP.items()}, NEW_SHOP)
        for item, price in NEW_SHOP.items():   # in SHOP at their prices, and sold
            self.assertEqual(tokens.SHOP[tuple(item.split("/", 1))], price, item)
            self.assertNotIn(tuple(item.split("/", 1)), tokens.NOT_SOLD, item)
        for key, wanted in (("white", WHITE), ("ls", LS)):
            name, price, prizes = tokens.ODDS_CASES[key]
            self.assertEqual((name, price), BOXES[key])
            self.assertEqual(items_of(key), list(wanted), key)
            for (kind, what), chance in prizes:
                self.assertAlmostEqual(chance, wanted[f"{kind}/{what}"], places=9, msg=f"{key}: {kind}/{what}")
            self.assertTrue(math.isclose(sum(chance for _, chance in prizes), 100), key)   # they add up to 100
        self.assertEqual({item: tokens.SHOP[tuple(item.split("/", 1))] for item in KNIVES}, KNIFE_PRICES)
        self.assertEqual({f"{w}/{k}": p for (w, k), p in tokens.BOX_ITEMS.items()}, NEW_ITEMS)
        for item, price in NEW_ITEMS.items():   # nominal prices in SHOP (an admin can give them), and never sold
            self.assertEqual(tokens.SHOP[tuple(item.split("/", 1))], price, item)
            self.assertIn(tuple(item.split("/", 1)), tokens.NOT_SOLD, item)
        # The knives the shop sells are in the Knife box too, and still sold.
        for item in KNIVES[:5]:
            self.assertNotIn(tuple(item.split("/", 1)), tokens.NOT_SOLD, item)
        # A 1.22.8 game is offered all the cases: the skin cases (the Knife box among them, without odds), then the odds
        # cases, each with its chances in the order of its items.
        listed = {case["id"]: case for case in self.get()["cases"]}
        self.assertEqual(list(listed), CASE_IDS)
        self.assertEqual(listed["knife"], {"id": "knife", "name": "Knife box", "price": 600, "items": KNIVES})
        self.assertEqual(listed["gloves"], {"id": "gloves", "name": "Glove box", "price": 500, "items": GLOVE_BOX})
        for key, wanted in (("white", WHITE), ("ls", LS)):
            self.assertEqual((listed[key]["name"], listed[key]["price"], listed[key]["items"]), (*BOXES[key], list(wanted)))
            self.assertEqual(listed[key]["odds"], list(wanted.values()), key)

    def test_older_games_get_the_answers_they_got_before(self):
        def before(version):   # the case list as tokens.view made it in 1.22.7
            return ([{"id": key, "name": name, "price": price, "items": [f"{w}/{k}" for w, k in items]}
                     for key, (name, price, items) in tokens.CASES.items()
                     if key not in ("knife", "gloves") and not (key == "old" and version is not None and version < tokens.OLD_CASE_FROM)]
                    + [{"id": "ice", "name": "Ice case", "price": 700, "items": items_of("ice"),
                        "odds": [chance for _, chance in tokens.ODDS_CASES["ice"][2]]}
                       for _ in [0] if version is not None and version >= tokens.ICE_CASE_FROM])

        old_shop = [{"weapon": w, "skin": k, "price": p} for (w, k), p in tokens.SHOP.items()
                    if (w, k) not in tokens.BOX_ITEMS and (w, k) not in tokens.NEW_SHOP]
        self.assertEqual(old_shop[-3:], [{"weapon": "character", "skin": "Ice Mummy", "price": 10000},   # 1.22.7's last ones
                                         {"weapon": "m4a1", "skin": "Ice", "price": 1500}, {"weapon": "glove", "skin": "ice", "price": 1000}])
        for version in OLDER:
            answer = self.get(version)
            self.assertEqual(answer["cases"], before(tokens.game_version(self.request(version))), version)
            self.assertEqual(answer["shop"], old_shop, version)   # the shop list without the boxes' items
        for version in NEWER:
            answer = self.get(version)
            self.assertEqual([case["id"] for case in answer["cases"]], CASE_IDS, version)
            self.assertEqual(answer["shop"], old_shop + [{"weapon": item.split("/")[0], "skin": item.split("/", 1)[1], "price": price}
                                                         for item, price in {**NEW_ITEMS, **NEW_SHOP}.items()], version)   # theirs come last

    def test_older_games_cannot_open_them(self):
        self.set_tokens(5000)
        for version in OLDER:
            for key, (name, _) in BOXES.items():
                self.assertEqual(self.refused(lambda: self.open(key, version), 426), f"Update Low Strike to open the {name}.",
                                 (key, version))
        self.assertEqual((self.balance(), self.stored(), self.limits), (5000, {}, []))   # nothing taken, no limit used
        # Older games' other answers are the same: the Old case is still refused to games before 1.22.5, an unknown
        # case is no case, and the Ice case opens for a 1.22.7 game as before.
        self.assertEqual(self.refused(lambda: self.open("old", "1.22.4"), 426), "Update Low Strike to open the Old case.")
        self.assertEqual(self.refused(lambda: self.open("gold", "1.22.7"), 404), "There is no such case.")
        self.assertIn(self.open("ice", "1.22.7")["won"], items_of("ice"))
        for key in BOXES:
            self.open(key, "1.22.8")
        self.assertEqual(self.limits, [("tokens-open", 60, 3600, "player")] * (1 + len(BOXES)))   # the cases' limit, shared

    def test_none_of_the_new_items_can_be_bought(self):
        self.set_tokens(50_000)
        for item in NEW_ITEMS:
            for version in ("1.22.7", "1.22.8"):
                self.assertEqual(self.refused(lambda: self.buy(item, version), 404), "That skin is not for sale.", item)
        self.assertEqual((self.balance(), self.stored()), (50_000, {}))
        self.assertEqual(self.buy("knife/karambit")["tokens"], 49_600)   # the shop's own knives are still sold
        prices = {f"{entry['weapon']}/{entry['skin']}": entry["price"] for entry in self.get()["shop"]}
        self.assertEqual({item: prices.get(item) for item in NEW_ITEMS}, NEW_ITEMS)   # a 1.22.8 game knows their prices
        self.assertFalse(set(TOKEN_PRIZES) & set(prices))   # a Token prize is no item

    def test_the_new_skins_are_sold_to_new_games_only(self):
        self.set_tokens(5000)
        for item in NEW_SHOP:
            for version in OLDER:
                self.assertEqual(self.refused(lambda: self.buy(item, version), 426), "Update Low Strike to buy this skin.",
                                 (item, version))
        self.assertEqual((self.balance(), self.stored(), self.limits), (5000, {}, []))   # nothing taken, no limit used
        left = 5000
        for item, price in NEW_SHOP.items():
            left -= price
            self.assertEqual(self.buy(item)["tokens"], left, item)
            self.assertEqual(self.buy(item)["tokens"], left, item)   # bought once: asking again changes nothing
        self.assertEqual(self.stored(), NEW_SHOP)
        self.assertTrue(set(NEW_SHOP) <= set(self.get()["owned"]))
        self.assertEqual(self.refused(lambda: self.sell("glock/Synthwave", 600) and self.buy("glock/Synthwave"), 409),
                         "You are selling that on the market. Cancel the sale to get it back.")

    def test_an_admin_can_give_and_take_them(self):
        for item in NEW_ITEMS:
            self.assertIn(item, self.admin_skin(item)["owned"])
        self.assertEqual(self.stored(), {item: 0 for item in NEW_ITEMS})
        for item in NEW_ITEMS:
            self.assertNotIn(item, self.admin_skin(item, owned=False)["owned"])
        self.assertEqual(self.stored(), {})
        actions = [row["action"] for row in self.db.execute("SELECT action FROM admin_log ORDER BY id")]
        self.assertEqual(actions, [f"gave {item}" for item in NEW_ITEMS] + [f"took {item}" for item in NEW_ITEMS])

    def test_each_box_takes_its_price(self):
        for key, (name, price) in BOXES.items():
            self.set_tokens(price - 1)
            self.assertEqual(self.refused(lambda: self.open(key), 409), "Not enough Tokens.", key)
            self.assertEqual((self.balance(), self.stored()), (price - 1, {}), key)
            self.set_tokens(price)
            answer = self.open(key)
            prize = TOKEN_PRIZES.get(answer["won"], 0)
            self.assertIn(answer["won"], items_of(key), key)
            self.assertEqual((answer["tokens"], self.balance()), (prize, prize), key)   # the price taken, a Token prize paid
            # An item is kept as bought for the box's price; a Token prize is never kept.
            self.assertEqual(self.stored(), {} if prize else {answer["won"]: price}, key)
            self.db.execute("DELETE FROM owned_skins")

    def test_the_knife_box_gives_only_knives_the_account_lacks(self):
        self.give("knife/karambit", "knife/Gold Balisong", "knife/nogektestskin", "knife/Crimson Karambit", "knife/Kukri")
        self.set_tokens(600 * 5)
        won = [self.open("knife")["won"] for _ in range(4)]
        self.assertEqual(set(won), {"knife/Balisong", "knife/Gold Karambit", "knife/Crimson Balisong", "knife/Bayonet"})   # each once
        self.assertEqual(set(self.stored()), set(KNIVES))
        self.assertEqual(self.refused(lambda: self.open("knife"), 409), "You have every skin of this case already.")
        self.assertEqual(self.balance(), 600)   # nothing taken for the refused opening
        # The knives a 1.22.8 game shows in its inventory are the box's nine.
        self.assertEqual({item for item in self.get()["owned"] if item.startswith("knife/")}, set(KNIVES))

    def test_the_glove_box_gives_each_pair_once(self):
        self.give("glove/skulls")
        self.sell("glove/skulls", 900)   # up for sale: still the player's, so the box does not give it
        self.set_tokens(500 * 3)
        won = [self.open("gloves")["won"] for _ in range(2)]
        self.assertEqual(set(won), {"glove/shadow", "glove/rider"})
        self.assertEqual(self.stored(), {"glove/shadow": 500, "glove/rider": 500})   # kept as bought for the box's price
        self.assertEqual(self.refused(lambda: self.open("gloves"), 409), "You have every skin of this case already.")
        self.assertEqual(self.balance(), 500)
        # The dice weigh each pair by 1/price, as every skin case does: the cheapest is the commonest.
        rng = random.Random(SEED)
        counts = Counter()
        with mock.patch.object(tokens, "random", SimpleNamespace(SystemRandom=lambda: rng)):
            for _ in range(3000):
                self.db.execute("DELETE FROM owned_skins")
                self.db.execute("DELETE FROM market_listings")
                self.set_tokens(500)
                counts[self.open("gloves")["won"]] += 1
        weights = {item: 1 / price for item, price in GLOVE_PRICES.items()}
        wanted = {item: 100 * weight / sum(weights.values()) for item, weight in weights.items()}
        report("The Glove box's first pair (a new account, seeded dice)", counts, 3000, wanted)
        for item, percent in wanted.items():
            self.assertTrue(within(counts[item], 3000, percent), f"{item}: {100 * counts[item] / 3000:.2f}%")

    def test_the_knife_box_never_gives_a_knife_up_for_sale(self):
        self.give("knife/Crimson Balisong", "knife/karambit")
        self.sell("knife/Crimson Balisong", 2000)   # out of owned_skins while it is up, but still the player's
        self.sell("knife/karambit", 400)
        self.assertEqual(self.get()["selling"], ["knife/Crimson Balisong", "knife/karambit"])
        self.set_tokens(600 * 8)
        won = [self.open("knife")["won"] for _ in range(7)]
        self.assertEqual(set(won), set(KNIVES) - {"knife/Crimson Balisong", "knife/karambit"})
        self.assertEqual(self.refused(lambda: self.open("knife"), 409), "You have every skin of this case already.")
        self.assertEqual(self.balance(), 600)
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM market_listings").fetchone()[0], 2)   # both still up for sale

    def test_the_knife_box_odds_through_the_server(self):
        # A new account's first knife, many times: the dice weigh each knife by 1/price, as every skin case does.
        weights = {item: 1 / price for item, price in KNIFE_PRICES.items()}
        wanted = {item: 100 * weight / sum(weights.values()) for item, weight in weights.items()}
        self.assertTrue(math.isclose(sum(wanted.values()), 100))
        rng = random.Random(SEED)
        counts = Counter()
        with mock.patch.object(tokens, "random", SimpleNamespace(SystemRandom=lambda: rng)):   # seeded, for the same run each time
            for _ in range(KNIFE_OPENINGS):
                self.set_tokens(600)
                counts[self.open("knife")["won"]] += 1
                self.db.execute("DELETE FROM owned_skins")
        report("The Knife box's first knife (a new account, seeded dice)", counts, KNIFE_OPENINGS, wanted)
        self.assertEqual(set(counts), set(KNIVES))
        for item, percent in wanted.items():
            self.assertTrue(within(counts[item], KNIFE_OPENINGS, percent), f"{item}: {100 * counts[item] / KNIFE_OPENINGS:.2f}%")

    def test_the_white_and_ls_odds_over_many_rolls(self):
        rng = random.Random(SEED)
        for key, wanted in (("white", WHITE), ("ls", LS)):
            prizes = tokens.ODDS_CASES[key][2]
            counts = Counter()
            for _ in range(ROLLS):
                (kind, what), rolled = tokens.roll_prize(prizes, set(), rng)
                self.assertIsNone(rolled)   # a new player has nothing twice
                counts[f"{kind}/{what}"] += 1
            report(f"The {BOXES[key][0]}'s odds measured (a new player, seeded dice)", counts, ROLLS, wanted)
            for item, percent in wanted.items():
                self.assertTrue(within(counts[item], ROLLS, percent), f"{key} {item}: {100 * counts[item] / ROLLS:.3f}%")
            # A player with all the box's items: every opening pays Tokens, at the Token prizes' own shares.
            everything = {tuple(item.split("/", 1)) for item in wanted if item not in TOKEN_PRIZES}
            token_total = sum(wanted[prize] for prize in TOKEN_PRIZES)
            shares = {prize: 100 * wanted[prize] / token_total for prize in TOKEN_PRIZES}
            paid = Counter()
            for _ in range(ROLLS):
                (kind, what), rolled = tokens.roll_prize(prizes, everything, rng)
                paid[f"{kind}/{what}"] += 1
            report(f"Tokens from the {BOXES[key][0]} for a player who has all its items", paid, ROLLS, shares)
            self.assertEqual(sum(paid[prize] for prize in TOKEN_PRIZES), ROLLS)
            for prize, percent in shares.items():
                self.assertTrue(within(paid[prize], ROLLS, percent), f"{key} {prize}: {100 * paid[prize] / ROLLS:.3f}%")

    def test_a_prize_the_player_has_becomes_tokens(self):
        # The White box's six items, one of them up for sale on the market: every opening pays Tokens, names the item
        # the dice gave first, and keeps nothing (the one for sale stays up for sale).
        white = [item for item in WHITE if item not in TOKEN_PRIZES]
        self.give(*white)
        self.sell("awp/Whiteout", 3000)
        self.set_tokens(500 * 120)
        paid, duplicates = 0, Counter()
        for _ in range(120):
            answer = self.open("white")
            self.assertIn(answer["won"], TOKEN_PRIZES)
            self.assertEqual(answer["prize"], TOKEN_PRIZES[answer["won"]])
            self.assertIn(answer["duplicate"], white + [""])
            duplicates[answer["duplicate"]] += 1
            paid += answer["prize"]
        self.assertEqual(self.balance(), paid)
        self.assertEqual(set(self.stored()), set(white) - {"awp/Whiteout"})   # nothing new, and the AWP not back
        self.assertEqual(self.get()["selling"], ["awp/Whiteout"])
        self.assertGreater(duplicates["awp/Whiteout"], 0)   # the one for sale was rolled, and became Tokens too
        self.assertGreater(duplicates[""], 0)   # (and the dice gave Tokens straight away too)
        # The LS box: with the gloves only, a Riptide can still come; the gloves become Tokens.
        self.give("glove/ls")
        self.set_tokens(400 * 60)
        for _ in range(60):
            answer = self.open("ls")
            self.assertIn(answer["won"], list(TOKEN_PRIZES) + ["ak47/Riptide"])
            self.assertIn(answer["duplicate"], ["", "glove/ls"])
            if answer["won"] == "ak47/Riptide":
                self.assertEqual(self.stored()["ak47/Riptide"], 400)
                self.db.execute("DELETE FROM owned_skins WHERE skin = 'Riptide'")   # so that it can come again


class AllOddsTests(BoxTests):
    """The cases as games from 1.22.10 get them. (Every test of BoxTests runs here too: older games' answers stay.)"""

    def test_every_case_has_odds_and_tokens(self):
        self.assertEqual(tokens.ALL_ODDS_FROM, (1, 22, 10))
        self.assertEqual(set(tokens.SKIN_CASE_ODDS), set(tokens.CASES))
        for version in WITH_ALL_ODDS:
            listed = {case["id"]: case for case in self.get(version)["cases"]}
            self.assertEqual(list(listed), CASE_IDS, version)
            for key, case in listed.items():
                self.assertEqual(len(case["odds"]), len(case["items"]), key)
                self.assertTrue(math.isclose(sum(case["odds"]), 100), f"{key}: {sum(case['odds'])}")
                self.assertTrue(any(item.startswith("tokens/") for item in case["items"]), key)
                self.assertEqual(len(set(case["items"])), len(case["items"]), key)   # nothing listed twice
            for key, (name, price, wanted) in ALL_ODDS.items():
                self.assertEqual((listed[key]["name"], listed[key]["price"]), (name, price))
                self.assertEqual(sorted(listed[key]["items"]), sorted(wanted), key)
                for item, chance in zip(listed[key]["items"], listed[key]["odds"]):
                    self.assertAlmostEqual(chance, wanted[item], places=9, msg=f"{key}: {item}")
                # The same skins as the case has for older games, every one in SHOP (the game knows its price).
                self.assertEqual({item for item in wanted if not item.startswith("tokens/")}, set(items_of(key)), key)
                self.assertTrue(all(tuple(item.split("/", 1)) in tokens.SHOP for item in items_of(key)), key)
            # The Ice, White and LS cases as 1.22.8 games have them.
            before = {case["id"]: case for case in self.get("1.22.8")["cases"]}
            for key in ("ice", "white", "ls"):
                self.assertEqual(listed[key], before[key])

    def test_1228_and_1229_games_get_the_answers_they_got(self):
        for version in ("1.22.8", "1.22.9", "1.22.9.5"):
            listed = {case["id"]: case for case in self.get(version)["cases"]}
            self.assertEqual(list(listed), CASE_IDS, version)
            for key, (name, price, _) in ALL_ODDS.items():
                self.assertEqual(listed[key], {"id": key, "name": name, "price": price, "items": items_of(key)}, (version, key))
        # And they still open them the old way: a skin the player lacks every time, no "prize" in the answer.
        self.set_tokens(85 * 56 + 85)
        won = [self.open("neon", "1.22.9") for _ in range(56)]
        self.assertEqual({answer["won"] for answer in won}, set(items_of("neon")))
        self.assertFalse(any("prize" in answer or "duplicate" in answer for answer in won))
        self.assertEqual(self.refused(lambda: self.open("neon", "1.22.9"), 409), "You have every skin of this case already.")

    def test_an_opening_takes_the_price_and_gives_one_prize(self):
        for key, (_, price, wanted) in ALL_ODDS.items():
            self.set_tokens(price - 1)
            self.assertEqual(self.refused(lambda: self.open(key, "1.22.10"), 409), "Not enough Tokens.", key)
            seen = set()
            for _ in range(150):
                self.db.execute("DELETE FROM owned_skins")
                self.set_tokens(price)
                answer = self.open(key, "1.22.10")
                won, prize = answer["won"], answer["prize"]
                seen.add(won.split("/")[0] == "tokens")
                self.assertIn(won, wanted, key)
                self.assertEqual((answer["duplicate"], answer["tokens"], self.balance()), ("", prize, prize), key)
                self.assertEqual(prize, int(won.split("/")[1]) if won.startswith("tokens/") else 0, key)
                self.assertEqual(self.stored(), {} if prize else {won: price}, key)
            self.assertEqual(seen, {True, False}, key)   # both kinds came

    def test_an_item_the_player_has_comes_once_more(self):
        self.assertEqual(tokens.COPIES_FROM, (1, 22, 10))
        for key in CASE_IDS:
            price = tokens.CASES[key][1] if key in tokens.CASES else tokens.ODDS_CASES[key][1]
            self.db.execute("DELETE FROM market_listings")
            self.db.execute("DELETE FROM owned_skins")
            mine = [item for item in items_of(key) if not item.startswith("tokens/")]
            self.give(*mine)
            have = Counter(mine)
            if key == "old":
                self.sell("knife/karambit", 400)   # up for sale: the next one won is a karambit in the inventory again
                del have["knife/karambit"]
            self.set_tokens(price * 200)
            paid = 0
            for _ in range(200):
                answer = self.open(key, "1.22.10")   # never refused: there is always a prize
                won, prize = answer["won"], answer["prize"]
                if won.startswith("tokens/"):
                    self.assertEqual(prize, int(won.split("/")[1]), key)
                    paid += prize
                else:
                    self.assertEqual(prize, 0, key)
                    have[won] += 1
                self.assertEqual(answer["duplicate"], "", key)   # nothing becomes Tokens
                self.assertEqual(sorted(answer["owned"]), sorted(have), key)   # each named once ...
                self.assertEqual({c["item"]: c["count"] for c in answer["copies"]}, {i: n for i, n in have.items() if n > 1}, key)
            self.assertEqual((self.balance(), self.copies()), (paid, dict(have)), key)
            self.assertGreater(max(have.values()), 1, key)
            self.assertEqual(self.get()["selling"], ["knife/karambit"] if key == "old" else [])
            self.assertEqual(set(self.stored().values()) - {price}, {0}, key)   # the first one's price stays

    def test_a_1229_game_with_copies_on_the_account(self):
        # The same account in an older game: each item is named once, there is no "copies", and one it has becomes Tokens.
        white = [item for item in WHITE if item not in TOKEN_PRIZES]
        self.give(*white)
        self.db.execute("UPDATE owned_skins SET copies = 3 WHERE skin = 'Porcelain'")
        self.assertEqual(self.get("1.22.10")["copies"], [{"item": "ak47/Porcelain", "count": 3}])
        self.set_tokens(500 * 60)
        for version in ("1.22.8", "1.22.9"):
            answer = self.get(version)
            self.assertNotIn("copies", answer, version)
            self.assertEqual(sorted(answer["owned"]), sorted(white), version)
            for _ in range(30):
                answer = self.open("white", version)
                self.assertIn(answer["won"], TOKEN_PRIZES, version)
                self.assertNotIn("copies", answer, version)
        self.assertEqual(self.copies(), {**{item: 1 for item in white}, "ak47/Porcelain": 3})

    def test_the_tokens_in_a_case_are_far_less_than_it_costs(self):
        for key, case in {case["id"]: case for case in self.get("1.22.10")["cases"]}.items():
            average = sum(int(item.split("/")[1]) * chance / 100 for item, chance in zip(case["items"], case["odds"])
                          if item.startswith("tokens/"))
            print(f"\n{case['name']}: an opening of {case['price']} gives {average:.1f} Tokens on average, and a skin in "
                  f"{sum(c for i, c in zip(case['items'], case['odds']) if not i.startswith('tokens/')):.0f}% of them")
            self.assertLess(average, 0.5 * case["price"], key)

    def test_the_odds_over_many_rolls(self):
        rng = random.Random(SEED)
        for key, (name, _, wanted) in ALL_ODDS.items():
            counts = Counter()
            for _ in range(ROLLS):
                (kind, what), rolled = tokens.roll_prize(tokens.SKIN_CASE_ODDS[key], set(), rng)
                self.assertIsNone(rolled)
                counts[f"{kind}/{what}"] += 1
            self.assertEqual(set(counts), set(wanted), key)
            if len(wanted) < 20:
                report(f"The {name}'s odds measured (a new player, seeded dice)", counts, ROLLS, wanted)
            for item, percent in wanted.items():
                self.assertTrue(within(counts[item], ROLLS, percent), f"{key} {item}: {100 * counts[item] / ROLLS:.3f}%")


if __name__ == "__main__":
    unittest.main(verbosity=2)

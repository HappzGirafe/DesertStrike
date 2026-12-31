"""Checks the Ice case (1.22.7) against an isolated in-memory account database, without a network: its odds over many
rolls with a seeded random number generator, one prize an opening, a prize the player has already becoming Tokens, its
price, the version gate (older games get exactly the answers they got before), that Token prizes are never kept as
items, that none of its cosmetics can be bought, and that an admin can still give and take them.

Run:  .venv/Scripts/python.exe tests/test_ice_case.py      (from online-server/; prints the odds it measured)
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

NAME, PRICE, PRIZES = tokens.ODDS_CASES["ice"]
ODDS = {f"{kind}/{what}": chance for (kind, what), chance in PRIZES}
CHARACTERS = ["character/Grinch", "character/Santa Claus", "character/Christmas Elf"]
ITEMS = ["character/Ice Mummy", *CHARACTERS, "m4a1/Ice", "glove/ice"]   # the case's six cosmetics
TOKEN_PRIZES = {"tokens/100": 100, "tokens/250": 250, "tokens/500": 500, "tokens/1000": 1000}
# The owner's table (2026-12-03), written out again here so that a slip in tokens.ODDS_CASES shows.
WANTED = {"character/Ice Mummy": 1.0, **{name: 10 / 3 for name in CHARACTERS}, "m4a1/Ice": 20.0, "glove/ice": 15.0,
          "tokens/100": 30.0, "tokens/250": 15.0, "tokens/500": 7.0, "tokens/1000": 2.0}
ROLLS = 200_000      # rolls of the dice alone, for the odds
OPENINGS = 3_000     # openings through the server's endpoint, database and all
SEED = 20261203


def within(count: int, total: int, percent: float, sigmas: float = 5.0) -> bool:
    """Whether count of total is percent%, give or take a few standard deviations of such a count."""
    p = percent / 100
    return abs(count / total - p) <= sigmas * math.sqrt(p * (1 - p) / total)


def report(title: str, counts: Counter, total: int, wanted: dict):
    print(f"\n{title}, {total} openings:")
    for item, percent in wanted.items():
        print(f"  {item:<24} wanted {percent:7.3f}%   measured {100 * counts[item] / total:7.3f}%")


class IceCaseTests(unittest.TestCase):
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
                                  now=lambda: datetime(2026, 12, 3, tzinfo=timezone.utc).timestamp(), limit=limit,
                                  CONFIG=SimpleNamespace(admin_nicks={"boss"}))
        admin.install(app, service, tokens, tokens.install(app, service)["view"])
        self.routes = {route.path: route.endpoint for route in app.routes}
        seeded = mock.patch.object(tokens, "ROLL", random.Random(SEED))   # the same openings on every run
        seeded.start()
        self.addCleanup(seeded.stop)

    def tearDown(self):
        self.db.close()

    @staticmethod
    def request(version=None):
        return Request({"type": "http", "headers": [(b"x-game-version", version.encode())] if version else []})

    def get(self, version="1.22.7"):
        return self.routes["/tokens"](self.request(version), {"id": "player", "nick": "Player"})

    def open(self, case="ice", version="1.22.7"):
        with redirect_stdout(io.StringIO()):   # the server's log line for each opening
            return self.routes["/tokens/open"](tokens.CaseBody(case=case), self.request(version), {"id": "player", "nick": "Player"})

    def buy(self, item):
        weapon, skin = item.split("/", 1)
        with redirect_stdout(io.StringIO()):
            return self.routes["/tokens/buy"](tokens.BuyBody(weapon=weapon, skin=skin), self.request("1.22.7"),
                                              {"id": "player", "nick": "Player"})

    def admin_skin(self, item, owned=True):
        weapon, skin = item.split("/", 1)
        with redirect_stdout(io.StringIO()):
            return self.routes["/admin/skins"](admin.SkinBody(nick="Player", weapon=weapon, skin=skin, owned=owned),
                                               self.request("1.22.7"), {"id": "boss", "nick": "Boss"})

    def set_tokens(self, amount):
        self.db.execute("UPDATE users SET halloween_tokens = ? WHERE id = 'player'", (amount,))

    def balance(self):
        return self.db.execute("SELECT halloween_tokens FROM users WHERE id = 'player'").fetchone()[0]

    def stored(self):
        """The player's owned_skins rows: "weapon/skin" -> the price kept with it."""
        return {f"{r['weapon']}/{r['skin']}": r["price"] for r in
                self.db.execute("SELECT weapon, skin, price FROM owned_skins WHERE user_id = 'player'")}

    def refused(self, call, status):
        with self.assertRaises(HTTPException) as caught:
            call()
        self.assertEqual(caught.exception.status_code, status)
        return caught.exception.detail

    def test_the_case_and_its_odds_are_the_owners(self):
        self.assertEqual((NAME, PRICE), ("Ice case", 700))
        self.assertEqual(list(ODDS), list(WANTED))
        for item, percent in WANTED.items():
            self.assertAlmostEqual(ODDS[item], percent, places=9, msg=item)
        self.assertTrue(math.isclose(sum(ODDS.values()), 100))
        self.assertTrue(math.isclose(sum(ODDS[name] for name in CHARACTERS), 10))
        self.assertTrue(math.isclose(sum(ODDS[prize] for prize in TOKEN_PRIZES), 54))
        listed = {case["id"]: case for case in self.get()["cases"]}
        self.assertEqual(list(listed), ["neon", "old", "ice"])
        ice = listed["ice"]
        self.assertEqual((ice["name"], ice["price"], ice["items"]), ("Ice case", 700, list(WANTED)))
        self.assertEqual(len(ice["odds"]), len(ice["items"]))
        for item, percent in zip(ice["items"], ice["odds"]):
            self.assertAlmostEqual(percent, WANTED[item], places=9, msg=item)

    def test_older_games_get_the_answers_they_got_before(self):
        def before(version):   # the case list as tokens.view made it until 1.22.7 (the 1.22.8 boxes: tests/test_boxes.py)
            return [{"id": key, "name": name, "price": price, "items": [f"{w}/{k}" for w, k in items]}
                    for key, (name, price, items) in tokens.CASES.items()
                    if key not in tokens.NEW_BOXES and not (key == "old" and version is not None and version < tokens.OLD_CASE_FROM)]

        for version in (None, "1.19", "1.22.4", "1.22.5", "1.22.6"):
            self.assertEqual(self.get(version)["cases"], before(tokens.game_version(self.request(version))), version)
        for version in ("1.22.7", "1.22.8", "1.22.9"):
            cases = [case for case in self.get(version)["cases"] if case["id"] not in tokens.NEW_BOXES]
            self.assertEqual(cases[:-1], before((1, 22, 7)), version)   # no "odds" on the skin cases
            self.assertEqual(cases[-1]["id"], "ice", version)
        for version in ("1.22.10", "1.23", "2.0"):   # odds on every case since 1.22.10 (tests/test_boxes.py); the Ice case stays
            cases = [case for case in self.get(version)["cases"] if case["id"] not in tokens.NEW_BOXES]
            self.assertEqual([case["id"] for case in cases], ["neon", "old", "ice"], version)
            self.assertEqual(cases[-1], self.get("1.22.7")["cases"][-1], version)
        # The shop list keeps its shape and its order: the Ice case's three new entries come after all the others.
        shop = self.get(None)["shop"]
        self.assertTrue(all(set(entry) == {"weapon", "skin", "price"} for entry in shop))
        self.assertEqual(shop[-3:], [{"weapon": "character", "skin": "Ice Mummy", "price": 10000},
                                     {"weapon": "m4a1", "skin": "Ice", "price": 1500}, {"weapon": "glove", "skin": "ice", "price": 1000}])
        self.set_tokens(5000)
        for item in ("ak47/Halloween", "m4a1/Halloween", "knife/Classic Halloween", "rpg/Web"):   # retired in 1.22.6
            self.assertEqual(self.refused(lambda: self.buy(item), 404), "That skin is not for sale.", item)
        opened = self.open("neon", "1.22.7")   # a skin case answers as before, even to a new game
        self.assertIn(opened["won"], before(None)[0]["items"])
        self.assertFalse({"duplicate", "prize"} & set(opened), opened.keys())
        self.assertEqual(self.refused(lambda: self.open("old", "1.22.4"), 426), "Update Low Strike to open the Old case.")
        self.assertEqual(self.refused(lambda: self.open("halloween"), 404), "There is no such case.")

    def test_older_games_cannot_open_it(self):
        self.set_tokens(5000)
        for version in (None, "1.19", "1.22.5", "1.22.6"):
            self.assertEqual(self.refused(lambda: self.open(version=version), 426), "Update Low Strike to open the Ice case.")
        self.assertEqual((self.balance(), self.stored(), self.limits), (5000, {}, []))
        self.open(version="1.22.7")
        self.open("neon", version="1.22.7")
        self.assertEqual(self.limits, [("tokens-open", 60, 3600, "player")] * 2)   # the skin cases' limit, shared

    def test_it_takes_700_tokens(self):
        self.set_tokens(699)
        self.assertEqual(self.refused(self.open, 409), "Not enough Tokens.")
        self.assertEqual((self.balance(), self.stored()), (699, {}))
        self.set_tokens(700)
        answer = self.open()
        prize = TOKEN_PRIZES.get(answer["won"], 0)
        self.assertIn(answer["won"], WANTED)
        self.assertEqual((answer["prize"], answer["tokens"], self.balance(), answer["duplicate"]), (prize, prize, prize, ""))
        self.assertEqual(self.stored(), {} if prize else {answer["won"]: 700})   # kept as bought, for the case's price
        self.assertEqual(answer["today"], 0)   # a case's Tokens are not a match's: not in the day's total

    def test_the_odds_over_many_rolls(self):
        rng = random.Random(SEED)
        counts, firsts = Counter(), set()
        for _ in range(ROLLS):
            (kind, what), rolled = tokens.roll_prize(PRIZES, set(), rng)
            counts[f"{kind}/{what}"] += 1
            firsts.add(rolled)
        report("The Ice case's odds measured (a new player, seeded dice)", counts, ROLLS, WANTED)
        self.assertEqual(firsts, {None})   # a new player has nothing twice
        self.assertEqual(sum(counts.values()), ROLLS)
        for item, percent in WANTED.items():
            self.assertTrue(within(counts[item], ROLLS, percent), f"{item}: {100 * counts[item] / ROLLS:.3f}%, not {percent:.3f}%")
        self.assertTrue(within(sum(counts[name] for name in CHARACTERS), ROLLS, 10))
        self.assertTrue(within(sum(counts[prize] for prize in TOKEN_PRIZES), ROLLS, 54))
        # A player with all six: every opening pays Tokens, at 30:15:7:2 (each Token prize's share of the 54%), and the
        # items rolled first (the duplicates) still come at their own odds.
        everything = {tuple(item.split("/", 1)) for item in ITEMS}
        paid, duplicates = Counter(), Counter()
        for _ in range(ROLLS):
            (kind, what), rolled = tokens.roll_prize(PRIZES, everything, rng)
            paid[f"{kind}/{what}"] += 1
            duplicates["/".join(rolled) if rolled else "no duplicate"] += 1
        shares = {prize: WANTED[prize] * 100 / 54 for prize in TOKEN_PRIZES}
        report("Tokens for a player who has all six", paid, ROLLS, shares)
        self.assertEqual(sum(paid[prize] for prize in TOKEN_PRIZES), ROLLS)
        for prize, percent in shares.items():
            self.assertTrue(within(paid[prize], ROLLS, percent), f"{prize}: {100 * paid[prize] / ROLLS:.3f}%, not {percent:.3f}%")
        firsts = {**{item: WANTED[item] for item in ITEMS}, "no duplicate": 54}
        report("The duplicates of a player who has all six (the item rolled first)", duplicates, ROLLS, firsts)
        for item, percent in firsts.items():
            self.assertTrue(within(duplicates[item], ROLLS, percent), f"duplicate {item}: {100 * duplicates[item] / ROLLS:.3f}%")

    def test_openings_through_the_server(self):
        self.set_tokens(PRICE * OPENINGS)
        firsts, owned, paid = Counter(), set(), 0
        for _ in range(OPENINGS):
            answer = self.open()
            won, duplicate, prize, now_owned = answer["won"], answer["duplicate"], answer["prize"], set(answer["owned"])
            firsts[duplicate or won] += 1   # what the dice gave before any duplicate became Tokens
            if won in TOKEN_PRIZES:
                self.assertEqual((prize, now_owned), (TOKEN_PRIZES[won], owned))   # paid at once, never kept as an item
                self.assertTrue(duplicate == "" or duplicate in owned, duplicate)
            else:
                self.assertEqual((prize, duplicate, now_owned - owned), (0, "", {won}))   # one item, never two
                self.assertNotIn(won, owned)
            paid += prize
            owned = now_owned
        report("The first roll through the server (the prize, or the item that became Tokens)", firsts, OPENINGS, WANTED)
        for item, percent in WANTED.items():
            self.assertTrue(within(firsts[item], OPENINGS, percent), f"{item}: {100 * firsts[item] / OPENINGS:.2f}%")
        self.assertEqual(self.balance(), paid)   # all the 700s taken, every Token prize given
        self.assertEqual(self.stored(), {item: 700 for item in ITEMS})   # the six, each once, and no Token prize
        self.assertEqual(self.get()["today"], 0)   # a case's Tokens are not a match's: not in the day's total

    def test_a_prize_the_player_has_becomes_tokens(self):
        for item in ITEMS:
            self.admin_skin(item)
        self.set_tokens(PRICE * 300)
        duplicates, paid = Counter(), 0
        for _ in range(300):
            answer = self.open()
            self.assertIn(answer["won"], TOKEN_PRIZES)
            self.assertEqual(answer["prize"], TOKEN_PRIZES[answer["won"]])
            self.assertIn(answer["duplicate"], ITEMS + [""])
            duplicates[answer["duplicate"]] += 1
            paid += answer["prize"]
        self.assertEqual(self.balance(), paid)
        self.assertEqual(self.stored(), {item: 0 for item in ITEMS})   # nothing new kept (an admin's gifts cost 0)
        self.assertTrue(duplicates[""] and duplicates["m4a1/Ice"] and duplicates["glove/ice"], duplicates)
        # Only what the player has turns into Tokens: an admin takes the Grinch back, and the next Grinch the dice roll is
        # won as the character again; the ones after it are duplicates.
        self.admin_skin("character/Grinch", owned=False)
        self.set_tokens(PRICE * 300)
        grinch = [answer for answer in (self.open() for _ in range(300)) if "character/Grinch" in (answer["won"], answer["duplicate"])]
        self.assertGreater(len(grinch), 1)
        self.assertEqual((grinch[0]["won"], grinch[0]["duplicate"], grinch[0]["prize"]), ("character/Grinch", "", 0))
        self.assertTrue(all(answer["duplicate"] == "character/Grinch" for answer in grinch[1:]))

    def test_none_of_its_cosmetics_can_be_bought(self):
        self.set_tokens(50_000)
        for item in ITEMS:
            self.assertEqual(self.refused(lambda: self.buy(item), 404), "That skin is not for sale.", item)
        self.assertEqual((self.balance(), self.stored()), (50_000, {}))
        prices = {f"{entry['weapon']}/{entry['skin']}": entry["price"] for entry in self.get()["shop"]}
        self.assertEqual({item: prices.get(item) for item in ITEMS}, {"character/Ice Mummy": 10000, **{name: 3000 for name in CHARACTERS},
                                                                      "m4a1/Ice": 1500, "glove/ice": 1000})
        self.assertFalse(set(TOKEN_PRIZES) & set(prices))   # a Token prize is no item: nobody buys one or is given one
        self.assertEqual(self.buy("sticker/A")["tokens"], 49_990)   # the rest of the shop still sells
        # Who bought a character before 1.22.7 keeps it.
        self.db.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES ('player', 'character', 'Grinch', 3000, 0)")
        self.refused(lambda: self.buy("character/Grinch"), 404)
        self.assertIn("character/Grinch", self.get()["owned"])

    def test_an_admin_can_still_give_and_take_them(self):
        for item in ITEMS:
            self.assertIn(item, self.admin_skin(item)["owned"])
        self.assertEqual(set(self.stored()), set(ITEMS))
        for item in ITEMS:
            self.assertNotIn(item, self.admin_skin(item, owned=False)["owned"])
        self.assertEqual(self.stored(), {})
        self.assertEqual(self.refused(lambda: self.admin_skin("tokens/1000"), 404), "That skin is not for sale.")
        actions = [row["action"] for row in self.db.execute("SELECT action FROM admin_log ORDER BY id")]
        self.assertEqual(actions, [f"gave {item}" for item in ITEMS] + [f"took {item}" for item in ITEMS])

    def test_an_opening_is_one_transaction(self):
        # Keeping the item fails after the 700 were taken: the whole opening is undone.
        self.set_tokens(1000)
        with mock.patch.object(tokens, "roll_prize", return_value=(("m4a1", "Ice"), None)):
            with mock.patch.object(tokens, "add_item", side_effect=sqlite3.IntegrityError):
                with self.assertRaises(sqlite3.IntegrityError):
                    self.open()
            self.assertEqual((self.balance(), self.stored()), (1000, {}))
            self.open()   # (and the same opening goes through when it does not fail)
        self.assertEqual((self.balance(), self.stored()), (300, {"m4a1/Ice": 700}))


if __name__ == "__main__":
    unittest.main()

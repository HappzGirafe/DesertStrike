"""Checks the promo codes (1.22.19) against an isolated in-memory account database, without a network: an admin makes one for
Tokens, a skin, a wrap for all weapons; a player types it in (any capitals, spaces) and gets that once, also with several requests at the same
moment; a code for so many players stops after them, also when one of them deletes the account; a code that was ended, and one
made again with the same name; what cannot be a code, and what cannot be on one; that only admins make, see and end them; what
is logged; and the limits against guessing.

Run:  .venv/Scripts/python.exe tests/test_promo.py      (from online-server/)
"""
from contextlib import contextmanager, redirect_stdout
import inspect
import io
from pathlib import Path
import sqlite3
import sys
import threading
from types import SimpleNamespace
import unittest

from fastapi import FastAPI, HTTPException, Request

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import admin
import market
import promo
import tokens
import trades

PEOPLE = {"ann": "Ann", "ben": "Ben", "cid": "Cid", "boss": "Boss"}
START = 1798700000.0   # 31 December 2026
NOW_GAME = "1.22.19"


class PromoTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:", isolation_level=None, check_same_thread=False)
        self.db.row_factory = sqlite3.Row
        self.db.execute("PRAGMA foreign_keys = ON")
        self.db.execute("CREATE TABLE users (id TEXT PRIMARY KEY, nick TEXT NOT NULL, nick_key TEXT NOT NULL, "
                        "created_at REAL NOT NULL DEFAULT 0, played_seconds REAL NOT NULL DEFAULT 0)")
        self.db.executescript(tokens.SCHEMA + tokens.ADVENT_SCHEMA + admin.SCHEMA + market.SCHEMA + market.COPIES_SCHEMA + trades.SCHEMA)
        # As the server runs it: one statement after the other, split at the semicolons.
        for statement in [part.strip() for part in promo.SCHEMA.split(";") if part.strip()]:
            self.db.execute(statement)
        self.db.executemany("INSERT INTO users (id, nick, nick_key) VALUES (?, ?, ?)", [(key, nick, key) for key, nick in PEOPLE.items()])
        self.limits = []
        self.clock = [START]
        self.lock = threading.RLock()

        @contextmanager
        def transaction():
            with self.lock:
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

        def now():
            self.clock[0] += 0.01
            return self.clock[0]

        app = FastAPI()
        service = SimpleNamespace(DB=self.db, DB_LOCK=self.lock, Transaction=transaction, current_user=lambda: None, now=now,
                                  limit=limit, CONFIG=SimpleNamespace(admin_nicks={"boss"}))
        view = tokens.install(app, service)["view"]
        self.admins = admin.install(app, service, tokens, view)
        promo.install(app, service, view, self.admins)
        self.routes = {(method, route.path): route for route in app.routes for method in getattr(route, "methods", ())}
        self.log = io.StringIO()

    def tearDown(self):
        self.db.close()

    @staticmethod
    def request(version=NOW_GAME):
        return Request({"type": "http", "headers": [(b"x-game-version", version.encode())] if version else []})

    def call(self, method, path, who, body=None, version=NOW_GAME):
        """The route as FastAPI calls it: its admin check first (admin.py), then the function with what it asks for."""
        route, user = self.routes[method, path], {"id": who, "nick": PEOPLE[who], "nick_key": who}
        wanted = inspect.signature(route.endpoint).parameters
        with redirect_stdout(self.log):
            if wanted["user"].default.dependency is self.admins["admin"]:
                user = self.admins["admin"](self.request(version), user)
            given = {"user": user}
            if "body" in wanted:
                given["body"] = body
            if "request" in wanted:
                given["request"] = self.request(version)
            return route.endpoint(**given)

    def make(self, code, gives, most=0, who="boss"):
        return self.call("POST", "/admin/promo", who, promo.NewCodeBody(code=code, gives=gives, most=most))

    def use(self, who, code, version=NOW_GAME):
        return self.call("POST", "/promo/use", who, promo.CodeBody(code=code), version)

    def remove(self, number, who="boss"):
        return self.call("POST", "/admin/promo/remove", who, promo.CodeIdBody(id=number))

    def codes(self):
        return self.call("GET", "/admin/promo", "boss")["codes"]

    def balance(self, who):
        return self.db.execute("SELECT halloween_tokens FROM users WHERE id = ?", (who,)).fetchone()[0]

    def has(self, who):
        return {f"{r['weapon']}/{r['skin']}": r["copies"] for r in self.db.execute("SELECT * FROM owned_skins WHERE user_id = ?", (who,))}

    def refused(self, call, status):
        with self.assertRaises(HTTPException) as caught:
            call()
        self.assertEqual(caught.exception.status_code, status)
        return caught.exception.detail

    def test_merryxmas(self):
        """The code of the request: an admin makes merryxmas, a player types it and has 200 Tokens."""
        made = self.make("merryxmas", "tokens/200")["codes"]
        self.assertEqual([(c["code"], c["gives"], c["used"], c["most"], c["by"]) for c in made], [("merryxmas", "tokens/200", 0, 0, "Boss")])
        self.assertAlmostEqual(made[0]["at"], START, delta=1)
        self.db.execute("UPDATE users SET halloween_tokens = 35 WHERE id = 'ann'")
        answer = self.use("ann", "merryxmas")
        self.assertEqual((answer["won"], answer["prize"], answer["tokens"]), ("tokens/200", 200, 235))
        self.assertLessEqual({"owned", "copies", "shop", "cases", "selling"}, answer.keys())   # the answer of GET /tokens too
        self.assertEqual(self.refused(lambda: self.use("ann", "merryxmas"), 409), "You have used this promo code already.")
        self.assertEqual(self.balance("ann"), 235)
        self.assertEqual(self.use("ben", "merryxmas")["tokens"], 200)   # everyone else can
        self.assertEqual(self.use("boss", "merryxmas")["tokens"], 200)  # the admin too
        self.assertEqual(self.codes()[0]["used"], 3)
        self.assertEqual(self.balance("cid"), 0)
        self.assertIn("[promo] Ann used merryxmas: tokens/200", self.log.getvalue())
        # The day's total counts what matches pay, not this.
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM token_days").fetchone()[0], 0)

    def test_a_skin(self):
        self.make("riptide", "ak47/Riptide")
        self.make("neon", "awp/Neon Cyan")
        self.make("candy", "usp/Candy Cane")       # an Advent wrap: a gift, not in the shop
        self.make("santa", "character/Santa Claus")
        for code, item in (("riptide", "ak47/Riptide"), ("neon", "awp/Neon Cyan"), ("candy", "usp/Candy Cane"), ("santa", "character/Santa Claus")):
            answer = self.use("ann", code)
            self.assertEqual((answer["won"], answer["prize"], answer["tokens"]), (item, 0, 0))
            self.assertIn(item, answer["owned"])
        self.assertEqual(self.has("ann"), {"ak47/Riptide": 1, "awp/Neon Cyan": 1, "usp/Candy Cane": 1, "character/Santa Claus": 1})
        # One the player has already comes once more, as from a case.
        tokens.add_item(self.db, "ben", ("ak47", "Riptide"), 400, 5.0)
        answer = self.use("ben", "riptide")
        self.assertEqual((self.has("ben"), answer["copies"]), ({"ak47/Riptide": 2}, [{"item": "ak47/Riptide", "count": 2}]))
        self.assertEqual(self.db.execute("SELECT price, bought_at FROM owned_skins WHERE user_id = 'ben'").fetchone()[:], (400, 5.0))

    def test_a_wrap_for_all_weapons(self):
        weapons = ("knife", "glock", "usp", "tec9", "m1911", "deagle", "uzi", "mp5", "shotgun", "ak47", "m4a1", "awp", "rpg", "svd")
        self.make("neon", "wrap/Neon Cyan")
        self.assertEqual(self.codes()[0]["gives"], "wrap/Neon Cyan")
        tokens.add_item(self.db, "ann", ("awp", "Neon Cyan"), 90, 5.0)   # she has bought one of them before
        answer = self.use("ann", "neon")
        self.assertEqual((answer["won"], answer["prize"], answer["tokens"]), ("wrap/Neon Cyan", 0, 0))
        self.assertEqual(self.has("ann"), {f"{weapon}/Neon Cyan": 2 if weapon == "awp" else 1 for weapon in weapons})
        self.assertEqual(sorted(answer["owned"]), sorted(f"{weapon}/Neon Cyan" for weapon in weapons))
        self.assertEqual(self.refused(lambda: self.use("ann", "neon"), 409), "You have used this promo code already.")
        self.assertEqual(sum(self.has("ann").values()), 15)
        # Every wrap there is: each of its skins is one that an admin can give by itself too.
        panel = self.call("GET", "/admin/promo", "boss")
        self.assertEqual(panel["wraps"], ["wrap/Neon Cyan", "wrap/Neon Pink", "wrap/Neon Green", "wrap/Neon Yellow", "wrap/Gold", "wrap/Pink Scribble", "wrap/Candy Cane"])
        for i, wrap in enumerate(panel["wraps"]):
            self.make(f"wrap{i}", wrap)
            self.assertEqual(self.use("ben", f"wrap{i}")["won"], wrap)
        self.assertEqual(len(self.has("ben")), 7 * 14)
        self.assertLessEqual(self.has("ben").keys(), set(panel["items"]))
        self.assertIn("[promo] Ann used neon: wrap/Neon Cyan", self.log.getvalue())

    def test_how_it_is_typed(self):
        self.make("Merry-Xmas_26", "tokens/50")
        self.assertEqual(self.codes()[0]["code"], "Merry-Xmas_26")   # shown as the admin wrote it
        for who, typed in (("ann", "MERRY-XMAS_26"), ("ben", "  merry-xmas_26 "), ("cid", "Merry - Xmas _26\n")):
            self.assertEqual(self.use(who, typed)["tokens"], 50)
        self.assertEqual(self.refused(lambda: self.make("merry-XMAS_26", "tokens/5"), 409), "There is a promo code with that name already.")
        self.assertEqual(self.refused(lambda: self.make("m e r r y-xmas_26", "tokens/5"), 409), "There is a promo code with that name already.")
        for typed in ("", "   ", "me", "merryxmas26", "різдво", "merry-xma\u017f_26", "x" * 5000, "merry-xmas_26'; --", "\ud800"):
            self.assertEqual(self.refused(lambda: self.use("boss", typed), 404), "There is no such promo code.")
        self.assertEqual(self.balance("boss"), 0)

    def test_only_so_many_players(self):
        self.make("first2", "tokens/10", most=2)
        self.use("ann", "first2")
        self.use("ben", "first2")
        self.assertEqual(self.refused(lambda: self.use("cid", "first2"), 410), "This promo code is used up.")
        self.assertEqual(self.refused(lambda: self.use("ann", "first2"), 409), "You have used this promo code already.")
        # An account that is deleted does not make room for another one.
        self.db.execute("DELETE FROM users WHERE id = 'ann'")
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM promo_uses").fetchone()[0], 1)
        self.assertEqual(self.refused(lambda: self.use("cid", "first2"), 410), "This promo code is used up.")
        self.assertEqual([(c["used"], c["most"]) for c in self.codes()], [(2, 2)])
        self.assertEqual(self.balance("cid"), 0)

    def test_at_the_same_moment(self):
        """Eight requests of one player, then of many players for a code for three: never more than there should be."""
        self.make("rush", "tokens/100")
        self.make("three", "sticker/A", most=3)
        crowd = [f"p{i}" for i in range(12)]
        self.db.executemany("INSERT INTO users (id, nick, nick_key) VALUES (?, ?, ?)", [(key, key, key) for key in crowd])
        PEOPLE.update({key: key for key in crowd})
        self.addCleanup(lambda: [PEOPLE.pop(key) for key in crowd])

        def all_at_once(jobs):
            results, start = [], threading.Barrier(len(jobs))

            def run(job):
                start.wait()
                try:
                    results.append(job()["won"])
                except HTTPException as refusal:
                    results.append(refusal.status_code)
            threads = [threading.Thread(target=run, args=(job,)) for job in jobs]
            for thread in threads:
                thread.start()
            for thread in threads:
                thread.join(30)
            return results

        results = all_at_once([lambda: self.routes["POST", "/promo/use"].endpoint(promo.CodeBody(code="rush"), self.request(), {"id": "ann", "nick": "Ann"})] * 8)
        self.assertEqual((results.count("tokens/100"), results.count(409)), (1, 7))
        self.assertEqual(self.balance("ann"), 100)
        results = all_at_once([lambda who=who: self.routes["POST", "/promo/use"].endpoint(promo.CodeBody(code="three"), self.request(), {"id": who, "nick": who})
                               for who in crowd])
        self.assertEqual((results.count("sticker/A"), results.count(410)), (3, 9))
        self.assertEqual(self.db.execute("SELECT SUM(copies) FROM owned_skins").fetchone()[0], 3)
        self.assertEqual({c["code"]: c["used"] for c in self.codes()}, {"rush": 1, "three": 3})

    def test_a_code_that_was_ended(self):
        self.make("old", "tokens/10")
        number = self.codes()[0]["id"]
        self.use("ann", "old")
        self.assertEqual(self.remove(number)["codes"], [])
        self.assertEqual(self.balance("ann"), 10)     # what it gave stays
        self.assertEqual(self.refused(lambda: self.use("ben", "old"), 404), "There is no such promo code.")
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM promo_uses").fetchone()[0], 0)
        self.make("old", "tokens/20")                 # a new code with the old name: for everyone again
        self.assertEqual(self.use("ann", "old")["tokens"], 30)
        self.assertNotEqual(self.codes()[0]["id"], number)
        # A panel that still shows the first one cannot end the second by mistake; nor does anything else happen.
        for wrong in (number, 0, -1, 10 ** 30):
            self.assertEqual([c["code"] for c in self.remove(wrong)["codes"]], ["old"])

    def test_what_cannot_be(self):
        letters = "A promo code has 3 to 20 letters (A-Z) or digits."
        for name in ("", "ab", "a" * 21, "різдво", "merry!", "ber\u00fchmt", "\u212aelvin", "a/b/c", "<b>x</b>"):
            self.assertEqual(self.refused(lambda: self.make(name, "tokens/5"), 422), letters, name)
        for gives in ("tokens/0", "tokens/-5", "tokens/100001", "tokens/abc", "tokens/1.5", "tokens/\u00b2", "tokens/99999999999999999999"):
            self.assertEqual(self.refused(lambda: self.make("code", gives), 422), "A promo code gives 1 to 100000 Tokens.", gives)
        for gives in ("", "tokens", "tokens/", "ak47/No such", "nothing/Riptide", "/Riptide", "ak47/Riptide/x", "ak47/Arctic", "x" * 500,
                      "wrap", "wrap/", "wrap/Riptide", "wrap/neon cyan", "wrap/Whiteout"):
            self.assertEqual(self.refused(lambda: self.make("code", gives), 404), "A promo code cannot give that.", gives)
        for most in (-1, promo.MAX_PLAYERS + 1, 10 ** 30):
            self.assertEqual(self.refused(lambda: self.make("code", "tokens/5", most), 422), "A promo code is for 1 to 1000000 players, or for everyone.")
        self.assertEqual(self.codes(), [])
        self.assertEqual(self.make("abc", "tokens/0100000")["codes"][0]["gives"], "tokens/100000")   # the most there is
        self.assertEqual(self.make("a" * 20, "tokens/1", promo.MAX_PLAYERS)["codes"][0]["most"], promo.MAX_PLAYERS)
        for i in range(promo.MAX_CODES - 2):
            self.make(f"code{i}", "tokens/1")
        self.assertEqual(self.refused(lambda: self.make("toomany", "tokens/5"), 409), "There are 100 promo codes already. Remove one first.")
        self.assertEqual((len(self.codes()), self.codes()[0]["code"]), (100, "code97"))   # the newest first

    def test_admins_only(self):
        self.make("mine", "tokens/5")
        number = self.codes()[0]["id"]
        for call in (lambda: self.call("GET", "/admin/promo", "ann"), lambda: self.make("theirs", "tokens/5", who="ann"), lambda: self.remove(number, who="ann")):
            self.assertEqual(self.refused(call, 403), "Only admins can do that.")
        self.assertEqual([c["code"] for c in self.codes()], ["mine"])
        items = self.call("GET", "/admin/promo", "boss")["items"]
        self.assertEqual(len(items), len(set(items)))
        self.assertLessEqual({"ak47/Riptide", "awp/Neon Cyan", "knife/Candy Cane", "glove/ls", "character/Grinch", "sticker/A"}, set(items))
        self.assertFalse([item for item in items if item.startswith("tokens/")])
        for item in items:   # and a code can give each of them
            self.assertEqual("/".join(promo.gift(item)), item)

    def test_the_log(self):
        self.make("one", "tokens/200")
        self.make("two", "ak47/Riptide", most=1)
        self.make("three", "tokens/5", most=10)
        self.use("ann", "two")
        for code in self.codes():
            self.remove(code["id"])
        entries = [(r["admin"], r["target"], r["action"]) for r in self.db.execute("SELECT * FROM admin_log ORDER BY id")]
        self.assertEqual(entries, [("Boss", "one", "made a promo code: 200 tokens"), ("Boss", "two", "made a promo code: ak47/Riptide, for 1 player"),
                                   ("Boss", "three", "made a promo code: 5 tokens, for 10 players"), ("Boss", "three", "removed the promo code (used 0 times)"),
                                   ("Boss", "two", "removed the promo code (used 1 time)"), ("Boss", "one", "removed the promo code (used 0 times)")])

    def test_nothing_happens_halfway(self):
        """When giving fails, the code is not used up for the player either; nor is half of a wrap given."""
        self.make("half", "ak47/Riptide")
        self.make("halfwrap", "wrap/Gold")
        real, given = tokens.add_item, []

        def full_disk(*args):
            given.append(args)
            if len(given) in (1, 6):   # the skin; then the wrap's fifth weapon
                raise RuntimeError("the disk is full")
            real(*args)
        tokens.add_item = full_disk
        try:
            for code in ("half", "halfwrap"):
                with self.assertRaises(RuntimeError):
                    self.use("ann", code)
        finally:
            tokens.add_item = real
        self.assertEqual((len(given), self.has("ann")), (6, {}))
        self.assertEqual(([c["used"] for c in self.codes()], self.db.execute("SELECT COUNT(*) FROM promo_uses").fetchone()[0]), ([0, 0], 0))
        self.assertEqual(self.use("ann", "half")["won"], "ak47/Riptide")
        self.use("ann", "halfwrap")
        self.assertEqual(len(self.has("ann")), 15)

    def test_guessing_is_limited(self):
        for code in ("aaa", "bbb"):
            self.refused(lambda: self.use("ann", code), 404)
        self.assertEqual(self.limits, [("promo", 20, 600, "ann"), ("promo-address", 200, 3600, None)] * 2)

    def test_older_games_and_scripts(self):
        """Older games never ask for it; a script without a version gets the answers they get."""
        self.make("script", "ak47/Riptide")
        answer = self.use("ann", "script", version=None)
        self.assertEqual((answer["won"], answer["owned"]), ("ak47/Riptide", ["ak47/Riptide"]))
        self.assertNotIn("copies", answer)


if __name__ == "__main__":
    unittest.main(verbosity=2)

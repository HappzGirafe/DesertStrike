"""Checks trading (1.22.11) against an isolated in-memory account database, without a network: making an offer, accepting it
(the items and the Tokens change hands at once, copies too), declining it, taking it back and answering it with another;
presents; the market's tax on Tokens; what is refused (nothing of one's own in it, Tokens on both sides, items one does not have,
oneself, nobody, too many); that nothing moves when one side has not got everything any more, and that an offer cannot be
accepted twice, also not at the same moment; that offers end after a week; what each side sees; the note for the game (waiting);
that an admin gives and takes several of a skin at once; and that older games are told to update (426).

Run:  .venv/Scripts/python.exe tests/test_trades.py      (from online-server/)
"""
from contextlib import contextmanager, redirect_stdout
from datetime import datetime, timezone
import io
from pathlib import Path
import sqlite3
import sys
import threading
from types import SimpleNamespace
import unittest

from fastapi import FastAPI, HTTPException, Request
from pydantic import ValidationError

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import admin
import market
import tokens
import trades

PEOPLE = {"ann": "Ann", "ben": "Ben", "cid": "Cid", "boss": "Boss"}
START = datetime(2026, 12, 29, 18, 0, tzinfo=timezone.utc).timestamp()
NOW_GAME = "1.22.11"


class TradeTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:", isolation_level=None, check_same_thread=False)
        self.db.row_factory = sqlite3.Row
        self.db.execute("PRAGMA foreign_keys = ON")
        self.db.execute("CREATE TABLE users (id TEXT PRIMARY KEY, nick TEXT NOT NULL, nick_key TEXT NOT NULL, "
                        "created_at REAL NOT NULL DEFAULT 0, played_seconds REAL NOT NULL DEFAULT 0)")
        self.db.executescript(tokens.SCHEMA + tokens.ADVENT_SCHEMA + admin.SCHEMA + market.SCHEMA + market.COPIES_SCHEMA + trades.SCHEMA)
        self.db.executemany("INSERT INTO users (id, nick, nick_key) VALUES (?, ?, ?)", [(key, nick, key) for key, nick in PEOPLE.items()])
        self.limits = []
        self.clock = [START]
        lock = threading.RLock()

        @contextmanager
        def transaction():
            with lock:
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
        service = SimpleNamespace(DB=self.db, DB_LOCK=lock, Transaction=transaction, current_user=lambda: None, now=now,
                                  limit=limit, CONFIG=SimpleNamespace(admin_nicks={"boss"}))
        view = tokens.install(app, service)["view"]
        market.install(app, service, view)
        admin.install(app, service, tokens, view)
        self.installed = trades.install(app, service, view)
        self.routes = {route.path: route.endpoint for route in app.routes}
        self.log = io.StringIO()

    def tearDown(self):
        self.db.close()

    @staticmethod
    def request(version=NOW_GAME):
        return Request({"type": "http", "headers": [(b"x-game-version", version.encode())] if version else []})

    @staticmethod
    def user(key):
        return {"id": key, "nick": PEOPLE[key], "nick_key": key}

    def call(self, path, body, who, version=NOW_GAME):
        with redirect_stdout(self.log):
            if body is None:
                return self.routes[path](self.request(version), user=self.user(who))
            return self.routes[path](body, self.request(version), self.user(who))

    @staticmethod
    def side(items):
        """"ak47/Riptide*2, sticker/A" as the list a game sends."""
        parts = [p.strip() for p in items.split(",") if p.strip()]
        return [trades.Stack(item=p.split("*")[0], count=int(p.split("*")[1]) if "*" in p else 1) for p in parts]

    def offer(self, who, nick, give="", get="", version=NOW_GAME, **more):
        return self.call("/trades/offer", trades.OfferBody(nick=nick, give=self.side(give), get=self.side(get), **more), who, version)

    def accept(self, who, offer, version=NOW_GAME):
        return self.call("/trades/accept", trades.TradeBody(id=offer), who, version)

    def decline(self, who, offer):
        return self.call("/trades/decline", trades.TradeBody(id=offer), who)

    def offers(self, who):
        return self.call("/trades", None, who)["trades"]["offers"]

    def give(self, who, item, copies=1):
        weapon, skin = item.split("/", 1)
        self.db.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at, copies) VALUES (?, ?, ?, 0, 0, ?)", (who, weapon, skin, copies))

    def has(self, who):
        return {f"{r['weapon']}/{r['skin']}": r["copies"] for r in self.db.execute("SELECT * FROM owned_skins WHERE user_id = ?", (who,))}

    def set_tokens(self, who, amount):
        self.db.execute("UPDATE users SET halloween_tokens = ? WHERE id = ?", (amount, who))

    def balance(self, who):
        return self.db.execute("SELECT halloween_tokens FROM users WHERE id = ?", (who,)).fetchone()[0]

    def refused(self, call, status):
        with self.assertRaises(HTTPException) as caught:
            call()
        self.assertEqual(caught.exception.status_code, status)
        return caught.exception.detail

    def test_a_swap(self):
        self.give("ann", "ak47/Riptide", 3)
        self.give("ann", "sticker/A", 2)
        self.give("ben", "knife/Kukri")
        self.give("ben", "sticker/A")
        answer = self.offer("ann", "BEN", "ak47/Riptide*2, sticker/A*2", "knife/Kukri")
        made = answer["offered"]
        self.assertEqual(self.has("ann"), {"ak47/Riptide": 3, "sticker/A": 2})   # nothing is set aside
        mine = answer["trades"]["offers"][0]
        self.assertEqual({k: mine[k] for k in ("id", "nick", "mine", "give", "get", "give_tokens", "get_tokens", "state", "lacking")},
                         {"id": made, "nick": "Ben", "mine": True, "give": [{"item": "ak47/Riptide", "count": 2}, {"item": "sticker/A", "count": 2}],
                          "get": [{"item": "knife/Kukri", "count": 1}], "give_tokens": 0, "get_tokens": 0, "state": "open", "lacking": ""})
        theirs = self.offers("ben")[0]   # the same offer, the other way round
        self.assertEqual((theirs["nick"], theirs["mine"], theirs["give"], theirs["get"]), ("Ann", False, mine["get"], mine["give"]))
        self.assertEqual((self.installed["waiting"](self.db, "ben"), self.installed["waiting"](self.db, "ann")), (1, 0))
        self.assertEqual(self.refused(lambda: self.accept("ann", made), 404), "That offer is over.")   # only the other one can
        self.assertEqual(self.refused(lambda: self.accept("cid", made), 404), "That offer is over.")
        answer = self.accept("ben", made)
        self.assertEqual((answer["traded"], answer["owned"]), (made, ["sticker/A", "ak47/Riptide"]))
        self.assertEqual(self.has("ann"), {"ak47/Riptide": 1, "knife/Kukri": 1})
        self.assertEqual(self.has("ben"), {"sticker/A": 3, "ak47/Riptide": 2})
        self.assertEqual([o["state"] for o in self.offers("ann")], ["done"])
        self.assertEqual(self.refused(lambda: self.accept("ben", made), 404), "That offer is over.")   # not twice
        self.assertEqual(self.has("ben"), {"sticker/A": 3, "ak47/Riptide": 2})
        self.assertEqual(self.installed["waiting"](self.db, "ben"), 0)
        self.assertEqual([self.installed["made"](self.db, who) for who in ("ann", "ben", "cid")], [1, 1, 0])
        self.assertIn("[trade] Ben accepted: Ann gave 2 ak47/Riptide, 2 sticker/A, Ben gave knife/Kukri", self.log.getvalue())

    def test_a_present_and_tokens(self):
        self.give("ann", "glove/ls")
        made = self.offer("ann", "Ben", "glove/ls")["offered"]   # asks for nothing
        self.accept("ben", made)
        self.assertEqual((self.has("ann"), self.has("ben")), ({}, {"glove/ls": 1}))
        # Tokens for an item: they pay the market's tax (100 -> 90), on either side of an offer.
        self.set_tokens("ann", 100)
        made = self.offer("ann", "Ben", "", "glove/ls", give_tokens=100)["offered"]
        self.assertEqual(self.offers("ben")[0]["get_tokens"], 100)
        self.accept("ben", made)
        self.assertEqual((self.balance("ann"), self.balance("ben"), self.has("ann"), self.has("ben")), (0, 90, {"glove/ls": 1}, {}))
        made = self.offer("ann", "Ben", "glove/ls", get_tokens=91)["offered"]
        self.assertEqual(self.offers("ann")[0]["lacking"], "")       # how many Tokens Ben has is not told to Ann
        self.assertEqual(self.offers("ben")[0]["lacking"], "me")
        self.assertEqual(self.refused(lambda: self.accept("ben", made), 409), "Not enough Tokens.")
        self.set_tokens("ben", 91)
        self.accept("ben", made)
        self.assertEqual((self.balance("ann"), self.balance("ben"), self.has("ben")), (91 - 10, 0, {"glove/ls": 1}))

    def test_what_is_refused(self):
        self.give("ann", "ak47/Riptide")
        self.give("ben", "knife/Kukri")
        self.set_tokens("ann", 50)
        refused = self.refused
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "", "knife/Kukri"), 422), "Put something of yours in the offer too.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben"), 422), "Put something of yours in the offer too.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "ak47/Riptide*2", "knife/Kukri"), 409), "You do not have that item.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "usp/Whiteout"), 409), "You do not have that item.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "ak47/Riptide", "knife/Kukri*2"), 409), "Ben does not have that item any more.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ann", "ak47/Riptide"), 422), "That is you.")
        self.assertEqual(refused(lambda: self.offer("ann", "nobody", "ak47/Riptide"), 404), "No player has that nickname.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", give_tokens=51), 409), "Not enough Tokens.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", give_tokens=10, get_tokens=5), 422), "Tokens can be on one side only.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", give_tokens=100001), 422), "At most 100000 Tokens in a trade.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", give_tokens=-5), 422), "At most 100000 Tokens in a trade.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", ", ".join(f"sticker/{c}" for c in "ABCDEFGHI")), 422),
                         "At most 8 different items on each side.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "sticker/A*21"), 422), "At most 20 of one item.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "sticker/A*0"), 422), "The request was not understood.")
        self.assertEqual(refused(lambda: self.offer("ann", "Ben", "nonsense"), 422), "The request was not understood.")
        for wrong in ({"give_tokens": "5"}, {"give_tokens": 5.5}, {"give": [{"item": "ak47/Riptide", "count": "1"}]}, {"instead_of": -1}):
            with self.assertRaises(ValidationError):
                trades.OfferBody(nick="Ben", **wrong)
        self.assertEqual(self.offers("ann"), [])
        self.assertEqual((self.has("ann"), self.balance("ann")), ({"ak47/Riptide": 1}, 50))

    def test_both_sides_must_still_have_everything(self):
        self.give("ann", "ak47/Riptide")
        self.give("ben", "knife/Kukri")
        made = self.offer("ann", "Ben", "ak47/Riptide", "knife/Kukri")["offered"]
        # Ben puts his knife up for sale: it is not there now; then Ann sells her gun.
        sale = self.call("/market/sell", market.SellBody(item="knife/Kukri", price=500), "ben")["listed"]
        self.assertEqual((self.offers("ben")[0]["lacking"], self.offers("ann")[0]["lacking"]), ("me", "them"))
        self.assertEqual(self.refused(lambda: self.accept("ben", made), 409), "You do not have everything in this offer right now.")
        self.call("/market/cancel", market.SaleBody(id=sale), "ben")
        self.assertEqual(self.offers("ben")[0]["lacking"], "")
        self.db.execute("DELETE FROM owned_skins WHERE user_id = 'ann'")
        self.assertEqual((self.offers("ben")[0]["lacking"], self.offers("ann")[0]["lacking"]), ("them", "me"))
        self.assertEqual(self.refused(lambda: self.accept("ben", made), 409), "Ann does not have everything in this offer right now.")
        self.assertEqual((self.has("ann"), self.has("ben")), ({}, {"knife/Kukri": 1}))
        self.assertEqual(self.offers("ben")[0]["state"], "open")   # it still can be, once she has it again
        self.give("ann", "ak47/Riptide")
        self.accept("ben", made)
        self.assertEqual((self.has("ann"), self.has("ben")), ({"knife/Kukri": 1}, {"ak47/Riptide": 1}))

    def test_decline_take_back_and_answer_with_another(self):
        self.give("ann", "ak47/Riptide", 5)
        self.give("ben", "knife/Kukri")
        first = self.offer("ann", "Ben", "ak47/Riptide", "knife/Kukri")["offered"]
        self.assertEqual(self.refused(lambda: self.decline("cid", first), 404), "That offer is over.")
        self.decline("ben", first)
        second = self.offer("ann", "Ben", "ak47/Riptide*2", "knife/Kukri")["offered"]
        self.decline("ann", second)
        self.assertEqual([o["state"] for o in self.offers("ann")], ["cancelled", "declined"])
        self.assertEqual(self.refused(lambda: self.accept("ben", second), 404), "That offer is over.")
        third = self.offer("ann", "Ben", "ak47/Riptide*2", "knife/Kukri")["offered"]
        answer = self.offer("ben", "Ann", "knife/Kukri", "ak47/Riptide*3", instead_of=third)["offered"]
        self.assertEqual([(o["id"], o["state"], o["mine"]) for o in self.offers("ann")][:2], [(answer, "open", False), (third, "declined", True)])
        self.accept("ann", answer)
        self.assertEqual((self.has("ann"), self.has("ben")), ({"ak47/Riptide": 2, "knife/Kukri": 1}, {"ak47/Riptide": 3}))
        # Someone else's offer cannot be ended that way.
        fourth = self.offer("ann", "Ben", "ak47/Riptide")["offered"]
        self.give("cid", "sticker/A")
        self.offer("cid", "Ann", "sticker/A", instead_of=fourth)
        self.assertEqual(self.db.execute("SELECT state FROM trades WHERE id = ?", (fourth,)).fetchone()[0], "open")

    def test_the_limits(self):
        self.give("ann", "sticker/A", 100)
        for _ in range(3):
            self.offer("ann", "Ben", "sticker/A")
        self.assertEqual(self.refused(lambda: self.offer("ann", "Ben", "sticker/A"), 409),
                         "Ben has 3 open offers from you already. Wait for an answer.")
        for i in range(17):   # 20 in all
            self.db.execute("INSERT INTO users (id, nick, nick_key) VALUES (?, ?, ?)", (f"p{i}", f"P{i}", f"p{i}"))
            self.offer("ann", f"P{i}", "sticker/A")
        self.assertEqual(self.refused(lambda: self.offer("ann", "Cid", "sticker/A"), 409), "You have 20 open offers already. Take one back first.")
        self.decline("ann", self.offers("ann")[0]["id"])
        self.offer("ann", "Cid", "sticker/A")
        self.assertEqual({name for name, *_ in self.limits}, {"trades", "trade-offer", "trade-decline"})

    def test_an_offer_ends_after_a_week(self):
        self.give("ann", "sticker/A")
        made = self.offer("ann", "Ben", "sticker/A")["offered"]
        self.clock[0] += 6.9 * 86400
        self.assertEqual((self.offers("ben")[0]["state"], self.installed["waiting"](self.db, "ben")), ("open", 1))
        self.clock[0] += 0.2 * 86400
        self.assertEqual(self.installed["waiting"](self.db, "ben"), 0)
        self.assertEqual(self.refused(lambda: self.accept("ben", made), 404), "That offer is over.")
        self.assertEqual(self.offers("ben")[0]["state"], "expired")
        self.assertEqual((self.has("ann"), self.has("ben")), ({"sticker/A": 1}, {}))

    def test_two_at_the_same_moment(self):
        """Ann offers her one gun to Ben and to Cid; both accept at once: one gets it, the other is told it is not there."""
        for turn in range(20):
            self.db.execute("DELETE FROM owned_skins")
            self.db.execute("DELETE FROM trades")
            self.give("ann", "ak47/Riptide")
            one, two = self.offer("ann", "Ben", "ak47/Riptide")["offered"], self.offer("ann", "Cid", "ak47/Riptide")["offered"]
            results, start = {}, threading.Barrier(2)

            def run(who, offer):
                start.wait()
                try:
                    self.routes["/trades/accept"](trades.TradeBody(id=offer), self.request(), self.user(who))
                    results[who] = 200
                except HTTPException as e:
                    results[who] = e.status_code
            with redirect_stdout(self.log):
                threads = [threading.Thread(target=run, args=pair) for pair in (("ben", one), ("cid", two))]
                for t in threads:
                    t.start()
                for t in threads:
                    t.join()
            self.assertEqual(sorted(results.values()), [200, 409], turn)
            self.assertEqual((self.has("ann"), sorted([len(self.has("ben")), len(self.has("cid"))])), ({}, [0, 1]))

    def test_another_players_items(self):
        self.give("ben", "knife/Kukri")
        self.give("ben", "sticker/A", 4)
        look = self.routes["/trades/player"]
        self.assertEqual(look(self.request(), "bEn", self.user("ann")),
                         {"nick": "Ben", "items": [{"item": "knife/Kukri", "count": 1}, {"item": "sticker/A", "count": 4}]})
        self.assertEqual(self.refused(lambda: look(self.request(), "Ann", self.user("ann")), 422), "That is you.")
        self.assertEqual(self.refused(lambda: look(self.request(), "nobody", self.user("ann")), 404), "No player has that nickname.")

    def test_older_games_are_told_to_update(self):
        for version in (None, "1.19", "1.22.8", "1.22.10", "1.22.10.5"):
            for call in (lambda: self.call("/trades", None, "ann", version), lambda: self.offer("ann", "Ben", "sticker/A", version=version),
                         lambda: self.accept("ann", 1, version)):
                self.assertEqual(self.refused(call, 426), "Update Low Strike to trade.")
        self.assertNotIn("trades", self.call("/tokens", None, "ann"))   # the usual answer stays as it is

    def test_a_deleted_account_takes_its_offers_with_it(self):
        self.give("ann", "sticker/A", 2)
        self.offer("ann", "Ben", "sticker/A")
        self.db.execute("DELETE FROM users WHERE id = 'ann'")
        self.assertEqual((self.offers("ben"), self.installed["waiting"](self.db, "ben")), ([], 0))

    def test_an_admin_gives_and_takes_several(self):
        def skin(item, owned, count=0, nick="Ann", who="boss"):
            weapon, name = item.split("/", 1)
            return self.call("/admin/skins", admin.SkinBody(nick=nick, weapon=weapon, skin=name, owned=owned, count=count), who)
        rip = "ak47/Riptide"
        self.assertEqual(skin(rip, True, 5)["copies"], [{"item": rip, "count": 5}])
        self.assertEqual(skin(rip, True, 2)["copies"], [{"item": rip, "count": 7}])
        skin(rip, True)   # an older panel: they have it, so nothing changes
        self.assertEqual(self.has("ann"), {rip: 7})
        skin(rip, False, 3)
        self.assertEqual(self.has("ann"), {rip: 4})
        sale = self.call("/market/sell", market.SellBody(item=rip, price=500), "ann")["listed"]
        self.assertTrue(sale)
        skin(rip, False, 2)       # from the items first...
        self.assertEqual((self.has("ann"), self.db.execute("SELECT COUNT(*) FROM market_listings").fetchone()[0]), ({rip: 1}, 1))
        skin(rip, False, 10)      # ... and then the ones up for sale
        self.assertEqual((self.has("ann"), self.db.execute("SELECT COUNT(*) FROM market_listings").fetchone()[0]), ({}, 0))
        skin(rip, False, 1)       # none left: nothing to take, nothing in the log
        wrap = skin("awp/Candy Cane", True, 1, nick="Boss")   # to themselves, and one the shop does not have (Advent)
        self.assertIn("awp/Candy Cane", wrap["owned"])
        self.assertEqual((len(wrap["gifts"]), wrap["gifts"][0]), (14, "knife/Candy Cane"))
        for count in (-1, 101):
            self.assertEqual(self.refused(lambda: skin(rip, True, count), 422), "Give or take 1 to 100 at a time.")
        self.assertEqual(self.refused(lambda: skin("ak47/No such", True, 1), 404), "That skin is not for sale.")
        self.assertEqual([r["action"] for r in self.db.execute("SELECT action FROM admin_log ORDER BY id")],
                         [f"gave {rip} x5", f"gave {rip} x2", f"took {rip} x3", f"took {rip} x2", f"took {rip} x2 (1 up for sale)", "gave awp/Candy Cane"])

    def test_deathmatch_pays_less_for_a_kill(self):
        self.assertEqual([tokens.pay(30, True, "Normal", mode) for mode in ("", "bomb", "deathmatch", "hideseek")], [35, 35, 20, 35])
        self.assertEqual(tokens.pay(500, False, "Extreme", "deathmatch"), 60)


if __name__ == "__main__":
    unittest.main(verbosity=2)

"""Checks the market (1.22.8) against an isolated in-memory account database, without a network: putting an item up for
sale, taking it back (with its old price and date) and buying it; the tax (10%, rounded up: 100 -> 10 -> 90, 15 -> 2 -> 13,
10 -> 1 -> 9); the price limits and the strict request types; selling what one does not have, buying one's own sale or an
item one has; not enough Tokens; that the item and the Tokens really move; that a second buyer of one sale gets 404,
also two at the same moment; the 30-listing cap; that an item up for sale still counts as the seller's (the shop, the
cases, an admin); the listing order and the last sales; the rate limits; and that older games are told to update (426).
Since 1.22.10 an account can have an item more than once: selling and buying one of several, buying one more in the shop,
an admin taking them all, and that 1.22.8 and 1.22.9 games are still told "You have that item already.".

Run:  .venv/Scripts/python.exe tests/test_market.py      (from online-server/)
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
from unittest import mock

from fastapi import FastAPI, HTTPException, Request
from pydantic import ValidationError

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import admin
import market
import tokens

PEOPLE = {"seller": "Seller", "buyer": "Buyer", "third": "Third", "boss": "Boss"}
START = datetime(2026, 12, 16, 12, 0, tzinfo=timezone.utc).timestamp()
OLDER = (None, "1.19", "1.22.5", "1.22.7", "1.22.7.9")   # games without the market (and a request without a version)
PRICE_TEXT = "The price must be between 10 and 100000 Tokens."


class MarketTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:", isolation_level=None, check_same_thread=False)
        self.db.row_factory = sqlite3.Row
        self.db.execute("PRAGMA foreign_keys = ON")
        self.db.execute("CREATE TABLE users (id TEXT PRIMARY KEY, nick TEXT NOT NULL, nick_key TEXT NOT NULL, "
                        "created_at REAL NOT NULL DEFAULT 0, played_seconds REAL NOT NULL DEFAULT 0)")
        self.db.executescript(tokens.SCHEMA + tokens.ADVENT_SCHEMA + admin.SCHEMA + market.SCHEMA + market.COPIES_SCHEMA)
        self.db.executemany("INSERT INTO users (id, nick, nick_key) VALUES (?, ?, ?)",
                            [(key, nick, key) for key, nick in PEOPLE.items()])
        self.limits = []
        self.clock = [START]
        lock = threading.RLock()

        @contextmanager
        def transaction():   # as the server's Transaction: one at a time (DB_LOCK), BEGIN IMMEDIATE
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
            self.clock[0] += 1   # each step a second later: the order of sales is the order of the steps
            return self.clock[0]

        app = FastAPI()
        service = SimpleNamespace(DB=self.db, DB_LOCK=lock, Transaction=transaction, current_user=lambda: None, now=now,
                                  limit=limit, CONFIG=SimpleNamespace(admin_nicks={"boss"}))
        view = tokens.install(app, service)["view"]
        admin.install(app, service, tokens, view)
        self.installed = market.install(app, service, view)
        self.routes = {route.path: route.endpoint for route in app.routes}
        self.log = io.StringIO()

    def tearDown(self):
        self.db.close()

    @staticmethod
    def request(version="1.22.8"):
        return Request({"type": "http", "headers": [(b"x-game-version", version.encode())] if version else []})

    @staticmethod
    def user(key):
        return {"id": key, "nick": PEOPLE[key]}

    def call(self, path, body, who, version="1.22.8"):
        with redirect_stdout(self.log):   # the server's log lines, kept for the checks
            if body is None:
                return self.routes[path](self.request(version), self.user(who))
            return self.routes[path](body, self.request(version), self.user(who))

    def market(self, who="buyer", version="1.22.8"):
        return self.call("/market", None, who, version)

    def sell(self, item, price, who="seller", version="1.22.8"):
        return self.call("/market/sell", market.SellBody(item=item, price=price), who, version)

    def cancel(self, sale, who="seller", version="1.22.8"):
        return self.call("/market/cancel", market.SaleBody(id=sale), who, version)

    def buy(self, sale, who="buyer", version="1.22.8"):
        return self.call("/market/buy", market.SaleBody(id=sale), who, version)

    def shop_buy(self, item, who="seller", version="1.22.8", **more):
        weapon, skin = item.split("/", 1)
        return self.call("/tokens/buy", tokens.BuyBody(weapon=weapon, skin=skin, **more), who, version)

    def admin_skin(self, item, owned, nick="Seller"):
        weapon, skin = item.split("/", 1)
        return self.call("/admin/skins", admin.SkinBody(nick=nick, weapon=weapon, skin=skin, owned=owned), "boss")

    def give(self, who, item, price=0, at=0, copies=1):
        weapon, skin = item.split("/", 1)
        self.db.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at, copies) VALUES (?, ?, ?, ?, ?, ?)",
                        (who, weapon, skin, price, at, copies))

    def copies(self, who):
        """How many the account has of each item: "weapon/skin" -> copies."""
        return {f"{r['weapon']}/{r['skin']}": r["copies"] for r in
                self.db.execute("SELECT weapon, skin, copies FROM owned_skins WHERE user_id = ?", (who,))}

    def set_tokens(self, who, amount):
        self.db.execute("UPDATE users SET halloween_tokens = ? WHERE id = ?", (amount, who))

    def balance(self, who):
        return self.db.execute("SELECT halloween_tokens FROM users WHERE id = ?", (who,)).fetchone()[0]

    def stored(self, who):
        """The account's owned_skins rows: "weapon/skin" -> (price, bought_at)."""
        return {f"{r['weapon']}/{r['skin']}": (r["price"], r["bought_at"]) for r in
                self.db.execute("SELECT weapon, skin, price, bought_at FROM owned_skins WHERE user_id = ?", (who,))}

    def listings(self):
        return [dict(r) for r in self.db.execute("SELECT * FROM market_listings ORDER BY id")]

    def refused(self, call, status):
        with self.assertRaises(HTTPException) as caught:
            call()
        self.assertEqual(caught.exception.status_code, status)
        return caught.exception.detail

    def test_the_tax(self):
        for price, cut, got in ((100, 10, 90), (15, 2, 13), (10, 1, 9), (11, 2, 9), (19, 2, 17), (20, 2, 18), (99, 10, 89),
                                (101, 11, 90), (1000, 100, 900), (99999, 10000, 89999), (100000, 10000, 90000)):
            self.assertEqual((market.tax(price), price - market.tax(price)), (cut, got), price)
        for price in range(market.MIN_PRICE, market.MAX_PRICE + 1):   # every price a sale can have: 10%, rounded up
            cut = market.tax(price)
            self.assertTrue(cut * 10 >= price > (cut - 1) * 10 and 1 <= cut < price, price)
        self.assertIs(self.installed["tax"], market.tax)
        self.assertEqual((market.TAX_PERCENT, market.MIN_PRICE, market.MAX_PRICE, market.MAX_LISTINGS), (10, 10, 100000, 30))

    def test_sell_take_back_and_buy(self):
        self.give("seller", "ak47/Riptide", 400, 1234.5)   # won from an LS box at 1234.5
        self.give("seller", "usp/Whiteout", 500, 99.0)
        answer = self.sell("ak47/Riptide", 1000)
        sale = answer["listed"]
        self.assertEqual((answer["owned"], answer["selling"]), (["usp/Whiteout"], ["ak47/Riptide"]))
        self.assertEqual(answer["market"]["listings"], [{"id": sale, "item": "ak47/Riptide", "price": 1000, "seller": "Seller", "mine": True}])
        self.assertEqual({k: answer["market"][k] for k in ("tax_percent", "min_price", "max_price", "max_listings", "sold")},
                         {"tax_percent": 10, "min_price": 10, "max_price": 100000, "max_listings": 30, "sold": []})
        self.assertEqual(self.stored("seller"), {"usp/Whiteout": (500, 99.0)})   # out of the seller's items while it is up
        self.assertEqual([(r["seller_id"], r["weapon"], r["skin"], r["price"], r["bought_price"], r["bought_at"]) for r in self.listings()],
                         [("seller", "ak47", "Riptide", 1000, 400, 1234.5)])
        self.assertEqual(self.market("buyer")["market"]["listings"],
                         [{"id": sale, "item": "ak47/Riptide", "price": 1000, "seller": "Seller", "mine": False}])
        self.assertEqual(self.refused(lambda: self.sell("ak47/Riptide", 900), 404), "You do not have that item.")   # up already
        # Taken back: the item comes back as it was (its price and date), and the sale is over.
        answer = self.cancel(sale)
        self.assertEqual((answer["selling"], answer["market"]["listings"]), ([], []))
        self.assertEqual(self.stored("seller"), {"usp/Whiteout": (500, 99.0), "ak47/Riptide": (400, 1234.5)})
        self.assertEqual(self.refused(lambda: self.cancel(sale), 404), "That sale is over.")
        self.assertEqual(self.refused(lambda: self.buy(sale), 404), "That item was sold already.")
        # Up again (a new sale, a new id), and bought: the item and the Tokens move.
        sale = self.sell("ak47/Riptide", 1000)["listed"]
        self.set_tokens("seller", 50)
        self.set_tokens("buyer", 1000)
        answer = self.buy(sale)
        self.assertEqual((answer["bought"], answer["tokens"], answer["owned"], answer["market"]["listings"]), ("ak47/Riptide", 0, ["ak47/Riptide"], []))
        self.assertEqual((self.balance("buyer"), self.balance("seller")), (0, 50 + 900))   # the buyer -1000, the seller +900
        self.assertEqual(self.stored("buyer")["ak47/Riptide"][0], 1000)   # kept as bought, for what was paid
        self.assertEqual((self.stored("seller"), self.listings()), ({"usp/Whiteout": (500, 99.0)}, []))
        self.assertNotIn(("ak47", "Riptide"), tokens.holdings(self.db, "seller"))
        sold = self.market("seller")["market"]["sold"]
        self.assertEqual([{k: v for k, v in s.items() if k != "sold_at"} for s in sold],
                         [{"item": "ak47/Riptide", "price": 1000, "tax": 100, "got": 900, "buyer": "Buyer"}])
        row = dict(self.db.execute("SELECT * FROM market_sales").fetchone())
        self.assertEqual({k: row[k] for k in ("listing_id", "seller_id", "buyer_id", "seller", "buyer", "weapon", "skin", "price", "tax")},
                         {"listing_id": sale, "seller_id": "seller", "buyer_id": "buyer", "seller": "Seller", "buyer": "Buyer",
                          "weapon": "ak47", "skin": "Riptide", "price": 1000, "tax": 100})
        self.assertEqual(sold[0]["sold_at"], row["sold_at"])
        self.assertEqual(self.market("buyer")["market"]["sold"], [])   # a buyer's purchases are not their sales
        # A second buyer of the same sale, and the seller taking it back: it is over.
        self.set_tokens("third", 5000)
        self.assertEqual(self.refused(lambda: self.buy(sale, "third"), 404), "That item was sold already.")
        self.assertEqual(self.refused(lambda: self.cancel(sale), 404), "That sale is over.")
        self.assertEqual((self.balance("third"), self.stored("third")), (5000, {}))
        # The log, as the other [tokens] lines.
        lines = [line for line in self.log.getvalue().splitlines() if line.startswith("[market]")]
        self.assertEqual(lines, [f"[market] Seller put ak47/Riptide up for sale for 1000 (sale {sale - 1})",
                                 f"[market] Seller took ak47/Riptide off the market (sale {sale - 1})",
                                 f"[market] Seller put ak47/Riptide up for sale for 1000 (sale {sale})",
                                 f"[market] Buyer bought ak47/Riptide from Seller for 1000 (tax 100, Seller got 900; sale {sale})"])

    def test_the_tax_through_real_sales(self):
        for price, got in ((100, 90), (15, 13), (10, 9), (100000, 90000)):
            self.db.execute("DELETE FROM owned_skins")
            self.give("seller", "glove/ls", 400)
            sale = self.sell("glove/ls", price)["listed"]
            self.set_tokens("seller", 7)
            self.set_tokens("buyer", price + 3)
            self.buy(sale)
            self.assertEqual((self.balance("buyer"), self.balance("seller")), (3, 7 + got), price)
            self.assertEqual(self.market("seller")["market"]["sold"][0]["got"], got)
        # The Tokens that went: nobody gets the tax.
        total = sum(r["price"] for r in self.db.execute("SELECT price FROM market_sales"))
        taxes = sum(r["tax"] for r in self.db.execute("SELECT tax FROM market_sales"))
        self.assertEqual((total, taxes), (100 + 15 + 10 + 100000, 10 + 2 + 1 + 10000))

    def test_the_price_limits_and_the_request_types(self):
        self.give("seller", "ak47/Riptide", 400)
        for price in (9, 0, -1, -100000, 100001, 10 ** 30, -10 ** 30):
            self.assertEqual(self.refused(lambda: self.sell("ak47/Riptide", price), 422), PRICE_TEXT, price)
        self.assertEqual((self.listings(), list(self.stored("seller"))), ([], ["ak47/Riptide"]))
        self.assertEqual(self.limits, [])   # refused before any limit or step
        for price in (10, 100000):
            sale = self.sell("ak47/Riptide", price)["listed"]
            self.assertEqual(self.listings()[0]["price"], price)
            self.cancel(sale)
        # Whole Tokens only: a text, a fraction, true or a list is not understood (the server answers 422 for it).
        for price in ("900", 900.0, 900.5, True, None, [900], "1e3"):
            self.assertRaises(ValidationError, market.SellBody.model_validate, {"item": "ak47/Riptide", "price": price})
        for item in (5, None, ["ak47/Riptide"], {"a": 1}):
            self.assertRaises(ValidationError, market.SellBody.model_validate, {"item": item, "price": 900})
        for sale in ("1", 1.0, True, None, -1, 2 ** 63):   # 2**63: bigger than SQLite can hold
            self.assertRaises(ValidationError, market.SaleBody.model_validate, {"id": sale})
        self.assertEqual(market.SaleBody.model_validate({"id": 2 ** 63 - 1}).id, 2 ** 63 - 1)
        self.assertEqual(self.refused(lambda: self.buy(2 ** 63 - 1), 404), "That item was sold already.")
        self.assertEqual(self.refused(lambda: self.cancel(0), 404), "That sale is over.")

    def test_one_sells_only_what_one_has(self):
        self.give("seller", "ak47/Riptide", 400)
        self.give("buyer", "glove/ls", 400)
        for item in ("glove/ls", "awp/Whiteout", "tokens/100", "", "ak47", "/Riptide", "ak47/", "/", "ak47/riptide",
                     "AK47/Riptide", "ak47/Riptide ", "ak47/Rip\ntide", "ak47/Rip\x00tide", "a" * 50 + "/" + "b" * 50,
                     "ak47/Riptide' OR '1'='1"):
            self.assertEqual(self.refused(lambda: self.sell(item, 500), 404), "You do not have that item.", repr(item))
        self.assertEqual((self.listings(), self.stored("buyer")), ([], {"glove/ls": (400, 0)}))
        # Someone else's sale cannot be taken back.
        sale = self.sell("ak47/Riptide", 500)["listed"]
        self.assertEqual(self.refused(lambda: self.cancel(sale, "buyer"), 404), "That sale is over.")
        self.assertEqual((len(self.listings()), self.stored("buyer")), (1, {"glove/ls": (400, 0)}))

    def test_what_a_buyer_cannot_buy(self):
        self.give("seller", "ak47/Riptide", 400)
        self.give("third", "ak47/Riptide", 400)
        sale = self.sell("ak47/Riptide", 500)["listed"]
        self.set_tokens("seller", 10_000)
        self.assertEqual(self.refused(lambda: self.buy(sale, "seller"), 409), "That is your own sale.")
        self.give("buyer", "ak47/Riptide", 0)
        self.set_tokens("buyer", 10_000)
        self.assertEqual(self.refused(lambda: self.buy(sale), 409), "You have that item already.")
        # ... and also while the buyer has theirs up for sale.
        self.db.execute("DELETE FROM owned_skins WHERE user_id = 'buyer'")
        self.give("buyer", "ak47/Riptide", 0)
        own = self.sell("ak47/Riptide", 9000, "buyer")["listed"]
        self.assertEqual(self.refused(lambda: self.buy(sale), 409), "You have that item already.")
        self.cancel(own, "buyer")
        self.db.execute("DELETE FROM owned_skins WHERE user_id = 'buyer'")
        # Not enough Tokens: 499 for a sale of 500, and nothing moves.
        self.set_tokens("buyer", 499)
        self.assertEqual(self.refused(lambda: self.buy(sale), 409), "Not enough Tokens.")
        self.assertEqual((self.balance("buyer"), self.balance("seller"), len(self.listings()), self.stored("buyer")),
                         (499, 10_000, 1, {}))
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM market_sales").fetchone()[0], 0)
        self.set_tokens("buyer", 500)   # exactly the price: then 0 Tokens, never fewer
        self.assertEqual(self.buy(sale)["tokens"], 0)
        self.assertEqual(self.balance("seller"), 10_000 + 450)
        self.assertEqual(self.balance("third"), 0)   # another seller of the same item gets nothing

    def test_at_most_30_items_at_once(self):
        items = [f"sticker/{chr(ord('A') + n)}" for n in range(26)] + ["ak47/Riptide", "glove/ls", "glove/white", "usp/Whiteout",
                                                                      "awp/Whiteout"]
        for item in items:
            self.give("seller", item, 10)
        sales = [self.sell(item, 100)["listed"] for item in items[:30]]
        self.assertEqual(len(self.market("seller")["selling"]), 30)
        self.assertEqual(self.refused(lambda: self.sell(items[30], 100), 409), "You can sell at most 30 items at once.")
        self.assertEqual(list(self.stored("seller")), [items[30]])   # the 31st is still the seller's
        self.cancel(sales[0])
        self.sell(items[30], 100)   # one taken back: room for another
        self.assertEqual(self.refused(lambda: self.sell(items[0], 100), 409), "You can sell at most 30 items at once.")
        # Bought ones make room too.
        self.set_tokens("buyer", 100)
        self.buy(sales[1])
        self.sell(items[0], 100)
        self.assertEqual(len(self.listings()), 30)

    def test_an_item_up_for_sale_is_still_the_sellers(self):
        self.give("seller", "knife/karambit", 400, 77.0)
        sale = self.sell("knife/karambit", 2000)["listed"]
        self.set_tokens("seller", 5000)
        # The shop does not sell it to them again ...
        self.assertEqual(self.refused(lambda: self.shop_buy("knife/karambit"), 409),
                         "You are selling that on the market. Cancel the sale to get it back.")
        self.assertEqual(self.balance("seller"), 5000)
        self.assertEqual(self.shop_buy("knife/Balisong")["tokens"], 4250)   # (another one it sells as before)
        # ... an admin giving it changes nothing, and taking it ends the sale.
        self.assertNotIn("knife/karambit", self.admin_skin("knife/karambit", True)["owned"])
        self.assertEqual((len(self.listings()), "knife/karambit" in self.stored("seller")), (1, False))
        self.admin_skin("knife/karambit", False)
        self.assertEqual((self.listings(), "knife/karambit" in self.stored("seller")), ([], False))
        self.assertEqual(self.refused(lambda: self.buy(sale), 404), "That item was sold already.")
        actions = [r["action"] for r in self.db.execute("SELECT action FROM admin_log ORDER BY id")]
        self.assertEqual(actions, ["took knife/karambit (it was up for sale)"])
        # (The cases count it as the seller's too: tests/test_boxes.py.)
        self.assertIn(("knife", "Balisong"), tokens.holdings(self.db, "seller"))

    def test_older_games_are_told_to_update(self):
        self.give("seller", "ak47/Riptide", 400)
        sale = self.sell("ak47/Riptide", 500)["listed"]
        self.limits.clear()
        self.set_tokens("buyer", 1000)
        self.give("buyer", "glove/ls", 400)
        for version in OLDER:
            for step in (lambda: self.market("buyer", version), lambda: self.sell("glove/ls", 500, "buyer", version),
                         lambda: self.cancel(sale, "seller", version), lambda: self.buy(sale, "buyer", version)):
                self.assertEqual(self.refused(step, 426), "Update Low Strike to use the market.", version)
        self.assertEqual((self.limits, len(self.listings()), self.balance("buyer")), ([], 1, 1000))   # nothing done
        # Their GET /tokens says what is up for sale ("selling", which they ignore), and lists no 1.22.8 box.
        for version in OLDER:
            answer = self.call("/tokens", None, "seller", version)
            self.assertEqual((answer["selling"], answer["owned"]), (["ak47/Riptide"], []), version)
        for version in ("1.22.8", "1.22.10", "1.23", "2.0"):
            self.assertIn("market", self.market("buyer", version))

    def test_the_rate_limits(self):
        self.give("seller", "ak47/Riptide", 400)
        self.market("seller")
        sale = self.sell("ak47/Riptide", 500)["listed"]
        self.cancel(sale)
        sale = self.sell("ak47/Riptide", 500)["listed"]
        self.set_tokens("buyer", 500)
        self.buy(sale)
        self.assertEqual(self.limits, [("market", 60, 60, "seller"), ("market-sell", 60, 3600, "seller"),
                                       ("market-cancel", 60, 3600, "seller"), ("market-sell", 60, 3600, "seller"),
                                       ("market-buy", 60, 3600, "buyer")])

    def test_the_listing_order_and_the_last_sales(self):
        for who, item, price in (("third", "usp/Whiteout", 900), ("third", "ak47/Riptide", 800), ("buyer", "ak47/Riptide", 700),
                                 ("boss", "ak47/Riptide", 800), ("seller", "glove/ls", 1500), ("seller", "ak47/Porcelain", 50)):
            self.give(who, item, 1)
            self.sell(item, price, who)
        shown = [(l["item"], l["price"], l["seller"]) for l in self.market("buyer")["market"]["listings"]]
        self.assertEqual(shown, [("ak47/Porcelain", 50, "Seller"), ("ak47/Riptide", 700, "Buyer"), ("ak47/Riptide", 800, "Third"),
                                 ("ak47/Riptide", 800, "Boss"), ("glove/ls", 1500, "Seller"), ("usp/Whiteout", 900, "Third")])
        # At most MAX_SHOWN in an answer, the caller's own always among them (here 3: Third's two and the first other).
        with mock.patch.object(market, "MAX_SHOWN", 3):
            shown = [(l["item"], l["seller"], l["mine"]) for l in self.market("third")["market"]["listings"]]
        self.assertEqual(shown, [("ak47/Porcelain", "Seller", False), ("ak47/Riptide", "Third", True), ("usp/Whiteout", "Third", True)])
        # The seller's last LAST_SALES sales, the newest first.
        self.db.execute("DELETE FROM market_listings")
        self.set_tokens("buyer", 100_000)
        for n in range(12):
            self.give("seller", f"sticker/{chr(ord('A') + n)}", 10)
            self.buy(self.sell(f"sticker/{chr(ord('A') + n)}", 10 + n)["listed"])
        sold = self.market("seller")["market"]["sold"]
        self.assertEqual([s["item"] for s in sold], [f"sticker/{chr(ord('A') + n)}" for n in range(11, 1, -1)])
        self.assertEqual([(s["price"], s["tax"], s["got"]) for s in sold[:2]], [(21, 3, 18), (20, 2, 18)])
        self.assertEqual(self.balance("seller"), sum(n + 10 - market.tax(n + 10) for n in range(12)))

    def test_two_buyers_at_the_same_moment(self):
        self.give("seller", "awp/Whiteout", 1500)
        sale = self.sell("awp/Whiteout", 3000)["listed"]
        for who in ("buyer", "third"):
            self.set_tokens(who, 3000)
        start, results = threading.Barrier(2), {}

        def try_to_buy(who):
            start.wait()
            try:
                results[who] = self.routes["/market/buy"](market.SaleBody(id=sale), self.request(), self.user(who))["bought"]
            except HTTPException as error:
                results[who] = (error.status_code, error.detail)

        with redirect_stdout(io.StringIO()):
            threads = [threading.Thread(target=try_to_buy, args=(who,)) for who in ("buyer", "third")]
            for thread in threads:
                thread.start()
            for thread in threads:
                thread.join(10)
        self.assertEqual(sorted(map(str, results.values())), sorted(["awp/Whiteout", str((404, "That item was sold already."))]))
        winner = next(who for who, result in results.items() if result == "awp/Whiteout")
        loser = "third" if winner == "buyer" else "buyer"
        self.assertEqual((self.balance(winner), self.balance(loser), self.balance("seller")), (0, 3000, 2700))
        self.assertEqual((list(self.stored(winner)), self.stored(loser), self.listings()), (["awp/Whiteout"], {}, []))
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM market_sales").fetchone()[0], 1)

    def test_copies_are_sold_and_bought_one_at_a_time(self):
        rip, new = "ak47/Riptide", "1.22.10"
        self.give("seller", rip, 400, 1234.5, copies=3)
        self.assertEqual(self.market("seller", new)["copies"], [{"item": rip, "count": 3}])
        first = self.sell(rip, 1000, version=new)
        self.assertEqual((first["owned"], first["copies"], first["selling"]), ([rip], [{"item": rip, "count": 2}], [rip]))
        second = self.sell(rip, 900, version=new)
        self.assertEqual((second["owned"], second["copies"], second["selling"]), ([rip], [], [rip]))   # one is not a "copy"
        third = self.sell(rip, 800, version="1.22.9")   # (an older game can sell them too)
        self.assertEqual((third["owned"], third["selling"], "copies" in third), ([], [rip], False))
        self.assertEqual(self.refused(lambda: self.sell(rip, 700, version=new), 404), "You do not have that item.")   # all three are up
        self.assertEqual([(l["item"], l["price"], l["mine"]) for l in self.market("seller", new)["market"]["listings"]],
                         [(rip, 800, True), (rip, 900, True), (rip, 1000, True)])
        # Taking them back: one, then two, with the price and the date the item had.
        self.assertEqual(self.cancel(second["listed"], version=new)["copies"], [])
        self.assertEqual((self.copies("seller"), self.stored("seller")), ({rip: 1}, {rip: (400, 1234.5)}))
        self.assertEqual(self.cancel(first["listed"], version=new)["copies"], [{"item": rip, "count": 2}])
        self.assertEqual((self.copies("seller"), self.stored("seller")), ({rip: 2}, {rip: (400, 1234.5)}))
        # A buyer of an older game gets one, and is then told "You have that item already."; a 1.22.10 game buys another.
        self.set_tokens("buyer", 5000)
        self.assertEqual(self.buy(third["listed"], version="1.22.9")["owned"], [rip])
        sale = self.sell(rip, 700, version=new)["listed"]
        for version in ("1.22.8", "1.22.9", "1.22.9.9"):
            self.assertEqual(self.refused(lambda: self.buy(sale, version=version), 409), "You have that item already.", version)
        answer = self.buy(sale, version=new)
        self.assertEqual((answer["bought"], answer["owned"], answer["copies"], answer["tokens"]),
                         (rip, [rip], [{"item": rip, "count": 2}], 5000 - 800 - 700))
        self.assertEqual((self.copies("buyer"), self.copies("seller"), self.listings()), ({rip: 2}, {rip: 1}, []))
        self.assertEqual(self.stored("buyer")[rip][0], 800)   # the first one's price stays
        # Also while the buyer has theirs up for sale, and never one's own.
        own = self.sell(rip, 9000, "buyer", version=new)["listed"]
        self.assertEqual(self.refused(lambda: self.buy(own, "buyer", new), 409), "That is your own sale.")
        sale = self.sell(rip, 600, version=new)["listed"]
        self.assertEqual(self.buy(sale, version=new)["copies"], [{"item": rip, "count": 2}])
        self.assertEqual((self.copies("seller"), len(self.listings())), ({}, 1))
        # Every sale is kept, with its own number.
        self.assertEqual([r["price"] for r in self.db.execute("SELECT price FROM market_sales ORDER BY id")], [800, 700, 600])
        self.assertEqual(len({r["listing_id"] for r in self.db.execute("SELECT listing_id FROM market_sales")}), 3)

    def test_at_most_30_sales_of_one_item(self):
        self.give("seller", "sticker/A", 10, copies=31)
        for _ in range(30):
            self.sell("sticker/A", 10, version="1.22.10")
        self.assertEqual(self.refused(lambda: self.sell("sticker/A", 10, version="1.22.10"), 409), "You can sell at most 30 items at once.")
        self.assertEqual((self.copies("seller"), len(self.listings())), ({"sticker/A": 1}, 30))   # the last one is still theirs
        self.give("buyer", "sticker/B", 10, copies=2)
        for version in ("1.22.10", "1.22.10"):   # (each sale has a number of its own)
            self.sell("sticker/B", 10, "buyer", version)
        self.assertEqual(len({r["id"] for r in self.listings()}), 32)

    def test_the_shop_sells_one_more_when_asked(self):
        gold = "ak47/Gold"
        price = tokens.SHOP[("ak47", "Gold")]
        self.set_tokens("seller", 10 * price)
        self.assertEqual(self.shop_buy(gold, version="1.22.10")["tokens"], 9 * price)
        for more in ({}, {"another": False}):   # the same request once more (a slow network): nothing bought, nothing paid
            answer = self.shop_buy(gold, version="1.22.10", **more)
            self.assertEqual((answer["tokens"], answer["owned"], answer["copies"]), (9 * price, [gold], []))
        answer = self.shop_buy(gold, version="1.22.10", another=True)
        self.assertEqual((answer["tokens"], answer["owned"], answer["copies"]), (8 * price, [gold], [{"item": gold, "count": 2}]))
        for version in ("1.22.8", "1.22.9", None):   # games that know one of each cannot ask for it
            self.assertEqual(self.shop_buy(gold, version=version, another=True)["tokens"], 8 * price)
        self.assertEqual(self.copies("seller"), {gold: 2})
        # Up for sale: the shop still says so, and sells one more when asked.
        self.sell(gold, 500, version="1.22.10")
        self.sell(gold, 500, version="1.22.10")
        self.assertEqual(self.refused(lambda: self.shop_buy(gold, version="1.22.10"), 409),
                         "You are selling that on the market. Cancel the sale to get it back.")
        self.assertEqual(self.shop_buy(gold, version="1.22.10", another=True)["owned"], [gold])
        self.assertEqual((self.balance("seller"), self.copies("seller"), len(self.listings())), (7 * price, {gold: 1}, 2))
        # Another of an item one has not got is simply the first one; what is not sold stays so; and it takes the Tokens.
        self.assertEqual(self.shop_buy("sticker/C", version="1.22.10", another=True)["owned"], [gold, "sticker/C"])
        self.give("seller", "knife/Kukri", 600)
        self.assertEqual(self.refused(lambda: self.shop_buy("knife/Kukri", version="1.22.10", another=True), 404), "That skin is not for sale.")
        self.set_tokens("seller", price - 1)
        self.assertEqual(self.refused(lambda: self.shop_buy(gold, version="1.22.10", another=True), 409), "Not enough Tokens.")
        self.assertEqual((self.balance("seller"), self.copies("seller")[gold], self.copies("seller")["knife/Kukri"]), (price - 1, 1, 1))

    def test_an_admin_takes_every_copy(self):
        rip = "ak47/Riptide"
        self.give("seller", rip, 400, copies=4)
        self.sell(rip, 1000, version="1.22.10")
        self.sell(rip, 1100, version="1.22.10")
        self.admin_skin(rip, True)   # they have it: giving it changes nothing
        self.assertEqual((self.copies("seller"), len(self.listings())), ({rip: 2}, 2))
        self.assertEqual(self.admin_skin(rip, False)["owned"], [])
        self.assertEqual((self.copies("seller"), self.listings()), ({}, []))
        self.admin_skin(rip, True)
        self.assertEqual(self.copies("seller"), {rip: 1})
        self.give("buyer", rip, 0, copies=2)
        self.admin_skin(rip, False, "Buyer")
        self.assertEqual(self.copies("buyer"), {})
        self.assertEqual([r["action"] for r in self.db.execute("SELECT action FROM admin_log ORDER BY id")],
                         [f"took {rip}, all 4 (it was up for sale)", f"gave {rip}", f"took {rip}, all 2"])

    def test_a_deleted_account_takes_its_sales_with_it(self):
        self.give("seller", "ak47/Riptide", 400)
        self.give("seller", "glove/ls", 400)
        self.sell("ak47/Riptide", 500)
        self.set_tokens("buyer", 500)
        self.buy(self.sell("glove/ls", 500)["listed"])
        self.db.execute("DELETE FROM users WHERE id = 'seller'")   # as DELETE /account does
        self.assertEqual((self.listings(), self.market("buyer")["market"]["listings"]), ([], []))
        row = self.db.execute("SELECT seller_id, seller, buyer_id FROM market_sales").fetchone()
        self.assertEqual(tuple(row), (None, "Seller", "buyer"))   # the sale is kept, with the nickname it had


if __name__ == "__main__":
    unittest.main(verbosity=2)

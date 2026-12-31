"""Checks that a database of the 1.22.8 server keeps everything when this server opens it (the real migrations of
lowstrike_server.py, on files in a temporary folder): every item (once each), every sale with its number, and the sales
made; that a sale's number never comes again; that an account can then have an item more than once and put several of it up
for sale; that deleting an account still takes its items and sales; that an older server can go on with the database (a
rollback); and that a new database is made without a problem.

Run:  .venv/Scripts/python.exe tests/test_migration.py      (from online-server/)
"""
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
FOLDER = tempfile.TemporaryDirectory(prefix="lowstrike-migration-")
os.environ["LOWSTRIKE_ENV"] = str(Path(FOLDER.name) / "none.env")   # never this computer's own .env
import lowstrike_server as server

BEFORE = 14   # the 1.22.8 server's database


class MigrationTests(unittest.TestCase):
    def setUp(self):
        path = mock.patch.object(server.CONFIG, "database_path", Path(FOLDER.name) / f"{self.id()}.sqlite3")
        path.start()
        self.addCleanup(path.stop)

    def open(self, version=None):
        """The database as the server opens it: with every migration, or only the first ones (an older server)."""
        with mock.patch.object(server, "MIGRATIONS", server.MIGRATIONS[:version]), redirect_stdout(io.StringIO()):
            db = server.open_database()
        self.addCleanup(db.close)
        return db

    @staticmethod
    def rows(db, query):
        return [dict(row) for row in db.execute(query)]

    def older(self):
        """A 1.22.8 database with accounts, items, sales and a sale number that is over."""
        db = self.open(BEFORE)
        for key in ("ann", "bob", "eve"):
            db.execute("INSERT INTO users (id, nick, nick_key, password_hash, created_at, halloween_tokens) VALUES (?, ?, ?, 'x', '2026-12-16', 100)",
                       (key, key.title(), key))
        db.executemany("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                       [("ann", "ak47", "Riptide", 400, 10.5), ("ann", "knife", "Kukri", 600, 11.5), ("bob", "ak47", "Riptide", 0, 12.5)])
        for who, weapon, skin, price in (("ann", "usp", "Whiteout", 900), ("bob", "glove", "ls", 1500), ("bob", "usp", "Whiteout", 800),
                                         ("eve", "awp", "Whiteout", 3000), ("eve", "sticker", "A", 10)):
            db.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                       "VALUES (?, ?, ?, ?, 500, 77.5, 88.5)", (who, weapon, skin, price))
        db.execute("INSERT INTO market_sales (listing_id, seller_id, buyer_id, seller, buyer, weapon, skin, price, tax, sold_at) "
                   "VALUES (5, 'eve', 'ann', 'Eve', 'Ann', 'sticker', 'A', 10, 1, 99.5)")
        db.execute("DELETE FROM market_listings WHERE id = 5")   # the last one was sold: number 5 must never come again
        return db

    def test_everything_is_kept(self):
        old = self.older()
        with self.assertRaises(sqlite3.IntegrityError):   # one of each, until now
            old.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                        "VALUES ('ann', 'usp', 'Whiteout', 50, 0, 0, 0)")
        skins, listings = self.rows(old, "SELECT * FROM owned_skins"), self.rows(old, "SELECT * FROM market_listings")
        sales, users = self.rows(old, "SELECT * FROM market_sales"), self.rows(old, "SELECT * FROM users")
        old.close()
        db = self.open()
        self.assertEqual(db.execute("SELECT version FROM schema_version").fetchone()[0], len(server.MIGRATIONS))
        self.assertEqual(self.rows(db, "SELECT * FROM owned_skins"), [dict(row, copies=1) for row in skins])
        self.assertEqual(self.rows(db, "SELECT * FROM market_listings"), listings)
        self.assertEqual([row["id"] for row in listings], [1, 2, 3, 4])
        self.assertEqual((self.rows(db, "SELECT * FROM market_sales"), self.rows(db, "SELECT * FROM users")), (sales, users))
        self.assertEqual(db.execute("PRAGMA integrity_check").fetchone()[0], "ok")
        self.assertEqual(self.rows(db, "PRAGMA foreign_key_check"), [])
        names = {row["name"] for row in db.execute("SELECT name FROM sqlite_master WHERE tbl_name = 'market_listings' AND type = 'index'")}
        self.assertEqual(names, {"market_listings_item", "market_listings_seller"})
        # The next sale has a new number, and an item can be up for sale more than once.
        for number in (6, 7):
            added = db.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                               "VALUES ('ann', 'usp', 'Whiteout', 50, 0, 0, 0)").lastrowid
            self.assertEqual(added, number)
        # An item more than once; never fewer than one.
        server.tokens.add_item(db, "ann", ("ak47", "Riptide"), 1, 1)
        self.assertEqual(server.tokens.take_item(db, "ann", ("ak47", "Riptide"))["copies"], 2)
        self.assertEqual(tuple(server.tokens.take_item(db, "ann", ("ak47", "Riptide"))), (400, 10.5, 1))
        self.assertIsNone(server.tokens.take_item(db, "ann", ("ak47", "Riptide")))
        with self.assertRaises(sqlite3.IntegrityError):
            db.execute("UPDATE owned_skins SET copies = 0")
        # An account that is deleted takes its items and its sales with it; the sales made are kept.
        db.execute("DELETE FROM users WHERE id = 'ann'")
        self.assertEqual({row["seller_id"] for row in db.execute("SELECT seller_id FROM market_listings")}, {"bob", "eve"})
        self.assertEqual({row["user_id"] for row in db.execute("SELECT user_id FROM owned_skins")}, {"bob"})
        self.assertEqual(self.rows(db, "SELECT seller_id, buyer_id, buyer FROM market_sales"), [{"seller_id": "eve", "buyer_id": None, "buyer": "Ann"}])
        db.close()
        self.assertEqual(self.open().execute("SELECT COUNT(*) FROM market_listings").fetchone()[0], 3)   # opened again: as it was

    def test_an_older_server_goes_on_with_it(self):
        self.older().close()
        db = self.open()
        server.tokens.add_item(db, "bob", ("ak47", "Riptide"), 1, 1)
        db.close()
        db = self.open(BEFORE)   # back to the 1.22.8 server: its own statements
        db.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES ('eve', 'ak47', 'Riptide', 5, 5)")
        self.assertEqual(db.execute("INSERT OR IGNORE INTO owned_skins (user_id, weapon, skin, price, bought_at) "
                                    "VALUES ('bob', 'ak47', 'Riptide', 5, 5)").rowcount, 0)
        db.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                   "VALUES ('eve', 'usp', 'Whiteout', 50, 0, 0, 0)")
        self.assertEqual(self.rows(db, "SELECT user_id, copies FROM owned_skins WHERE skin = 'Riptide' ORDER BY user_id"),
                         [{"user_id": "ann", "copies": 1}, {"user_id": "bob", "copies": 2}, {"user_id": "eve", "copies": 1}])

    def test_the_sales_go_back_to_their_owners(self):
        # The SQL of README.md for going back to a server from before the market, as it is written there.
        text = (Path(server.HERE) / "README.md").read_text(encoding="utf-8")
        sql = text[text.index("BEGIN;\nINSERT INTO owned_skins"):text.index("COMMIT;") + len("COMMIT;")]
        self.older().close()
        db = self.open()
        for _ in range(2):   # Eve sells three AWPs, and has none left; Bob has one USP and sells one
            db.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                       "VALUES ('eve', 'awp', 'Whiteout', 50, 1, 2, 3)")
        server.tokens.add_item(db, "bob", ("usp", "Whiteout"), 900, 5)
        db.executescript(sql)
        self.assertEqual(db.execute("SELECT COUNT(*) FROM market_listings").fetchone()[0], 0)
        self.assertEqual(self.rows(db, "SELECT user_id, weapon, copies FROM owned_skins WHERE skin = 'Whiteout' ORDER BY user_id"),
                         [{"user_id": "ann", "weapon": "usp", "copies": 1}, {"user_id": "bob", "weapon": "usp", "copies": 2},
                          {"user_id": "eve", "weapon": "awp", "copies": 3}])

    def test_promo_codes_come_to_a_1_22_18_database(self):
        db = self.open(17)
        db.execute("INSERT INTO users (id, nick, nick_key, password_hash, created_at, halloween_tokens) VALUES ('ann', 'Ann', 'ann', 'x', '2026', 70)")
        server.tokens.add_item(db, "ann", ("ak47", "Riptide"), 1, 1, 3)
        db.execute("INSERT INTO admin_log (at, admin, target, action) VALUES (1, '001', 'Ann', 'gave ak47/Riptide x3')")
        tables = [row["name"] for row in db.execute("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'")]
        before = {name: self.rows(db, f"SELECT * FROM {name}") for name in tables if name != "schema_version"}
        db.close()
        db = self.open(18)
        self.assertEqual({name: self.rows(db, f"SELECT * FROM {name}") for name in before}, before)
        db.execute("INSERT INTO promo_codes (code, code_key, kind, what, made_by, made_at) VALUES ('Xmas', 'xmas', 'tokens', '200', '001', 5)")
        db.execute("INSERT INTO promo_uses VALUES (1, 'ann', 6)")
        with self.assertRaises(sqlite3.IntegrityError):   # nobody twice
            db.execute("INSERT INTO promo_uses VALUES (1, 'ann', 7)")
        db.close()
        db = self.open(17)   # back to the 1.22.18 server: it goes on, and deleting an account still works
        db.execute("DELETE FROM users WHERE id = 'ann'")
        self.assertEqual(db.execute("SELECT COUNT(*) FROM promo_uses").fetchone()[0], 0)
        self.assertEqual(self.rows(db, "PRAGMA foreign_key_check"), [])
        db.close()
        self.assertEqual(self.rows(self.open(), "SELECT code, used FROM promo_codes"), [{"code": "Xmas", "used": 0}])

    def test_a_market_nobody_used_yet(self):
        db = self.open(BEFORE)
        db.execute("INSERT INTO users (id, nick, nick_key, password_hash, created_at) VALUES ('ann', 'Ann', 'ann', 'x', '2026')")
        db.close()
        db = self.open()
        self.assertEqual(db.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                                    "VALUES ('ann', 'usp', 'Whiteout', 50, 0, 0, 0)").lastrowid, 1)

    def test_a_new_database(self):
        db = self.open()
        self.assertEqual(db.execute("SELECT version FROM schema_version").fetchone()[0], len(server.MIGRATIONS))
        self.assertEqual(self.rows(db, "PRAGMA foreign_key_check"), [])
        self.assertIn("copies", {row["name"] for row in db.execute("PRAGMA table_info(owned_skins)")})


def tearDownModule():
    FOLDER.cleanup()


if __name__ == "__main__":
    unittest.main(verbosity=2)

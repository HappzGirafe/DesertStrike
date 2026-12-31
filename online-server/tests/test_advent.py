"""Check the Advent transaction against an isolated in-memory account database."""
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path
import sqlite3
import sys
from threading import RLock
from types import SimpleNamespace
import unittest

from fastapi import FastAPI, HTTPException, Request

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import market
import tokens


class AdventTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:", isolation_level=None)
        self.db.row_factory = sqlite3.Row
        self.db.execute("PRAGMA foreign_keys = ON")
        self.db.execute("CREATE TABLE users (id TEXT PRIMARY KEY)")
        self.db.executescript(tokens.SCHEMA + tokens.ADVENT_SCHEMA + market.SCHEMA + market.COPIES_SCHEMA)   # tokens.py reads the market's sales
        self.db.execute("INSERT INTO users (id) VALUES ('first'), ('other')")
        self.time = self.date(12, 2)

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

        app = FastAPI()
        service = SimpleNamespace(DB=self.db, DB_LOCK=RLock(), now=lambda: self.time,
                                  Transaction=transaction, current_user=lambda: None, limit=lambda *a, **k: None)
        tokens.install(app, service)
        self.routes = {route.path: route.endpoint for route in app.routes}
        self.request = Request({"type": "http", "headers": []})

    def tearDown(self):
        self.db.close()

    @staticmethod
    def date(month, day, year=2026):
        return datetime(year, month, day, tzinfo=timezone.utc).timestamp()

    def user(self, account):
        return {"id": account, "nick": account}

    def claim(self, day, account="first", season=2026):
        return self.routes["/tokens/advent"](tokens.AdventBody(season=season, day=day), self.request, self.user(account))

    def buy(self, weapon, skin, account="other"):
        return self.routes["/tokens/buy"](tokens.BuyBody(weapon=weapon, skin=skin), self.request, self.user(account))

    def test_date_gates_order_and_retries(self):
        with self.assertRaises(HTTPException):
            self.claim(2)
        with self.assertRaises(HTTPException):
            self.claim(3)
        with self.assertRaises(HTTPException):
            self.claim(1, season=2025)
        first = self.claim(1)
        self.assertTrue(10 <= first["tokens"] <= 30)
        second = self.claim(2)
        self.assertTrue(10 <= second["tokens"] - first["tokens"] <= 30)
        self.assertEqual(self.claim(1)["tokens"], second["tokens"])
        self.assertGreater(self.claim(1, "other")["tokens"], 0)
        self.time = self.date(1, 1, 2027)
        with self.assertRaises(HTTPException):
            self.claim(1, season=2027)

    def test_wraps_final_prize_and_prices(self):
        self.time = self.date(12, 24)
        for day in range(1, 12):
            self.claim(day)
        wraps = self.claim(12)
        self.assertEqual(set(wraps["owned"]), {f"{gun}/Candy Cane" for gun in tokens.NEON_WEAPONS})
        for day in range(13, 24):
            self.claim(day)
        final = self.claim(24)
        self.assertIn("shotgun/Candy Cane Shotgun", final["owned"])
        self.assertEqual(final["tokens"], sum(final["advent"]["rewards"]))
        self.assertEqual(self.claim(24)["tokens"], final["tokens"])
        self.db.execute("UPDATE users SET halloween_tokens = 2000 WHERE id = 'other'")
        self.assertEqual(self.buy("shotgun", "Candy Cane Shotgun")["tokens"], 500)
        self.assertEqual(self.buy("sticker", "Z")["tokens"], 490)
        self.assertEqual(self.buy("sticker", "Z")["tokens"], 490)
        with self.assertRaises(HTTPException):
            self.buy("knife", "Candy Cane")


if __name__ == "__main__":
    unittest.main()

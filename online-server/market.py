"""The market (1.22.8): players sell their items to each other for Tokens, at the prices they choose.

    GET  /market          the answer of GET /tokens (tokens.py), plus "market": {tax_percent, min_price, max_price,
                          max_listings, listings: [{id, item, price, seller, mine}], sold: [{item, price, tax, got, buyer,
                          sold_at}]}: the items up for sale (by item, the cheapest first, then the oldest; at most
                          MAX_SHOWN, the caller's own always among them) and the caller's last sales, the newest first
    POST /market/sell     {item: "ak47/Riptide", price}: puts one of the player's items up for sale (MIN_PRICE to
                          MAX_PRICE Tokens, at most MAX_LISTINGS at once); the answer adds "listed" (the sale's id)
    POST /market/cancel   {id}: takes the player's own sale back; the item comes back with the price and date it had
    POST /market/buy      {id}: buys that sale for its price; the answer adds "bought" (the item)

While an item is up for sale it is out of the seller's items (owned_skins) and kept by its sale (market_listings), but it
still counts as the seller's (tokens.holdings): the shop does not sell it to them, a skin case does not give it, an odds
case turns it into Tokens like any duplicate, and nobody sells them another here. Any item of owned_skins can be sold
(skins, knives, gloves, characters, stickers). The buyer pays the price and the seller gets the price less the tax:
TAX_PERCENT, rounded up to whole Tokens, so every sale pays at least 1 (tax). The tax goes to nobody: it is gone.

Each step is one transaction that reads the sale again inside it, so two buyers of one sale cannot both get it, and
nobody pays Tokens they do not have. Every sale is kept (market_sales) and printed in the server log ("[market] ...").
Games before 1.22.8 (X-Game-Version, or none) are told to update (426) by every endpoint here.
"""
from typing import Optional

from fastapi import Depends, HTTPException, Request
from pydantic import BaseModel, Field, StrictInt, StrictStr

import tokens

SCHEMA = """
CREATE TABLE IF NOT EXISTS market_listings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    seller_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    weapon TEXT NOT NULL,
    skin TEXT NOT NULL,
    price INTEGER NOT NULL CHECK(price BETWEEN 10 AND 100000),
    bought_price INTEGER NOT NULL,
    bought_at REAL NOT NULL,
    listed_at REAL NOT NULL,
    UNIQUE(seller_id, weapon, skin)
);
CREATE INDEX IF NOT EXISTS market_listings_item ON market_listings(weapon, skin, price);
CREATE TABLE IF NOT EXISTS market_sales (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    listing_id INTEGER NOT NULL,
    seller_id TEXT REFERENCES users(id) ON DELETE SET NULL,
    buyer_id TEXT REFERENCES users(id) ON DELETE SET NULL,
    seller TEXT NOT NULL,
    buyer TEXT NOT NULL,
    weapon TEXT NOT NULL,
    skin TEXT NOT NULL,
    price INTEGER NOT NULL,
    tax INTEGER NOT NULL,
    sold_at REAL NOT NULL
);
CREATE INDEX IF NOT EXISTS market_sales_seller ON market_sales(seller_id, sold_at);
"""
# market_listings holds the open sales only: a sale sold or taken back is gone from it (a sold one goes on in
# market_sales). bought_price and bought_at are the item's own (owned_skins), put back when the sale is taken back. The
# ids never come again (AUTOINCREMENT): a game that still shows a sale that is over cannot buy another by mistake.
# market_sales keeps the nicknames as they were at the sale, as admin_log does.

MARKET_FROM = (1, 22, 8)
TAX_PERCENT = 10
MIN_PRICE = 10
MAX_PRICE = 100000      # the CHECK in SCHEMA says the same
MAX_LISTINGS = 30       # items up for sale per account at once
MAX_SHOWN = 500         # sales in one answer
LAST_SALES = 10         # the caller's own sales shown
MAX_ITEM = 100          # characters in an item ("kind/id")

LISTING = "SELECT l.*, u.nick FROM market_listings l JOIN users u ON u.id = l.seller_id"


def tax(price: int) -> int:
    """The market's cut of a sale: TAX_PERCENT of the price, rounded up to whole Tokens (100 -> 10, 15 -> 2, 10 -> 1)."""
    return (price * TAX_PERCENT + 99) // 100


def split_item(text: str) -> Optional[tuple]:
    """An item as (kind, id): "ak47/Riptide" -> ("ak47", "Riptide"); None when the text cannot be one."""
    # Printable text only: no control characters, and no lone surrogates (they cannot go into the database as UTF-8).
    if not text or len(text) > MAX_ITEM or "/" not in text or not text.isprintable():
        return None
    kind, what = text.split("/", 1)
    return (kind, what) if kind and what else None


class SellBody(BaseModel):
    item: StrictStr = ""
    price: StrictInt = 0      # whole Tokens only: "900", 900.5 or true are not understood (422)


class SaleBody(BaseModel):
    id: StrictInt = Field(0, ge=0, le=2 ** 63 - 1)   # an id SQLite can hold (a bigger one is not understood: 422)


def install(app, s, token_view):
    """Adds the routes. `s` is the server module (database, accounts, limits); token_view is tokens.py's view."""

    def check_game(request: Request) -> tuple:
        version = tokens.game_version(request)
        if version is None or version < MARKET_FROM:
            raise HTTPException(426, "Update Low Strike to use the market.")
        return version

    def market_view(con, user_id: str) -> dict:
        own = con.execute(LISTING + " WHERE l.seller_id = ?", (user_id,)).fetchall()
        others = con.execute(LISTING + " WHERE l.seller_id != ? ORDER BY l.weapon, l.skin, l.price, l.listed_at, l.id LIMIT ?",
                             (user_id, MAX_SHOWN - len(own))).fetchall()
        rows = sorted(own + others, key=lambda r: (r["weapon"], r["skin"], r["price"], r["listed_at"], r["id"]))
        sold = con.execute("SELECT * FROM market_sales WHERE seller_id = ? ORDER BY sold_at DESC, id DESC LIMIT ?",
                           (user_id, LAST_SALES)).fetchall()
        return {"tax_percent": TAX_PERCENT, "min_price": MIN_PRICE, "max_price": MAX_PRICE, "max_listings": MAX_LISTINGS,
                "listings": [{"id": r["id"], "item": f"{r['weapon']}/{r['skin']}", "price": r["price"], "seller": r["nick"],
                              "mine": r["seller_id"] == user_id} for r in rows],
                "sold": [{"item": f"{r['weapon']}/{r['skin']}", "price": r["price"], "tax": r["tax"], "got": r["price"] - r["tax"],
                          "buyer": r["buyer"], "sold_at": r["sold_at"]} for r in sold]}

    def answer(con, user_id: str, version: tuple, **extra) -> dict:
        """The market's answer: GET /tokens' (the balance, the items, the cases, ...) with "market" added."""
        return dict(token_view(con, user_id, version), market=market_view(con, user_id), **extra)

    @app.get("/market")
    def get_market(request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        s.limit(request, "market", 60, 60, key=user["id"])   # the game asks while its MARKET screen is open
        with s.DB_LOCK:
            return answer(s.DB, user["id"], version)

    @app.post("/market/sell")
    def sell(body: SellBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        item = split_item(body.item)
        if item is None:
            raise HTTPException(404, "You do not have that item.")
        if not MIN_PRICE <= body.price <= MAX_PRICE:
            raise HTTPException(422, f"The price must be between {MIN_PRICE} and {MAX_PRICE} Tokens.")
        user_id = user["id"]
        s.limit(request, "market-sell", 60, 3600, key=user_id)
        with s.Transaction() as con:
            row = con.execute("SELECT price, bought_at FROM owned_skins WHERE user_id = ? AND weapon = ? AND skin = ?",
                              (user_id, *item)).fetchone()
            if row is None:   # not theirs, or up for sale already
                raise HTTPException(404, "You do not have that item.")
            # Owned AND up for sale can only happen after the server ran older code (a rollback: the old shop or cases
            # can give an item again while it is for sale); refused here instead of failing on the listings' UNIQUE key.
            if con.execute("SELECT 1 FROM market_listings WHERE seller_id = ? AND weapon = ? AND skin = ?",
                           (user_id, *item)).fetchone():
                raise HTTPException(409, "You are selling that already.")
            if con.execute("SELECT COUNT(*) AS n FROM market_listings WHERE seller_id = ?", (user_id,)).fetchone()["n"] >= MAX_LISTINGS:
                raise HTTPException(409, f"You can sell at most {MAX_LISTINGS} items at once.")
            con.execute("DELETE FROM owned_skins WHERE user_id = ? AND weapon = ? AND skin = ?", (user_id, *item))
            listed = con.execute("INSERT INTO market_listings (seller_id, weapon, skin, price, bought_price, bought_at, listed_at) "
                                 "VALUES (?, ?, ?, ?, ?, ?, ?)",
                                 (user_id, *item, body.price, row["price"], row["bought_at"], s.now())).lastrowid
            print(f"[market] {user['nick']} put {item[0]}/{item[1]} up for sale for {body.price} (sale {listed})")
            return answer(con, user_id, version, listed=listed)

    @app.post("/market/cancel")
    def cancel(body: SaleBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        user_id = user["id"]
        s.limit(request, "market-cancel", 60, 3600, key=user_id)
        with s.Transaction() as con:
            sale = con.execute("SELECT * FROM market_listings WHERE id = ? AND seller_id = ?", (body.id, user_id)).fetchone()
            if sale is None:   # sold meanwhile, taken back already, or not theirs
                raise HTTPException(404, "That sale is over.")
            con.execute("DELETE FROM market_listings WHERE id = ?", (sale["id"],))
            con.execute("INSERT OR IGNORE INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)",
                        (user_id, sale["weapon"], sale["skin"], sale["bought_price"], sale["bought_at"]))
            print(f"[market] {user['nick']} took {sale['weapon']}/{sale['skin']} off the market (sale {sale['id']})")
            return answer(con, user_id, version)

    @app.post("/market/buy")
    def buy(body: SaleBody, request: Request, user=Depends(s.current_user)):
        version = check_game(request)
        buyer = user["id"]
        s.limit(request, "market-buy", 60, 3600, key=buyer)
        with s.Transaction() as con:
            sale = con.execute(LISTING + " WHERE l.id = ?", (body.id,)).fetchone()   # read again: it may be gone
            if sale is None:
                raise HTTPException(404, "That item was sold already.")
            item, price = (sale["weapon"], sale["skin"]), sale["price"]
            if sale["seller_id"] == buyer:
                raise HTTPException(409, "That is your own sale.")
            if item in tokens.holdings(con, buyer):   # theirs, or up for sale by them
                raise HTTPException(409, "You have that item already.")
            if con.execute("UPDATE users SET halloween_tokens = halloween_tokens - ? WHERE id = ? AND halloween_tokens >= ?",
                           (price, buyer, price)).rowcount != 1:
                raise HTTPException(409, "Not enough Tokens.")
            if con.execute("DELETE FROM market_listings WHERE id = ?", (sale["id"],)).rowcount != 1:
                raise HTTPException(404, "That item was sold already.")   # (the transaction undoes the payment)
            cut, t = tax(price), s.now()
            con.execute("UPDATE users SET halloween_tokens = halloween_tokens + ? WHERE id = ?", (price - cut, sale["seller_id"]))
            con.execute("INSERT INTO owned_skins (user_id, weapon, skin, price, bought_at) VALUES (?, ?, ?, ?, ?)", (buyer, *item, price, t))
            con.execute("INSERT INTO market_sales (listing_id, seller_id, buyer_id, seller, buyer, weapon, skin, price, tax, sold_at) "
                        "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", (sale["id"], sale["seller_id"], buyer, sale["nick"], user["nick"],
                                                                   *item, price, cut, t))
            print(f"[market] {user['nick']} bought {item[0]}/{item[1]} from {sale['nick']} for {price} "
                  f"(tax {cut}, {sale['nick']} got {price - cut}; sale {sale['id']})")
            return answer(con, buyer, version, bought=f"{item[0]}/{item[1]}")

    return {"tax": tax, "view": market_view}

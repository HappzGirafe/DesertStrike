using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// The MARKET (1.22.8, online-server/market.py): players sell their items to each other for Tokens. BUY lists every
/// item up for sale (the cheapest first for each item) by kind; SELL lists the account's items, at a price the player
/// sets (the market keeps its tax, worked out as the server does); SELLING has the account's sales, which it can take
/// back, and its last sales; TRADE is for swapping items with another player (GameUI.Trade). A question (buy this? sell this?) is drawn instead of the screen, as the shop's is. Opened
/// from the inventory's header, the start menu and an inventory row "On the market"; it needs the online log-in.
/// </summary>
public partial class GameUI
{
    enum MarketTab { Buy, Sell, Selling, Trade }
    enum MarketAsk { None, Buy, Sell, Bought }

    readonly string[] marketTabs = { "BUY", "SELL", "SELLING", "TRADE" };
    static readonly string[] MarketKinds = { "ALL", "KNIVES", "GUNS", "GLOVES", "PEOPLE", "STICKERS" };
    const int MarketPageRows = 7;              // rows on a page of the BUY and SELL lists
    const int SalesPageRows = 6;               // and of the SELLING list (its title takes a row)
    const float MarketRefreshSeconds = 30f;    // the market is asked for again this often while the screen is open
    const string MarketPriceField = "market-price";

    bool marketOpen, marketToMenu;             // the screen, and whether BACK goes back to the start menu
    MarketTab marketTab;
    int marketKind, marketPage;                // the kind picked (MarketKinds) and the list's page
    int marketPick = -1;                       // BUY: the sale picked (its id)
    string sellPick, sellPriceText;            // SELL: the item picked, and its price as typed
    int sellPrice;
    MarketAsk marketAsk;
    MarketListing askListing;                  // BUY: the sale asked about
    string askItem, askProblem;                // the item asked about (or bought), and the server's "no"
    int askPrice;
    string marketMessage;                      // the line over BACK: what was done, or what went wrong
    bool marketMessageBad;
    float nextMarketRefresh, nextMarketClick, nextMarketTurn;
    string marketAccount;                      // the account the screen is filled for (another one starts it again)
    string testMarketItem;                     // -ds-market <tab> <item>: the item picked once the market is known
    string testMarketDo;                       // ... <price> or now: and sold at that price, or bought, at once

    readonly List<MarketListing> marketRows = new List<MarketListing>();   // BUY: the sales of the kind picked
    readonly List<MarketListing> mySales = new List<MarketListing>();      // SELLING: the account's own sales
    readonly List<string> sellRows = new List<string>();                   // SELL: the account's items of that kind
    readonly Dictionary<string, int> cheapestSale = new Dictionary<string, int>();   // item -> other players' lowest price
    readonly Dictionary<int, GUIStyle> centeredWraps = new Dictionary<int, GUIStyle>();
    int marketRowsRevision = -1, marketRowsKind = -1;

    /// <summary>Opens the MARKET on a tab. Not in the demo (nothing online there).</summary>
    void OpenMarket(MarketTab tab = MarketTab.Buy)
    {
        if (Edition.Demo)
        {
            ShowToast("Not in the demo: get the full game");
            return;
        }
        marketToMenu = !inventoryOpen;   // opened from the start menu: BACK goes back there
        inventoryOpen = marketOpen = true;
        casesOpen = false;
        marketTab = tab;
        marketKind = marketPage = 0;
        marketPick = -1;
        sellPick = sellPriceText = null;
        marketAsk = MarketAsk.None;
        askProblem = marketMessage = null;
        nextMarketRefresh = 0f;   // asks at once
        ForgetTradeScreen();
        preview.Hide();
    }

    // The start menu's MARKET button: with an offer to answer (its badge) it opens the offers.
    void OpenMarketOrOffers() => OpenMarket(Online.TradeCount > 0 ? MarketTab.Trade : MarketTab.Buy);

    void CloseMarket()
    {
        marketOpen = false;
        marketAsk = MarketAsk.None;
        LetGoOfPrice();
        preview.Hide();
        if (marketToMenu) CloseInventory();
    }

    // The price box stops being typed in (another item, another tab, a question, the screen closed).
    void LetGoOfPrice()
    {
        if (IsMarketField(keyboardField)) keyboardField = null;
        if (IsMarketField(GUI.GetNameOfFocusedControl())) GUIUtility.keyboardControl = 0;
    }

    static bool IsMarketField(string id) => id == MarketPriceField || id == TradeNickField || id == TradeGiveField || id == TradeGetField;

    void SwitchMarketTab(MarketTab tab)
    {
        marketTab = tab;
        marketPage = 0;
        marketMessage = null;
        LetGoOfPrice();
        ForgetTradeScreen();
    }

    /// <summary>-ds-market buy|sell|selling [item] (tests): opens that tab (it fills once logged in online) and picks
    /// the item ("ak47/Riptide") once the market is known; "sell [item] [price]" and "buy [item] now" then do it, as the
    /// buttons would. "trade [nickname] [what]": see ApplyTestTrade. Not in the demo.</summary>
    void OpenTestMarket(string[] args)
    {
        int i = Array.IndexOf(args, "-ds-market");
        if (i < 0 || Edition.Demo) return;
        string tab = i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : "buy";
        OpenMarket(tab == "sell" ? MarketTab.Sell : tab == "selling" ? MarketTab.Selling : tab == "trade" ? MarketTab.Trade : MarketTab.Buy);
        testMarketItem = i + 2 < args.Length && !args[i + 2].StartsWith("-") ? args[i + 2] : null;
        testMarketDo = testMarketItem != null && i + 3 < args.Length && !args[i + 3].StartsWith("-") ? args[i + 3] : null;
    }

    void ApplyTestMarket()
    {
        string item = testMarketItem;
        testMarketItem = null;
        if (marketTab == MarketTab.Trade)
        {
            ApplyTestTrade(item, testMarketDo);
            return;
        }
        int at = marketTab == MarketTab.Buy ? marketRows.FindIndex(s => s.item == item) : sellRows.IndexOf(item);
        if (at < 0) return;
        marketPage = at / MarketPageRows;
        if (marketTab == MarketTab.Buy) marketPick = marketRows[at].id;
        else PickToSell(item, Online.Market);
        if (testMarketDo == null) return;
        if (marketTab == MarketTab.Buy) AskMarket(MarketAsk.Buy, marketRows[at], item, marketRows[at].price);
        else if (int.TryParse(testMarketDo, out int price)) AskMarket(MarketAsk.Sell, null, item, price);
        ConfirmMarketAsk();
    }

    // Asks "Buy this?" or "Sell this?" (DrawMarketAsk).
    void AskMarket(MarketAsk ask, MarketListing sale, string item, int price)
    {
        marketAsk = ask;
        askListing = sale;
        askItem = item;
        askPrice = price;
        askProblem = null;
    }

    // Asks for the market at once, then every half minute while the screen is open; another account starts it again.
    void KeepMarketFresh()
    {
        string account = Online.User?.id;
        if (account != marketAccount)
        {
            marketAccount = account;
            marketPick = -1;
            sellPick = sellPriceText = null;
            marketPage = 0;
            marketAsk = MarketAsk.None;
            marketMessage = null;
            nextMarketRefresh = 0f;
            ForgetTradeScreen();
        }
        if (account == null || Time.unscaledTime < nextMarketRefresh) return;
        bool asked = Online.RefreshMarket(problem =>
        {
            if (problem != null && marketOpen) ShowMarketMessage(problem, true);
        });
        nextMarketRefresh = Time.unscaledTime + (asked ? MarketRefreshSeconds : 1f);   // busy: again in a second
    }

    void ShowMarketMessage(string text, bool bad)
    {
        marketMessage = text;
        marketMessageBad = bad;
    }

    // Which kind an item is under (MarketKinds): 1 knives, 2 guns, 3 gloves, 4 people, 5 stickers; 0 one of a kind
    // this game does not know (under ALL only).
    static int MarketKindOf(string item)
    {
        string kind = KindOf(item);
        if (kind == WeaponData.Knife.Id) return 1;
        if (kind == GloveSkins.ShopId) return 3;
        if (kind == CharacterSkins.ShopId) return 4;
        if (kind == StickerKind) return 5;
        return WeaponById(kind) != null ? 2 : 0;
    }

    // The lists, made again when the market or the account's items change, or another kind is picked.
    void MakeMarketRows()
    {
        if (marketRowsRevision == Online.MarketRevision && marketRowsKind == marketKind) return;
        marketRowsRevision = Online.MarketRevision;
        marketRowsKind = marketKind;
        marketRows.Clear();
        mySales.Clear();
        cheapestSale.Clear();
        if (Online.Market != null)
            foreach (var sale in Online.Market.listings)
            {
                if (sale == null || string.IsNullOrEmpty(sale.item)) continue;
                if (sale.mine) mySales.Add(sale);
                else if (!cheapestSale.TryGetValue(sale.item, out int low) || sale.price < low) cheapestSale[sale.item] = sale.price;
                if (marketKind == 0 || MarketKindOf(sale.item) == marketKind) marketRows.Add(sale);
            }
        sellRows.Clear();
        foreach (var item in Online.OwnedItems)
            if (marketKind == 0 || MarketKindOf(item) == marketKind) sellRows.Add(item);
    }

    void DrawMarket()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            e.Use();
            if (marketAsk == MarketAsk.None && marketTab == MarketTab.Trade && tradeMaking) StopMakingTrade();
            else if (marketAsk == MarketAsk.None) CloseMarket();
            else if (!Online.Busy) marketAsk = MarketAsk.None;   // not while the server is being asked
            return;
        }
        bool online = Accounts.IsOnline;
        if (online) KeepMarketFresh();
        if (online && marketAsk != MarketAsk.None)
        {
            DrawMarketAsk();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(1240f, width - 40f), h = 820f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 15f, w, 60f), "MARKET", 48, Gold, TextAnchor.MiddleCenter);
        var market = Online.Market;
        if (!online)
        {
            preview.Hide();
            WrapLabel(new Rect(x + 120f, y + 300f, w - 240f, 80f), "Log in online to buy, sell and trade items with other players.", 26, Color.white);
            if (Button(new Rect(x + w / 2f - 160f, y + 420f, 320f, 62f), "LOG IN / SIGN UP", true, true, 22))
            {
                OpenAccount("Log in online to use the market", online: true);
                return;
            }
        }
        else
        {
            if (Online.Tokens >= 0)
                Label(new Rect(x + w - 330f, y + 30f, 300f, 34f), $"Tokens: {Online.Tokens}", 22, Pumpkin, TextAnchor.MiddleRight);
            if (Button(new Rect(x + 30f, y + 22f, 150f, 50f), "REFRESH", false, !Online.Busy && Time.unscaledTime >= nextMarketClick, 20))
            {
                nextMarketClick = Time.unscaledTime + 2f;
                nextMarketRefresh = 0f;
                marketMessage = null;
            }
            marketTabs[(int)MarketTab.Trade] = Online.TradeCount > 0 ? $"{Loc.T("TRADE")} ({Online.TradeCount})" : "TRADE";
            int tab = Segmented(new Rect(x + w / 2f - 360f, y + 84f, 720f, 50f), marketTabs, (int)marketTab, size: 21);
            if (tab >= 0 && tab != (int)marketTab) SwitchMarketTab((MarketTab)tab);
            if (market == null)
            {
                preview.Hide();
                Label(new Rect(x, y + 360f, w, 40f), "Asking the server...", 24, Dim, TextAnchor.MiddleCenter);
            }
            else
            {
                MakeMarketRows();
                if (testMarketItem != null) ApplyTestMarket();
                string hint = marketTab == MarketTab.Buy ? "Items other players sell, the cheapest first. Pick one to see it."
                            : marketTab == MarketTab.Sell ? $"Sell your items to other players: the market keeps {market.tax_percent}% of the price."
                            : marketTab == MarketTab.Selling ? "Your items up for sale (cancel a sale to get the item back) and your last sales."
                            : TradeHint();
                Label(new Rect(x, y + 140f, w, 30f), hint, 19, Dim, TextAnchor.MiddleCenter);
                float top = y + 180f;
                if (marketTab == MarketTab.Buy) DrawMarketBuy(x, top, w);
                else if (marketTab == MarketTab.Sell) DrawMarketSell(x, top, w, market);
                else if (marketTab == MarketTab.Selling) DrawMarketSelling(x, top, w, market);
                else DrawMarketTrade(x, top, w);
            }
            if (marketMessage != null)
                FitLabel(new Rect(x + 30f, y + h - 122f, w - 60f, 34f), marketMessage, 20, marketMessageBad ? Danger : MoneyGreen, TextAnchor.MiddleCenter);
        }
        if (!Button(new Rect(x + w / 2f - 150f, y + h - 80f, 300f, 56f), "BACK")) return;
        if (online && marketTab == MarketTab.Trade && tradeMaking) StopMakingTrade();
        else CloseMarket();
    }

    // The kinds down the left, as the inventory lists its weapons; another kind starts its list again.
    void DrawMarketKinds(float x, float top)
    {
        for (int i = 0; i < MarketKinds.Length; i++)
            if (Button(new Rect(x + 30f, top + i * 58f, 190f, 50f), MarketKinds[i], i == marketKind, true, 20) && i != marketKind)
            {
                marketKind = i;
                marketPage = 0;
                marketPick = -1;
                sellPick = null;
                LetGoOfPrice();
            }
    }

    static int PagesOf(int count, int perPage) => Mathf.Max(1, (count + perPage - 1) / perPage);

    // Under a list: arrows and "2 / 5" when it has pages; the mouse wheel over the list turns them too.
    void MarketPager(Rect list, float y, int count, int perPage)
    {
        int pages = PagesOf(count, perPage);
        if (pages <= 1) return;
        var e = Event.current;
        if (e.type == EventType.ScrollWheel && list.Contains(e.mousePosition) && e.delta.y != 0f)
        {
            if (Time.unscaledTime >= nextMarketTurn) marketPage += e.delta.y > 0f ? 1 : -1;
            nextMarketTurn = Time.unscaledTime + 0.15f;
            e.Use();
        }
        if (ArrowButton(new Rect(list.x, y, 50f, 50f), "prev", marketPage > 0)) marketPage--;
        if (ArrowButton(new Rect(list.xMax - 50f, y, 50f, 50f), "next", marketPage < pages - 1)) marketPage++;
        marketPage = Mathf.Clamp(marketPage, 0, pages - 1);
        Text(new Rect(list.x + 60f, y, list.width - 120f, 50f), $"{marketPage + 1} / {pages}", 20, Dim, TextAnchor.MiddleCenter);
    }

    // BUY: the kinds, the sales (an item, who sells it, its price) and the one picked, with what can be done with it.
    void DrawMarketBuy(float x, float top, float w)
    {
        DrawMarketKinds(x, top);
        float lx = x + 240f, lw = Mathf.Clamp(w * 0.42f, 360f, 520f), dx = lx + lw + 30f, dw = x + w - 30f - dx;
        if (marketRows.Count == 0)
        {
            preview.Hide();
            Label(new Rect(lx, top + 180f, x + w - 30f - lx, 40f), marketKind == 0 ? "Nothing is for sale right now. Be the first: SELL one of your items."
                  : "Nothing of this kind is for sale right now.", 22, Dim, TextAnchor.MiddleCenter);
            return;
        }
        marketPage = Mathf.Clamp(marketPage, 0, PagesOf(marketRows.Count, MarketPageRows) - 1);
        var picked = marketRows.Find(s => s.id == marketPick);
        if (picked == null)   // nothing picked yet, or that sale is over: the page's first
        {
            picked = marketRows[Mathf.Min(marketPage * MarketPageRows, marketRows.Count - 1)];
            marketPick = picked.id;
        }
        int first = marketPage * MarketPageRows, last = Mathf.Min(marketRows.Count, first + MarketPageRows);
        for (int i = first; i < last; i++)
        {
            var sale = marketRows[i];
            var row = new Rect(lx, top + (i - first) * 62f, lw, 56f);
            DrawMarketRow(row, sale.item, sale.mine ? "Your sale" : $"Sold by {sale.seller}", $"{sale.price} Tokens", sale == picked);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none)) marketPick = sale.id;
        }
        MarketPager(new Rect(lx, top, lw, MarketPageRows * 62f), top + MarketPageRows * 62f + 8f, marketRows.Count, MarketPageRows);
        DrawSaleDetail(picked, dx, top, dw);
    }

    void DrawSaleDetail(MarketListing sale, float x, float top, float w)
    {
        var view = new Rect(x, top, w, Mathf.Min(262f, w / 1.6f));
        DrawItemPreview(view, sale.item);
        float y = view.yMax + 8f;
        FitLabel(new Rect(x, y, w, 36f), ItemName(sale.item), 24, Color.white, TextAnchor.MiddleCenter);
        FitLabel(new Rect(x, y + 36f, w, 28f), sale.mine ? "Your sale" : $"Sold by {sale.seller}", 18, Dim, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 68f, w, 36f), $"{sale.price} Tokens", 28, Pumpkin, TextAnchor.MiddleCenter);
        bool known = KnownItem(sale.item), enough = Online.Tokens >= sale.price;
        // One of each only, on a server before 1.22.10; since then another one can be bought.
        bool had = !Online.KnowsCopies && (Online.Owns(KindOf(sale.item), IdOf(sale.item)) || Online.IsSelling(sale.item));
        var button = new Rect(x + 20f, y + 114f, w - 40f, 60f);
        if (sale.mine)
        {
            if (Button(button, "CANCEL SALE", false, !Online.Busy, 22)) CancelMarketSale(sale);
        }
        else if (!known) Button(button, "NOT IN THIS VERSION", false, false, 22);   // an item of a newer game
        else if (had) Button(button, "YOU HAVE IT", false, false, 22);
        else if (!enough) Button(button, "NOT ENOUGH TOKENS", false, false, 22);
        else if (Button(button, "BUY", true, !Online.Busy, 26)) AskMarket(MarketAsk.Buy, sale, sale.item, sale.price);
        int copies = Online.CopiesOf(sale.item);
        if (!sale.mine && known && !had && !enough)
            Label(new Rect(x, button.yMax + 6f, w, 26f), $"You have {Mathf.Max(0, Online.Tokens)}", 18, Dim, TextAnchor.MiddleCenter);
        else if (!had && copies > 0)
            Label(new Rect(x, button.yMax + 6f, w, 26f), $"You have {copies} of these", 18, Dim, TextAnchor.MiddleCenter);
    }

    // SELL: the kinds, the account's items, and the one picked with its price (typed, or stepped with - and +) and what
    // the sale gives: the price, the market's tax and what is left for the seller, as the server works them out.
    void DrawMarketSell(float x, float top, float w, MarketInfo market)
    {
        DrawMarketKinds(x, top);
        float lx = x + 240f, lw = Mathf.Clamp(w * 0.42f, 360f, 520f), dx = lx + lw + 30f, dw = x + w - 30f - dx;
        if (sellPick != null && !sellRows.Contains(sellPick)) sellPick = null;   // sold, or of another kind
        if (sellRows.Count == 0)
        {
            preview.Hide();
            Label(new Rect(lx, top + 180f, x + w - 30f - lx, 40f), marketKind == 0 ? "You have no items to sell yet: they come from cases, the shop and the market."
                  : "You have no items of this kind.", 22, Dim, TextAnchor.MiddleCenter);
            return;
        }
        marketPage = Mathf.Clamp(marketPage, 0, PagesOf(sellRows.Count, MarketPageRows) - 1);
        int first = marketPage * MarketPageRows, last = Mathf.Min(sellRows.Count, first + MarketPageRows);
        if (sellPick == null) PickToSell(sellRows[Mathf.Min(first, sellRows.Count - 1)], market);
        for (int i = first; i < last; i++)
        {
            string item = sellRows[i];
            var row = new Rect(lx, top + (i - first) * 62f, lw, 56f);
            DrawMarketRow(row, item, null, null, item == sellPick, Online.CopiesOf(item) > 1 ? 58f : 0f);
            DrawCopies(row, item);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none) && item != sellPick) PickToSell(item, market);
        }
        MarketPager(new Rect(lx, top, lw, MarketPageRows * 62f), top + MarketPageRows * 62f + 8f, sellRows.Count, MarketPageRows);

        string picked = sellPick;
        float vh = 190f, vw = Mathf.Min(dw, vh * 1.6f);
        DrawItemPreview(new Rect(dx + (dw - vw) / 2f, top, vw, vh), picked);
        FitLabel(new Rect(dx, top + 196f, dw, 34f), ItemName(picked), 24, Color.white, TextAnchor.MiddleCenter);
        FitLabel(new Rect(dx, top + 230f, dw, 28f), cheapestSale.TryGetValue(picked, out int low) ? $"Cheapest on the market: {low} Tokens"
                 : "Nobody else sells it now.", 17, Dim, TextAnchor.MiddleCenter);

        // The price box: typed (on a phone with the game's keyboard), or - and + in steps that fit the price.
        var minus = new Rect(dx + 20f, top + 266f, 60f, 52f);
        var plus = new Rect(dx + dw - 80f, top + 266f, 60f, 52f);
        var field = new Rect(minus.xMax + 10f, top + 266f, plus.x - minus.xMax - 20f, 52f);
        bool editing = OnPhone ? keyboardField == MarketPriceField : GUI.GetNameOfFocusedControl() == MarketPriceField;
        string typed = TextInput(field, MarketPriceField, editing && sellPriceText != null ? sellPriceText : sellPrice.ToString(), 6, numbers: true);
        typed = new string(Array.FindAll(typed.ToCharArray(), char.IsDigit));
        if (typed != sellPriceText) sellPrice = int.TryParse(typed, out int value) ? Mathf.Min(value, market.max_price) : 0;
        sellPriceText = typed;
        int stepped = sellPrice;
        if (Button(minus, "-", false, sellPrice > market.min_price && !Online.Busy, 28))
            stepped = Mathf.Max(market.min_price, sellPrice - PriceStep(sellPrice - 1));
        if (Button(plus, "+", false, sellPrice < market.max_price && !Online.Busy, 28))
            stepped = Mathf.Clamp(sellPrice + PriceStep(sellPrice), market.min_price, market.max_price);
        if (stepped != sellPrice)
        {
            sellPrice = stepped;
            sellPriceText = stepped.ToString();
            // On a phone the game's keyboard keeps its own copy of the text it edits: it follows - and + too, or the
            // next frame would put the typed price back.
            if (keyboardField == MarketPriceField) keyboardText = sellPriceText;
        }

        int tax = OnlineClient.MarketTax(sellPrice, market.tax_percent);
        Label(new Rect(dx, top + 326f, dw, 26f), $"Price: {sellPrice} Tokens", 20, Color.white, TextAnchor.MiddleCenter);
        Label(new Rect(dx, top + 354f, dw, 26f), $"Tax ({market.tax_percent}%): {tax} Tokens", 20, Dim, TextAnchor.MiddleCenter);
        Label(new Rect(dx, top + 382f, dw, 28f), $"You get: {Mathf.Max(0, sellPrice - tax)} Tokens", 22, MoneyGreen, TextAnchor.MiddleCenter);
        bool inRange = sellPrice >= market.min_price && sellPrice <= market.max_price, room = mySales.Count < market.max_listings;
        if (Button(new Rect(dx + 20f, top + 420f, dw - 40f, 60f), "PUT UP FOR SALE", true, inRange && room && !Online.Busy, 24))
        {
            LetGoOfPrice();
            AskMarket(MarketAsk.Sell, null, picked, sellPrice);
        }
        string note = !inRange ? $"The price must be between {market.min_price} and {market.max_price} Tokens."
                    : !room ? $"You can sell at most {market.max_listings} items at once." : null;
        if (note != null) FitLabel(new Rect(dx, top + 484f, dw, 26f), note, 17, Danger, TextAnchor.MiddleCenter);
    }

    // Picks an item to sell at the price it goes for: the cheapest sale of it, else the shop's price, else 100.
    void PickToSell(string item, MarketInfo market)
    {
        LetGoOfPrice();
        sellPick = item;
        int start = cheapestSale.TryGetValue(item, out int low) ? low : Online.PriceOf(KindOf(item), IdOf(item), 0);
        sellPrice = Mathf.Clamp(start > 0 ? start : 100, market.min_price, market.max_price);
        sellPriceText = sellPrice.ToString();
    }

    // What - and + change a price by: 5 under 100 Tokens, 10 under 1000, 100 under 10000, else 1000.
    static int PriceStep(int price) => price < 100 ? 5 : price < 1000 ? 10 : price < 10000 ? 100 : 1000;

    // SELLING: the account's sales (each with what it gives and CANCEL SALE) and, beside them, its last sales.
    void DrawMarketSelling(float x, float top, float w, MarketInfo market)
    {
        preview.Hide();
        float lx = x + 30f, lw = Mathf.Round((w - 90f) * 0.56f), rx = lx + lw + 30f, rw = x + w - 30f - rx;
        Label(new Rect(lx, top, lw, 30f), $"Up for sale: {mySales.Count} of at most {market.max_listings}", 20, Gold);
        if (mySales.Count == 0) Label(new Rect(lx, top + 150f, lw, 34f), "You are not selling anything.", 22, Dim, TextAnchor.MiddleCenter);
        marketPage = Mathf.Clamp(marketPage, 0, PagesOf(mySales.Count, SalesPageRows) - 1);
        int first = marketPage * SalesPageRows, last = Mathf.Min(mySales.Count, first + SalesPageRows);
        for (int i = first; i < last; i++)
        {
            var sale = mySales[i];
            var row = new Rect(lx, top + 40f + (i - first) * 62f, lw, 56f);
            int got = sale.price - OnlineClient.MarketTax(sale.price, market.tax_percent);
            DrawMarketRow(row, sale.item, $"For {sale.price} Tokens: you get {got}", null, false, 176f);
            if (Button(new Rect(row.xMax - 172f, row.y + 8f, 162f, row.height - 16f), "CANCEL SALE", false, !Online.Busy, 17))
                CancelMarketSale(sale);
        }
        MarketPager(new Rect(lx, top + 40f, lw, SalesPageRows * 62f), top + 40f + SalesPageRows * 62f + 6f, mySales.Count, SalesPageRows);

        Label(new Rect(rx, top, rw, 30f), "RECENT SALES", 20, Gold);
        var sold = market.sold;
        if (sold.Count == 0) Label(new Rect(rx, top + 40f, rw, 30f), "No sales yet.", 19, Dim);
        for (int i = 0; i < Mathf.Min(10, sold.Count); i++)
        {
            var sale = sold[i];
            float ey = top + 40f + i * 46f;
            WrapLabel(new Rect(rx, ey, rw - 96f, 44f), $"Sold {ItemName(sale.item)} to {sale.buyer} for {sale.price} Tokens: you got {sale.got}", 16, Color.white);
            Text(new Rect(rx + rw - 90f, ey, 90f, 22f), SoldWhen(sale.sold_at), 14, Dim, TextAnchor.UpperRight);
        }
    }

    // When a sale went through, in this computer's time ("16.12 18:05").
    static string SoldWhen(double seconds)
    {
        if (seconds <= 0 || double.IsNaN(seconds) || seconds > 3e10) return "";
        return DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000.0)).ToLocalTime().ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);
    }

    void CancelMarketSale(MarketListing sale)
    {
        string item = sale.item;
        marketMessage = null;
        Online.CancelSale(sale.id, problem =>
        {
            if (problem != null) ShowMarketMessage(problem, true);
            else ShowMarketMessage($"{ItemName(item)} is back in your inventory.", false);
        });
    }

    // Buy this? Sell this? (and, once bought, what came, with EQUIP): drawn instead of the screen, so only its own
    // buttons take clicks, and the preview shows one item.
    void DrawMarketAsk()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.6f));
        float w = 860f, h = 640f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        var box = new Rect(x, y, w, h);
        Round(box, new Color(0.05f, 0.05f, 0.06f, 0.97f), 18f);
        Outline(box, new Color(Gold.r, Gold.g, Gold.b, 0.35f), 18f);
        bool bought = marketAsk == MarketAsk.Bought, buy = marketAsk == MarketAsk.Buy;
        Label(new Rect(x, y + 20f, w, 50f), bought ? "YOU GOT" : buy ? "BUY" : "SELL", 34, Gold, TextAnchor.MiddleCenter);
        DrawItemPreview(new Rect(x + (w - 400f) / 2f, y + 80f, 400f, 250f), askItem);
        float ty = y + 344f;
        string name = ItemName(askItem);
        FitLabel(new Rect(x + 30f, ty, w - 60f, 40f), name, 30, bought ? Gold : Color.white, TextAnchor.MiddleCenter);
        float by = y + h - 86f, bw = (w - 120f) / 2f;
        int copies = Online.CopiesOf(askItem);
        if (bought)
        {
            if (copies > 1) Label(new Rect(x, ty + 48f, w, 30f), $"You have {copies} of these", 21, Color.white, TextAnchor.MiddleCenter);
            var equip = EquipAction(askItem);
            if (equip != null && Button(new Rect(x + 40f, by, bw, 62f), "EQUIP", true, true, 24))
            {
                equip();
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
                marketAsk = MarketAsk.None;
            }
            if (Button(new Rect(equip != null ? x + 80f + bw : x + (w - bw) / 2f, by, bw, 62f), "DONE", false, true, 24))
                marketAsk = MarketAsk.None;
            return;
        }
        if (buy)
        {
            CenterWrap(new Rect(x + 60f, ty + 48f, w - 120f, 56f), $"Buy {name} from {askListing?.seller} for {askPrice} Tokens?", 22, Color.white);
            Label(new Rect(x, ty + 106f, w, 28f), $"You have {Mathf.Max(0, Online.Tokens)}", 19, Dim, TextAnchor.MiddleCenter);
            if (copies > 0) Label(new Rect(x, ty + 134f, w, 28f), $"You have {copies} of these already. Buy one more?", 18, Dim, TextAnchor.MiddleCenter);
        }
        else
        {
            int tax = OnlineClient.MarketTax(askPrice, Online.Market?.tax_percent ?? 10);
            CenterWrap(new Rect(x + 60f, ty + 48f, w - 120f, 56f), $"Put {name} up for sale for {askPrice} Tokens?", 22, Color.white);
            Label(new Rect(x, ty + 106f, w, 28f), $"You get {askPrice - tax} Tokens when it is sold ({tax} Tokens of tax).", 19, MoneyGreen, TextAnchor.MiddleCenter);
            FitLabel(new Rect(x + 30f, ty + 134f, w - 60f, 28f), copies > 1 ? $"One of your {copies} goes on the market until it is sold or you cancel the sale."
                     : "It leaves your inventory until it is sold or you cancel the sale.", 18, Dim, TextAnchor.MiddleCenter);
        }
        if (askProblem != null) CenterWrap(new Rect(x + 50f, ty + 164f, w - 100f, 40f), askProblem, 19, Danger);
        bool busy = Online.Busy, can = !busy && (!buy || askListing != null && Online.Tokens >= askPrice);
        if (Button(new Rect(x + 40f, by, bw, 62f), busy ? "Please wait..." : buy ? "BUY" : "PUT UP FOR SALE", true, can, 24)) ConfirmMarketAsk();
        if (Button(new Rect(x + 80f + bw, by, bw, 62f), "CANCEL", false, !busy, 24)) marketAsk = MarketAsk.None;
    }

    void ConfirmMarketAsk()
    {
        askProblem = null;
        if (marketAsk == MarketAsk.Buy)
        {
            var sale = askListing;
            Online.BuyOnMarket(sale.id, (bought, problem) =>
            {
                if (marketAsk != MarketAsk.Buy) return;   // the screen was left (another account)
                if (problem != null)
                {
                    askProblem = problem;
                    return;
                }
                askItem = bought ?? sale.item;
                marketAsk = MarketAsk.Bought;
                marketPick = -1;
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.8f, 1f, false);
            });
        }
        else if (marketAsk == MarketAsk.Sell)
        {
            string item = askItem;
            int price = askPrice;
            Online.SellOnMarket(item, price, problem =>
            {
                if (problem == null && Online.CopiesOf(item) == 0) TakeOffSoldSticker(item);   // (the last one of it)
                if (marketAsk != MarketAsk.Sell) return;
                if (problem != null)
                {
                    askProblem = problem;
                    return;
                }
                marketAsk = MarketAsk.None;
                if (Online.CopiesOf(item) == 0) sellPick = null;   // another one of it stays picked, at the same price
                ShowMarketMessage($"{ItemName(item)} is on the market for {price} Tokens.", false);
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
            });
        }
    }

    // A sticker put up for sale comes off this player's guns: while it is for sale it is not theirs (the same letter on
    // every gun is one sticker), and when the sale is cancelled the inventory's sticker slots can put it back.
    static void TakeOffSoldSticker(string item)
    {
        if (KindOf(item) != StickerKind || !IsStickerLetter(IdOf(item))) return;
        char letter = IdOf(item)[0];
        foreach (var weapon in WeaponData.All)
        {
            if (!WeaponStickers.Allowed(weapon)) continue;
            string letters = WeaponStickers.Chosen(weapon), kept = letters;
            for (int slot = 0; slot < WeaponStickers.Slots; slot++)
                if (WeaponStickers.At(kept, slot) == letter) kept = WeaponStickers.With(kept, slot, '\0');
            if (kept != letters) WeaponStickers.Choose(weapon, kept);
        }
    }

    // What EQUIP does with an item bought: the skin on its gun, the character for both teams, the gloves on; none for
    // a sticker (the inventory's sticker slots take it) or an item this game does not know.
    static Action EquipAction(string item)
    {
        string kind = KindOf(item), id = IdOf(item);
        if (kind == CharacterSkins.ShopId)
        {
            if (!CharacterSkins.IsKnown(id)) return null;
            return () =>
            {
                CharacterSkins.Equip(Team.Terrorists, id);
                CharacterSkins.Equip(Team.Swat, id);
            };
        }
        if (kind == GloveSkins.ShopId) return KnownGlove(id) is GloveSkin gloves ? () => GloveSkins.Equip(gloves) : (Action)null;
        if (kind == WrapKind) return KnownItem(item) ? () => EquipWrap(id) : (Action)null;
        if (SkinOfItem(item, out var weapon) is WeaponSkin skin) return () => WeaponSkins.Equip(weapon, skin);
        return null;
    }

    // A row of a list: the item's picture and name, a second line under it, and a price on the right (or room kept
    // there for a button).
    void DrawMarketRow(Rect row, string item, string under, string right, bool picked, float reserve = 0f)
    {
        float hover = Hover(row);
        if (picked)
        {
            Glow(row, new Color(1f, 0.6f, 0.15f, 0.18f), 10f);
            Round(row, new Color(0.32f, 0.22f, 0.09f, 0.96f), 10f);
            Outline(row, new Color(Gold.r, Gold.g, Gold.b, 0.9f), 10f);
        }
        else
        {
            Round(row, Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 0.9f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), 10f);
            Outline(row, new Color(1f, 1f, 1f, 0.07f + 0.2f * hover), 10f);
        }
        float icon = row.height - 14f, tx = row.x + icon + 24f;
        DrawItemIcon(new Rect(row.x + 10f, row.y + 7f, icon, icon), item);
        float tw = row.xMax - tx - Mathf.Max(reserve, right != null ? 146f : 12f);
        if (under != null)
        {
            FitLabel(new Rect(tx, row.y + 3f, tw, row.height * 0.56f), ItemName(item), 20, Color.white);
            FitLabel(new Rect(tx, row.y + row.height * 0.5f, tw, row.height * 0.46f), under, 16, Dim);
        }
        else FitLines(new Rect(tx, row.y, tw, row.height), ItemName(item), 20, Color.white);   // a long name on two lines
        if (right != null) Text(new Rect(row.xMax - 142f, row.y, 130f, row.height), Loc.T(right), 20, Pumpkin, TextAnchor.MiddleRight);
    }

    // An item's small picture: a skin's colours (or a gun), a character, gloves in their colours, a sticker, or a
    // question mark for an item this game does not know.
    void DrawItemIcon(Rect r, string item)
    {
        if (KindOf(item) == WrapKind) item = WrapOn(WeaponData.Ak47, item);
        string kind = KindOf(item), id = IdOf(item);
        var color = RarityColor(PriceOfItem(item));
        if (kind == CharacterSkins.ShopId) DrawPersonIcon(r, color);
        else if (kind == GloveSkins.ShopId) DrawGloveIcon(r, GloveColor(id, color));
        else if (kind == StickerKind && IsStickerLetter(id)) DrawStickerPicture(r, id[0]);
        else if (SkinOfItem(item, out _) is WeaponSkin skin) SkinChip(r, skin, color);
        else
        {
            Round(r, new Color(1f, 1f, 1f, 0.08f), 8f);
            Text(r, "?", Mathf.RoundToInt(r.height * 0.6f), Dim, TextAnchor.MiddleCenter);
        }
    }

    // An item's big picture: the 3D preview for the skins, characters and gloves this game has, a sticker's picture,
    // else its icon and that this version of the game does not have it. A wrap is shown on one weapon after the other.
    void DrawItemPreview(Rect r, string item)
    {
        if (KindOf(item) == WrapKind) item = WrapOn(WeaponData.All[(int)(Time.unscaledTime / 1.5f) % WeaponData.All.Length], item);
        Round(r, new Color(0f, 0f, 0f, 0.3f), 14f);
        string kind = KindOf(item), id = IdOf(item);
        if (kind == CharacterSkins.ShopId && CharacterSkins.IsKnown(id))
            preview.ShowCharacter(gm.Side == PlayerSide.Swat ? Team.Swat : Team.Terrorists, id);
        else if (kind == GloveSkins.ShopId && KnownGlove(id) is GloveSkin gloves) preview.ShowGlove(gloves);
        else if (SkinOfItem(item, out var weapon) is WeaponSkin skin) preview.Show(weapon, skin);
        else
        {
            preview.Hide();
            float s = Mathf.Min(r.width, r.height) * (kind == StickerKind ? 0.7f : 0.42f);
            var icon = new Rect(r.center.x - s / 2f, r.center.y - s / 2f - (KnownItem(item) ? 0f : 16f), s, s);
            DrawItemIcon(icon, item);
            if (!KnownItem(item)) Label(new Rect(r.x, icon.yMax + 8f, r.width, 28f), "Not in this version of Low Strike", 18, Dim, TextAnchor.MiddleCenter);
            return;
        }
        GUI.DrawTexture(r, preview.Texture, ScaleMode.ScaleToFit);
    }

    /// <summary>Whether this game has the item, to show and to use.</summary>
    static bool KnownItem(string item)
    {
        string kind = KindOf(item), id = IdOf(item);
        if (kind == CharacterSkins.ShopId) return CharacterSkins.IsKnown(id);
        if (kind == GloveSkins.ShopId) return KnownGlove(id) != null;
        if (kind == StickerKind) return IsStickerLetter(id);
        return SkinOfItem(kind == WrapKind ? WrapOn(WeaponData.Ak47, item) : item, out _) != null;
    }

    static bool IsStickerLetter(string id) => id != null && id.Length == 1 && id[0] >= 'A' && id[0] <= 'Z';

    // Wrapped text in the middle of its box (WrapLabel's is on the left); a longer translation gets smaller to fit.
    void CenterWrap(Rect rect, string text, int size, Color color)
    {
        text = Loc.T(text);
        if (!Loc.English) (size, rect.height) = FitWrapped(text, size, rect);
        if (!centeredWraps.TryGetValue(size, out var style))
            centeredWraps[size] = style = new GUIStyle(WrapStyle(size)) { alignment = TextAnchor.UpperCenter };
        GUI.color = color;
        GUI.Label(rect, text, style);
        GUI.color = Color.white;
    }
}

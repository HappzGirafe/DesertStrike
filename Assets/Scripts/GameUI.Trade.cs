using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// TRADE, the MARKET's fourth tab (1.22.11, online-server/trades.py): two players swap items, and Tokens, with each other.
/// The list has the offers (to answer, sent, and the last ended ones) and the picked one's two sides: YOU GIVE and YOU GET.
/// NEW TRADE picks the other player (a friend, or by nickname) and puts the two sides together from both players' items; it
/// is sent as an offer that the other one accepts, declines or answers with another. Nothing is set aside meanwhile, so an
/// offer can stop being possible (the items were sold or traded); it says so. Also opened by TRADE at a friend.
/// </summary>
public partial class GameUI
{
    const int TradePageRows = 7;      // offers on a page of the list
    const int TradeItemRows = 5;      // rows, of two items, on a page of either player's items
    const float TradeRefreshSeconds = 6f;
    const string TradeNickField = "trade-nick", TradeGiveField = "trade-give", TradeGetField = "trade-get";

    // One side of the trade being put together: what is in it, and what its owner has.
    class TradeSide
    {
        public readonly List<ItemCount> Chosen = new List<ItemCount>();
        public readonly List<ItemCount> Has = new List<ItemCount>();
        public int Tokens, Page;

        public int CountOf(string item) => Chosen.Find(s => s.item == item)?.count ?? 0;
        public int CountHad(string item) => Has.Find(s => s.item == item)?.count ?? 0;
        public bool Empty => Chosen.Count == 0 && Tokens == 0;

        public void Clear()
        {
            Chosen.Clear();
            Has.Clear();
            Tokens = Page = 0;
        }

        public void Change(string item, int by)
        {
            var stack = Chosen.Find(s => s.item == item);
            if (stack == null) Chosen.Add(stack = new ItemCount { item = item });
            stack.count += by;
            if (stack.count <= 0) Chosen.Remove(stack);
        }
    }

    readonly TradeSide tradeGive = new TradeSide(), tradeGet = new TradeSide();
    bool tradeMaking;                 // NEW TRADE is open...
    string tradePartner;              // ... with this player (null: still to be picked)
    string tradeNick = "";            // the nickname typed
    int tradeInsteadOf;               // the offer this one answers, or 0
    int tradePick = -1;               // the offer picked in the list
    bool tradeSure;                   // ACCEPT was pressed: once more does it
    int tradeRevision = -1;           // the account's items as the maker last showed them
    float nextTradeRefresh;
    string tradeProblem;              // why there is no list

    /// <summary>TRADE at a friend: the market's TRADE tab, putting a trade with them together.</summary>
    void OpenTrade(string nick)
    {
        OpenMarket(MarketTab.Trade);
        StartTrade(nick, null);
    }

    // Another tab, the screen closed or opened again, another account.
    void ForgetTradeScreen()
    {
        StopMakingTrade();
        tradePick = -1;
        nextTradeRefresh = 0f;
        tradeProblem = null;
    }

    void StopMakingTrade()
    {
        LetGoOfPrice();
        tradeMaking = tradeSure = false;
        tradePartner = null;
        tradeNick = "";
        tradeInsteadOf = 0;
        tradeGive.Clear();
        tradeGet.Clear();
    }

    /// <summary>Starts putting a trade together: with this player (null: to be picked), and with what another offer has.</summary>
    void StartTrade(string nick, TradeOffer like)
    {
        StopMakingTrade();
        marketMessage = null;
        tradeMaking = true;
        if (!string.IsNullOrWhiteSpace(nick)) PickTrader(nick, like, null);
    }

    void PickTrader(string nick, TradeOffer like, Action then)
    {
        tradeNick = nick.Trim();
        marketMessage = null;
        Online.AskTrader(tradeNick, (name, items, problem) =>
        {
            if (!tradeMaking || !marketOpen) return;   // left meanwhile
            if (problem != null)
            {
                ShowMarketMessage(problem, true);
                return;
            }
            LetGoOfPrice();
            tradePartner = name;
            tradeGet.Clear();
            tradeGive.Clear();
            items.RemoveAll(s => s == null || string.IsNullOrEmpty(s.item) || s.count < 1);
            items.Sort((a, b) => string.CompareOrdinal(a.item, b.item));
            tradeGet.Has.AddRange(items);
            KnowOwnItems(true);
            if (like != null)
            {
                tradeInsteadOf = like.mine ? 0 : like.id;
                TakeOver(like.give, tradeGive);
                TakeOver(like.get, tradeGet);
                tradeGive.Tokens = Mathf.Min(like.give_tokens, Mathf.Max(0, Online.Tokens));
                tradeGet.Tokens = like.get_tokens;
            }
            then?.Invoke();
        });
    }

    // What another offer has, as far as it is still there.
    static void TakeOver(List<ItemCount> from, TradeSide side)
    {
        foreach (var stack in from)
        {
            int count = Mathf.Min(stack.count, side.CountHad(stack.item));
            if (count > 0) side.Change(stack.item, count);
        }
    }

    // The account's items as the maker lists them; what was chosen and is gone since comes off.
    void KnowOwnItems(bool now = false)
    {
        if (!now && tradeRevision == Online.MarketRevision) return;
        tradeRevision = Online.MarketRevision;
        tradeGive.Has.Clear();
        foreach (var item in Online.OwnedItems) tradeGive.Has.Add(new ItemCount { item = item, count = Online.CopiesOf(item) });
        foreach (var stack in tradeGive.Chosen.ToArray())
        {
            int over = stack.count - tradeGive.CountHad(stack.item);
            if (over > 0) tradeGive.Change(stack.item, -over);
        }
    }

    // Trades made while nobody looked (GameUI's menus call this): stickers that went away come off the guns, and whoever
    // accepted is named.
    void TellOfTrades()
    {
        if (Online == null) return;
        while (Online.NewTrades.Count > 0)
        {
            var trade = Online.NewTrades.Dequeue();
            TakeOffTraded(trade);
            if (trade.mine) ShowToast($"{trade.nick} accepted your trade", 6f);
        }
    }

    void TakeOffTraded(TradeOffer trade)
    {
        foreach (var stack in trade.give)
            if (Online.CopiesOf(stack.item) == 0) TakeOffSoldSticker(stack.item);
    }

    void KeepTradesFresh()
    {
        if (Time.unscaledTime < nextTradeRefresh) return;
        bool asked = Online.RefreshTrades(problem => tradeProblem = problem);
        nextTradeRefresh = Time.unscaledTime + (asked ? TradeRefreshSeconds : 0.5f);
    }

    string TradeHint() =>
        !tradeMaking ? "Swap items with other players: the trade is made when the other one accepts."
        : tradePartner == null ? "Who do you want to trade with?"
        : "Tap an item to add it, tap it above to take it out. Nothing changes hands until the other one accepts.";

    void DrawMarketTrade(float x, float top, float w)
    {
        preview.Hide();
        KeepTradesFresh();
        if (tradeMaking && tradePartner == null) DrawTradePartners(x, top, w);
        else if (tradeMaking) DrawTradeMaker(x, top, w);
        else DrawTradeList(x, top, w);
    }

    // ----------------------------------------------------------------- the offers

    void DrawTradeList(float x, float top, float w)
    {
        float lx = x + 30f, lw = Mathf.Round((w - 90f) * 0.42f), dx = lx + lw + 30f, dw = x + w - 30f - dx;
        if (Button(new Rect(lx, top, lw, 50f), "NEW TRADE", true, !Online.Busy, 21))
        {
            StartTrade(null, null);
            return;
        }
        var offers = Online.Trades?.offers;
        if (offers == null || offers.Count == 0)
        {
            string text = offers == null ? tradeProblem ?? "Asking the server..." : "No trades yet. Offer another player one of your items for one of theirs.";
            Label(new Rect(x, top + 200f, w, 40f), text, 22, Dim, TextAnchor.MiddleCenter);
            return;
        }
        marketPage = Mathf.Clamp(marketPage, 0, PagesOf(offers.Count, TradePageRows) - 1);
        var picked = offers.Find(o => o.id == tradePick);
        if (picked == null)   // none yet, or gone from the list: the first one that waits for an answer, else the page's first
        {
            picked = offers.Find(o => o.Open && !o.mine) ?? offers[Mathf.Min(marketPage * TradePageRows, offers.Count - 1)];
            tradePick = picked.id;
            tradeSure = false;
        }
        int first = marketPage * TradePageRows, last = Mathf.Min(offers.Count, first + TradePageRows);
        for (int i = first; i < last; i++)
        {
            var offer = offers[i];
            var row = new Rect(lx, top + 58f + (i - first) * 58f, lw, 52f);
            float hover = Hover(row);
            bool on = offer == picked, toAnswer = offer.Open && !offer.mine;
            Round(row, on ? new Color(0.32f, 0.22f, 0.09f, 0.96f) : Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 0.9f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), 10f);
            Outline(row, on ? new Color(Gold.r, Gold.g, Gold.b, 0.9f) : new Color(1f, 1f, 1f, 0.07f + 0.2f * hover), 10f);
            float rw = 150f, tw = lw - rw - 26f;
            FitLabel(new Rect(row.x + 14f, row.y + 3f, tw, 27f), offer.mine ? $"To {offer.nick}" : $"From {offer.nick}", 20, Color.white);
            FitLabel(new Rect(row.x + 14f, row.y + 28f, tw, 21f), $"You give {CountOf(offer.give, offer.give_tokens)}, you get {CountOf(offer.get, offer.get_tokens)}", 15, Dim);
            FitLabel(new Rect(row.xMax - rw - 12f, row.y + 3f, rw, 27f), TradeState(offer), 17, TradeStateColor(offer), TextAnchor.MiddleRight);
            Text(new Rect(row.xMax - rw - 12f, row.y + 28f, rw, 21f), SoldWhen(offer.Open ? offer.at : offer.ended_at), 14, Dim, TextAnchor.MiddleRight);
            if (toAnswer) Round(new Rect(row.x + 3f, row.y + 10f, 4f, row.height - 20f), Gold, 2f);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none) && !on)
            {
                tradePick = offer.id;
                tradeSure = false;
            }
        }
        MarketPager(new Rect(lx, top + 58f, lw, TradePageRows * 58f), top + 58f + TradePageRows * 58f + 2f, offers.Count, TradePageRows);
        DrawTradeOffer(picked, dx, top, dw);
    }

    // "3" things on a side (each copy counts, and the Tokens as one more).
    static int CountOf(List<ItemCount> side, int tokens)
    {
        int count = tokens > 0 ? 1 : 0;
        foreach (var stack in side) count += stack.count;
        return count;
    }

    static string TradeState(TradeOffer offer) => offer.state switch
    {
        "open" => offer.mine ? "waiting" : "your answer?",
        "done" => "traded",
        "declined" => "declined",
        "cancelled" => "taken back",
        _ => "ran out",
    };

    static Color TradeStateColor(TradeOffer offer) =>
        offer.state == "done" ? MoneyGreen : !offer.Open ? Dim : offer.mine ? new Color(1f, 1f, 1f, 0.8f) : Gold;

    void DrawTradeOffer(TradeOffer offer, float x, float top, float w)
    {
        FitLabel(new Rect(x, top, w, 40f), offer.mine ? $"Your offer to {offer.nick}" : $"{offer.nick} offers you a trade", 25, Color.white, TextAnchor.MiddleCenter);
        float half = (w - 20f) / 2f, y = top + 46f;
        DrawTradeStacks(new Rect(x, y, half, 372f), "YOU GIVE", Danger, offer.give, offer.give_tokens);
        DrawTradeStacks(new Rect(x + half + 20f, y, half, 372f), "YOU GET", MoneyGreen, offer.get, offer.get_tokens);
        float by = top + 456f;
        if (!offer.Open)
        {
            Label(new Rect(x, by, w, 50f), offer.state == "done" ? "This trade was made." : "This offer is over.", 20, Dim, TextAnchor.MiddleCenter);
            return;
        }
        int days = Mathf.Max(1, Mathf.CeilToInt((float)(((offer.at + (Online.Trades?.days ?? 7) * 86400.0) - DateTimeOffset.UtcNow.ToUnixTimeSeconds()) / 86400.0)));
        int tax = OnlineClient.MarketTax(offer.get_tokens, Online.Trades?.tax_percent ?? 10);
        string note = offer.lacking == "me" ? "You do not have everything in this offer right now."
                    : offer.lacking == "them" ? $"{offer.nick} does not have everything in this offer right now."
                    : tradeSure ? "Sure? This cannot be undone."
                    : offer.get_tokens > 0 ? $"After the market's tax you get {offer.get_tokens - tax} Tokens."
                    : $"It is open for {days} more day{(days == 1 ? "" : "s")}.";
        FitLabel(new Rect(x, top + 420f, w, 30f), note, 18, offer.lacking.Length > 0 || tradeSure ? Danger : Dim, TextAnchor.MiddleCenter);
        bool free = !Online.Busy;
        if (offer.mine)
        {
            if (Button(new Rect(x + w / 2f - 160f, by, 320f, 56f), "TAKE IT BACK", false, free, 21)) EndTrade(offer);
            return;
        }
        float bw = (w - 24f) / 3f;
        if (Button(new Rect(x, by, bw, 56f), tradeSure ? "YES, TRADE" : "ACCEPT", true, free && offer.lacking.Length == 0, 21))
        {
            if (tradeSure) AcceptTrade(offer);
            else tradeSure = true;
        }
        if (Button(new Rect(x + bw + 12f, by, bw, 56f), "OTHER OFFER", false, free, 19)) StartTrade(offer.nick, offer);
        else if (Button(new Rect(x + 2f * (bw + 12f), by, bw, 56f), "DECLINE", false, free, 19)) EndTrade(offer);
    }

    // One side of an offer: its items under each other, then its Tokens.
    void DrawTradeStacks(Rect box, string title, Color color, List<ItemCount> stacks, int tokens)
    {
        Round(box, new Color(0f, 0f, 0f, 0.3f), 12f);
        Label(new Rect(box.x, box.y + 4f, box.width, 28f), title, 18, color, TextAnchor.MiddleCenter);
        float y = box.y + 36f;
        const float row = 37f;
        foreach (var stack in stacks)
        {
            DrawItemIcon(new Rect(box.x + 12f, y + 2f, 32f, 32f), stack.item);
            FitLabel(new Rect(box.x + 54f, y, box.width - 66f - (stack.count > 1 ? 42f : 0f), row), ItemName(stack.item), 17, Color.white);
            if (stack.count > 1) Text(new Rect(box.xMax - 54f, y, 42f, row), "x" + stack.count, 17, Gold, TextAnchor.MiddleRight);
            y += row;
        }
        if (tokens > 0) Label(new Rect(box.x + 14f, y, box.width - 26f, row), $"{tokens} Tokens", 20, Pumpkin);
        else if (stacks.Count == 0) Label(new Rect(box.x, box.y + 150f, box.width, 34f), "Nothing", 20, Dim, TextAnchor.MiddleCenter);
    }

    void AcceptTrade(TradeOffer offer)
    {
        marketMessage = null;
        Online.AcceptTrade(offer.id, problem =>
        {
            tradeSure = false;
            if (problem != null)
            {
                ShowMarketMessage(problem, true);
                return;
            }
            ShowMarketMessage($"You traded with {offer.nick}. What you got is in your inventory.", false);
            SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.8f, 1f, false);
        });
    }

    // Declines an offer, or takes the account's own back.
    void EndTrade(TradeOffer offer)
    {
        marketMessage = null;
        tradeSure = false;
        Online.DeclineTrade(offer.id, problem =>
        {
            if (problem != null) ShowMarketMessage(problem, true);
            else ShowMarketMessage(offer.mine ? "Your offer is taken back." : $"You declined {offer.nick}'s offer.", false);
        });
    }

    // ----------------------------------------------------------------- NEW TRADE: with whom

    void DrawTradePartners(float x, float top, float w)
    {
        Online.WantFriends = true;
        float cw = Mathf.Min(900f, w - 60f), cx = x + (w - cw) / 2f;
        var e = Event.current;
        bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                     && GUI.GetNameOfFocusedControl() == TradeNickField;
        if (enter) e.Use();
        tradeNick = TextInput(new Rect(cx, top + 6f, cw - 220f, 52f), TradeNickField, tradeNick, 16);
        if (tradeNick.Length == 0 && !KeyboardOpenFor(TradeNickField))
            Label(new Rect(cx + 12f, top + 6f, cw - 240f, 52f), "player's nickname", 18, new Color(1f, 1f, 1f, 0.3f));
        bool named = tradeNick.Trim().Length > 0;
        if ((Button(new Rect(cx + cw - 200f, top + 6f, 200f, 52f), Online.Busy ? "Please wait..." : "NEXT", true, named && !Online.Busy, 21) || enter
             || KeyboardDone(TradeNickField)) && named && !Online.Busy)
        {
            PickTrader(tradeNick, null, null);
            return;
        }
        var friends = Online.Friends;
        Label(new Rect(cx, top + 76f, cw, 32f), $"Your friends ({friends.Count})", 20, Gold);
        if (friends.Count == 0) Label(new Rect(cx, top + 112f, cw, 30f), "No friends yet: find players by their nickname above.", 18, Dim);
        const int perPage = 12;
        marketPage = Mathf.Clamp(marketPage, 0, PagesOf(friends.Count, perPage) - 1);
        float fw = (cw - 20f) / 2f;
        for (int i = marketPage * perPage; i < Mathf.Min(friends.Count, (marketPage + 1) * perPage); i++)
        {
            var friend = friends[i];
            int cell = i - marketPage * perPage;
            var row = new Rect(cx + cell % 2 * (fw + 20f), top + 112f + cell / 2 * 56f, fw, 50f);
            if (Button(row, "", false, !Online.Busy)) PickTrader(friend.nick, null, null);
            Fill(new Rect(row.x + 16f, row.y + 18f, 14f, 14f), StatusColor(friend.status));
            FitLabel(new Rect(row.x + 44f, row.y, fw - 170f, row.height), friend.nick, 20, Color.white);
            Label(new Rect(row.xMax - 126f, row.y, 112f, row.height), StatusText(friend.status), 16, StatusColor(friend.status), TextAnchor.MiddleRight);
        }
        MarketPager(new Rect(cx, top + 112f, cw, 336f), top + 456f, friends.Count, perPage);
    }

    // ----------------------------------------------------------------- NEW TRADE: what for what

    void DrawTradeMaker(float x, float top, float w)
    {
        KnowOwnItems();
        float half = (w - 90f) / 2f;
        FitLabel(new Rect(x + 30f, top - 2f, w - 300f, 36f), $"Trade with {tradePartner}", 24, Color.white);
        if (Button(new Rect(x + w - 260f, top - 4f, 230f, 40f), "ANOTHER PLAYER", false, !Online.Busy, 17))
        {
            StartTrade(null, null);
            return;
        }
        DrawTradeSide(new Rect(x + 30f, top + 42f, half, 472f), tradeGive, tradeGet, "YOU GIVE", Danger, TradeGiveField);
        DrawTradeSide(new Rect(x + 60f + half, top + 42f, half, 472f), tradeGet, tradeGive, "YOU GET", MoneyGreen, TradeGetField);
        bool enough = tradeGive.Tokens <= Mathf.Max(0, Online.Tokens);
        // Beside BACK (DrawMarket): asking for nothing makes it a present.
        if (Button(new Rect(x + w - 330f, top + 560f, 300f, 56f), Online.Busy ? "Please wait..." : tradeGet.Empty && !tradeGive.Empty ? "SEND AS A PRESENT" : "SEND THE OFFER",
                   true, !tradeGive.Empty && enough && !Online.Busy, 20))
            SendTrade();
        if (marketMessage == null)
        {
            string note = !enough ? "Not enough Tokens."
                        : tradeGive.Empty ? "Put something of yours in the offer too."
                        : tradeGive.Tokens > 0 ? $"{tradePartner} gets {AfterTax(tradeGive.Tokens)} Tokens after the market's tax."
                        : tradeGet.Tokens > 0 ? $"You get {AfterTax(tradeGet.Tokens)} Tokens after the market's tax." : null;
            if (note != null) FitLabel(new Rect(x + 30f, top + 518f, w - 60f, 34f), note, 18, enough ? Dim : Danger, TextAnchor.MiddleCenter);
        }
    }

    int AfterTax(int tokens) => tokens - OnlineClient.MarketTax(tokens, Online.Trades?.tax_percent ?? 10);

    // One side: what is in it (a tap takes one out), its Tokens, and its owner's items (a tap adds one).
    void DrawTradeSide(Rect r, TradeSide side, TradeSide other, string title, Color color, string field)
    {
        int maxKinds = Online.Trades?.max_kinds ?? 8, maxCount = Online.Trades?.max_count ?? 20, maxTokens = Online.Trades?.max_tokens ?? 100000;
        var box = new Rect(r.x, r.y, r.width, 148f);
        Round(box, new Color(0f, 0f, 0f, 0.32f), 12f);
        Outline(box, new Color(color.r, color.g, color.b, 0.35f), 12f);
        Label(new Rect(box.x + 14f, box.y + 3f, 200f, 28f), title, 18, color);

        float gap = 8f, s = Mathf.Min(60f, (box.width - 24f - gap * (maxKinds - 1)) / maxKinds);
        for (int i = 0; i < maxKinds; i++)
        {
            var slot = new Rect(box.x + 12f + i * (s + gap), box.y + 32f, s, s);
            if (i >= side.Chosen.Count)
            {
                Outline(slot, new Color(1f, 1f, 1f, 0.12f), 8f);
                continue;
            }
            var stack = side.Chosen[i];
            float hover = Hover(slot);
            Round(slot, new Color(1f, 1f, 1f, 0.08f + 0.12f * hover), 8f);
            DrawItemIcon(new Rect(slot.x + 5f, slot.y + 5f, s - 10f, s - 10f), stack.item);
            if (stack.count > 1)
            {
                var badge = new Rect(slot.xMax - 34f, slot.yMax - 20f, 34f, 20f);
                Round(badge, new Color(0f, 0f, 0f, 0.75f), 9f);
                Text(badge, "x" + stack.count, 14, Gold, TextAnchor.MiddleCenter);
            }
            if (hover > 0.3f) FitLabel(new Rect(box.x + 130f, box.y + 3f, box.width - 142f, 28f), ItemName(stack.item), 16, Color.white, TextAnchor.MiddleRight);
            if (GUI.Button(slot, GUIContent.none, GUIStyle.none) && !Online.Busy)
            {
                side.Change(stack.item, -1);
                marketMessage = null;
                return;
            }
        }

        // Tokens, on one side only: typing some here empties the other side's.
        float ty = box.y + 100f;
        Label(new Rect(box.x + 14f, ty, 110f, 40f), "Tokens", 19, Pumpkin);
        var minus = new Rect(box.x + 130f, ty, 46f, 40f);
        var plus = new Rect(box.xMax - 58f, ty, 46f, 40f);
        var input = new Rect(minus.xMax + 8f, ty, plus.x - minus.xMax - 16f, 40f);
        string typed = TextInput(input, field, side.Tokens.ToString(), 6, numbers: true);
        typed = new string(Array.FindAll(typed.ToCharArray(), char.IsDigit));
        int tokens = int.TryParse(typed, out int value) ? Mathf.Min(value, maxTokens) : 0;
        if (Button(minus, "-", false, side.Tokens > 0 && !Online.Busy, 24)) tokens = Mathf.Max(0, side.Tokens - PriceStep(side.Tokens - 1));
        if (Button(plus, "+", false, side.Tokens < maxTokens && !Online.Busy, 24)) tokens = Mathf.Min(maxTokens, side.Tokens + PriceStep(side.Tokens));
        if (tokens != side.Tokens)
        {
            side.Tokens = tokens;
            if (tokens > 0) other.Tokens = 0;
            if (keyboardField == field) keyboardText = tokens.ToString();   // the phone's keyboard keeps its own copy
            marketMessage = null;
        }

        // The owner's items.
        float ly = box.yMax + 10f, cw = (r.width - 10f) / 2f;
        const float row = 52f;
        if (side.Has.Count == 0)
            Label(new Rect(r.x, ly + 90f, r.width, 34f), side == tradeGive ? "You have no items to trade yet." : $"{tradePartner} has no items to trade.", 19, Dim, TextAnchor.MiddleCenter);
        int perPage = TradeItemRows * 2;
        side.Page = Mathf.Clamp(side.Page, 0, PagesOf(side.Has.Count, perPage) - 1);
        for (int i = side.Page * perPage; i < Mathf.Min(side.Has.Count, (side.Page + 1) * perPage); i++)
        {
            var stack = side.Has[i];
            int cell = i - side.Page * perPage, inIt = side.CountOf(stack.item), left = stack.count - inIt;
            var rect = new Rect(r.x + cell % 2 * (cw + 10f), ly + cell / 2 * row, cw, row - 6f);
            bool can = left > 0 && inIt < maxCount && (inIt > 0 || side.Chosen.Count < maxKinds) && !Online.Busy;
            float hover = can ? Hover(rect) : 0f;
            Round(rect, Color.Lerp(new Color(0.12f, 0.13f, 0.15f, can ? 0.9f : 0.5f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), 9f);
            if (inIt > 0) Outline(rect, new Color(color.r, color.g, color.b, 0.6f), 9f);
            DrawItemIcon(new Rect(rect.x + 6f, rect.y + 5f, 36f, 36f), stack.item);
            FitLabel(new Rect(rect.x + 50f, rect.y, cw - 56f - (stack.count > 1 ? 40f : 0f), rect.height), ItemName(stack.item), 16, left > 0 ? Color.white : Dim);
            if (stack.count > 1) Text(new Rect(rect.xMax - 46f, rect.y, 38f, rect.height), "x" + left, 16, left > 0 ? Gold : Dim, TextAnchor.MiddleRight);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none) && can)
            {
                side.Change(stack.item, 1);
                marketMessage = null;
            }
        }
        // Its pages: MarketPager turns marketPage, so each side lends it its own.
        int keep = marketPage;
        marketPage = side.Page;
        MarketPager(new Rect(r.x, ly, r.width, TradeItemRows * row), ly + TradeItemRows * row, side.Has.Count, perPage);
        side.Page = marketPage;
        marketPage = keep;
    }

    void SendTrade()
    {
        LetGoOfPrice();
        marketMessage = null;
        string nick = tradePartner;
        Online.OfferTrade(nick, tradeGive.Chosen, tradeGet.Chosen, tradeGive.Tokens, tradeGet.Tokens, tradeInsteadOf, (id, problem) =>
        {
            if (problem != null)
            {
                ShowMarketMessage(problem, true);
                return;
            }
            StopMakingTrade();
            tradePick = id;
            marketPage = 0;
            ShowMarketMessage($"Your offer is sent to {nick}.", false);
            SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
        });
    }

    /// <summary>
    /// -ds-market trade [nickname] [what] (tests, once the market is known): "Ben" opens a trade with them; what goes in is
    /// "ak47/Riptide*2,sticker/A;knife/Kukri;100;0" (give; get; Tokens given; Tokens got), with ";send" it is sent. "first":
    /// the first offer that waits for an answer, with "sure", "accept", "decline" or "other"; "back" takes one's own back.
    /// </summary>
    void ApplyTestTrade(string nick, string what)
    {
        if (nick == "first")
        {
            gm.StartCoroutine(TestFirstTrade(what));
            return;
        }
        StartTrade(null, null);
        if (nick == "-") return;
        PickTrader(nick, null, () =>
        {
            var parts = (what ?? "").Split(';');
            for (int side = 0; side < 2 && side < parts.Length; side++)
                foreach (string text in parts[side].Split(','))
                {
                    var stack = text.Split('*');
                    if (stack[0].Length > 0)
                        (side == 0 ? tradeGive : tradeGet).Change(stack[0], stack.Length > 1 ? int.Parse(stack[1], CultureInfo.InvariantCulture) : 1);
                }
            if (parts.Length > 2) int.TryParse(parts[2], out tradeGive.Tokens);
            if (parts.Length > 3) int.TryParse(parts[3], out tradeGet.Tokens);
            if (parts[parts.Length - 1] == "send") SendTrade();
        });
    }

    System.Collections.IEnumerator TestFirstTrade(string what)
    {
        for (bool asked = false; !asked;)   // not while the game itself asks for them
        {
            yield return new WaitForSecondsRealtime(0.5f);
            asked = Online.RefreshTrades(problem =>
            {
                var offer = Online.Trades?.offers.Find(o => o.Open && o.mine == (what == "back"));
                Debug.Log($"[Trade] first offer: {(offer == null ? "none " + problem : JsonUtility.ToJson(offer))}");
                if (offer == null) return;
                tradePick = offer.id;
                if (what == "sure") tradeSure = true;
                else if (what == "accept") AcceptTrade(offer);
                else if (what == "decline" || what == "back") EndTrade(offer);
                else if (what == "other") StartTrade(offer.nick, offer);
            });
        }
    }
}

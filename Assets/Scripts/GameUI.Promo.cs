using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Promo codes (1.22.19, online-server/promo.py). PROMO CODE in the main menu: the player types a code that an admin made
/// ("merryxmas") and gets what is on it, Tokens, an item or a wrap, once. The admin panel's PROMO CODES page: an admin types a
/// new code, picks what it gives (Tokens; a skin: one item; or a wrap: a look for all weapons) and how many players can use it;
/// under that are all the codes, with how often each was used, and REMOVE, which ends one. The server checks all of it.
/// </summary>
public partial class GameUI
{
    /// <summary>A wrap: one look on every weapon at once, the knife too ("wrap/Neon Cyan").</summary>
    const string WrapKind = "wrap";

    // Its skin for one weapon, as an item of its own ("awp/Neon Cyan").
    static string WrapOn(WeaponData weapon, string wrap) => weapon.Id + "/" + IdOf(wrap);

    static void EquipWrap(string look)
    {
        foreach (var weapon in WeaponData.All)
            if (WeaponSkins.For(weapon).Find(s => s.Id == look) is WeaponSkin skin) WeaponSkins.Equip(weapon, skin);
    }

    // ----------------------------------------------------------------- PROMO CODE, for every player

    const string PromoField = "promo-code";
    const int MaxPromoText = 24;   // a code has at most 20 letters; spaces typed between them do not count

    bool promoOpen, promoFocus;
    string promoText = "", promoProblem;
    CaseWin promoWin;              // what the code gave; null while one is typed

    void OpenPromo()
    {
        promoOpen = promoFocus = true;
        promoText = "";
        promoProblem = null;
        promoWin = null;
    }

    void ClosePromo()
    {
        promoOpen = false;
        promoWin = null;
        LetGoOfPromoFields();
        preview.Hide();
    }

    // The code box stops being typed in (the window closes, or a code was used).
    void LetGoOfPromoFields()
    {
        if (keyboardField != null && keyboardField.StartsWith("promo-")) keyboardField = null;
        if (GUI.GetNameOfFocusedControl().StartsWith("promo-")) GUIUtility.keyboardControl = 0;
    }

    void UsePromo()
    {
        promoProblem = null;
        if (promoText.Trim().Length == 0)
        {
            promoProblem = "Type the code first.";
            return;
        }
        Online.UsePromoCode(promoText, (win, problem) =>
        {
            promoProblem = problem;
            if (problem != null) return;
            promoWin = win;
            promoText = "";
            LetGoOfPromoFields();
            SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.8f, 1f, false);
        });
    }

    void DrawPromo()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            e.Use();
            ClosePromo();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.5f));
        bool online = Accounts.IsOnline, won = online && promoWin != null;
        float w = Mathf.Min(860f, width - 40f), h = won ? 640f : 500f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h), 22f);
        Label(new Rect(x, y + 20f, w, 56f), won ? "YOU GET" : "PROMO CODE", 44, Gold, TextAnchor.MiddleCenter);
        if (won)
        {
            DrawPromoWin(x, y, w, h);
            return;
        }
        preview.Hide();
        float fw = Mathf.Min(560f, w - 80f), fx = x + (w - fw) / 2f;
        CenterWrap(new Rect(x + 60f, y + 84f, w - 120f, 56f), "Type a promo code and get what is on it: Tokens, a skin or a wrap. Each code works once for you.", 20, Dim);
        if (!online)
        {
            Label(new Rect(x, y + 190f, w, 40f), "Log in online to use a promo code.", 24, Color.white, TextAnchor.MiddleCenter);
            if (Button(new Rect(x + w / 2f - 160f, y + 256f, 320f, 62f), "LOG IN / SIGN UP", true, true, 22))
                OpenAccount("Log in online to use a promo code", online: true);
        }
        else
        {
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (enter) e.Use();
            var field = new Rect(fx, y + 164f, fw, 60f);
            string before = promoText;
            promoText = TextInput(field, PromoField, promoText, MaxPromoText);
            if (promoText != before) promoProblem = null;   // that was about another code
            if (promoText.Length == 0 && !KeyboardOpenFor(PromoField))
                Label(new Rect(field.x + 12f, field.y, fw - 24f, field.height), "the code", 22, new Color(1f, 1f, 1f, 0.3f));
            if (promoFocus && e.type == EventType.Repaint)   // typed at once, without a click into the box
            {
                promoFocus = false;
                if (!OnPhone) GUI.FocusControl(PromoField);
            }
            bool busy = Online.Busy;
            if ((Button(new Rect(fx, y + 238f, fw, 64f), busy ? "Please wait..." : "GET IT", true, !busy, 28) || enter || KeyboardDone(PromoField)) && !busy) UsePromo();
            if (promoProblem != null) CenterWrap(new Rect(x + 50f, y + 322f, w - 100f, 60f), promoProblem, 22, Danger);
        }
        if (Button(new Rect(x + w / 2f - 150f, y + h - 84f, 300f, 58f), "BACK")) ClosePromo();
    }

    // What the code gave: the item as the market shows one bought (EQUIP puts it on at once), or a coin for Tokens.
    void DrawPromoWin(float x, float y, float w, float h)
    {
        string item = promoWin.Item;
        var view = new Rect(x + (w - 560f) / 2f, y + 84f, 560f, 334f);
        bool tokens = KindOf(item) == TokensKind;
        if (tokens)
        {
            preview.Hide();
            Round(view, new Color(0f, 0f, 0f, 0.3f), 14f);
            var coin = new Rect(view.center.x - 80f, view.center.y - 80f, 160f, 160f);
            Glow(coin, new Color(Pumpkin.r, Pumpkin.g, Pumpkin.b, 0.35f), 40f);
            DrawTokenIcon(coin, Pumpkin);
        }
        else DrawItemPreview(view, item);
        FitLabel(new Rect(x + 30f, view.yMax + 14f, w - 60f, 44f), tokens ? $"+{promoWin.Prize} Tokens" : ItemName(item), 34, tokens ? Pumpkin : Gold, TextAnchor.MiddleCenter);
        int copies = tokens ? 0 : Online.CopiesOf(item);
        if (tokens) Label(new Rect(x, view.yMax + 62f, w, 32f), $"Tokens: {Online.Tokens}", 22, Color.white, TextAnchor.MiddleCenter);
        else if (KindOf(item) == WrapKind) Label(new Rect(x, view.yMax + 62f, w, 32f), "for all weapons", 22, Color.white, TextAnchor.MiddleCenter);
        else if (copies > 1) Label(new Rect(x, view.yMax + 62f, w, 32f), $"You have {copies} of these", 22, Color.white, TextAnchor.MiddleCenter);

        var equip = tokens ? null : EquipAction(item);
        int buttons = equip != null ? 3 : 2;
        float bw = Mathf.Min(250f, (w - 60f - 16f * (buttons - 1)) / buttons), bx = x + (w - bw * buttons - 16f * (buttons - 1)) / 2f, by = y + h - 86f;
        if (equip != null)
        {
            if (Button(new Rect(bx, by, bw, 60f), "EQUIP", true, true, 24))
            {
                equip();
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
                ClosePromo();
                return;
            }
            bx += bw + 16f;
        }
        if (Button(new Rect(bx, by, bw, 60f), "ANOTHER CODE", false, true, 21)) OpenPromo();
        if (Button(new Rect(bx + bw + 16f, by, bw, 60f), "DONE", false, true, 24)) ClosePromo();
    }

    // ----------------------------------------------------------------- the admin panel's PROMO CODES page

    static readonly string[] AdminPages = { "PLAYERS", "PROMO CODES" };
    static readonly string[] PromoGives = { "TOKENS", "SKIN", "WRAP" };
    static readonly int[] PromoAmounts = { 50, 100, 200, 500, 1000 }, PromoPlayers = { 0, 1, 10, 50, 100 };   // 0: everyone
    static readonly string[] PromoAmountTexts = { "50", "100", "200", "500", "1000" }, PromoPlayerTexts = { "Everyone", "1", "10", "50", "100" };
    const string NewPromoField = "promo-new", PromoAmountField = "promo-amount", PromoPlayersField = "promo-players", PromoSearchField = "promo-search";
    const float PromoRefreshSeconds = 20f;   // how often the codes are asked for again while the page is open

    int adminPage;                           // AdminPages
    // The new code: what is typed, what it gives (PromoGives: the Tokens typed, or the item or wrap picked) and for how many players.
    string newPromo = "", newPromoAmount = "200", newPromoPlayers = "", newPromoItem;
    int newPromoGives;
    // The items or wraps to pick from; for the items a filter (MarketKinds) and a part of the name; the page.
    int newPromoFilter, newPromoPage;
    string newPromoSearch = "", promoItemsFor;
    PromoCodes promoItemsOf;
    readonly List<string> promoItems = new List<string>();
    int promoListPage, removePromo;          // the list's page, and the code whose REMOVE was clicked once
    string promoListProblem;                 // why the codes are not known
    float nextPromoRefresh;
    string[] testPromo;                      // see OpenTestPromo

    void ShowAdminPage(int page)
    {
        adminPage = page;
        adminMessage = null;
        removePromo = 0;
        nextPromoRefresh = 0f;   // asks at once
        keyboardField = null;
        GUIUtility.keyboardControl = 0;   // another page's box must not go on being typed in
    }

    void DrawAdminCodes(float x, float y, float w, float bottom)
    {
        if (Time.unscaledTime >= nextPromoRefresh && !Online.Busy)
        {
            nextPromoRefresh = Time.unscaledTime + PromoRefreshSeconds;
            Online.RefreshPromoCodes(problem => promoListProblem = problem);
        }
        var promo = Online.PromoCodes;
        if (promo == null)
        {
            Label(new Rect(x, y + 20f, w, 40f), promoListProblem ?? "Asking the server...", 22, promoListProblem != null ? Danger : Dim);
            return;
        }
        MakePromoItems(promo);
        if (testPromo != null) ApplyTestPromo(promo);

        // The new code: what players type, and whether it gives Tokens, a skin or a wrap.
        Label(new Rect(x, y, w, 32f), "New promo code", 24, Gold);
        y += 38f;
        float left = Mathf.Round(w * 0.46f);
        newPromo = TextInput(new Rect(x, y, left, 48f), NewPromoField, newPromo, MaxPromoText);
        if (newPromo.Length == 0 && !KeyboardOpenFor(NewPromoField))
            FitLabel(new Rect(x + 12f, y, left - 24f, 48f), "the code, for example merryxmas", 19, new Color(1f, 1f, 1f, 0.3f));
        int gives = Segmented(new Rect(x + left + 12f, y, w - left - 12f, 48f), PromoGives, newPromoGives, size: 19);
        if (gives >= 0 && gives != newPromoGives) PickPromoGives(gives, promo);
        y += 58f;
        if (newPromoGives == 0) y = DrawPromoNumber(x, y, w, null, PromoAmountField, ref newPromoAmount, PromoAmounts, PromoAmountTexts, null);
        else y = DrawPromoItems(x, y, w);
        y = DrawPromoNumber(x, y, w, "How many players can use it", PromoPlayersField, ref newPromoPlayers, PromoPlayers, PromoPlayerTexts, "everyone");

        // What it will do, in words, and the button that makes it.
        string code = string.Concat(newPromo.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)), item = NewPromoItem(promo);
        int players = NumberIn(newPromoPlayers);
        string gift = item == null ? null : PromoGift(item);
        string says = code.Length == 0 ? "Type the code players will use, for example merryxmas."
                    : item == null ? newPromoGives == 0 ? $"Type how many Tokens it gives: 1 to {promo.max_tokens}." : "Pick what it gives."
                    : players == 0 ? $"Everyone who types {code} gets {gift}, once."
                    : players == 1 ? $"The first player who types {code} gets {gift}."
                    : $"The first {players} players who type {code} get {gift}, each once.";
        FitLines(new Rect(x, y, w - 262f, 54f), says, 19, code.Length > 0 && item != null ? Color.white : Dim);
        if (Button(new Rect(x + w - 246f, y + 2f, 246f, 50f), "MAKE THE CODE", true, code.Length > 0 && item != null && !Online.Busy, 21)) MakePromo(code, item, players);
        y += 66f;

        // The codes there are, the newest first.
        int rows = Mathf.Max(1, Mathf.FloorToInt((bottom - y - 38f) / 54f)), pages = PagesOf(promo.codes.Count, rows);
        promoListPage = Mathf.Clamp(promoListPage, 0, pages - 1);
        Label(new Rect(x, y, w - 200f, 32f), $"Promo codes ({promo.codes.Count})", 24, Gold);
        PromoPager(x + w, y - 3f, pages, ref promoListPage);
        y += 38f;
        if (promo.codes.Count == 0) Label(new Rect(x, y, w, 40f), "No promo codes yet.", 19, Dim);
        for (int i = promoListPage * rows; i < Mathf.Min(promo.codes.Count, (promoListPage + 1) * rows); i++, y += 54f) DrawPromoRow(new Rect(x, y, w, 50f), promo.codes[i]);
    }

    // A box for a number (empty: 0) with usual ones beside it, and what it is for in front.
    float DrawPromoNumber(float x, float y, float w, string title, string field, ref string text, int[] usual, string[] usualTexts, string whenEmpty)
    {
        float tw = title != null ? Mathf.Round(w * 0.3f) : 0f;
        if (title != null) FitLabel(new Rect(x, y, tw - 10f, 46f), title, 19, Color.white);
        var box = new Rect(x + tw, y, 130f, 46f);
        string typed = TextInput(box, field, text, 7, numbers: true);
        text = new string(Array.FindAll(typed.ToCharArray(), char.IsDigit));
        if (text.Length == 0 && whenEmpty != null && !KeyboardOpenFor(field)) FitLabel(new Rect(box.x + 12f, y, box.width - 20f, 46f), whenEmpty, 19, new Color(1f, 1f, 1f, 0.3f));
        int picked = Segmented(new Rect(box.xMax + 12f, y, x + w - box.xMax - 12f, 46f), usualTexts, Array.IndexOf(usual, NumberIn(text)), size: 19);
        if (picked >= 0)
        {
            text = usual[picked] == 0 ? "" : usual[picked].ToString();
            if (keyboardField == field) keyboardText = text;   // the phone's keyboard keeps its own copy of what it edits
        }
        return y + 58f;
    }

    static int NumberIn(string text) => int.TryParse(text, out int number) ? number : 0;

    // The items: a filter (their kinds), a part of the name, and three rows to pick one from. Or the wraps: all of them at once.
    float DrawPromoItems(float x, float y, float w)
    {
        bool wraps = newPromoGives == 2;
        int columns = w > 800f ? 3 : 2, rows = wraps ? PagesOf(promoItems.Count, columns) : 3, perPage = columns * rows, pages = PagesOf(promoItems.Count, perPage);
        newPromoPage = Mathf.Clamp(newPromoPage, 0, pages - 1);
        if (wraps)
        {
            Label(new Rect(x, y, w, 32f), "One look for all weapons at once, the knife too", 19, Color.white);
            y += 38f;
        }
        else
        {
            int filter = Segmented(new Rect(x, y, w, 42f), MarketKinds, newPromoFilter, size: 17);
            if (filter >= 0)
            {
                newPromoFilter = filter;
                newPromoPage = 0;
            }
            y += 50f;
            string before = newPromoSearch;
            var search = new Rect(x, y, Mathf.Round(w * 0.46f), 42f);
            newPromoSearch = TextInput(search, PromoSearchField, newPromoSearch, 20);
            if (newPromoSearch != before) newPromoPage = 0;
            if (newPromoSearch.Length == 0 && !KeyboardOpenFor(PromoSearchField))
                FitLabel(new Rect(search.x + 12f, y, search.width - 24f, 42f), "part of its name", 18, new Color(1f, 1f, 1f, 0.3f));
            PromoPager(x + w, y + 2f, pages, ref newPromoPage);
            y += 50f;
            if (promoItems.Count == 0) Label(new Rect(x, y + 50f, w, 34f), "No item has that in its name.", 20, Dim, TextAnchor.MiddleCenter);
        }
        float cw = (w - 8f * (columns - 1)) / columns;
        for (int i = newPromoPage * perPage; i < Mathf.Min(promoItems.Count, (newPromoPage + 1) * perPage); i++)
        {
            int cell = i - newPromoPage * perPage;
            var box = new Rect(x + cell % columns * (cw + 8f), y + cell / columns * 49f, cw, 44f);
            DrawMarketRow(box, promoItems[i], null, null, promoItems[i] == newPromoItem);
            if (GUI.Button(box, GUIContent.none, GUIStyle.none)) newPromoItem = promoItems[i];
        }
        return y + rows * 49f + 6f;
    }

    // "‹ 2 / 5 ›", its right end at `right`; nothing when there is one page only.
    void PromoPager(float right, float y, int pages, ref int page)
    {
        if (pages <= 1) return;
        if (ArrowButton(new Rect(right - 180f, y, 38f, 38f), "prev", page > 0)) page--;
        Text(new Rect(right - 140f, y, 100f, 38f), $"{page + 1} / {pages}", 19, Dim, TextAnchor.MiddleCenter);
        if (ArrowButton(new Rect(right - 38f, y, 38f, 38f), "next", page < pages - 1)) page++;
    }

    void PickPromoGives(int gives, PromoCodes promo)
    {
        newPromoGives = gives;
        newPromoItem = null;
        newPromoFilter = newPromoPage = 0;
        newPromoSearch = "";
        if (keyboardField == PromoSearchField || keyboardField == PromoAmountField) keyboardField = null;
        MakePromoItems(promo);
    }

    // What can be picked: with SKIN the items of the kind picked with that part of a name; with WRAP the wraps.
    void MakePromoItems(PromoCodes promo)
    {
        string part = newPromoSearch.Trim(), made = $"{newPromoGives}|{newPromoFilter}|{part}";
        if (promoItemsOf == promo && promoItemsFor == made) return;
        promoItemsOf = promo;
        promoItemsFor = made;
        promoItems.Clear();
        if (newPromoGives == 2) promoItems.AddRange(promo.wraps);
        else
            foreach (var item in promo.items)
                if ((newPromoFilter == 0 || MarketKindOf(item) == newPromoFilter)
                    && (part.Length == 0 || ItemName(item).IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)) promoItems.Add(item);
    }

    // What the new code gives, as the server names it ("tokens/200", "awp/Neon Cyan", "wrap/Gold"); null while that is not settled.
    string NewPromoItem(PromoCodes promo)
    {
        if (newPromoGives != 0) return newPromoItem;
        int amount = NumberIn(newPromoAmount);
        return amount >= 1 && amount <= promo.max_tokens ? $"{TokensKind}/{amount}" : null;
    }

    /// <summary>What a code gives, in words: "200 Tokens", "AWP | Neon Cyan", "Gold wrap for all weapons".</summary>
    static string PromoGift(string item) =>
        KindOf(item) == TokensKind ? $"{IdOf(item)} Tokens" : KindOf(item) == WrapKind ? $"{IdOf(item)} wrap for all weapons" : ItemName(item);

    void MakePromo(string code, string gives, int players)
    {
        removePromo = 0;
        Online.AdminMakePromo(code, gives, players, problem =>
        {
            AdminSay(problem ?? $"{code} works now: players type it under PROMO CODE in the main menu.", problem != null);
            if (problem != null) return;
            newPromo = "";
            promoListPage = 0;
            LetGoOfPromoFields();
        });
    }

    // A code: what players type and who made it, what it gives, how often it was used, and REMOVE (which asks once more).
    void DrawPromoRow(Rect row, PromoCode code)
    {
        bool over = code.most > 0 && code.used >= code.most, sure = removePromo == code.id;
        Round(row, new Color(1f, 1f, 1f, 0.06f), 10f);
        var icon = new Rect(row.x + 8f, row.y + 8f, 34f, 34f);
        if (KindOf(code.gives) == TokensKind) DrawTokenIcon(icon, Pumpkin);
        else DrawItemIcon(icon, code.gives);
        float bw = Mathf.Clamp(row.width * 0.15f, 100f, 130f), left = icon.xMax + 12f, room = row.xMax - bw - 16f - left;
        string name = code.code ?? "";
        Text(new Rect(left, row.y + 2f, room * 0.4f, 28f), name, FitSize(name, 21, room * 0.4f - 8f), over ? Dim : Color.white, TextAnchor.MiddleLeft);
        Text(new Rect(left, row.y + 28f, room * 0.4f, 19f), $"{code.by}  ·  {SoldWhen(code.at)}", 14, Dim, TextAnchor.MiddleLeft);
        FitLabel(new Rect(left + room * 0.4f, row.y, room * 0.36f - 8f, row.height), KindOf(code.gives) == WrapKind ? ItemName(code.gives) : PromoGift(code.gives), 18, over ? Dim : Gold);
        FitLabel(new Rect(left + room * 0.76f, row.y, room * 0.24f, row.height), code.most > 0 ? $"Used {code.used} of {code.most}" : $"Used: {code.used}", 17, over ? Danger : Color.white);
        if (!Button(new Rect(row.xMax - bw - 8f, row.y + 8f, bw, 34f), sure ? "REALLY?" : "REMOVE", sure, !Online.Busy, 16)) return;
        if (!sure)
        {
            removePromo = code.id;
            return;
        }
        removePromo = 0;
        Online.AdminEndPromo(code.id, problem =>
            AdminSay(problem ?? $"{name} does not work any more. Whoever used it keeps what it gave.", problem != null));
    }

    /// <summary>-ds-online-screen promo|admin-promo with -ds-promo &lt;code&gt; [gives] [players] [only] (tests): the player's window,
    /// with the code typed and used as its button would; or the admin's page, with the form filled ("tokens/200", "awp/Neon Cyan",
    /// "wrap/Gold") and the code made ("only": filled, not made).</summary>
    void OpenTestPromo(bool admin)
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-ds-promo");
        var given = new List<string>();
        for (int i = at + 1; at >= 0 && i < args.Length && !args[i].StartsWith("-"); i++) given.Add(args[i]);
        if (admin)
        {
            OpenAdmin();
            ShowAdminPage(1);
            if (given.Count > 0) testPromo = given.ToArray();
            return;
        }
        OpenPromo();
        if (given.Count == 0) return;
        promoText = given[0];
        UsePromo();
    }

    void ApplyTestPromo(PromoCodes promo)
    {
        string[] given = testPromo;
        testPromo = null;
        newPromo = given[0];
        if (given.Length < 2) return;
        string item = given[1];
        PickPromoGives(KindOf(item) == TokensKind ? 0 : KindOf(item) == WrapKind ? 2 : 1, promo);
        if (newPromoGives == 0) newPromoAmount = IdOf(item);
        else
        {
            newPromoItem = item;
            newPromoPage = Mathf.Max(0, promoItems.IndexOf(item)) / (width > 1330f ? 9 : 6);
        }
        newPromoPlayers = given.Length > 2 && given[2] != "0" ? given[2] : "";
        if (given.Length < 4) MakePromo(newPromo, item, NumberIn(newPromoPlayers));
    }
}

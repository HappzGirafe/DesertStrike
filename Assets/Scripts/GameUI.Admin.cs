using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The admin panel (ADMIN in the main menu, for the accounts on the server's ADMIN_NICKS list): find a player by
/// nickname, give or take Tokens, give or take any item, as many of it as wanted (skins, gloves, people, stickers; to
/// oneself too), and see what admins did lately. Its second page is for the promo codes (GameUI.Promo). The server decides
/// who is an admin and checks every request (online-server/admin.py); it logs everything done here.
/// </summary>
public partial class GameUI
{
    static readonly int[] QuickAmounts = { 10, 50, 100, 500, 1000 };
    static readonly int[] ItemCounts = { 1, 2, 5, 10, 50 };        // how many of an item GIVE and TAKE move at a time
    static readonly string[] ItemCountTexts = { "x1", "x2", "x5", "x10", "x50" };
    const string AdminSearchField = "admin-search";

    bool adminOpen;
    string adminNick = "", adminAmount = "50";
    AdminPlayer adminPlayer;
    int adminItemPage, adminKind, adminCount;    // the items' page, their kind (MarketKinds) and ItemCounts' choice
    string adminSearch = "";                     // only items with this in their name
    readonly List<string> adminItems = new List<string>();
    AdminPlayer adminItemsOf;                    // what the list was made for
    string adminItemsFor;
    string adminMessage;
    bool adminProblem;

    void OpenAdmin()
    {
        adminOpen = true;
        adminMessage = null;
        if (Online.User != null) AdminFind(adminPlayer?.nick ?? Online.User.nick);   // fresh numbers for whoever was shown
        Online.RefreshAdminLog();
    }

    void AdminFind(string nick)
    {
        if (string.IsNullOrWhiteSpace(nick))
        {
            AdminSay("Type a nickname and press FIND.", true);
            return;
        }
        adminNick = nick.Trim();
        adminMessage = null;
        Online.AdminFind(adminNick, (player, problem) =>
        {
            if (problem != null) AdminSay(problem, true);
            else adminPlayer = player;
        });
    }

    void AdminChangeTokens(string nick, int amount)
    {
        Online.AdminTokens(nick, amount, (player, problem) =>
        {
            if (problem != null)
            {
                AdminSay(problem, true);
                return;
            }
            adminPlayer = player;
            AdminSay($"{player.nick} now has {player.tokens} Tokens.", false);
        });
    }

    // Gives the player this many of an item ("ak47/Riptide"), or takes some away (a number under 0).
    void AdminChangeItem(string nick, string item, int by)
    {
        string name = ItemName(item);
        int count = Mathf.Abs(by);
        Online.AdminSkin(nick, KindOf(item), IdOf(item), by > 0, count, (player, problem) =>
        {
            if (problem != null)
            {
                AdminSay(problem, true);
                return;
            }
            adminPlayer = player;
            AdminSay($"{(by > 0 ? $"Gave {player.nick} {count} x {name}" : $"Took {count} x {name} from {player.nick}")}: now {AdminCountOf(player, item)}.", false);
        });
    }

    static int AdminCountOf(AdminPlayer player, string item) =>
        player.copies.Find(c => c.item == item)?.count ?? (player.owned.Contains(item) ? 1 : 0);

    // Everything that can be given: the shop's list (it has the cases' items and those not sold any more too), the gifts and
    // whatever else the player has; of the kind picked, with the text typed in its name.
    void MakeAdminItems(AdminPlayer player)
    {
        string made = adminKind + "|" + adminSearch.Trim();
        if (adminItemsOf == player && adminItemsFor == made) return;
        adminItemsOf = player;
        adminItemsFor = made;
        var all = new List<string>();
        foreach (var item in player.shop) all.Add(item.weapon + "/" + item.skin);
        foreach (var item in player.gifts) if (!all.Contains(item)) all.Add(item);
        foreach (var item in player.owned) if (!all.Contains(item)) all.Add(item);
        adminItems.Clear();
        foreach (var item in all)
            if ((adminKind == 0 || MarketKindOf(item) == adminKind)
                && (adminSearch.Trim().Length == 0 || ItemName(item).IndexOf(adminSearch.Trim(), StringComparison.OrdinalIgnoreCase) >= 0))
                adminItems.Add(item);
    }

    void AdminSay(string text, bool problem)
    {
        adminMessage = text;
        adminProblem = problem;
    }

    void DrawAdmin()
    {
        var online = Online;
        var e = Event.current;
        if (!online.IsAdmin || (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape))
        {
            adminOpen = false;
            if (!online.IsAdmin) adminPlayer = null;   // logged out
            return;
        }
        preview.Hide();
        bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                     && GUI.GetNameOfFocusedControl() == "admin-nick";
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.55f));
        float w = Mathf.Min(1440f, width - 40f), h = 1040f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;   // tall enough for the shop's skins
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 18f, w, 60f), "ADMIN PANEL", 46, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 76f, w, 28f), "Only admins see this. Everything done here is kept in the server's log.", 18, Dim,
              TextAnchor.MiddleCenter);

        // Left: one player's account, or the promo codes.
        float lx = x + 40f, lw = w * 0.62f, cy = y + 158f;
        int page = Segmented(new Rect(lx, y + 108f, lw, 42f), AdminPages, adminPage, size: 19);
        if (page >= 0 && page != adminPage) ShowAdminPage(page);
        if (adminPage == 1) DrawAdminCodes(lx, cy, lw, y + h - 146f);
        else DrawAdminPlayer(lx, cy, lw, y + h, enter);

        DrawAdminLog(lx + lw + 30f, y + 116f, x + w - 40f - (lx + lw + 30f));

        if (adminMessage != null) WrapLabel(new Rect(x + 50f, y + h - 140f, w - 100f, 50f), adminMessage, 20, adminProblem ? Danger : Gold);
        if (Button(new Rect(x + (w - 320f) / 2f, y + h - 82f, 320f, 58f), "CLOSE", false, true, 24)) adminOpen = false;
    }

    // One player's account: found by nickname, with what can be given to them and taken away. `end` is the panel's lower edge.
    void DrawAdminPlayer(float lx, float cy, float lw, float end, bool enter)
    {
        var online = Online;
        adminNick = TextInput(new Rect(lx, cy, lw - 340f, 52f), "admin-nick", adminNick, 16);
        Label(new Rect(lx + 10f, cy, lw - 340f, 52f), adminNick.Length == 0 && !KeyboardOpenFor("admin-nick") ? "player's nickname" : "", 18,
              new Color(1f, 1f, 1f, 0.3f));
        if (Button(new Rect(lx + lw - 330f, cy, 160f, 52f), "FIND", false, !online.Busy, 22) || (enter && !online.Busy)) AdminFind(adminNick);
        if (Button(new Rect(lx + lw - 160f, cy, 160f, 52f), "ME", false, !online.Busy, 22)) AdminFind(online.User.nick);
        cy += 64f;

        var player = adminPlayer;
        if (player == null) Label(new Rect(lx, cy, lw, 40f), "Find a player to see their account.", 22, Dim);
        else
        {
            Fill(new Rect(lx, cy, lw, 96f), new Color(1f, 1f, 1f, 0.05f));
            Label(new Rect(lx + 20f, cy + 4f, lw - 40f, 44f), player.nick, 32, Color.white);
            string since = player.created_at?.Substring(0, Mathf.Min(10, player.created_at.Length));
            Label(new Rect(lx + 20f, cy + 4f, lw - 40f, 44f), $"Account since {since}  ·  Time in the game: {PlayedText(player.played)}", 18, Dim,
                  TextAnchor.MiddleRight);
            Label(new Rect(lx + 20f, cy + 48f, lw - 40f, 44f), $"Tokens: {player.tokens}", 28, Pumpkin);
            Label(new Rect(lx + 20f, cy + 48f, lw - 40f, 44f), player.day_limit > 0 ? $"Today from own matches: {player.today} / {player.day_limit}" : $"Today from own matches: {player.today}", 18, Dim,
                  TextAnchor.MiddleRight);
            cy += 104f;

            // Account recovery: a one-time code the admin passes on; the player sets a new password with it.
            if (Button(new Rect(lx, cy, 300f, 44f), "RECOVERY CODE", false, !online.Busy, 18))
            {
                string nick = player.nick;
                online.AdminRecoveryCode(nick, (code, hours, problem) =>
                    AdminSay(problem ?? $"Recovery code for {nick}: {code}  (once, {hours} hours). They press FORGOT PASSWORD? > I HAVE A CODE.",
                             problem != null));
            }
            Label(new Rect(lx + 316f, cy, lw - 316f, 44f), "for a player who cannot log in", 17, Dim);
            cy += 54f;

            // Give or take tokens: the amount typed, or one of the quick ones.
            adminAmount = TextInput(new Rect(lx, cy, 130f, 46f), "admin-amount", adminAmount, 6, numbers: true);
            int amount = int.TryParse(adminAmount, out int typed) ? Mathf.Abs(typed) : 0;
            if (Button(new Rect(lx + 138f, cy, 130f, 46f), "GIVE", false, amount > 0 && !online.Busy, 20)) AdminChangeTokens(player.nick, amount);
            if (Button(new Rect(lx + 276f, cy, 150f, 46f), "TAKE AWAY", false, amount > 0 && !online.Busy, 20)) AdminChangeTokens(player.nick, -amount);
            float qx = lx + 444f, qw = (lw - 444f - 8f * (QuickAmounts.Length - 1)) / QuickAmounts.Length;
            for (int i = 0; i < QuickAmounts.Length; i++)
                if (Button(new Rect(qx + i * (qw + 8f), cy, qw, 46f), $"+{QuickAmounts[i]}", false, !online.Busy, 18))
                    AdminChangeTokens(player.nick, QuickAmounts[i]);
            cy += 58f;

            // The items: how many at a time, which kind, a part of the name; then GIVE or TAKE at each.
            Label(new Rect(lx, cy, 130f, 44f), "Items", 24, Gold);
            int picked = Segmented(new Rect(lx + 138f, cy, 330f, 44f), ItemCountTexts, adminCount, size: 18);
            if (picked >= 0) adminCount = picked;
            var search = new Rect(lx + 484f, cy, lw - 484f, 44f);
            string before = adminSearch;
            adminSearch = TextInput(search, AdminSearchField, adminSearch, 20);
            if (adminSearch.Length == 0 && !KeyboardOpenFor(AdminSearchField))
                Label(new Rect(search.x + 10f, cy, search.width - 20f, 44f), "part of its name", 17, new Color(1f, 1f, 1f, 0.3f));
            cy += 50f;
            int kind = Segmented(new Rect(lx, cy, lw, 42f), MarketKinds, adminKind, size: 17);
            if (kind >= 0) adminKind = kind;
            if (kind >= 0 || before != adminSearch) adminItemPage = 0;
            cy += 50f;
            MakeAdminItems(player);
            int rows = Mathf.Max(1, Mathf.FloorToInt((end - 198f - cy) / 50f)), perPage = rows * 2;
            int pages = PagesOf(adminItems.Count, perPage), by = ItemCounts[adminCount];
            adminItemPage = Mathf.Clamp(adminItemPage, 0, pages - 1);
            if (adminItems.Count == 0) Label(new Rect(lx, cy + 60f, lw, 34f), "No item has that in its name.", 20, Dim, TextAnchor.MiddleCenter);
            if (pages > 1)
            {
                float py = end - 190f;
                if (ArrowButton(new Rect(lx, py, 110f, 42f), "prev", adminItemPage > 0)) adminItemPage--;
                Label(new Rect(lx + 130f, py, lw - 260f, 42f), $"Page {adminItemPage + 1} / {pages}", 19, Dim, TextAnchor.MiddleCenter);
                if (ArrowButton(new Rect(lx + lw - 110f, py, 110f, 42f), "next", adminItemPage < pages - 1)) adminItemPage++;
            }
            float cw = (lw - 10f) / 2f;
            for (int i = adminItemPage * perPage; i < Mathf.Min(adminItems.Count, (adminItemPage + 1) * perPage); i++)
            {
                string item = adminItems[i];
                int count = AdminCountOf(player, item), cell = i - adminItemPage * perPage;
                float cx = lx + cell / rows * (cw + 10f), cellY = cy + cell % rows * 50f;
                Fill(new Rect(cx, cellY, cw, 46f), new Color(1f, 1f, 1f, count > 0 ? 0.09f : 0.04f));
                DrawItemIcon(new Rect(cx + 6f, cellY + 5f, 36f, 36f), item);
                FitLabel(new Rect(cx + 50f, cellY + 1f, cw - 226f, 26f), ItemName(item), 16, Color.white);
                Label(new Rect(cx + 50f, cellY + 25f, cw - 226f, 19f), count > 0 ? $"has {count}" : "has none", 14, count > 0 ? Gold : Dim);
                if (Button(new Rect(cx + cw - 170f, cellY + 5f, 80f, 36f), "GIVE", false, !online.Busy, 15)) AdminChangeItem(player.nick, item, by);
                if (Button(new Rect(cx + cw - 84f, cellY + 5f, 78f, 36f), "TAKE", false, count > 0 && !online.Busy, 15))
                    AdminChangeItem(player.nick, item, -Mathf.Min(by, count));
            }
        }
    }

    // Right: what admins did lately (newest first).
    void DrawAdminLog(float rx, float ry, float rw)
    {
        var online = Online;
        Label(new Rect(rx, ry, rw, 34f), "What admins did lately", 24, Gold);
        ry += 44f;
        if (online.AdminLog.Count == 0) Label(new Rect(rx, ry, rw, 30f), "Nothing yet.", 18, Dim);
        for (int i = 0; i < Mathf.Min(12, online.AdminLog.Count); i++)
        {
            var entry = online.AdminLog[i];
            string when = DateTimeOffset.FromUnixTimeSeconds((long)entry.at).ToLocalTime().ToString("dd.MM HH:mm");
            // The server's own words and players' names, as they are: a translation took them for other texts.
            string who = $"{when}   {entry.admin} > {entry.target}", did = entry.action ?? "";
            Text(new Rect(rx, ry, rw, 22f), who, FitSize(who, 16, rw), Dim, TextAnchor.MiddleLeft);
            Text(new Rect(rx, ry + 22f, rw, 26f), did, FitSize(did, 18, rw), Color.white, TextAnchor.MiddleLeft);
            ry += 54f;
        }
    }
}

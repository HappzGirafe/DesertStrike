using System;
using UnityEngine;

/// <summary>
/// The game modes (<see cref="GameMode"/>, since 1.22.11) in the menus and in a match: the choice of the mode and how long it is
/// played, the names of the sides, what the seeker sees while the others hide, and the hints.
/// </summary>
public partial class GameUI
{
    static readonly string[] ModeHelp =
    {
        "Plant the bomb or stop it, round by round",
        "No bomb and no rounds: whoever dies is back in two seconds",
        "One player seeks, the others have two minutes to hide",
    };

    bool HideAndSeek => gm.Mode == GameMode.HideAndSeek;

    /// <summary>A side's name in the tables and at the end: in hide and seek they are not Terrorists and SWAT.</summary>
    string SideTitle(Team team) =>
        HideAndSeek ? (team == Team.Terrorists ? "HIDERS" : "SEEKERS") : team == Team.Terrorists ? "TERRORISTS" : "SWAT";

    string PlayingOn() => gm.Mode == GameMode.Bomb ? $"Terrorists vs SWAT on {gm.Map.Description}"
                        : gm.Mode == GameMode.Deathmatch ? $"Deathmatch on {gm.Map.Description}" : $"Hide and seek on {gm.Map.Description}";

    // ----------------------------------------------------------------- menus

    float ModeRow(float x, float y, float rowWidth) =>
        OptionRow(x, y, "Mode", GameManager.ModeNames, (int)gm.Mode, i => gm.SetMode((GameMode)i), rowWidth);

    static string LengthTitle(GameMode mode) =>
        mode == GameMode.Deathmatch ? "Kills to win" : mode == GameMode.HideAndSeek ? "Points to win" : "Rounds to win";

    /// <summary>"First to" in a mode's own numbers: Deathmatch counts in tens of kills.</summary>
    static string[] LengthNames(GameMode mode) =>
        Array.ConvertAll(GameManager.LengthsOf(mode), n => (mode == GameMode.Deathmatch ? n * 10 : n).ToString());

    float LengthRow(float x, float y, float rowWidth, GameMode mode, int rounds, Action<int> onSelect)
    {
        int[] lengths = GameManager.LengthsOf(mode);
        return OptionRow(x, y, LengthTitle(mode), LengthNames(mode), Array.IndexOf(lengths, rounds), i => onSelect(lengths[i]), rowWidth);
    }

    /// <summary>Hide and seek has no teams to choose from: one number of players, one of whom seeks.</summary>
    float AllPlayersRow(float x, float y, float rowWidth, string id, int terrorists, int swat, Action<int, int> onChange)
    {
        Label(new Rect(x + 40f, y, rowWidth, 34f), "Players, one of them seeks", 22, Color.white);
        int all = terrorists + swat;
        int chosen = CountField(new Rect(x + 40f, y + 38f, Mathf.Min(rowWidth, 360f), 48f), id + "-all", "Players", all, 2, 2 * MostInTeam(id, (all + 1) / 2));
        if (chosen != all) onChange((chosen + 1) / 2, chosen / 2);
        return y + 105f;
    }

    // ----------------------------------------------------------------- in a match

    /// <summary>The seeker, while the others hide: a dark screen and the time left.</summary>
    void DrawSeekerWaits()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0.03f, 0.04f, 0.06f, 1f));
        float y = RefHeight * 0.36f;
        Label(new Rect(0f, y, width, 80f), "YOU SEEK", 64, SwatColor, TextAnchor.MiddleCenter);
        int left = (int)Mathf.Max(0f, gm.StateEndsAt - Time.time);   // as the top bar's clock
        Label(new Rect(0f, y + 84f, width, 44f), "The others are hiding", 28, Color.white, TextAnchor.MiddleCenter);
        Text(new Rect(0f, y + 132f, width, 90f), $"{left / 60}:{left % 60:00}", 76, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(0f, y + 236f, width, 32f), "Shoot whoever you find: one hit is enough. Find everyone and the point is yours.", 21, Dim, TextAnchor.MiddleCenter);
        if (gm.Combatants.Count > GameManager.SeeksTooEvery + 1)
            Label(new Rect(0f, y + 270f, width, 32f), "Every fourth one you find seeks too.", 21, Dim, TextAnchor.MiddleCenter);
    }

    /// <summary>Hide and seek: nobody who hides sees on the map, or by the names over their heads, where the others do. The next
    /// one found may seek too, and would know where to look.</summary>
    bool HidesFrom(Combatant me, Combatant c) =>
        HideAndSeek && me != null && c != me && me.Team == Team.Terrorists && c.Team == Team.Terrorists && (me.IsAlive || gm.JustFound);

    /// <summary>What to do now, above the bottom of the screen.</summary>
    void DrawModeHints(Combatant me)
    {
        string hint = null;
        Color color = Color.white;
        if (HideAndSeek && gm.State == MatchState.Live)
        {
            if (gm.Hiding)
            {
                hint = me.Ready ? "Ready. The search begins when everyone is hidden."
                     : gm.SmallHiders ? (GameInput.Touch ? "You are half as big now. Tap the tick when you are hidden" : $"You are half as big now. Press {GameInput.UseName} when you are hidden")
                     : GameInput.Touch ? "Tap the tick when you are hidden" : $"Press {GameInput.UseName} when you are hidden";
                color = me.Ready ? MoneyGreen : Gold;
            }
            else if (me.Team == Team.Swat) hint = $"Still hidden: {gm.AliveCount(Team.Terrorists)}. One hit is enough.";
        }
        else if (gm.Mode == GameMode.Deathmatch && gm.State == MatchState.Live && me.Primary == null && !gm.BuyMenuOpen)
        {
            hint = $"{(GameInput.Touch ? "Tap" : "Press")} {GameInput.BuyName} to buy a gun, anywhere and any time";
            color = Gold;
        }
        if (hint != null) Label(new Rect(0f, RefHeight - 180f, width, 30f), hint, 22, color, TextAnchor.MiddleCenter);
    }

    /// <summary>Out of a Deathmatch for a moment, or found: when it goes on. Under what the spectator sees.</summary>
    void DrawModeWait()
    {
        if (gm.State != MatchState.Live || gm.Player == null || gm.Player.Self.IsAlive) return;
        if (gm.Mode == GameMode.Deathmatch) Label(new Rect(0f, RefHeight - 170f, width, 40f), "You are back in a moment", 28, Gold, TextAnchor.MiddleCenter);
        // Every fourth one found is back in a moment: only then is it sure who waits for the next round.
        else if (HideAndSeek && !gm.JustFound) Label(new Rect(0f, RefHeight - 170f, width, 40f), "You are found. You play again in the next round.", 26, Gold, TextAnchor.MiddleCenter);
    }

    // The round's result: the first line big, what follows (who seeks next, the most kills) smaller.
    void DrawBanner(string banner, Color color)
    {
        int cut = banner.IndexOf('\n');
        string first = cut < 0 ? banner : banner.Substring(0, cut);
        Label(new Rect(0f, 280f, width, 80f), first, first.Length > 34 ? 44 : 56, color, TextAnchor.MiddleCenter);
        if (cut >= 0) Label(new Rect(0f, 352f, width, 44f), banner.Substring(cut + 1), 30, Color.white, TextAnchor.MiddleCenter);
    }
}

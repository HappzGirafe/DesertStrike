using System;
using UnityEngine;

[Serializable]
public class AdventInfo
{
    public int season, unlocked;
    public int[] rewards;

    public int Reward(int day) => rewards != null && day > 0 && day <= rewards.Length ? rewards[day - 1] : 0;
}

public partial class GameUI
{
    bool adventOpen;
    string adventMessage;
    bool adventProblem;
    float nextAdventRefresh;

    void OpenAdvent()
    {
        inventoryOpen = adventOpen = true;
        adventMessage = null;
        preview.Hide();
        nextAdventRefresh = 0f;
    }

    void DrawAdvent()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            e.Use();
            adventOpen = false;
            return;
        }
        if (Accounts.IsOnline && Time.unscaledTime >= nextAdventRefresh)
        {
            nextAdventRefresh = Time.unscaledTime + 30f;
            Online.RefreshTokens();
        }

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.55f));
        float w = Mathf.Min(1160f, width - 36f), h = 780f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        var panel = new Rect(x, y, w, h);
        Panel(panel);
        Label(new Rect(x, y + 20f, w, 60f), "ADVENT CALENDAR", 43, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x + 28f, y + 82f, w - 56f, 36f), "December 1–24  ·  10–30 Tokens per door", 23, Color.white, TextAnchor.MiddleCenter);

        var calendar = Online.Advent;
        int first = 1;
        while (first <= 24 && calendar != null && calendar.Reward(first) != 0) first++;
        float gap = 12f, cw = (w - 80f - gap * 5f) / 6f;
        for (int day = 1; day <= 24; day++)
        {
            int reward = calendar?.Reward(day) ?? 0;
            bool claimable = Accounts.IsOnline && calendar != null && day == first && day <= calendar.unlocked;
            var card = new Rect(x + 40f + (day - 1) % 6 * (cw + gap), y + 136f + (day - 1) / 6 * 104f, cw, 92f);
            Round(card, new Color(0.27f, 0.08f, 0.09f, 0.75f), 12f);
            string status = reward > 0 ? $"+{reward} Tokens" : claimable ? "OPEN" : "LOCKED";
            if (Button(card, $"{day}\n{status}", claimable, claimable && !Online.Busy, 21)) ClaimAdventDoor(day);
        }

        Label(new Rect(x + 25f, y + 565f, w - 50f, 40f), "Day 12: Candy Cane wraps  ·  Day 24: Candy Cane Shotgun", 23, Gold, TextAnchor.MiddleCenter);
        string note = adventMessage ?? (!Accounts.IsOnline ? "Log in online to collect your rewards."
            : calendar == null ? (Online.Tokens < 0 ? "Checking the calendar…" : "The server has not enabled Advent yet.")
            : calendar.unlocked == 0 ? "Doors open in December."
            : first > 24 ? "All 24 doors opened!" : first > calendar.unlocked ? "The next door opens on its December date (UTC)."
            : "Open available doors in order. Missed doors can still be claimed in December.");
        Label(new Rect(x + 30f, y + 612f, w - 60f, 44f), note, 20, adventMessage != null && adventProblem ? Danger : Dim, TextAnchor.MiddleCenter);

        if (!Accounts.IsOnline && Button(new Rect(x + w / 2f - 260f, y + h - 83f, 240f, 58f), "LOG IN", true))
            OpenAccount("Log in online to collect Advent rewards", online: true);
        if (Button(new Rect(x + w / 2f + (Accounts.IsOnline ? -120f : 20f), y + h - 83f, 240f, 58f), "BACK"))
            adventOpen = false;
    }

    void ClaimAdventDoor(int day)
    {
        Online.ClaimAdvent(day, (amount, problem) =>
        {
            adventProblem = problem != null;
            adventMessage = problem ?? $"Door {day}: +{amount} Tokens"
                + (day == 12 ? " and Candy Cane wraps!" : day == 24 ? " and the Candy Cane Shotgun!" : "");
            if (problem == null) SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.65f, 1f, false);
        });
    }
}

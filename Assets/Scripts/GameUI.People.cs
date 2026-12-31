using System;
using UnityEngine;

public partial class GameUI
{
    bool peopleOpen;
    Team peopleTeam;
    string peopleChoice;

    void OpenPeople()
    {
        inventoryOpen = peopleOpen = true;
        preview.Hide();
        SelectPeopleTeam(gm.Side == PlayerSide.Swat ? Team.Swat : Team.Terrorists);
        if (Accounts.IsOnline) Online.RefreshTokens();
    }

    void SelectPeopleTeam(Team team)
    {
        peopleTeam = team;
        peopleChoice = null;
    }

    void OpenTestPeople(string[] args)
    {
        int i = Array.IndexOf(args, "-ds-people");
        if (i < 0 || Edition.Demo) return;
        OpenPeople();
        if (i + 2 < args.Length && string.Equals(args[i + 2], "swat", StringComparison.OrdinalIgnoreCase))
            SelectPeopleTeam(Team.Swat);
        if (i + 1 < args.Length && CharacterSkins.IsKnown(args[i + 1])) peopleChoice = args[i + 1];
    }

    // Characters are not sold since 1.22.7: one the account has not got says where it comes from (the Ice case), and its
    // button opens the cases (or first the online log-in).
    void DrawPeople()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(1100f, width - 40f), h = 810f, x = (width - w) * 0.5f, y = (RefHeight - h) * 0.5f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 15f, w, 60f), "PEOPLE", 44, Gold, TextAnchor.MiddleCenter);
        if (Accounts.IsOnline && Online.Tokens >= 0)
            Label(new Rect(x + w - 270f, y + 26f, 240f, 38f), $"{Online.Tokens} Tokens", 21, Pumpkin, TextAnchor.MiddleRight);

        float half = (w - 72f) / 2f;
        if (Button(new Rect(x + 30f, y + 88f, half, 60f), "Terrorist Skin", peopleTeam == Team.Terrorists))
            SelectPeopleTeam(Team.Terrorists);
        if (Button(new Rect(x + 42f + half, y + 88f, half, 60f), "SWAT Skin", peopleTeam == Team.Swat))
            SelectPeopleTeam(Team.Swat);

        float listWidth = Mathf.Min(408f, w * 0.42f), listX = x + w - listWidth - 30f;
        float top = y + 170f;
        // The rows share the column above the button (four were as tall as this before the Ice Mummy).
        float step = Mathf.Min(91f, 365f / CharacterSkins.All.Length);
        string equipped = CharacterSkins.Equipped(peopleTeam);
        for (int i = 0; i < CharacterSkins.All.Length; i++)
        {
            string id = CharacterSkins.All[i];
            string state = id == equipped ? "EQUIPPED" : CharacterSkins.CanUse(id) ? "OWNED"
                         : Accounts.IsOnline && Online.IsSelling(CharacterSkins.ShopId, id) ? "On the market" : "Ice case";
            var row = new Rect(listX, top + i * step, listWidth, step - 12f);
            if (Button(row, $"{id}\n{state}", id == (peopleChoice ?? equipped), true, 22)) peopleChoice = id;
            DrawCopies(row, CharacterSkins.ShopId + "/" + id);
        }

        string selected = peopleChoice ?? equipped;
        preview.ShowCharacter(peopleTeam, selected);
        var view = new Rect(x + 30f, top, listX - x - 52f, 475f);
        GUI.DrawTexture(view, preview.Texture, ScaleMode.ScaleAndCrop);
        Label(new Rect(view.x, view.yMax + 5f, view.width, 46f), selected, 27, Color.white, TextAnchor.MiddleCenter);

        bool owned = CharacterSkins.CanUse(selected);
        // Up for sale on the market: still the account's, back in use once the sale is cancelled (SELLING).
        bool onMarket = !owned && Accounts.IsOnline && Online.IsSelling(CharacterSkins.ShopId, selected);
        string action = selected == equipped ? "EQUIPPED" : owned ? "EQUIP" : onMarket ? "ON THE MARKET" : "GET IT FROM THE ICE CASE";
        bool enabled = selected != equipped;
        if (Button(new Rect(listX, top + 377f, listWidth, 64f), action, enabled, enabled, 22))
        {
            if (!owned)
            {
                if (onMarket) OpenMarket(MarketTab.Selling);
                else OpenCasesOrLogInAt("ice");
                return;
            }
            if (CharacterSkins.Equip(peopleTeam, selected)) SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
        }
        Label(new Rect(listX, top + 450f, listWidth, 65f), "Characters come from the Ice case.\nOne unlocks both teams.", 19, Dim, TextAnchor.MiddleCenter);
        bool escape = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape;
        if (escape || Button(new Rect(x + w * 0.5f - 150f, y + h - 83f, 300f, 56f), "BACK"))
        {
            if (escape) Event.current.Use();
            peopleOpen = false;
            preview.Hide();
        }
    }
}

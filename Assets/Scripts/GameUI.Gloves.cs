using System;
using UnityEngine;

public partial class GameUI
{
    bool glovesOpen;
    GloveSkin previewGlove;

    void OpenGloveInventory()
    {
        glovesOpen = true;
        previewGlove = null;
        preview.Hide();
    }

    void CloseGloveInventory()
    {
        glovesOpen = false;
        previewGlove = null;
        preview.Hide();
    }

    // Open this page with an optional preview without equipping it, like -ds-inventory.
    void OpenTestGloveInventory(string[] args)
    {
        int index = Array.IndexOf(args, "-ds-gloves");
        if (index < 0 || Edition.Demo) return;
        inventoryOpen = true;
        OpenGloveInventory();
        if (index + 1 < args.Length && !args[index + 1].StartsWith("-", StringComparison.Ordinal))
            previewGlove = GloveSkins.Find(args[index + 1]);
    }

    void DrawGloveInventory()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            Event.current.Use();
            CloseGloveInventory();
            return;
        }

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        const float h = 650f;
        float w = Mathf.Min(1040f, width - 40f), x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 20f, w, 60f), "GLOVE SKINS", 44, Gold, TextAnchor.MiddleCenter);

        float top = y + 106f, listWidth = Mathf.Min(280f, w * 0.34f);
        float previewWidth = w - listWidth - 90f;
        var previewRect = new Rect(x + 30f, top, previewWidth, previewWidth / 1.6f);
        float listX = previewRect.xMax + 30f;
        GloveSkin equipped = GloveSkins.Equipped;
        GloveSkin hovered = null;
        for (int i = 0; i < GloveSkins.All.Count; i++)
        {
            GloveSkin skin = GloveSkins.All[i];
            var row = new Rect(listX, top + i * 72f, listWidth, 62f);
            if (row.Contains(Event.current.mousePosition)) hovered = skin;   // locked ones preview too
            // Gloves other than the default ones come out of a case or box (the Ice case, the LS box, the White box):
            // until the online account has them, they are locked, their row names the box and opens the cases (or
            // first the online log-in).
            bool locked = !GloveSkins.CanUse(skin);
            // Up for sale on the market: still the account's, back in use once the sale is cancelled (SELLING).
            bool onMarket = locked && Accounts.IsOnline && Online.IsSelling(GloveSkins.ShopId, skin.Id);
            if (locked && Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                if (onMarket) OpenMarket(MarketTab.Selling);
                else OpenCasesOrLogInAt(skin.FromCase);
                return;
            }
            bool selected = skin == equipped;
            string title = selected ? $"{skin.Name}\nEQUIPPED" : onMarket ? $"{skin.Name}\nOn the market"
                         : locked ? $"{skin.Name}\n{CaseNames.Of(skin.FromCase)}" : skin.Name;
            if (Button(row, title, selected, !locked, 20) && GloveSkins.Equip(skin))
            {
                equipped = skin;
                previewGlove = null;
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
            }
            if (locked) DrawLock(row.xMax - 32f, row.center.y - 10f, LockColor);
            else DrawCopies(row, GloveSkins.ShopId + "/" + skin.Id);
        }

        GloveSkin shown = hovered ?? previewGlove ?? equipped;
        preview.ShowGlove(shown);
        GUI.DrawTexture(previewRect, preview.Texture);
        Label(new Rect(previewRect.x, previewRect.yMax + 10f, previewRect.width, 36f), shown.Name, 26, Color.white, TextAnchor.MiddleCenter);

        if (Button(new Rect(x + w / 2f - 150f, y + h - 80f, 300f, 56f), "BACK")) CloseGloveInventory();
    }
}

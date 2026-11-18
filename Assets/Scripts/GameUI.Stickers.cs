using UnityEngine;

/// <summary>
/// Stickers in the inventory (<see cref="WeaponStickers"/>): the STICKERS row under the 3D preview, 4 places on the
/// gun's side (slot 1 on the left is the one nearest the muzzle: while stickers are chosen the preview shows the gun
/// with its muzzle to the left), and the picker of the 26 letters, which shows the gun close up with the 4 places, tries
/// a letter on as the pointer rests on it, and after a letter put on an empty place moves on to the next place if that
/// one is empty too, so a word is spelled in one go. Free, for guests too.
/// </summary>
public partial class GameUI
{
    const float StickerCell = 100f;   // a slot or a letter in the picker: big enough for a finger
    const float StickerGap = 12f;
    const float StickerSettle = 0.4f; // seconds after the picker opens or closes in which clicks are not taken
    const float StickerStill = 6f;    // how far the pointer must move after opening or a pick before letters are tried on

    int stickerSlot = -1;             // the place whose letter is being picked (0: the front one); -1: no picker
    char stickerTryOn;                // -ds-sticker-picker <place> <letter>: that letter shown as if pointed at (screenshots)
    float stickerScreenAt = -10f;     // when the picker last opened or closed (unscaled time)
    Vector2 stickerPointerAt;         // where the pointer was when the picker opened or a letter was picked
    bool stickerPointerMoved;         // it has moved since then: only now does pointing at a letter try it on

    // -ds-sticker-spots [folder]: every gun model's places, found and logged once at the start (tests).
    void Start()
    {
        var args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-ds-sticker-spots");
        if (at >= 0) StickerSpots.LogAll(at + 1 < args.Length && !args[at + 1].StartsWith("-") ? args[at + 1] : null);
    }

    // The STICKERS row: 4 slots of 100 x 100 under the preview, each its letter's picture or "+". Pointing at the row
    // turns the preview to the stickers' side and moves in on them; a slot opens the picker on that place.
    void DrawStickerRow(Rect previewRect)
    {
        var row = new Rect(previewRect.x, previewRect.yMax + 52f, previewRect.width, StickerCell);
        FitLabel(new Rect(row.x, row.y, 130f, row.height), "STICKERS", 22, Gold);
        string letters = WeaponStickers.Chosen(inventoryWeapon);
        float left = row.xMax - WeaponStickers.Slots * StickerCell - (WeaponStickers.Slots - 1) * StickerGap;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            var rect = new Rect(left + slot * (StickerCell + StickerGap), row.y, StickerCell, StickerCell);
            if (StickerPlace(rect, letters, slot, false)) OpenStickerPicker(slot);
            if (Repainting && !GameInput.Touch && rect.Contains(Event.current.mousePosition)) preview.ShowStickerSide(0.6f);
        }
    }

    // The picker on a place. The pointer is still where the player clicked, which is over one of the picker's letters
    // (the screens line up), so nothing there is tried on or clicked until the pointer moves and a moment has passed.
    void OpenStickerPicker(int slot)
    {
        stickerSlot = slot;
        stickerScreenAt = Time.unscaledTime;
        PointerSettles();
    }

    // Letters are tried on again once the pointer moves away from here (see StickerStill).
    void PointerSettles()
    {
        stickerPointerAt = Event.current.mousePosition;
        stickerPointerMoved = false;
    }

    // For a moment after the picker opens or closes, clicks are not taken: the second click of a double-click would
    // land on whatever lies under the pointer on the new screen (a letter, or the inventory's BACK under DONE).
    void HoldClicksWhileStickerScreenChanges()
    {
        if (Time.unscaledTime - stickerScreenAt >= StickerSettle) return;
        var e = Event.current;
        if (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.TouchDown || e.type == EventType.TouchUp)
            e.Use();
    }

    // One place of a gun's row: its letter's picture or "+", outlined in gold while it is the one being picked. True
    // when it is clicked.
    bool StickerPlace(Rect rect, string letters, int slot, bool picking)
    {
        float hover = Hover(rect);
        if (picking) Glow(rect, new Color(1f, 0.6f, 0.15f, 0.3f + 0.15f * hover), 14f);
        Round(rect, Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 0.9f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), 10f);
        Sheen(rect, 0.05f + 0.05f * hover);
        Outline(rect, picking ? Gold : new Color(1f, 1f, 1f, 0.07f + 0.2f * hover), 10f);
        char letter = WeaponStickers.At(letters, slot);
        if (letter != '\0') DrawStickerPicture(new Rect(rect.x + 8f, rect.y + 8f, rect.width - 16f, rect.height - 16f), letter);
        else Text(rect, "+", 48, Dim, TextAnchor.MiddleCenter);
        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }

    // The letter picker: the gun close up on its stickers' side, with its 4 places beside it (the one being picked in
    // gold; clicking another picks that one), the 26 letters in rows of 9, 9 and 8, REMOVE and DONE. Pointing at a
    // letter tries it on the gun in that place; a click puts it there (see PutSticker for when the picker moves on to
    // the next place). Escape closes only the picker.
    void DrawStickerPicker()
    {
        var weapon = inventoryWeapon;
        if (!WeaponStickers.Allowed(weapon) || stickerSlot >= WeaponStickers.Slots)
        {
            stickerSlot = -1;
            return;
        }
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            Event.current.Use();
            CloseStickerPicker();
            return;
        }
        HoldClicksWhileStickerScreenChanges();
        if (!stickerPointerMoved && (Event.current.mousePosition - stickerPointerAt).sqrMagnitude > StickerStill * StickerStill)
            stickerPointerMoved = true;
        string letters = WeaponStickers.Chosen(weapon);
        char current = WeaponStickers.At(letters, stickerSlot);

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.6f));
        float w = 1044f, h = 900f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 18f, w, 44f), "CHOOSE A STICKER", 34, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x + 20f, y + 66f, w - 40f, 28f),
              $"{weapon.Name}  ·  Sticker {stickerSlot + 1} of {WeaponStickers.Slots}  ·  Pick a letter for the gold place", 20, Dim, TextAnchor.MiddleCenter);

        // The gun close up, with its 4 places beside it (the row reads like the stickers on the gun: slot 1 the front).
        var previewRect = new Rect(x + 40f, y + 104f, 480f, 300f);
        float rowWidth = WeaponStickers.Slots * StickerCell + (WeaponStickers.Slots - 1) * StickerGap;
        float rowLeft = previewRect.xMax + (x + w - 40f - previewRect.xMax - rowWidth) / 2f;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            var rect = new Rect(rowLeft + slot * (StickerCell + StickerGap), previewRect.center.y - StickerCell / 2f, StickerCell, StickerCell);
            if (StickerPlace(rect, letters, slot, slot == stickerSlot)) stickerSlot = slot;
        }

        char pointed = stickerTryOn;
        for (int i = 0; i < 26; i++)
        {
            int line = i / 9, inLine = i % 9, perLine = line < 2 ? 9 : 8;
            float lineWidth = perLine * StickerCell + (perLine - 1) * StickerGap;
            var rect = new Rect(x + (w - lineWidth) / 2f + inLine * (StickerCell + StickerGap), previewRect.yMax + 20f + line * (StickerCell + StickerGap),
                                StickerCell, StickerCell);
            char letter = (char)('A' + i);
            bool pointing = stickerPointerMoved && !GameInput.Touch && rect.Contains(Event.current.mousePosition);
            float hover = Hover(rect, pointing);
            if (pointing) pointed = letter;
            Round(rect, Color.Lerp(new Color(0.13f, 0.13f, 0.15f, 0.95f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), 10f);
            // The letter on that place now: outlined in white (gold marks only the place being picked).
            Outline(rect, letter == current ? new Color(1f, 1f, 1f, 0.85f) : new Color(1f, 1f, 1f, 0.07f + 0.2f * hover), 10f);
            DrawStickerPicture(new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - 12f), letter);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) PutSticker(weapon, letters, letter);
        }

        // The gun as it would look with the letter pointed at (as skins are tried on in the inventory), held on its
        // stickers' side while the picker is open, frame by frame, so slow frames do not turn it away.
        preview.Show(weapon, previewSkin ?? WeaponSkins.Equipped(weapon), pointed != '\0' ? WeaponStickers.With(letters, stickerSlot, pointed) : letters);
        preview.HoldStickerSide();
        GUI.DrawTexture(previewRect, preview.Texture);

        // In a match the first-person view shows the stickers' side only at a slant; inspecting the gun turns it.
        string seeThem = GameInput.Touch ? "In a match, inspect your gun to look at them (add INSPECT in Settings > TOUCH CONTROLS)."
                                         : "In a match, press F (inspect) to look at them.";
        WrapLabel(new Rect(x + 50f, y + h - 138f, w - 100f, 50f),
                  Loc.T("Up to 4 stickers on each gun, free. They stay on when you change the skin.") + "\n" + Loc.T(seeThem), 16, Dim);
        float by = y + h - 82f, bw = (w - 120f) / 2f;
        if (Button(new Rect(x + 40f, by, bw, 62f), "REMOVE", false, current != '\0', 24)) PutSticker(weapon, letters, '\0');
        if (Button(new Rect(x + 80f + bw, by, bw, 62f), "DONE", true, true, 24)) CloseStickerPicker();
    }

    // A letter on the place being picked ('\0' takes it off). A letter put on an empty place moves the picker on to
    // the next place if that one is empty too, so a word is spelled in one go. Changing a letter stays on its place,
    // so it never overwrites the one after it, and tapping letters in turn just swaps that one (a phone has no
    // pointing to try them on).
    void PutSticker(WeaponData weapon, string letters, char letter)
    {
        bool spelling = WeaponStickers.At(letters, stickerSlot) == '\0';   // the place was empty
        string after = WeaponStickers.With(letters, stickerSlot, letter);
        WeaponStickers.Choose(weapon, after);
        PointerSettles();   // the letter under the pointer is not tried on again at the next place
        if (letter == '\0') return;
        SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
        if (spelling && stickerSlot < WeaponStickers.Slots - 1 && WeaponStickers.At(after, stickerSlot + 1) == '\0') stickerSlot++;
    }

    // Back to the inventory, whose preview stays on the stickers for a moment.
    void CloseStickerPicker()
    {
        stickerSlot = -1;
        stickerTryOn = '\0';
        stickerScreenAt = Time.unscaledTime;
        preview.ShowStickerSide(1.5f);
    }

    // A letter's sticker picture; while the game has no picture for it, the letter on a plain lilac sticker.
    void DrawStickerPicture(Rect rect, char letter)
    {
        var picture = WeaponStickers.Picture(letter);
        if (picture != null)
        {
            if (Repainting) GUI.DrawTexture(rect, picture, ScaleMode.ScaleToFit, true);
            return;
        }
        Round(rect, new Color(0.84f, 0.78f, 0.87f), 14f);
        Text(rect, letter.ToString(), Mathf.RoundToInt(rect.height * 0.6f), new Color(0.24f, 0.21f, 0.26f), TextAnchor.MiddleCenter);
    }
}

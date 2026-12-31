using UnityEngine;

/// <summary>
/// The four sticker slots, letter shop and surface editor for the weapon shown in Inventory.
/// </summary>
public partial class GameUI
{
    const float StickerCell = 100f;   // a slot or a letter in the picker: big enough for a finger
    const float StickerGap = 12f;
    const float StickerSettle = 0.4f; // seconds after the picker opens or closes in which clicks are not taken
    const float StickerStill = 6f;    // how far the pointer must move after opening or a pick before letters are tried on

    int stickerSlot = -1;             // the place whose letter is being picked (0: the front one); -1: no picker
    char stickerTryOn;                // -ds-sticker-picker <place> <letter>: that letter shown as if pointed at (screenshots)
    bool stickerHeldClose;            // -ds-sticker-close: the camera stays close to it, as while it is turned (screenshots)
    float stickerScreenAt = -10f;     // when the picker last opened or closed (unscaled time)
    Vector2 stickerPointerAt;         // where the pointer was when the picker opened or a letter was picked
    bool stickerPointerMoved;         // it has moved since then: only now does pointing at a letter try it on
    int stickerSide;                  // the side of the gun the editor shows (StickerSides)
    bool stickerDragging;
    float stickerLook;                // how the sticker dragged is turned on the screen: that stays, whatever it is dragged onto
    float stickerCloseUntil = -1f;    // it was turned or sized a moment ago: the camera is close to it until then (unscaled time)
    bool stickerClose;
    string stickerDragChoice;         // the stickers while one is dragged, or turned or sized with a slider: saved when let go
    string stickerError;

    // Which way the gun is turned to show each of its sides (SkinPreview.PoseStickerEditor).
    static readonly (string Name, float Yaw, float Roll)[] StickerSides =
        { ("LEFT", 270f, 0f), ("TOP", 270f, 90f), ("RIGHT", 90f, 0f), ("BOTTOM", 270f, -90f) };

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
        stickerDragging = false;
        stickerDragChoice = null;
        stickerScreenAt = Time.unscaledTime;
        PickStickerPlace(slot, WeaponStickers.Chosen(inventoryWeapon));
        PointerSettles();
    }

    // Another place: the gun shows the side its letter is on.
    void PickStickerPlace(int slot, string letters)
    {
        stickerSlot = slot;
        stickerError = null;
        stickerSide = SideOf(WeaponStickers.AtPlacement(letters, slot));
        stickerCloseUntil = -1f;
    }

    // The side of the gun a sticker is on (StickerSides).
    static int SideOf(WeaponStickers.Placement placement) =>
        !placement.OnSurface ? 0 : placement.Normal.y > 0.8f ? 1 : placement.Normal.y < -0.8f ? 3 : placement.Normal.x > 0f ? 2 : 0;

    // A sticker turned or sized: kept until the slider is let go, and shown from near.
    string ChangePlacement(string letters, WeaponStickers.Placement placement)
    {
        stickerSide = SideOf(placement);
        stickerCloseUntil = Time.unscaledTime + 1.5f;
        return stickerDragChoice = WeaponStickers.WithPlacement(letters, stickerSlot, placement);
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
    // gold; clicking another picks that one), its turn and size, the 26 letters in rows of 9, 9 and 8, REMOVE and DONE. Pointing at a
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
        if (Event.current.type == EventType.Layout && !stickerDragging && GUIUtility.hotControl == 0) CommitStickerDrag();   // a slider let go
        string letters = stickerDragChoice ?? WeaponStickers.Chosen(weapon);
        char current = WeaponStickers.At(letters, stickerSlot);

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.6f));
        float w = 1044f, h = 900f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 18f, w, 44f), "CHOOSE A STICKER", 34, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x + 20f, y + 66f, w - 40f, 28f),
              $"{weapon.Name}  ·  Sticker {stickerSlot + 1} of {WeaponStickers.Slots}  ·  Drag on the weapon to place it", 20, Dim, TextAnchor.MiddleCenter);

        // The gun close up, with its 4 places beside it (the row reads like the stickers on the gun: slot 1 the front).
        var previewRect = new Rect(x + 40f, y + 104f, 480f, 300f);
        float rowWidth = WeaponStickers.Slots * StickerCell + (WeaponStickers.Slots - 1) * StickerGap;
        float rowLeft = previewRect.xMax + (x + w - 40f - previewRect.xMax - rowWidth) / 2f;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            var rect = new Rect(rowLeft + slot * (StickerCell + StickerGap), previewRect.y + 10f, StickerCell, StickerCell);
            if (StickerPlace(rect, letters, slot, slot == stickerSlot))
            {
                PickStickerPlace(slot, letters);
                return;
            }
        }

        var placement = WeaponStickers.AtPlacement(letters, stickerSlot);
        float size = placement.Size > 0f ? placement.Size : 1f;
        float turn = placement.Turn >= 180f ? placement.Turn - 360f : placement.Turn;   // upright in the middle of the slider
        float newTurn = StickerSlider(rowLeft, previewRect.y + 124f, rowWidth, $"TURN  {turn:0}°", turn, -180f, 174f, current != '\0');
        float newSize = StickerSlider(rowLeft, previewRect.y + 160f, rowWidth, $"SIZE  {size:0.00}×", size, 0.5f, 2f, current != '\0');
        if (current != '\0' && (!Mathf.Approximately(newTurn, turn) || !Mathf.Approximately(newSize, size)))
        {
            if (!Mathf.Approximately(newTurn, turn)) placement.Turn = Mathf.Repeat(SnapTurn(newTurn), 360f);
            if (!Mathf.Approximately(newSize, size)) placement.Size = Mathf.Round(newSize * 20f) / 20f;
            letters = ChangePlacement(letters, placement);
        }
        // The gun stands still: these turn it to its other sides, for a letter to be put there.
        float sideWidth = (rowWidth - 3f * StickerGap) / 4f;
        for (int side = 0; side < StickerSides.Length; side++)
            if (Button(new Rect(rowLeft + side * (sideWidth + StickerGap), previewRect.y + 200f, sideWidth, 44f), StickerSides[side].Name, side == stickerSide, true, 15))
            {
                stickerSide = side;
                stickerCloseUntil = -1f;
            }
        if (Button(new Rect(rowLeft, previewRect.y + 256f, rowWidth, 40f), "RESET PLACEMENT", false,
                   current != '\0' && (placement.OnSurface || placement.Turn != 0f || !Mathf.Approximately(size, 1f)), 16))
        {
            letters = WeaponStickers.WithPlacement(letters, stickerSlot, default);
            stickerDragChoice = null;
            WeaponStickers.Choose(weapon, letters);
            stickerSide = 0;   // where it is again
            stickerCloseUntil = -1f;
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
            bool unlocked = letter == current || Online.Owns("sticker", letter.ToString()) || WeaponStickers.RunOnly;
            DrawStickerPicture(new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - (unlocked ? 12f : 31f)), letter);
            if (!unlocked) Text(new Rect(rect.x, rect.yMax - 21f, rect.width, 19f), $"{WeaponStickers.Price} Tokens", 15, Gold, TextAnchor.MiddleCenter);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none) && !Online.Busy)
                SelectSticker(weapon, letters, letter, unlocked);
        }

        // The gun as it would look with the letter pointed at (as skins are tried on in the inventory), held on its
        // stickers' side while the picker is open, frame by frame, so slow frames do not turn it away.
        preview.Show(weapon, previewSkin ?? WeaponSkins.Equipped(weapon), !stickerDragging && pointed != '\0' ? WeaponStickers.With(letters, stickerSlot, pointed) : letters);
        if (!stickerDragging) stickerClose = Time.unscaledTime < stickerCloseUntil || stickerHeldClose;   // it stays as it is under a finger
        preview.PoseStickerEditor(StickerSides[stickerSide].Yaw, StickerSides[stickerSide].Roll, stickerClose ? stickerSlot : -1);
        GUI.DrawTexture(previewRect, preview.Texture);
        MoveStickerOnPreview(previewRect, weapon, letters);

        // In a match the first-person view shows the stickers' side only at a slant; inspecting the gun turns it.
        string seeThem = GameInput.Touch ? "In a match, tap the eye to look at them on your gun."
                                         : "In a match, press F (inspect) to look at them.";
        string turnIt = GameInput.Touch ? "Drag it on the gun to place it, turn it with TURN."
                                        : "Drag it on the gun to place it, turn it with TURN or the mouse wheel.";
        WrapLabel(new Rect(x + 50f, y + h - 138f, w - 100f, 50f),
                  stickerError ?? (Loc.T("Unlock each letter for 10 Tokens.") + " " + Loc.T(turnIt) + "\n" + Loc.T(seeThem)), 16, stickerError != null ? Danger : Dim);
        float by = y + h - 82f, bw = (w - 120f) / 2f;
        if (Button(new Rect(x + 40f, by, bw, 62f), "REMOVE", false, current != '\0', 24)) PutSticker(weapon, letters, '\0');
        if (Button(new Rect(x + 80f + bw, by, bw, 62f), "DONE", true, true, 24)) CloseStickerPicker();
    }

    // In steps of 3 degrees; near upright and near a quarter turn it is exactly that.
    static float SnapTurn(float degrees)
    {
        float quarter = Mathf.Round(degrees / 90f) * 90f;
        return Mathf.Abs(degrees - quarter) < 5f ? quarter : Mathf.Round(degrees / 3f) * 3f;
    }

    // Where the top of a letter that is not turned points in the picture, to a quarter turn: 0 up, 90 right, 180 down.
    float StickerLean(WeaponStickers.Placement placement)
    {
        if (!placement.OnSurface || preview.InPicture(placement.Normal).z > -0.35f) return 0f;   // it is not on the side shown
        Vector3 up = preview.InPicture(StickerSurface.Axes(placement.Normal).Up);
        return Mathf.Round(Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg / 90f) * 90f;
    }

    float StickerSlider(float x, float y, float w, string label, float value, float min, float max, bool enabled)
    {
        Label(new Rect(x, y, 136f, 30f), label, 16, Dim);
        bool wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && enabled;
        value = GUI.HorizontalSlider(new Rect(x + 145f, y + 9f, w - 145f, 24f), value, min, max);
        GUI.enabled = wasEnabled;
        return value;
    }

    void MoveStickerOnPreview(Rect rect, WeaponData weapon, string letters)
    {
        var e = Event.current;
        bool inside = rect.Contains(e.mousePosition);
        bool down = e.type == EventType.MouseDown && e.button == 0 || e.type == EventType.TouchDown;
        bool moved = e.type == EventType.MouseDrag || e.type == EventType.TouchMove;
        bool up = e.type == EventType.MouseUp && e.button == 0 || e.type == EventType.TouchUp;
        bool there = WeaponStickers.At(letters, stickerSlot) != '\0';
        if (e.type == EventType.ScrollWheel && inside && there && !stickerDragging)
        {
            var turned = WeaponStickers.AtPlacement(letters, stickerSlot);
            turned.Turn = Mathf.Repeat(turned.Turn + Mathf.Clamp(e.delta.y, -1f, 1f) * 15f, 360f);
            ChangePlacement(letters, turned);
            e.Use();
        }
        if (down && inside && there)
        {
            var placed = WeaponStickers.AtPlacement(letters, stickerSlot);
            stickerLook = placed.Turn + StickerLean(placed);
            stickerDragging = true;
        }
        if (!stickerDragging) return;
        if (inside && (down || moved))
        {
            var pos = e.mousePosition;
            var viewport = new Vector2((pos.x - rect.x) / rect.width, (rect.yMax - pos.y) / rect.height);
            if (preview.PickStickerSurface(viewport, out var hit))
            {
                hit.Size = WeaponStickers.AtPlacement(letters, stickerSlot).Size;
                hit.Turn = Mathf.Repeat(stickerLook - StickerLean(hit), 360f);
                stickerDragChoice = WeaponStickers.WithPlacement(letters, stickerSlot, hit);
            }
            e.Use();
        }
        if (up)
        {
            CommitStickerDrag();
            e.Use();
        }
    }

    void CommitStickerDrag()
    {
        if (stickerDragChoice != null) WeaponStickers.Choose(inventoryWeapon, stickerDragChoice);
        stickerDragChoice = null;
        stickerDragging = false;
    }

    void SelectSticker(WeaponData weapon, string letters, char letter, bool unlocked)
    {
        stickerError = null;
        if (unlocked)
        {
            PutSticker(weapon, letters, letter);
            return;
        }
        if (!Accounts.IsOnline)
        {
            OpenAccount("Log in online to unlock stickers with Tokens", online: true);
            return;
        }
        int slot = stickerSlot;
        string account = Accounts.CurrentId;
        Online.BuySkin("sticker", letter.ToString(), false, problem =>
        {
            if (inventoryWeapon != weapon || stickerSlot != slot || Accounts.CurrentId != account) return;
            stickerError = problem;
            if (problem == null) PutSticker(weapon, WeaponStickers.Chosen(weapon), letter);
        });
    }

    void PutSticker(WeaponData weapon, string letters, char letter)
    {
        string after = WeaponStickers.With(letters, stickerSlot, letter);
        WeaponStickers.Choose(weapon, after);
        PointerSettles();   // the letter under the pointer is not tried on again at the next place
        if (letter == '\0') return;
        SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
    }

    // Back to the inventory, whose preview stays on the stickers for a moment.
    void CloseStickerPicker()
    {
        CommitStickerDrag();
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

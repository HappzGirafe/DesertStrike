using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stickers on guns: up to 4 letters chosen per weapon in the inventory, with optional surface placement, size and turn
/// (since 1.22.14; older games show such a letter upright).
/// Legacy letters are the prefix ("AB_C"). Older games still show those letters in their original slots.
///
/// Saved on this computer like the guest's skins (PlayerPrefs, not accounts.json, which an older game rewrites
/// without them): the guest's, and each account's own. Other players see them in LAN games: a client's Hello ends with
/// its choices, and the host sends every gun's stickers to the games that know them (NetSession.Stickers.cs). Where
/// they go on each model: <see cref="StickerSpots"/>.
/// </summary>
public static class WeaponStickers
{
    public const int Slots = 4;
    public const int Price = 10;
    public const int MaxText = 1024;
    const int PlacementBytes = 8;
    public const float TurnStep = 1.5f;   // what a turn is kept in, in degrees
    public const char Empty = '_';
    const string PrefsPrefix = "DesertStrike.stickers.";

    public struct Placement
    {
        public Vector3 Anchor, Normal;  // normalized gun bounds and outward direction
        public bool OnSurface;
        public float Size;
        public float Turn;              // degrees clockwise, as whoever looks at the sticker sees it (0 to 360)
    }

    /// <summary>Goes up whenever what a gun shows may have changed (a choice, a log-in, the host's table), so the guns
    /// already built look again.</summary>
    public static int Version { get; private set; }

    /// <summary>-ds-stickers: this run uses only the stickers given there; nothing saved is read or written (tests).</summary>
    public static bool RunOnly
    {
        get
        {
            Init();
            return runChoices != null;
        }
    }

    static bool ready;
    static Dictionary<string, string> runChoices;   // -ds-stickers: weapon id -> letters, for this run only
    static readonly Dictionary<string, string> saved = new Dictionary<string, string>();   // PlayerPrefs key -> letters

    static void Init()
    {
        if (ready) return;
        ready = true;
        Accounts.Changed += Changed;   // another account (or the guest): other stickers
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-ds-stickers");   // -ds-stickers "<weapon>=<letters>;all=<letters>" or none
        if (at < 0) return;
        runChoices = ParseSpec(at + 1 < args.Length ? args[at + 1] : "none");
        Debug.Log($"[Stickers] This run only (-ds-stickers): {(runChoices.Count > 0 ? Encode(runChoices) : "none")}");
    }

    /// <summary>What guns show may have changed: the ones already built look again.</summary>
    public static void Changed() => Version++;

    /// <summary>Whether a weapon can have stickers: every gun, not the knives (nor the C4).</summary>
    public static bool Allowed(WeaponData weapon) => weapon != null && !weapon.IsMelee && !weapon.IsGrenade;

    /// <summary>The letters as a gun keeps them: the first 4 characters, a-z made A-Z, anything else an empty place,
    /// trailing empty places left off ("ab" -> "AB", "a-c!" -> "A_C", "__" -> "").</summary>
    public static string Clean(string letters)
    {
        if (string.IsNullOrEmpty(letters)) return "";
        var chars = new char[Math.Min(Slots, letters.Length)];
        int length = 0;
        for (int i = 0; i < chars.Length; i++)
        {
            char c = letters[i];
            if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
            chars[i] = c >= 'A' && c <= 'Z' ? c : Empty;
            if (chars[i] != Empty) length = i + 1;
        }
        string clean = new string(chars, 0, length);
        return letters.Length > Slots && letters[Slots] == '~' ? Pack(clean, Unpack(letters)) : clean;
    }

    /// <summary>The letter in a place ('A'..'Z'), or '\0' when the place is empty.</summary>
    public static char At(string letters, int slot) =>
        letters != null && slot >= 0 && slot < letters.Length && letters[slot] >= 'A' && letters[slot] <= 'Z' ? letters[slot] : '\0';

    /// <summary>The letters with one place set to <paramref name="letter"/> ('\0' or '_' empties it).</summary>
    public static string With(string letters, int slot, char letter)
    {
        string clean = Clean(letters);
        var chars = clean.Substring(0, Math.Min(Slots, clean.Length)).PadRight(Slots, Empty).ToCharArray();
        if (slot >= 0 && slot < Slots) chars[slot] = letter == '\0' ? Empty : letter;
        return Pack(Clean(new string(chars)), Unpack(clean));
    }

    public static Placement AtPlacement(string letters, int slot) =>
        slot >= 0 && slot < Slots ? Unpack(letters)[slot] : default;

    public static string WithPlacement(string letters, int slot, Placement placement)
    {
        if (At(letters, slot) == '\0' || slot >= Slots) return letters;
        var placements = Unpack(letters);
        placements[slot] = placement;
        return Pack(letters.Substring(0, Math.Min(Slots, letters.Length)).TrimEnd(Empty), placements);
    }

    static Placement[] Unpack(string text)
    {
        var placements = new Placement[Slots];
        if (text == null || text.Length <= Slots || text[Slots] != '~' || text.Length > 49) return placements;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(text.Substring(Slots + 1)); }
        catch (FormatException) { return placements; }
        if (bytes.Length % PlacementBytes != 0 || bytes.Length > PlacementBytes * Slots) return placements;
        for (int i = 0; i < bytes.Length; i += PlacementBytes)
        {
            int slot = bytes[i] & 3;
            var n = new Vector3(bytes[i + 4] / 127.5f - 1f, bytes[i + 5] / 127.5f - 1f, bytes[i + 6] / 127.5f - 1f);
            int turn = bytes[i] >> 3;   // see Pack; 0: not turned, as in games before 1.22.14
            if (turn > 0) turn = (turn - 1) * 8 + (bytes[i + 4] & 1) + (bytes[i + 5] & 1) * 2 + (bytes[i + 6] & 1) * 4;
            placements[slot] = new Placement
            {
                Anchor = new Vector3(bytes[i + 1], bytes[i + 2], bytes[i + 3]) / 255f,
                Normal = n.normalized,
                OnSurface = (bytes[i] & 4) != 0 && n.sqrMagnitude > 0.5f,
                Size = Mathf.Clamp(bytes[i + 7] / 100f, 0.5f, 2f),
                Turn = Mathf.Repeat(turn * TurnStep, 360f),
            };
        }
        return placements;
    }

    static byte UnitByte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

    // 8 bytes a letter: which one it is (bits 0 and 1) and whether it was put somewhere (bit 2), where (3), which way that
    // looks (3), the size. A longer text would make older games forget every placement on the gun, so the turn is in bits
    // they do not look at, or that hardly matter: the first byte's other five (0: not turned) and the lowest one of each
    // of the three for the direction.
    static string Pack(string letters, Placement[] placements)
    {
        var bytes = new List<byte>();
        for (int slot = 0; slot < Slots; slot++)
        {
            var p = placements[slot];
            float size = p.Size > 0f ? p.Size : 1f;
            int turn = TurnSteps(p.Turn);
            if (At(letters, slot) == '\0' || (!p.OnSurface && Mathf.Approximately(size, 1f) && turn == 0)) continue;
            byte Direction(float value, int bit) => turn == 0 ? UnitByte(value * 0.5f + 0.5f) : (byte)(UnitByte(value * 0.5f + 0.5f) & 254 | turn >> bit & 1);
            bytes.Add((byte)(slot | (p.OnSurface ? 4 : 0) | (turn == 0 ? 0 : (turn >> 3) + 1 << 3)));
            bytes.Add(UnitByte(p.Anchor.x)); bytes.Add(UnitByte(p.Anchor.y)); bytes.Add(UnitByte(p.Anchor.z));
            bytes.Add(Direction(p.Normal.x, 0));
            bytes.Add(Direction(p.Normal.y, 1));
            bytes.Add(Direction(p.Normal.z, 2));
            bytes.Add((byte)Mathf.RoundToInt(Mathf.Clamp(size, 0.5f, 2f) * 100f));
        }
        return bytes.Count == 0 ? letters : letters.PadRight(Slots, Empty) + "~" + Convert.ToBase64String(bytes.ToArray());
    }

    // 0 to 239: a whole turn is 240 steps.
    static int TurnSteps(float degrees)
    {
        int all = Mathf.RoundToInt(360f / TurnStep);
        return Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) / TurnStep) % all;
    }

    /// <summary>How many places have a sticker.</summary>
    public static int Count(string letters)
    {
        int count = 0;
        for (int slot = 0; slot < Slots; slot++)
            if (At(letters, slot) != '\0') count++;
        return count;
    }

    // ----------------------------------------------------------------- this player's choice

    /// <summary>The stickers this player chose for a weapon ("" none): the logged-in account's, else the guest's.</summary>
    public static string Chosen(WeaponData weapon)
    {
        if (!Allowed(weapon) || Edition.Demo) return "";   // the demo has no inventory, so no stickers of its own
        Init();
        if (runChoices != null) return runChoices.TryGetValue(weapon.Id, out var run) ? run : "";
        string key = PrefsKey(weapon);
        if (!saved.TryGetValue(key, out var letters))
        {
            letters = Clean(PlayerPrefs.GetString(key, ""));
            saved[key] = letters;
        }
        return letters;
    }

    /// <summary>Puts stickers on a weapon for the logged-in account, or for the guest; saved at once (free, no
    /// account needed). With -ds-stickers only this run's choice changes.</summary>
    public static void Choose(WeaponData weapon, string letters)
    {
        if (!Allowed(weapon) || Edition.Demo) return;
        Init();
        letters = Clean(letters);
        if (runChoices != null)
        {
            if (letters.Length > 0) runChoices[weapon.Id] = letters;
            else runChoices.Remove(weapon.Id);
        }
        else
        {
            string key = PrefsKey(weapon);
            PlayerPrefs.SetString(key, letters);
            PlayerPrefs.Save();
            saved[key] = letters;
        }
        Changed();
        Debug.Log($"[Stickers] {weapon.Name}: {(letters.Length > 0 ? letters : "none")}{(runChoices != null ? " (this run only)" : "")}");
    }

    /// <summary>weapon id -> letters, for every weapon this player put stickers on.</summary>
    public static Dictionary<string, string> ChosenAll()
    {
        var choices = new Dictionary<string, string>();
        foreach (var weapon in WeaponData.All)
        {
            string letters = Chosen(weapon);
            if (letters.Length > 0) choices[weapon.Id] = letters;
        }
        return choices;
    }

    /// <summary>A new account on this computer starts with the guest's stickers, as it does with the guest's skins.</summary>
    public static void CopyGuestTo(string accountId)
    {
        if (string.IsNullOrEmpty(accountId) || Edition.Demo || RunOnly) return;   // a test run saves nothing
        bool any = false;
        foreach (var weapon in WeaponData.All)
        {
            if (!Allowed(weapon)) continue;
            string letters = Clean(PlayerPrefs.GetString(PrefsPrefix + weapon.Id, ""));
            if (letters.Length == 0) continue;
            string key = PrefsPrefix + SafeId(accountId) + "." + weapon.Id;
            PlayerPrefs.SetString(key, letters);
            saved[key] = letters;
            any = true;
        }
        if (any) PlayerPrefs.Save();
    }

    static string PrefsKey(WeaponData weapon) =>
        Accounts.LoggedIn ? PrefsPrefix + SafeId(Accounts.CurrentId) + "." + weapon.Id : PrefsPrefix + weapon.Id;

    // Account ids are 12 hex digits (accounts on this computer) or the online server's: anything else in them becomes
    // '_'. Weapon ids have no dots, so a guest's key never looks like an account's.
    static string SafeId(string id)
    {
        var chars = (id ?? "").ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            bool plain = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
            if (!plain) chars[i] = '_';
        }
        return chars.Length > 0 ? new string(chars) : "_";
    }

    // ----------------------------------------------------------------- over the network

    /// <summary>"ak47=AB_C;awp=Z": the choices as a client's Hello carries them (weapon ids in shop order; weapons
    /// without stickers left out).</summary>
    public static string Encode(Dictionary<string, string> choices)
    {
        if (choices == null) return "";
        var parts = new List<string>();
        foreach (var weapon in WeaponData.All)
        {
            if (!Allowed(weapon) || !choices.TryGetValue(weapon.Id, out var letters)) continue;
            letters = Clean(letters);
            if (letters.Length > 0) parts.Add(weapon.Id + "=" + letters);
        }
        return string.Join(";", parts);
    }

    /// <summary>The choices from <see cref="Encode"/>'s text; anything that is not a gun with stickers is left out.</summary>
    public static Dictionary<string, string> Decode(string text)
    {
        var choices = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(text) || text.Length > MaxText) return choices;
        foreach (var part in text.Split(';', ','))
        {
            int split = part.IndexOf('=');
            if (split <= 0) continue;
            var weapon = WeaponData.Find(part.Substring(0, split).Trim());
            string letters = Clean(part.Substring(split + 1).Trim());
            if (Allowed(weapon) && letters.Length > 0) choices[weapon.Id] = letters;
        }
        return choices;
    }

    // -ds-stickers: "<weapon>=<letters>" parts (a weapon id or name, or "all" for every gun; later parts win), or "none".
    static Dictionary<string, string> ParseSpec(string spec)
    {
        var choices = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(spec) || spec.StartsWith("-") || spec.Equals("none", StringComparison.OrdinalIgnoreCase)) return choices;
        foreach (var part in spec.Split(';', ','))
        {
            int split = part.IndexOf('=');
            if (split <= 0) continue;
            string name = part.Substring(0, split).Trim();
            string letters = Clean(part.Substring(split + 1).Trim());
            foreach (var weapon in WeaponData.All)
            {
                bool named = name.Equals("all", StringComparison.OrdinalIgnoreCase) || weapon == WeaponData.Find(name);
                if (!named || !Allowed(weapon)) continue;
                if (letters.Length > 0) choices[weapon.Id] = letters;
                else choices.Remove(weapon.Id);
            }
        }
        return choices;
    }

    // ----------------------------------------------------------------- what each gun shows

    /// <summary>A person's carried guns as the host lists them (Msg.Stickers): the weapon in each slot (its place in
    /// <see cref="WeaponData.All"/>, 255 none) and its stickers.</summary>
    public struct Carried : IEquatable<Carried>
    {
        public int Primary, Secondary;
        public string PrimaryLetters, SecondaryLetters;

        public bool Equals(Carried other) => Primary == other.Primary && Secondary == other.Secondary
                                             && PrimaryLetters == other.PrimaryLetters && SecondaryLetters == other.SecondaryLetters;
    }

    /// <summary>A network client whose host sends stickers (a Msg.Stickers has come): the host's table says what
    /// everyone's guns show. False with a host from before stickers, and when not in a network game.</summary>
    public static bool FromHost { get; private set; }

    static Dictionary<int, Carried> hostGuns = new Dictionary<int, Carried>();   // by NetId
    static Dictionary<int, string> hostDrops = new Dictionary<int, string>();    // guns on the ground, by their id

    /// <summary>
    /// The stickers a carried gun shows ("" none). On a client whose host sends them: the host's table (until a new
    /// gun is in it, this player's own guns show its own choice and everyone else's none). Otherwise the ones it came
    /// with when it was picked up, else its owner's choice (bots have none).
    /// </summary>
    public static string Of(Combatant combatant, WeaponInstance gun)
    {
        if (gun == null || !Allowed(gun.Data)) return "";
        if (combatant != null && combatant.IsMirror && FromHost)
        {
            if (hostGuns.TryGetValue(combatant.NetId, out var carried))
            {
                int index = WeaponData.IndexOf(gun.Data);
                if (gun.Data.Slot == WeaponSlot.Primary && carried.Primary == index) return carried.PrimaryLetters ?? "";
                if (gun.Data.Slot == WeaponSlot.Secondary && carried.Secondary == index) return carried.SecondaryLetters ?? "";
            }
            if (!combatant.IsPlayer) return "";
        }
        return gun.Stickers ?? ChoiceOf(combatant, gun.Data);
    }

    static string ChoiceOf(Combatant combatant, WeaponData weapon) =>
        combatant != null && combatant.StickerChoices != null && combatant.StickerChoices.TryGetValue(weapon.Id, out var letters)
            ? Clean(letters)
            : "";

    /// <summary>A network client: the stickers of a gun on the ground, as the host's table says ("" none or not known).</summary>
    public static string HostDrop(int id) => FromHost && hostDrops.TryGetValue(id, out var letters) ? letters : "";

    /// <summary>A network client: the host's newest table. True (and the guns look again) when it differs.</summary>
    public static bool SetFromHost(Dictionary<int, Carried> guns, Dictionary<int, string> drops)
    {
        bool changed = !FromHost || !Same(guns, hostGuns) || !Same(drops, hostDrops);
        FromHost = true;
        hostGuns = guns;
        hostDrops = drops;
        if (changed) Changed();
        return changed;
    }

    /// <summary>A network client, at a match's start and end: the table goes (NetIds start again), the host still
    /// sends stickers.</summary>
    public static void ClearHostTable()
    {
        if (hostGuns.Count == 0 && hostDrops.Count == 0) return;
        hostGuns = new Dictionary<int, Carried>();
        hostDrops = new Dictionary<int, string>();
        Changed();
    }

    /// <summary>Not a network client any more (or not yet): guns show their own stickers again.</summary>
    public static void ForgetHost()
    {
        if (!FromHost && hostGuns.Count == 0 && hostDrops.Count == 0) return;
        FromHost = false;
        hostGuns = new Dictionary<int, Carried>();
        hostDrops = new Dictionary<int, string>();
        Changed();
    }

    static bool Same<T>(Dictionary<int, T> a, Dictionary<int, T> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var pair in a)
            if (!b.TryGetValue(pair.Key, out var other) || !EqualityComparer<T>.Default.Equals(pair.Value, other)) return false;
        return true;
    }

    // ----------------------------------------------------------------- pictures

    const float MipBias = -0.8f;   // the pictures' mipmaps are taken this much sharper than usual (see Picture)
    static readonly Dictionary<char, Texture2D> pictures = new Dictionary<char, Texture2D>();
    static readonly Dictionary<char, Material> materials = new Dictionary<char, Material>();
    static Texture2D plain;

    /// <summary>A letter's sticker picture (Resources/Stickers/&lt;letter&gt;.png), or null when the game does not have it.</summary>
    public static Texture2D Picture(char letter)
    {
        if (letter < 'A' || letter > 'Z') return null;
        if (!pictures.TryGetValue(letter, out var picture))
        {
            picture = Resources.Load<Texture2D>("Stickers/" + letter);
            if (picture == null) Debug.LogWarning($"[Stickers] Stickers/{letter}.png is missing: a plain sticker shows instead");
            // A gun's letters are 30-50 pixels tall in first person, where the usual mipmap blurs the thin dark band along
            // their edge away and leaves a pale shape on a light gun: a sharper one keeps it.
            else picture.mipMapBias = MipBias;
            pictures[letter] = picture;
        }
        return picture;
    }

    // How bright the stickers are drawn on guns, against their pictures (1: just as the pictures). The light lilac
    // letters were nearly as bright as light skins (Desert Camo, Arctic) and the digle's slide, so at the 30-70 pixels
    // they take up in a match only their thin dark edge showed. A little darker they stand out on those, and they stay
    // far lighter than dark guns. The inventory's tiles and the picker draw the pictures themselves, as they are.
    const float Shade = 0.85f;
    static float shade = -1f;   // Shade, or this run's -ds-sticker-shade

    /// <summary>The material of a letter's sticker on a gun: a cut-out (the picture's see-through parts are not drawn),
    /// copied from the saved Resources/DesertStrike/Cutout.mat, so builds keep its shader.</summary>
    public static Material MaterialFor(char letter)
    {
        if (!materials.TryGetValue(letter, out var material) || material == null)
        {
            float grey = DrawnShade();
            material = Effects.SurfaceMaterial(new Color(grey, grey, grey), Picture(letter) ?? Plain(), 0.3f, 0f, alpha: "MASK", cutoff: 0.5f);
            material.name = "Sticker " + letter;
            materials[letter] = material;
        }
        return material;
    }

    // Shade, unless the run says otherwise: -ds-sticker-shade <0.3-1> (tests; 1 shows the stickers as bright as before).
    static float DrawnShade()
    {
        if (shade >= 0f) return shade;
        shade = Shade;
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-ds-sticker-shade");
        if (at >= 0 && at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float,
                                                               System.Globalization.CultureInfo.InvariantCulture, out float value))
        {
            shade = Mathf.Clamp(value, 0.3f, 1f);
            Debug.Log($"[Stickers] This run draws them at {shade:0.00} of their pictures' brightness (-ds-sticker-shade)");
        }
        return shade;
    }

    // A plain lilac sticker with a dark edge, for a letter whose picture is missing.
    static Texture2D Plain()
    {
        if (plain != null) return plain;
        const int size = 64;
        plain = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Plain sticker" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance inside a square with round corners (radius 12 px, 4 px from the picture's edge).
                float qx = Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - 16f), qy = Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - 16f);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 12f;
                pixels[y * size + x] = outside > 0f ? new Color32(60, 53, 66, 0)
                                     : outside > -5f ? new Color32(60, 53, 66, 255)
                                     : new Color32(214, 199, 221, 255);
            }
        plain.SetPixels32(pixels);
        plain.Apply(true, true);
        return plain;
    }
}

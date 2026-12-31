using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Puts a gun's stickers (<see cref="WeaponStickers"/>) on it: one small mesh per place, a 7x7 grid that follows the
/// surface 1 mm off it (a decal), in the 4 places <see cref="StickerSearch"/> works out from the gun's triangles.
///
/// The game's own models come with their places worked out in the editor before each build (Resources/StickerPlaces.txt,
/// written by StickerPlacesBuilder), so a gun with stickers costs no more to build than one without. A skin's model from
/// another game, or a model changed since, is looked at the first time a gun with stickers is built from it (a few ms,
/// within a work limit). A model's places are kept for the session and shared by every gun built from it.
/// </summary>
public static class StickerSpots
{
    /// <summary>The stored places' file, in Resources (without its .txt).</summary>
    public const string TablePath = "StickerPlaces";
    const string TableHeader = "# StickerPlaces 1";   // the format; a file from another one is not read

    // A model's places: the sticker meshes (in the gun root's space; null where no place was found) and their box.
    sealed class Entry
    {
        public readonly Mesh[] Meshes = new Mesh[WeaponStickers.Slots];
        public bool HasPlaces;
        public Bounds Bounds;

        public bool Lost
        {
            get
            {
                foreach (var mesh in Meshes)
                    if (!ReferenceEquals(mesh, null) && mesh == null) return true;   // destroyed: made again
                return false;
            }
        }
    }

    static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
    static readonly Dictionary<string, StickerSurface> surfaces = new Dictionary<string, StickerSurface>();
    static Dictionary<string, string> table;   // the stored places: model key -> its line of StickerPlaces.txt

    /// <summary>-ds-sticker-spots: each model's places are logged as they are found (tests).</summary>
    public static bool Verbose;

    // A game without graphics (the online game server) draws no stickers.
    static bool Drawing => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

    /// <summary>Puts stickers on a gun that WeaponModels has just built and fitted under <paramref name="root"/>: one
    /// "Sticker n" object per place with a letter.</summary>
    public static void Add(Transform root, WeaponData weapon, WeaponSkin skin, string letters)
    {
        if (root == null || !WeaponStickers.Allowed(weapon) || string.IsNullOrEmpty(letters) || !Drawing) return;
        Entry entry = null;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            char letter = WeaponStickers.At(letters, slot);
            if (letter == '\0') continue;
            var placement = WeaponStickers.AtPlacement(letters, slot);
            Mesh mesh = null;
            bool owned = false;
            if (placement.OnSurface || placement.Turn != 0f || (placement.Size > 0f && !Mathf.Approximately(placement.Size, 1f)))
            {
                Mesh original = placement.OnSurface ? null : (entry ??= PlacesOf(root, weapon, skin)).Meshes[slot];
                mesh = Surface(root, weapon, skin).Project(placement, original, weapon.Slot == WeaponSlot.Primary);
                owned = mesh != null;
            }
            mesh ??= (entry ??= PlacesOf(root, weapon, skin)).Meshes[slot];
            if (mesh == null) continue;
            // Not named "Grip...": ViewModelInspect.HandPivot and KarambitSpin look for those.
            var sticker = new GameObject("Sticker " + (slot + 1));
            sticker.transform.SetParent(root, false);
            sticker.AddComponent<MeshFilter>().sharedMesh = mesh;
            if (owned) sticker.AddComponent<PlacedStickerMesh>().Mesh = mesh;
            var renderer = sticker.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = WeaponStickers.MaterialFor(letter);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static StickerSurface Surface(Transform root, WeaponData weapon, WeaponSkin skin)
    {
        string key = ModelKey(weapon, skin ?? WeaponSkins.DefaultFor(weapon));
        if (!surfaces.TryGetValue(key, out var surface)) surfaces[key] = surface = new StickerSurface(root);
        return surface;
    }

    public static bool Pick(Transform root, WeaponData weapon, WeaponSkin skin, Ray worldRay, out WeaponStickers.Placement hit)
    {
        var ray = new Ray(root.InverseTransformPoint(worldRay.origin), root.InverseTransformDirection(worldRay.direction));
        return Surface(root, weapon, skin).Pick(ray, out hit);
    }

    /// <summary>The box (in <paramref name="root"/>'s space) round all the model's places, with stickers or not: the
    /// inventory's preview moves in on it. False for knives, without graphics, and when the model has no places.</summary>
    public static bool PlaceBounds(Transform root, WeaponData weapon, WeaponSkin skin, out Bounds bounds)
    {
        bounds = default;
        if (root == null || !WeaponStickers.Allowed(weapon) || !Drawing) return false;
        var entry = PlacesOf(root, weapon, skin);
        bounds = entry.Bounds;
        return entry.HasPlaces;
    }

    static Entry PlacesOf(Transform root, WeaponData weapon, WeaponSkin skin)
    {
        skin ??= WeaponSkins.DefaultFor(weapon);
        string key = ModelKey(weapon, skin);
        if (cache.TryGetValue(key, out var entry) && !entry.Lost) return entry;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string model = WeaponSkins.ModelPath(weapon, skin) ?? "boxes";
        StickerSearch.Places places;
        bool stored;
        try
        {
            places = Stored(key, Fingerprint(root));
            stored = places != null;
            if (!stored) places = StickerSearch.Find(PartsOf(root), weapon.Slot == WeaponSlot.Primary, StickerSearch.RulesFor(key));
            entry = MakeEntry(places);
        }
        catch (System.Exception e)
        {
            // Stickers are an extra: a model whose places cannot be worked out gets none (and is not looked at again),
            // and its gun is built all the same.
            Debug.LogWarning($"[Stickers] {weapon.Name} / {model}: no places ({e.GetType().Name}: {e.Message})");
            cache[key] = entry = new Entry();
            return entry;
        }
        if (!stored)
        {
            if (places.TooHeavy)
                Debug.LogWarning($"[Stickers] {weapon.Name} / {model}: model too heavy for stickers ({places.Triangles} triangles)");
            else if (places.OutOfWork)
                Debug.LogWarning($"[Stickers] {weapon.Name} / {model}: the search for places ran out of work steps (budget): {places.Count} places");
            else if (places.Count < WeaponStickers.Slots)
                Debug.Log($"[Stickers] {weapon.Name} / {model}: {places.Count} places for stickers");
        }
        cache[key] = entry;   // "no places" is kept too: such a model is not looked at again
        // A model looked at while the game runs (a skin from another game) is logged with the time it took, once.
        if (Verbose || !stored)
            Debug.Log($"[Stickers] {weapon.Name} / {model}: {Describe(places)}, {(stored ? "stored" : "worked out now")}, {clock.Elapsed.TotalMilliseconds:0.0} ms");
        return entry;
    }

    /// <summary>A model's key: guns built from the same model have the same places. Every skin that only paints the
    /// weapon's default model shares them; a skin with its own model (or its own turn or place in the hand) has its own.</summary>
    public static string ModelKey(WeaponData weapon, WeaponSkin skin) =>
        weapon.Id + "|" + (WeaponSkins.ModelPath(weapon, skin) ?? "boxes") + "|"
        + Text(skin != null ? skin.Rotation : Vector3.zero) + "|" + Text(skin != null ? skin.Offset : Vector3.zero);

    static string Text(Vector3 v) =>
        string.Format(CultureInfo.InvariantCulture, "{0:F4},{1:F4},{2:F4}", v.x, v.y, v.z);

    /// <summary>"4 places in a row, size 0.047 m, z ..., y ..., 108578 steps": for the logs.</summary>
    public static string Describe(StickerSearch.Places places)
    {
        string zs = "", ys = "";
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            zs += places.Found[slot] ? string.Format(CultureInfo.InvariantCulture, " {0:+0.000;-0.000}", places.Centres[slot].x) : " -";
            ys += places.Found[slot] ? string.Format(CultureInfo.InvariantCulture, " {0:+0.000;-0.000}", places.Centres[slot].y) : " -";
        }
        return $"{places.Count} places{(places.Row ? " in a row" : "")}, size {places.Size.ToString("0.000", CultureInfo.InvariantCulture)} m, z{zs}, y{ys}"
               + (places.Work > 0 ? $", {places.Work} steps" : "");
    }

    // ----------------------------------------------------------------- the gun's triangles

    static readonly HashSet<Mesh> warnedUnreadable = new HashSet<Mesh>();

    // The 12 triangles of a box, for a mesh whose triangles cannot be read (exact for the box models' cubes).
    static readonly int[] BoxTriangles =
        { 0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 };

    /// <summary>A built gun's parts as the search reads them: each mesh's corners in the gun root's space, its
    /// triangles, and whether it is a Main part (named Main or Slide). Stickers already on it are left out, and so is a
    /// muffler: stickers stay where they were before the USP had one, in older games too.</summary>
    public static List<StickerSearch.Part> PartsOf(Transform root)
    {
        var parts = new List<StickerSearch.Part>();
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || NotForStickers(filter)) continue;
            Matrix4x4 toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var part = new StickerSearch.Part { Main = filter.name.StartsWith("Main") || filter.name.StartsWith("Slide") };
            if (mesh.isReadable)
            {
                mesh.GetVertices(vertices);
                part.Points = new Vector3[vertices.Count];
                for (int i = 0; i < part.Points.Length; i++) part.Points[i] = toRoot.MultiplyPoint3x4(vertices[i]);
                var all = new List<int>();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    mesh.GetTriangles(indices, sub);
                    all.AddRange(indices);
                }
                part.Triangles = all.ToArray();
                // Mirrored in Blender (a scale below zero, as most of the game's guns have): the corners of its triangles go
                // round the other way here, and StickerSurface would take its outside for its inside.
                if (toRoot.determinant < 0f)
                    for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
                        (part.Triangles[t + 1], part.Triangles[t + 2]) = (part.Triangles[t + 2], part.Triangles[t + 1]);
            }
            else
            {
                // Its box instead (a model added without Read/Write: see SkinIndexBuilder).
                if (warnedUnreadable.Add(mesh)) Debug.LogWarning($"[Stickers] Mesh '{mesh.name}' cannot be read: its box stands in for it");
                Bounds b = mesh.bounds;
                part.Points = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    part.Points[i] = toRoot.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 4) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 1) == 0 ? -1f : 1f)));
                part.Triangles = BoxTriangles;
            }
            parts.Add(part);
        }
        return parts;
    }

    static bool NotForStickers(MeshFilter filter) =>
        filter.name.StartsWith("Sticker") || filter.name.StartsWith(WeaponModels.Muffler);

    /// <summary>
    /// What a model's stored places were worked out for, without reading its triangles: each part's name, vertex and
    /// index counts, box, and place within the model, all as the model file has them. A model changed since the build
    /// no longer matches, and is looked at again. The model's own fit to the gun (WeaponModels) is left out: it comes
    /// out a hair different wherever in the world the gun is built, while the places it gives do not, to well under a
    /// millimetre.
    /// </summary>
    public static string Fingerprint(Transform root)
    {
        var text = new StringBuilder();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || NotForStickers(filter)) continue;
            long indexCount = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) indexCount += mesh.GetIndexCount(sub);
            text.Append(filter.name).Append(' ').Append(mesh.vertexCount).Append(' ').Append(indexCount);
            Bounds box = mesh.bounds;
            Append3(text, box.center);
            Append3(text, box.size);
            // Its place in the model: each transform up to the model's own (which the fit sets), as stored.
            for (var t = filter.transform; t != null && t != root && t.parent != root; t = t.parent)
            {
                Append3(text, t.localPosition);
                Append3(text, t.localScale);
                Quaternion turn = t.localRotation;
                Append3(text, new Vector3(turn.x, turn.y, turn.z));
                Append3(text, new Vector3(turn.w, 0f, 0f));
            }
            text.Append(';');
        }
        // FNV-1a: a short, steady number for the whole text.
        uint hash = 2166136261;
        foreach (char c in text.ToString()) hash = (hash ^ c) * 16777619;
        return hash.ToString("x8");
    }

    static void Append3(StringBuilder text, Vector3 v)
    {
        text.Append(' ').Append(v.x.ToString("F4", CultureInfo.InvariantCulture)).Append(' ').Append(v.y.ToString("F4", CultureInfo.InvariantCulture))
            .Append(' ').Append(v.z.ToString("F4", CultureInfo.InvariantCulture));
    }

    // ----------------------------------------------------------------- the stored places

    /// <summary>
    /// One model's line of StickerPlaces.txt (StickerPlacesBuilder writes them): its key, its fingerprint, the size,
    /// whether the places make a row, then per slot "z y" and the 49 x of the surface under its grid, or "-". Tab
    /// between fields, invariant numbers.
    /// </summary>
    public static string Line(string key, string fingerprint, StickerSearch.Places places)
    {
        var line = new StringBuilder();
        line.Append(key).Append('\t').Append(fingerprint).Append('\t').Append(places.Size.ToString("R", CultureInfo.InvariantCulture))
            .Append('\t').Append(places.Row ? '1' : '0');
        for (int slot = 0; slot < StickerSearch.Slots; slot++)
        {
            line.Append('\t');
            if (!places.Found[slot])
            {
                line.Append('-');
                continue;
            }
            line.Append(places.Centres[slot].x.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                .Append(places.Centres[slot].y.ToString("R", CultureInfo.InvariantCulture));
            foreach (float x in places.Surface[slot]) line.Append(' ').Append(x.ToString("R", CultureInfo.InvariantCulture));
        }
        return line.ToString();
    }

    /// <summary>The first line of StickerPlaces.txt.</summary>
    public static string Header => TableHeader;

    // A model's stored places, when the file has them for this key and fingerprint; null otherwise (or when its line
    // cannot be read).
    static StickerSearch.Places Stored(string key, string fingerprint)
    {
        if (table == null)
        {
            table = new Dictionary<string, string>();
            var file = Resources.Load<TextAsset>(TablePath);
            string[] lines = file != null ? file.text.Split('\n') : new string[0];
            if (lines.Length > 0 && lines[0].TrimEnd('\r') == TableHeader)
                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i].TrimEnd('\r');
                    int tab = line.IndexOf('\t');
                    if (tab > 0) table[line.Substring(0, tab)] = line;
                }
            else if (file != null) Debug.LogWarning($"[Stickers] {TablePath}.txt is not in this game's format: places are worked out as guns are built");
            if (file != null) Resources.UnloadAsset(file);
        }
        if (!table.TryGetValue(key, out string stored)) return null;
        try
        {
            var fields = stored.Split('\t');
            if (fields.Length != 4 + StickerSearch.Slots || fields[1] != fingerprint) return null;
            var places = new StickerSearch.Places { Size = Number(fields[2]), Row = fields[3] == "1" };
            for (int slot = 0; slot < StickerSearch.Slots; slot++)
            {
                if (fields[4 + slot] == "-") continue;
                var numbers = fields[4 + slot].Split(' ');
                if (numbers.Length != 2 + StickerSearch.Side * StickerSearch.Side) return null;
                places.Centres[slot] = new Vector2(Number(numbers[0]), Number(numbers[1]));
                places.Surface[slot] = new float[StickerSearch.Side * StickerSearch.Side];
                for (int k = 0; k < places.Surface[slot].Length; k++) places.Surface[slot][k] = Number(numbers[2 + k]);
                places.Found[slot] = true;
                places.Count++;
            }
            return places;
        }
        catch (FormatException)
        {
            Debug.LogWarning($"[Stickers] {TablePath}.txt: the line of {key} cannot be read");
            return null;
        }
    }

    static float Number(string text) => float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>Every model the game's own guns are built from, for the stored places and the tests: each gun's default
    /// model and each of its skins with a model of its own (null: the default skin).</summary>
    public static List<(WeaponData Weapon, WeaponSkin Skin)> OwnModels()
    {
        var models = new List<(WeaponData, WeaponSkin)>();
        var seen = new HashSet<string>();
        foreach (var weapon in WeaponData.All)
        {
            if (!WeaponStickers.Allowed(weapon)) continue;
            var skins = new List<WeaponSkin> { WeaponSkins.DefaultFor(weapon) };
            skins.AddRange(WeaponSkins.For(weapon).FindAll(s => s.Model != null));
            foreach (var skin in skins)
                if (seen.Add(ModelKey(weapon, skin ?? WeaponSkins.DefaultFor(weapon)))) models.Add((weapon, skin));
        }
        return models;
    }

    // ----------------------------------------------------------------- the -ds-sticker-spots test

    /// <summary>
    /// -ds-sticker-spots [folder] (tests): every model of <see cref="OwnModels"/> is built off-screen; its stored places
    /// and a new search's are logged, and whether they are the same (the stored ones are what the game uses). Then two
    /// made-up models that must stay within the work budget: one far too heavy (200,000 triangles over the whole side),
    /// and a ridged plate (thin ridges standing out between the side view's points, so it looks flat to it) whose every
    /// place fails the surface check. With a folder, each model's triangles are written there too (for the search's
    /// test program).
    /// </summary>
    public static void LogAll(string folder = null)
    {
        Verbose = true;
        cache.Clear();   // every model is looked at again (guns built already keep their stickers)
        var holder = new GameObject("Sticker spots test").transform;
        holder.position = new Vector3(0f, -1000f, 0f);
        foreach (var (weapon, skin) in OwnModels())
        {
            var root = WeaponModels.Build(weapon, holder, false, out _, skin);
            var shown = skin ?? WeaponSkins.DefaultFor(weapon);
            string key = ModelKey(weapon, shown), model = WeaponSkins.ModelPath(weapon, shown) ?? "boxes";
            var stored = Stored(key, Fingerprint(root));
            var parts = PartsOf(root);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var searched = StickerSearch.Find(parts, weapon.Slot == WeaponSlot.Primary, StickerSearch.RulesFor(key));
            double ms = clock.Elapsed.TotalMilliseconds;
            string verdict = stored == null ? "NOT STORED (the game searches)"
                           : Same(stored, searched) ? "stored = searched (to 0.5 mm)" : "STORED DIFFERS: " + Describe(stored);
            Debug.Log($"[Stickers] {weapon.Name} / {model}: {Describe(searched)}, {ms:0.0} ms; {verdict}");
            if (folder != null) Dump(folder, weapon, shown, key, model, parts);
            UnityEngine.Object.Destroy(root.gameObject);
        }
        UnityEngine.Object.Destroy(holder.gameObject);
        TestModel("made-up: too heavy", HeavyParts());
        TestModel("made-up: ridged plate", RidgedParts());
    }

    // The same places, to half a millimetre (the stored ones were worked out in the editor, on a gun fitted there).
    static bool Same(StickerSearch.Places a, StickerSearch.Places b)
    {
        if (a.Count != b.Count || Mathf.Abs(a.Size - b.Size) > 0.0005f) return false;
        for (int slot = 0; slot < StickerSearch.Slots; slot++)
            if (a.Found[slot] != b.Found[slot] || (a.Found[slot] && (a.Centres[slot] - b.Centres[slot]).magnitude > 0.0005f)) return false;
        return true;
    }

    // A made-up model (one part, named Main) through the search, as an AK-47.
    static void TestModel(string model, List<StickerSearch.Part> parts)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var places = StickerSearch.Find(parts, true);
        string how = places.TooHeavy ? $"model too heavy for stickers ({places.Triangles} triangles)"
                   : places.OutOfWork ? "the search ran out of work steps (budget)" : "";
        Debug.Log($"[Stickers] AK-47 / {model}: {how}{(how.Length > 0 ? ", " : "")}{Describe(places)}, {places.Checks} surface checks, {clock.Elapsed.TotalMilliseconds:0.0} ms");
    }

    // 200,000 triangles, each as big as a rifle's side (0.8 x 0.1 m).
    static List<StickerSearch.Part> HeavyParts()
    {
        var points = new[] { new Vector3(-0.03f, -0.05f, -0.3f), new Vector3(-0.03f, -0.05f, 0.5f), new Vector3(-0.03f, 0.05f, 0.5f), new Vector3(-0.03f, 0.05f, -0.3f) };
        var triangles = new int[600000];
        for (int i = 0; i < triangles.Length; i += 6)
        {
            triangles[i] = 0; triangles[i + 1] = 1; triangles[i + 2] = 2;
            triangles[i + 3] = 0; triangles[i + 4] = 2; triangles[i + 5] = 3;
        }
        return new List<StickerSearch.Part> { new StickerSearch.Part { Points = points, Triangles = triangles, Main = true } };
    }

    // A rifle-sized flat plate (0.8 x 0.1 m) with 160 ridges across it, 1 mm wide and standing 2 mm out, each cut into 8
    // strips: 2,562 triangles. The side view's points are 5 mm apart on it and the ridges lie halfway between them, so
    // the side view sees a flat plate (every square passes the flatness test), while every sticker would have ridges
    // poking through it: each place fails the surface check, the search's costliest part, until the work runs out.
    static List<StickerSearch.Part> RidgedParts()
    {
        const int ridges = 160, strips = 8;
        var points = new List<Vector3>
        {
            new Vector3(-0.03f, -0.05f, -0.3f), new Vector3(-0.03f, 0.05f, -0.3f), new Vector3(-0.03f, 0.05f, 0.5f), new Vector3(-0.03f, -0.05f, 0.5f),
        };
        var triangles = new List<int> { 0, 1, 2, 0, 2, 3 };
        for (int k = 0; k < ridges; k++)
        {
            float middle = -0.3f + 0.0025f + k * 0.005f;   // halfway between two of the side view's points
            int first = points.Count;
            for (int r = 0; r <= strips; r++)
            {
                float y = -0.05f + r * 0.1f / strips;
                points.Add(new Vector3(-0.032f, y, middle - 0.0005f));
                points.Add(new Vector3(-0.032f, y, middle + 0.0005f));
            }
            for (int r = 0; r < strips; r++)
            {
                int a = first + 2 * r, b = a + 1, c = a + 3, d = a + 2;
                triangles.AddRange(new[] { a, b, c, a, c, d });
            }
        }
        return new List<StickerSearch.Part> { new StickerSearch.Part { Points = points.ToArray(), Triangles = triangles.ToArray(), Main = true } };
    }

    // A model's triangles as the search's test program reads them: "model <weapon> <primary 0/1> <turn> <model>", then
    // per part "part <name> <main 0/1> <vertices> <triangles>", its corners and its triangles.
    static void Dump(string folder, WeaponData weapon, WeaponSkin skin, string key, string model, List<StickerSearch.Part> parts)
    {
        var text = new StringBuilder();
        text.Append("model ").Append(weapon.Id).Append(weapon.Slot == WeaponSlot.Primary ? " 1 " : " 0 ").Append(key.Split('|')[2]).Append(' ').Append(model).Append('\n');
        for (int p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            text.Append("part part").Append(p).Append(part.Main ? " 1 " : " 0 ").Append(part.Points.Length).Append(' ').Append(part.Triangles.Length / 3).Append('\n');
            foreach (var v in part.Points)
                text.Append(string.Format(CultureInfo.InvariantCulture, "{0:R} {1:R} {2:R}\n", v.x, v.y, v.z));
            for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
                text.Append(part.Triangles[t]).Append(' ').Append(part.Triangles[t + 1]).Append(' ').Append(part.Triangles[t + 2]).Append('\n');
        }
        System.IO.Directory.CreateDirectory(folder);
        string name = (weapon.Id + (skin != null && skin.Model != null ? "_" + skin.Id : "")).Replace(' ', '_');
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, name + ".txt"), text.ToString());
    }

    // ----------------------------------------------------------------- the stickers' meshes

    static Entry MakeEntry(StickerSearch.Places places)
    {
        var entry = new Entry();
        bool first = true;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
        {
            if (!places.Found[slot]) continue;
            entry.Meshes[slot] = DecalMesh(places, slot, ref entry.Bounds, ref first);
            entry.HasPlaces = true;
        }
        return entry;
    }

    // A sticker's mesh over a place: 7x7 vertices on the surface, Lift toward the viewer, the picture's u running from
    // the front edge back (seen from the left the muzzle points left, so the letter reads the right way round) and v
    // upwards; each quad cut along the same diagonal as the surface check's decal. `bounds` grows round it.
    static Mesh DecalMesh(StickerSearch.Places places, int slot, ref Bounds bounds, ref bool first)
    {
        const int side = StickerSearch.Side;
        var vertices = new Vector3[side * side];
        var uv = new Vector2[side * side];
        for (int i = 0; i < side; i++)
            for (int j = 0; j < side; j++)
            {
                var vertex = places.Vertex(slot, i, j, StickerSearch.Lift);
                vertices[i * side + j] = vertex;
                uv[i * side + j] = new Vector2(i / (side - 1f), j / (side - 1f));
                if (first) bounds = new Bounds(vertex, Vector3.zero);
                else bounds.Encapsulate(vertex);
                first = false;
            }
        // Corners (BL, TL, TR, BR in the picture) of each quad; clockwise seen from -X, so they face the viewer.
        var triangles = new int[(side - 1) * (side - 1) * 6];
        int n = 0;
        for (int i = 0; i < side - 1; i++)
            for (int j = 0; j < side - 1; j++)
            {
                int bl = i * side + j, tl = bl + 1, tr = bl + side + 1, br = bl + side;
                triangles[n++] = bl;
                triangles[n++] = tl;
                triangles[n++] = tr;
                triangles[n++] = bl;
                triangles[n++] = tr;
                triangles[n++] = br;
            }
        var mesh = new Mesh { name = "Sticker place " + (slot + 1), vertices = vertices, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }
}

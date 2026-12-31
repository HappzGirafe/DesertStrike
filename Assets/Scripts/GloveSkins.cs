using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>How a glove is made (GloveSkins): the default glove's plain dark cube, a modelled glove with its picture
/// (Resources/Gloves/&lt;Asset&gt;Mesh and &lt;Asset&gt;), or a cube wearing a picture laid out in Blender's default cube
/// unwrap (Resources/Gloves/&lt;Asset&gt;).</summary>
public enum GloveLook { Plain, Model, PictureCube }

public sealed class GloveSkin
{
    public string Id { get; }
    public string Name { get; }
    /// <summary>The case or box the gloves come out of (online-server/tokens.py; <see cref="CaseNames.Of"/> names it),
    /// or null for gloves everyone has.</summary>
    public string FromCase { get; }
    internal float InGameSize { get; }
    internal GloveLook Look { get; }
    internal string Asset { get; }
    internal float Smoothness { get; }
    internal Color? Glow { get; }   // the picture glows this much (neon): bright parts stay bright out of the light

    internal GloveSkin(string id, string name, string fromCase, float inGameSize, GloveLook look = GloveLook.Plain,
                       string asset = null, float smoothness = 0.12f, Color? glow = null)
    {
        Id = id;
        Name = name;
        FromCase = fromCase;
        InGameSize = inGameSize;
        Look = look;
        Asset = asset;
        Smoothness = smoothness;
        Glow = glow;
    }
}

/// <summary>
/// First person glove choices, saved on this device for each account or the guest profile. The default gloves are
/// everyone's; every other pair comes out of a case or box (online-server/tokens.py "glove/&lt;id&gt;": the Ice case's
/// Ice gloves, the LS box's LS gloves, the White box's White gloves, the Glove box's Shadow, Skull Wraps and Teal Rider
/// gloves), so only an online account that has them wears them, and a choice that is not usable shows the default.
/// </summary>
public static class GloveSkins
{
    public const string ShopId = "glove";   // the gloves' kind in the online account's items ("glove/ice")

    static readonly Color DefaultColor = new Color(0.24f, 0.27f, 0.29f);
    static readonly GloveSkin Default = new GloveSkin("default", "Default", null, 0.086f);

    // Every pair, in the order the gloves screen lists them. A picture cube is the default glove's size.
    static readonly GloveSkin[] Gloves =
    {
        Default,
        new GloveSkin("ice", "Ice", "ice", 0.102f, GloveLook.Model, "Ice", 0.24f),
        // The owner's LS gloves (Art/Blender/LSGloves.blend, Tools/export_ls_gloves.py): black with cyan letters that
        // glow a little, like the neon wraps, so they read on the dark side of the hand too.
        new GloveSkin("ls", "LS", "ls", 0.086f, GloveLook.PictureCube, "LS", 0.3f, new Color(0.5f, 0.5f, 0.5f)),
        // White sport gloves with grey pads and a grey wrist strap (Tools/make_white_gloves.py).
        new GloveSkin("white", "White", "white", 0.086f, GloveLook.PictureCube, "White", 0.16f),
        // The Glove box's three pairs (1.22.8, Tools/make_box_gloves.py): black sport gloves with steel-blue piping,
        // cobalt hand wraps printed with small skulls, white riding gloves with teal shards and a hard knuckle.
        new GloveSkin("shadow", "Shadow", "gloves", 0.086f, GloveLook.PictureCube, "Shadow", 0.22f),
        new GloveSkin("skulls", "Skull Wraps", "gloves", 0.086f, GloveLook.PictureCube, "SkullWraps", 0.08f),
        new GloveSkin("rider", "Teal Rider", "gloves", 0.086f, GloveLook.PictureCube, "TealRider", 0.2f),
    };

    // Blender's default cube unwrap (the LS gloves' picture): for each face of the cube, its outward side, the ways its
    // picture's u and v run on it, and the lower left corner of its square (a quarter of the picture across). The
    // cube sits on the hand as it sits in Blender's front view, which is the player's view (Blender's x, y, z are
    // Unity's x, z, y): Blender's top is the back of the hand, so the letters on it read the right way up from the eye
    // (their tops toward the fingers), and Blender's front is the wrist end.
    static readonly (Vector3 side, Vector3 u, Vector3 v, Vector2 corner)[] CubeFaces =
    {
        (Vector3.left, Vector3.up, Vector3.forward, new Vector2(0.375f, 0f)),       // Blender -X: the hand's left side
        (Vector3.forward, Vector3.up, Vector3.right, new Vector2(0.375f, 0.25f)),   // Blender +Y: the fingers' face
        (Vector3.right, Vector3.up, Vector3.back, new Vector2(0.375f, 0.5f)),       // Blender +X: the right side
        (Vector3.back, Vector3.up, Vector3.left, new Vector2(0.375f, 0.75f)),       // Blender -Y: the wrist end
        (Vector3.down, Vector3.right, Vector3.back, new Vector2(0.125f, 0.5f)),     // Blender -Z: the palm
        (Vector3.up, Vector3.left, Vector3.back, new Vector2(0.625f, 0.5f)),        // Blender +Z: the back of the hand
    };

    sealed class Model
    {
        public Mesh Right, Left;
        public Material Material;
    }

    static GloveSkin thisRun;   // -ds-wear-gloves (tests): worn in offline matches, nothing saved
    static readonly Dictionary<GloveSkin, Model> models = new Dictionary<GloveSkin, Model>();   // null: failed, default
    static Mesh pictureCube;

    static GloveSkins() => Accounts.Changed += () => Version++;

    public static IReadOnlyList<GloveSkin> All { get; } = Array.AsReadOnly(Gloves);
    /// <summary>Goes up whenever the gloves worn may have changed (a choice, a log-in, the account's items), so the
    /// first-person hands are built again (PlayerController).</summary>
    public static int Version { get; private set; }

    static string PrefsKey => "gloves.skin." + (Accounts.CurrentId ?? "guest");

    // The choice saved, which may be gloves the player cannot use now (logged out, or not the account's).
    static GloveSkin Chosen => Find(PlayerPrefs.GetString(PrefsKey, Default.Id));

    public static GloveSkin Equipped
    {
        get
        {
            if (thisRun != null && GameManager.Instance != null && GameManager.Instance.IsOfflineMatch) return thisRun;
            var chosen = Chosen;
            return CanUse(chosen) ? chosen : Default;
        }
    }

    /// <summary>The gloves with this id (any case of letters); the default ones for an id the game does not know.</summary>
    public static GloveSkin Find(string id)
    {
        foreach (var skin in Gloves)
            if (string.Equals(skin.Id, id, StringComparison.OrdinalIgnoreCase)) return skin;
        return Default;
    }

    /// <summary>The default gloves: they leave a character's own hands bare (FirstPersonHands).</summary>
    public static bool IsDefault(GloveSkin skin) => skin == null || skin == Default;

    /// <summary>-ds-wear-gloves &lt;id&gt; (tests): the player wears these gloves in offline matches this run, even
    /// ones the account does not have; nothing is saved.</summary>
    public static void WearThisRun(string id)
    {
        thisRun = Find(id);
        Debug.Log($"[Gloves] This run only (-ds-wear-gloves {id}): {thisRun.Name}");
        Version++;
    }

    /// <summary>The default gloves always; any other pair only for the online account that got it ("glove/&lt;id&gt;").</summary>
    public static bool CanUse(GloveSkin skin)
    {
        if (skin == null) return false;
        if (skin == Default) return true;
        var online = GameManager.Instance?.Online;
        return Accounts.IsOnline && online?.User?.id == Accounts.CurrentId && online.Owns(ShopId, skin.Id);
    }

    /// <summary>The online account's items changed (OnlineClient): gloves may have come or gone.</summary>
    public static void OwnershipChanged() => Version++;

    /// <summary>Puts the gloves on; false for gloves the player cannot use (see <see cref="CanUse"/>).</summary>
    public static bool Equip(GloveSkin skin)
    {
        if (!CanUse(skin)) return false;
        if (skin == Chosen) return true;
        PlayerPrefs.SetString(PrefsKey, skin.Id);
        PlayerPrefs.Save();
        Version++;
        return true;
    }

    /// <summary>The same centered, unit-sized glove used by the inventory and the animated hands. A picture cube is the
    /// same cube on both hands (a mirrored one would turn its picture's letters round); a modelled glove is mirrored for
    /// the left hand.</summary>
    public static Transform CreateGlove(Transform parent, string name, bool left, GloveSkin skin)
    {
        GameObject glove;
        var model = ModelOf(skin);
        if (model != null)
        {
            glove = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            glove.transform.SetParent(parent, false);
            glove.GetComponent<MeshFilter>().sharedMesh = left ? model.Left : model.Right;
            glove.GetComponent<MeshRenderer>().sharedMaterial = model.Material;
        }
        else
        {
            glove = Effects.Shape(PrimitiveType.Cube, parent, Vector3.zero, Vector3.one, DefaultColor);
            glove.name = name;
        }

        var renderer = glove.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return glove.transform;
    }

    // The gloves' meshes and material, loaded the first time they are worn or shown; null for the default glove and for
    // gloves whose files are missing or broken (warned about once: they look like the default glove).
    static Model ModelOf(GloveSkin skin)
    {
        if (skin == null || skin.Look == GloveLook.Plain) return null;
        if (models.TryGetValue(skin, out var model)) return model;
        model = null;
        var texture = Resources.Load<Texture2D>("Gloves/" + skin.Asset) ?? LoadEmbeddedTexture(skin.Asset);
        if (texture == null) Debug.LogWarning($"[Gloves] The {skin.Name} gloves' picture is missing; using the default glove.");
        else if (skin.Look == GloveLook.PictureCube)
        {
            var cube = PictureCube();
            model = new Model { Right = cube, Left = cube };
        }
        else model = LoadModel(skin);

        if (model != null)
        {
            model.Material = Effects.SurfaceMaterial(Color.white, texture, skin.Smoothness, 0f, skin.Glow,
                                                     skin.Glow.HasValue ? texture : null);
            model.Material.name = skin.Name + " glove";
        }
        models[skin] = model;
        return model;
    }

    // A unit cube centred on its middle (as Unity's own cube), each face with its square of the picture (CubeFaces).
    static Mesh PictureCube()
    {
        if (pictureCube != null) return pictureCube;
        var vertices = new Vector3[24];
        var normals = new Vector3[24];
        var uv = new Vector2[24];
        var triangles = new int[36];
        for (int f = 0; f < CubeFaces.Length; f++)
        {
            var (side, u, v, corner) = CubeFaces[f];
            for (int c = 0; c < 4; c++)
            {
                // Corners 0..3 at (u, v) = (0, 0), (1, 0), (1, 1), (0, 1) of the face's square.
                float a = c == 1 || c == 2 ? 1f : 0f, b = c >= 2 ? 1f : 0f;
                vertices[f * 4 + c] = (side + (2f * a - 1f) * u + (2f * b - 1f) * v) * 0.5f;
                normals[f * 4 + c] = side;
                uv[f * 4 + c] = corner + new Vector2(a, b) * 0.25f;
            }
            // Unity draws a triangle's side that sees its corners go round clockwise: the outside here.
            int[] order = Vector3.Dot(Vector3.Cross(u, v), side) > 0f ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
            for (int i = 0; i < 6; i++) triangles[f * 6 + i] = f * 4 + order[i];
        }
        pictureCube = MakeMesh("Picture glove", vertices, normals, uv, triangles);
        return pictureCube;
    }

    // A modelled glove (Tools/export_glove.py): its triangles' corners, each a position, a normal and a UV, made one
    // across and centred; the left one mirrored.
    static Model LoadModel(GloveSkin skin)
    {
        var imported = Resources.Load<TextAsset>("Gloves/" + skin.Asset + "Mesh");
        using Stream meshData = imported != null ? new MemoryStream(imported.bytes, false) : Embedded(skin.Asset + "Mesh.bytes");
        if (meshData == null)
        {
            Debug.LogWarning($"[Gloves] The {skin.Name} gloves' mesh is missing; using the default glove.");
            return null;
        }

        using var reader = new BinaryReader(meshData);
        int count = meshData.Length >= sizeof(int) ? reader.ReadInt32() : 0;
        if (count < 3 || count % 3 != 0 || count > ushort.MaxValue || meshData.Length != sizeof(int) + count * 8L * sizeof(float))
        {
            Debug.LogWarning($"[Gloves] The {skin.Name} gloves' mesh has an invalid vertex count; using the default glove.");
            return null;
        }

        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var triangles = new int[count];
        var bounds = new Bounds();
        for (int i = 0; i < count; i++)
        {
            vertices[i] = ReadVector(reader);
            normals[i] = ReadVector(reader);
            uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            triangles[i] = i;
            if (i == 0) bounds.center = vertices[i];
            else bounds.Encapsulate(vertices[i]);
        }

        float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        if (!(size > 0f)) return null;
        for (int i = 0; i < count; i++) vertices[i] = (vertices[i] - bounds.center) / size;
        var model = new Model { Right = MakeMesh(skin.Name + " right glove", vertices, normals, uv, triangles) };

        for (int i = 0; i < count; i++)
        {
            vertices[i].x = -vertices[i].x;
            normals[i].x = -normals[i].x;
        }
        // Mirroring the glove also reverses the order of each triangle's vertices.
        for (int i = 0; i < count; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
        model.Left = MakeMesh(skin.Name + " left glove", vertices, normals, uv, triangles);
        return model;
    }

    static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    static Mesh MakeMesh(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
    {
        var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    // The Windows script build can carry the same source assets inside its gameplay assembly.
    static Stream Embedded(string file) => typeof(GloveSkins).Assembly.GetManifestResourceStream("LowStrike.Gloves." + file);

    static Texture2D LoadEmbeddedTexture(string asset)
    {
        using Stream stream = Embedded(asset + ".png");
        if (stream == null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = asset + " glove texture" };
        if (ImageConversion.LoadImage(texture, bytes.ToArray(), true)) return texture;
        UnityEngine.Object.Destroy(texture);
        return null;
    }
}

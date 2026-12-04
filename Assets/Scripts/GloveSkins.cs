using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class GloveSkin
{
    public string Id { get; }
    public string Name { get; }
    internal float InGameSize { get; }

    internal GloveSkin(string id, string name, float inGameSize)
    {
        Id = id;
        Name = name;
        InGameSize = inGameSize;
    }
}

/// <summary>
/// First person glove choices, saved on this device for each account or the guest profile. The default gloves are
/// everyone's; the Ice gloves come out of the Ice case (1.22.7, online-server/tokens.py "glove/ice"), so only an online
/// account that has them wears them, and a choice that is not usable shows the default.
/// </summary>
public static class GloveSkins
{
    public const string ShopId = "glove";   // the gloves' kind in the online account's items ("glove/ice")

    static readonly GloveSkin Default = new GloveSkin("default", "Default", 0.086f);
    static readonly GloveSkin Ice = new GloveSkin("ice", "Ice", 0.102f);
    static readonly Color DefaultColor = new Color(0.24f, 0.27f, 0.29f);

    static bool loadedIce;
    static Mesh iceRight, iceLeft;
    static Material iceMaterial;

    static GloveSkins() => Accounts.Changed += () => Version++;

    public static IReadOnlyList<GloveSkin> All { get; } = Array.AsReadOnly(new[] { Default, Ice });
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
            var chosen = Chosen;
            return CanUse(chosen) ? chosen : Default;
        }
    }

    public static GloveSkin Find(string id) => string.Equals(id, Ice.Id, StringComparison.OrdinalIgnoreCase) ? Ice : Default;

    /// <summary>The default gloves always; the Ice gloves only for the online account that got them from the Ice case.</summary>
    public static bool CanUse(GloveSkin skin)
    {
        if (skin == null) return false;
        if (skin == Default) return true;
        var online = GameManager.Instance?.Online;
        return Accounts.IsOnline && online?.User?.id == Accounts.CurrentId && online.Owns(ShopId, skin.Id);
    }

    /// <summary>The online account's items changed (OnlineClient): the Ice gloves may have come or gone.</summary>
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

    /// <summary>The same centered, unit-sized glove used by the inventory and the animated hands.</summary>
    public static Transform CreateGlove(Transform parent, string name, bool left, GloveSkin skin)
    {
        GameObject glove;
        if (skin == Ice) LoadIce();
        if (skin == Ice && iceRight != null && iceMaterial != null)
        {
            glove = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            glove.transform.SetParent(parent, false);
            glove.GetComponent<MeshFilter>().sharedMesh = left ? iceLeft : iceRight;
            glove.GetComponent<MeshRenderer>().sharedMaterial = iceMaterial;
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

    static void LoadIce()
    {
        if (loadedIce) return;
        loadedIce = true;
        var imported = Resources.Load<TextAsset>("Gloves/IceMesh");
        using Stream meshData = imported != null ? new MemoryStream(imported.bytes, false) : Embedded("IceMesh.bytes");
        var texture = Resources.Load<Texture2D>("Gloves/Ice") ?? LoadEmbeddedTexture();
        if (meshData == null || texture == null)
        {
            Debug.LogWarning("[Gloves] Ice assets are missing; using the default glove.");
            return;
        }

        using var reader = new BinaryReader(meshData);
        if (meshData.Length < sizeof(int)) return;
        int count = reader.ReadInt32();
        if (count < 3 || count % 3 != 0 || count > ushort.MaxValue || meshData.Length != sizeof(int) + count * 8L * sizeof(float))
        {
            Debug.LogWarning("[Gloves] Ice mesh has an invalid vertex count.");
            return;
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
        if (size <= 0f) return;
        for (int i = 0; i < count; i++) vertices[i] = (vertices[i] - bounds.center) / size;
        iceRight = MakeMesh("Ice right glove", vertices, normals, uv, triangles);

        for (int i = 0; i < count; i++)
        {
            vertices[i].x = -vertices[i].x;
            normals[i].x = -normals[i].x;
        }
        // Mirroring the glove also reverses the order of each triangle's vertices.
        for (int i = 0; i < count; i += 3) (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
        iceLeft = MakeMesh("Ice left glove", vertices, normals, uv, triangles);
        iceMaterial = Effects.SurfaceMaterial(Color.white, texture, 0.24f, 0f);
        iceMaterial.name = "Ice glove";
    }

    static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    static Mesh MakeMesh(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
    {
        var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        mesh.UploadMeshData(true);
        return mesh;
    }

    // The Windows script build can carry the same source assets inside its gameplay assembly.
    static Stream Embedded(string file) => typeof(GloveSkins).Assembly.GetManifestResourceStream("LowStrike.Gloves." + file);

    static Texture2D LoadEmbeddedTexture()
    {
        using Stream stream = Embedded("Ice.png");
        if (stream == null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "Ice glove texture" };
        if (ImageConversion.LoadImage(texture, bytes.ToArray(), true)) return texture;
        UnityEngine.Object.Destroy(texture);
        return null;
    }
}

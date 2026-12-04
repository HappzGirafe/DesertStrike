using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The shared Advent wrap and the Pump Shotgun model supplied for the final door.</summary>
public static class SeasonalSkins
{
    public const string ShotgunModel = "Seasonal/Shotgun";
    public const string ShotgunSkin = "Candy Cane Shotgun";
    public const int ShotgunPrice = 1500;
    const string Wrap = "Candy Cane";
    const string WrapTexture = "Seasonal/CandyCane";
    const string EvergreenTexture = "Seasonal/Evergreen";
    static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    static GameObject shotgun;
    static bool shotgunLoaded;

    public static void AddTo(Dictionary<string, List<WeaponSkin>> index)
    {
        foreach (var weapon in WeaponData.All)
        {
            if (!index.TryGetValue(weapon.Id, out var list)) index[weapon.Id] = list = new List<WeaponSkin>();
            if (list.Count == 0) list.Add(new WeaponSkin { Id = "Default", Name = "Default", WeaponId = weapon.Id });
            var wrap = new WeaponSkin { Id = Wrap, Name = Wrap, WeaponId = weapon.Id, AdventReward = true, Smoothness = 0.36f };
            for (int i = 0; i < wrap.Textures.Length; i++) wrap.Textures[i] = WrapTexture;
            list.Add(wrap);
            if (weapon == WeaponData.Shotgun)
            {
                var skin = new WeaponSkin
                {
                    Id = ShotgunSkin, Name = ShotgunSkin, WeaponId = weapon.Id,
                    Model = ShotgunModel, TokenPrice = ShotgunPrice, Smoothness = 0.36f,
                };
                skin.Textures[(int)SkinPart.Main] = WrapTexture;
                skin.Textures[(int)SkinPart.Grip] = EvergreenTexture;
                list.Add(skin);
            }
        }
    }

    public static Texture2D Texture(string path)
    {
        if (!textures.TryGetValue(path, out var texture))
        {
            texture = Resources.Load<Texture2D>(path);
            if (texture == null)
            {
                using var stream = Embedded(Path.GetFileName(path) + ".png");
                if (stream != null)
                {
                    using var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = path };
                    if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true))
                    {
                        Object.Destroy(texture);
                        texture = null;
                    }
                }
            }
            if (texture != null) texture.wrapMode = TextureWrapMode.Repeat;
            textures[path] = texture;
        }
        return texture;
    }

    public static GameObject LoadShotgun()
    {
        if (shotgunLoaded) return shotgun;
        shotgunLoaded = true;
        TextAsset imported = Resources.Load<TextAsset>(ShotgunModel);
        using Stream stream = imported != null ? new MemoryStream(imported.bytes, false) : Embedded("Shotgun.bytes");
        if (stream == null) return null;
        using var reader = new BinaryReader(stream);
        try
        {
            int groups = reader.ReadInt32();
            if (groups < 1 || groups > 4) throw new InvalidDataException("Invalid material groups");
            shotgun = new GameObject("Candy Cane Shotgun Model") { hideFlags = HideFlags.HideAndDontSave };
            shotgun.SetActive(false);
            // Only a running game may keep it across scenes; the editor builds it too (the sticker places worked out
            // before every build), where HideAndDontSave is enough.
            if (Application.isPlaying) Object.DontDestroyOnLoad(shotgun);
            for (int i = 0; i < groups; i++) ReadPart(reader);
            if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected shotgun data");
        }
        catch (System.Exception error) when (error is IOException || error is InvalidDataException)
        {
            if (shotgun != null)
            {
                if (Application.isPlaying) Object.Destroy(shotgun);
                else Object.DestroyImmediate(shotgun);
            }
            shotgun = null;
            Debug.LogWarning("[Advent] Could not load the shotgun model: " + error.Message);
        }
        return shotgun;
    }

    static void ReadPart(BinaryReader reader)
    {
        int kind = reader.ReadInt32(), count = reader.ReadInt32();
        if (kind < 0 || kind > 3 || count < 3 || count % 3 != 0 || count > 500000
            || count * 32L > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException("Invalid shotgun mesh section");
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var triangles = new int[count];
        for (int i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            triangles[i] = i;
        }
        string name = kind == 0 ? "Main Peppermint" : kind == 1 ? "Grip Evergreen" : "Detail " + kind;
        var mesh = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                              vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(shotgun.transform, false);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        part.GetComponent<MeshRenderer>().sharedMaterial = kind switch
        {
            0 => Effects.SurfaceMaterial(Color.white, Texture(WrapTexture), 0.52f, 0.16f),
            1 => Effects.SurfaceMaterial(Color.white, Texture(EvergreenTexture), 0.19f, 0f),
            2 => Effects.SurfaceMaterial(new Color(0.73f, 0.48f, 0.17f), null, 0.65f, 0.76f),
            _ => Effects.SurfaceMaterial(new Color(0.08f, 0.1f, 0.1f), null, 0.4f, 0.65f),
        };
    }

    // The Windows script build carries copies of the Unity resource files in its gameplay assembly.
    static Stream Embedded(string file) => typeof(SeasonalSkins).Assembly.GetManifestResourceStream("LowStrike.Seasonal." + file);
}

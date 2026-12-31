using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A character's own first-person hands (CharacterSkins), made of cubes like the default gloves: its hand a cube in the
/// look of its model's hand, its sleeve a box like the team's sleeve in the look of its forearm, and a cuff band at the
/// wrist where the forearm has one (Santa's white fur), with a trim at the cuff's far end where it has one (the elf's
/// gold). The looks are picked from the model by Tools/export_hands.py (Resources/Hands/&lt;name&gt;.bytes and the
/// pictures beside it). FirstPersonHands wears them in place of the default gloves and the team's sleeves; gloves other
/// than the default ones go over the hand.
/// </summary>
public sealed class CharacterHands
{
    /// <summary>How big the hand cube is in the view model: the default glove's size.</summary>
    public const float HandSize = 0.086f;
    /// <summary>How far the cuff band reaches up the arm from the back of the hand, and how much thicker than the sleeve
    /// it is (a cuff is worn over the sleeve).</summary>
    public const float CuffLength = 0.034f, CuffThickness = 1.16f;
    /// <summary>The trim: a narrow band at the cuff's far end, standing out of the cuff a little.</summary>
    public const float TrimLength = 0.008f, TrimThickness = 1.24f;
    const int FileVersion = 2;
    // A picture on a sleeve repeats along it about this many times: the sleeve is about five times as long as it is thick.
    const float SleeveRepeats = 5f;

    static readonly Dictionary<string, CharacterHands> loaded = new Dictionary<string, CharacterHands>();
    static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    static Mesh sleeveBox;

    readonly Material hand, sleeve, cuff, trim;

    /// <summary>The character's hands; null for the default character (it wears the gloves and the team's sleeves) and
    /// for one whose file is missing or broken (warned about once: it looks like the default character).</summary>
    public static CharacterHands For(string character)
    {
        if (string.IsNullOrEmpty(character) || character == CharacterSkins.DefaultId || !CharacterSkins.IsKnown(character))
            return null;
        if (!loaded.TryGetValue(character, out var hands))
        {
            hands = Load(character.Replace(" ", ""));
            loaded[character] = hands;
        }
        return hands;
    }

    /// <summary>The bare hand: a unit cube (FirstPersonHands sizes it as the default glove).</summary>
    public Transform CreateHand(Transform parent, string name) => Create(parent, name, null, hand);

    /// <summary>The sleeve: a unit box that FirstPersonHands stretches from the wrist to the edge of the screen.</summary>
    public Transform CreateSleeve(Transform parent, string name) => Create(parent, name, SleeveBox(), sleeve);

    /// <summary>The cuff band (a unit box, posed with the sleeve), or null when the character has none.</summary>
    public Transform CreateCuff(Transform parent, string name) => cuff != null ? Create(parent, name, null, cuff) : null;

    /// <summary>The trim at the cuff's far end (a unit box), or null when the character has none.</summary>
    public Transform CreateTrim(Transform parent, string name) => trim != null ? Create(parent, name, null, trim) : null;

    // A part of the arm: Unity's cube, or `mesh`, with the look's material.
    static Transform Create(Transform parent, string name, Mesh mesh, Material material)
    {
        var part = Effects.Shape(PrimitiveType.Cube, parent, Vector3.zero, Vector3.one, Color.white);
        part.name = name;
        if (mesh != null) part.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return part.transform;
    }

    sealed class Look
    {
        public Color Color;   // linear, as Blender has it; a picture's average colour when there is a picture
        public float Smoothness, Metallic;
        public string Texture;
    }

    static CharacterHands Load(string asset)
    {
        var imported = Resources.Load<TextAsset>("Hands/" + asset);
        try
        {
            using Stream stream = imported != null ? new MemoryStream(imported.bytes, false) : Embedded(asset + ".bytes");
            if (stream == null) throw new FileNotFoundException("no hands for " + asset);
            using var reader = new BinaryReader(stream);
            if (reader.ReadInt32() != FileVersion) throw new InvalidDataException("unknown version");
            var hand = ReadLook(reader) ?? throw new InvalidDataException("no hand");
            var sleeve = ReadLook(reader) ?? throw new InvalidDataException("no sleeve");
            var cuff = ReadLook(reader);
            var trim = ReadLook(reader);
            if (stream.Position != stream.Length) throw new InvalidDataException("trailing bytes");
            return new CharacterHands(hand, sleeve, cuff, trim);
        }
        catch (Exception error) when (error is IOException || error is InvalidDataException)
        {
            Debug.LogWarning($"[Hands] Failed to load {asset}: {error.Message}");
            return null;
        }
    }

    // One look (Tools/export_hands.py): null where the file says there is none.
    static Look ReadLook(BinaryReader reader)
    {
        int present = reader.ReadInt32();
        if (present == 0) return null;
        if (present != 1) throw new InvalidDataException("bad look");
        var look = new Look
        {
            Color = new Color(Unit(reader.ReadSingle()), Unit(reader.ReadSingle()), Unit(reader.ReadSingle())),
            Smoothness = Unit(reader.ReadSingle()),
            Metallic = Unit(reader.ReadSingle()),
        };
        int length = reader.ReadInt32();
        if (length < 0 || length > 200) throw new InvalidDataException("bad texture name");
        byte[] name = reader.ReadBytes(length);
        if (name.Length != length) throw new EndOfStreamException();
        look.Texture = Encoding.UTF8.GetString(name);
        return look;
    }

    static float Unit(float value) => float.IsNaN(value) ? throw new InvalidDataException("bad number") : Mathf.Clamp01(value);

    CharacterHands(Look hand, Look sleeve, Look cuff, Look trim)
    {
        this.hand = MaterialOf(hand);
        this.sleeve = MaterialOf(sleeve);
        this.cuff = cuff != null ? MaterialOf(cuff) : null;
        this.trim = cuff != null && trim != null ? MaterialOf(trim) : null;   // a trim is on a cuff
    }

    // The look's picture when it has one (else its colour, which is the picture's average when the picture is missing).
    static Material MaterialOf(Look look)
    {
        var texture = look.Texture.Length > 0 ? LoadTexture(look.Texture) : null;
        // Blender's colours are linear (the game's are not); its shine is too much for the game's light.
        return Effects.SurfaceMaterial(texture != null ? Color.white : look.Color.gamma, texture, look.Smoothness * 0.5f,
                                       look.Metallic);
    }

    // A unit box (as Unity's cube) whose four long sides repeat their picture along their length (z), so a picture on
    // a sleeve is not stretched out; the ends show it once.
    static Mesh SleeveBox()
    {
        if (sleeveBox != null) return sleeveBox;
        var sides = new[] { Vector3.right, Vector3.up, Vector3.left, Vector3.down, Vector3.forward, Vector3.back };
        var vertices = new Vector3[24];
        var normals = new Vector3[24];
        var uv = new Vector2[24];
        var triangles = new int[36];
        for (int f = 0; f < sides.Length; f++)
        {
            Vector3 side = sides[f];
            bool end = Mathf.Abs(side.z) > 0.5f;
            Vector3 v = end ? Vector3.up : Vector3.forward;
            Vector3 u = Vector3.Cross(v, side);
            float repeats = end ? 1f : SleeveRepeats;
            for (int c = 0; c < 4; c++)
            {
                float a = c == 1 || c == 2 ? 1f : 0f, b = c >= 2 ? 1f : 0f;
                vertices[f * 4 + c] = (side + (2f * a - 1f) * u + (2f * b - 1f) * v) * 0.5f;
                normals[f * 4 + c] = side;
                uv[f * 4 + c] = new Vector2(a, b * repeats);
            }
            // Unity draws a triangle's side that sees its corners go round clockwise: the outside here.
            int[] order = Vector3.Dot(Vector3.Cross(u, v), side) > 0f ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
            for (int i = 0; i < 6; i++) triangles[f * 6 + i] = f * 4 + order[i];
        }
        sleeveBox = new Mesh { name = "Character sleeve", vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        sleeveBox.RecalculateBounds();
        sleeveBox.UploadMeshData(true);
        return sleeveBox;
    }

    static Texture2D LoadTexture(string name)
    {
        if (textures.TryGetValue(name, out var texture)) return texture;
        texture = Resources.Load<Texture2D>("Hands/" + name) ?? LoadEmbeddedTexture(name);
        if (texture == null) Debug.LogWarning($"[Hands] Missing texture {name}");
        textures[name] = texture;
        return texture;
    }

    // The Windows script build can carry the same source assets inside its gameplay assembly.
    static Stream Embedded(string file) => typeof(CharacterHands).Assembly.GetManifestResourceStream("LowStrike.Hands." + file);

    static Texture2D LoadEmbeddedTexture(string name)
    {
        using Stream stream = Embedded(name + ".png");
        if (stream == null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = name };
        if (ImageConversion.LoadImage(texture, bytes.ToArray(), true)) return texture;
        UnityEngine.Object.Destroy(texture);
        return null;
    }
}

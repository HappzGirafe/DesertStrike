using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The grenades' models and the shapes of what they leave (smoke puffs, flames), all made in code: turned shapes with
/// a few flat sides, like the rest of the game. A grenade stands upright with its middle at the root, 12 to 18 cm high.
/// </summary>
public static class GrenadeModels
{
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

    static readonly Color Metal = new Color(0.2f, 0.2f, 0.21f);
    static readonly Color Bright = new Color(0.62f, 0.63f, 0.65f);

    /// <summary>The name of the molotov's burning rag: shown once it is lit.</summary>
    public const string Flame = "Flame";
    /// <summary>The name of the pin's ring: gone once it is pulled.</summary>
    public const string Pin = "Pin";

    public static Transform Build(GrenadeKind kind, Transform parent)
    {
        var root = new GameObject(kind + " model").transform;
        root.SetParent(parent, false);
        switch (kind)
        {
            case GrenadeKind.Smoke:
                Can(root, 0.027f, new Color(0.33f, 0.39f, 0.35f), new Color(0.86f, 0.87f, 0.85f), 0.012f);
                break;
            case GrenadeKind.Decoy:
                Can(root, 0.026f, new Color(0.62f, 0.53f, 0.36f), new Color(0.93f, 0.5f, 0.12f), 0.016f);
                // Its loudspeaker: three slits round the top.
                for (int i = 0; i < 6; i++)
                    Part(root, Box, Metal, Around(i * 60f, 0.0262f, 0.024f), new Vector3(0.012f, 0.004f, 0.002f), new Vector3(0f, i * 60f, 0f));
                break;
            case GrenadeKind.Flash:
                Flashbang(root);
                break;
            case GrenadeKind.Frag:
                Frag(root);
                break;
            default:
                Molotov(root);
                break;
        }
        return root;
    }

    // A can with a coloured band, its fuse, lever and pin on top.
    static void Can(Transform root, float radius, Color body, Color band, float bandHeight)
    {
        float r = radius;
        Part(root, Turned("can" + r, 10, V(0f, -0.056f), V(r - 0.003f, -0.056f), V(r, -0.051f), V(r, 0.036f), V(r - 0.006f, 0.045f), V(0f, 0.045f)), body);
        Part(root, Turned("band" + r + bandHeight, 10, V(r + 0.0006f, -0.014f), V(r + 0.0006f, -0.014f + bandHeight)), band);
        Part(root, Turned("foot" + r, 10, V(r + 0.0006f, -0.051f), V(r + 0.0006f, -0.045f)), Metal);
        Fuse(root, 0.045f, r);
    }

    static void Flashbang(Transform root)
    {
        Part(root, Turned("flash ends", 8, V(0f, -0.054f), V(0.021f, -0.054f), V(0.023f, -0.051f), V(0.023f, -0.041f), V(0.018f, -0.038f)), Metal);
        Part(root, Turned("flash top", 8, V(0.018f, 0.028f), V(0.023f, 0.031f), V(0.023f, 0.041f), V(0.02f, 0.044f), V(0f, 0.044f)), Metal);
        Part(root, Turned("flash body", 8, V(0.0185f, -0.039f), V(0.0185f, 0.029f)), Bright);
        // The holes the light comes out of, in two rows.
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f + row * 45f + 22.5f;
                Part(root, Box, new Color(0.05f, 0.05f, 0.06f), Around(angle, 0.0172f, row == 0 ? -0.018f : 0.008f), new Vector3(0.0085f, 0.015f, 0.002f),
                     new Vector3(0f, angle, 0f));
            }
        Fuse(root, 0.044f, 0.02f);
    }

    // The plain one: an iron egg of squares ("a lemon"), dark in the grooves between them.
    static void Frag(Transform root)
    {
        const float Radius = 0.03f, Middle = -0.008f, Half = 0.047f;
        Vector2 At(float y) => V(EggRadius(y, Radius, Middle, Half), y);
        Part(root, Turned("frag inside", 14, V(0f, -0.051f), V(0.013f, -0.051f), At(-0.044f), At(-0.028f), At(-0.008f), At(0.012f), At(0.026f), V(0.013f, 0.034f),
                          V(0.0115f, 0.038f), V(0f, 0.038f)), new Color(0.12f, 0.15f, 0.085f));
        Part(root, Squares("frag squares", 8, 4, Radius, Middle, Half, -0.046f, 0.03f), new Color(0.29f, 0.36f, 0.19f));
        Fuse(root, 0.037f, 0.0315f);
    }

    static float EggRadius(float y, float radius, float middle, float half) =>
        radius * Mathf.Sqrt(Mathf.Max(0f, 1f - (y - middle) * (y - middle) / (half * half)));

    static void Fuse(Transform root, float top, float radius)
    {
        Part(root, Turned("neck", 8, V(0.0095f, 0f), V(0.0095f, 0.014f), V(0.006f, 0.02f), V(0f, 0.02f)), Metal, new Vector3(0f, top, 0f));
        // The lever: over the top and down the side.
        Part(root, Box, Bright, new Vector3(0f, top + 0.019f, 0.01f), new Vector3(0.011f, 0.0025f, 0.034f), new Vector3(14f, 0f, 0f));
        Part(root, Box, Bright, new Vector3(0f, top - 0.026f, radius + 0.0065f), new Vector3(0.011f, 0.082f, 0.0025f), new Vector3(-4f, 0f, 0f));
        var pin = new GameObject(Pin).transform;
        pin.SetParent(root, false);
        Part(pin, Box, Bright, new Vector3(-0.008f, top + 0.011f, 0f), new Vector3(0.022f, 0.002f, 0.002f));
        Part(pin, Ring("pin ring", 0.0115f, 0.0014f), Bright, new Vector3(-0.029f, top + 0.008f, 0f), Vector3.one, new Vector3(80f, 25f, 0f));
    }

    static void Molotov(Transform root)
    {
        var glass = new Color(0.36f, 0.2f, 0.06f);
        Part(root, Turned("bottle", 10, V(0f, -0.08f), V(0.029f, -0.08f), V(0.0325f, -0.074f), V(0.0325f, 0.004f), V(0.027f, 0.024f), V(0.013f, 0.046f),
                          V(0.0115f, 0.074f), V(0.0145f, 0.076f), V(0.0145f, 0.084f), V(0f, 0.084f)), glass);
        Part(root, Turned("label", 10, V(0.0331f, -0.056f), V(0.0331f, -0.012f)), new Color(0.82f, 0.77f, 0.63f));
        // The rag in its neck, and the flame once it is lit.
        var cloth = new Color(0.8f, 0.77f, 0.7f);
        Part(root, Box, cloth, new Vector3(0.002f, 0.092f, 0f), new Vector3(0.016f, 0.026f, 0.013f), new Vector3(6f, 12f, -10f));
        Part(root, Box, cloth, new Vector3(0.016f, 0.09f, 0.002f), new Vector3(0.012f, 0.032f, 0.009f), new Vector3(0f, 20f, -58f));
        var flame = new GameObject(Flame).transform;
        flame.SetParent(root, false);
        flame.localPosition = new Vector3(0.004f, 0.098f, 0f);
        Glowing(flame, FlameMesh, new Color(1f, 0.42f, 0.08f), Vector3.zero, new Vector3(0.034f, 0.07f, 0.034f));
        Glowing(flame, FlameMesh, new Color(1f, 0.83f, 0.3f), new Vector3(0f, 0.002f, 0f), new Vector3(0.02f, 0.042f, 0.02f));
        flame.gameObject.SetActive(false);
    }

    // ----------------------------------------------------------------- shapes

    static Vector2 V(float radius, float height) => new Vector2(radius, height);

    static Vector3 Around(float degrees, float radius, float height) =>
        new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad) * radius, height, Mathf.Cos(degrees * Mathf.Deg2Rad) * radius);

    static Mesh box;
    static Mesh Box
    {
        get
        {
            if (box == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box = probe.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(probe);
            }
            return box;
        }
    }

    /// <summary>A flame: a narrow drop with five sides, 1 high and 1 across, standing on the origin.</summary>
    public static Mesh FlameMesh => Turned("flame", 5, V(0f, 0f), V(0.36f, 0.08f), V(0.5f, 0.26f), V(0.3f, 0.6f), V(0f, 1f));

    static GameObject Part(Transform parent, Mesh mesh, Color color, Vector3 position = default, Vector3? scale = null, Vector3 euler = default) =>
        Place(parent, mesh, Effects.Mat(color), position, scale ?? Vector3.one, euler);

    public static GameObject Glowing(Transform parent, Mesh mesh, Color color, Vector3 position, Vector3 scale, Vector3 euler = default)
    {
        var part = Place(parent, mesh, Effects.Glow(color), position, scale, euler);
        part.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return part;
    }

    /// <summary>A mesh as an object of its own, without a collider.</summary>
    public static GameObject Place(Transform parent, Mesh mesh, Material material, Vector3 position, Vector3 scale, Vector3 euler = default)
    {
        var go = new GameObject(mesh.name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    /// <summary>A shape turned round the Y axis from its outline (radius, height), bottom to top, with flat sides.</summary>
    static Mesh Turned(string name, int sides, params Vector2[] outline)
    {
        if (meshes.TryGetValue(name, out var mesh) && mesh != null) return mesh;
        var build = new Faces();
        Vector3 At(Vector2 p, int side)
        {
            float a = side * 2f * Mathf.PI / sides;
            return new Vector3(Mathf.Sin(a) * p.x, p.y, Mathf.Cos(a) * p.x);
        }
        for (int i = 0; i + 1 < outline.Length; i++)
            for (int s = 0; s < sides; s++)
            {
                Vector3 a = At(outline[i], s), b = At(outline[i], s + 1), c = At(outline[i + 1], s + 1), d = At(outline[i + 1], s);
                if (outline[i].x > 0f) build.Triangle(a, b, c);
                if (outline[i + 1].x > 0f) build.Triangle(a, c, d);
            }
        return meshes[name] = build.Done(name);
    }

    /// <summary>Raised squares all over an egg (see <see cref="EggRadius"/>) between two heights, their edges sloping down
    /// into the grooves: <paramref name="round"/> round it, <paramref name="rows"/> on top of each other.</summary>
    static Mesh Squares(string name, int round, int rows, float radius, float middle, float half, float from, float to)
    {
        if (meshes.TryGetValue(name, out var mesh) && mesh != null) return mesh;
        const float Raised = 0.0032f, Groove = 0.0011f, Slope = 0.0021f;
        var build = new Faces();
        Vector3 At(float angle, float y, float above)
        {
            float r = EggRadius(y, radius, middle, half) + above;
            return new Vector3(Mathf.Sin(angle) * r, y, Mathf.Cos(angle) * r);
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            build.Triangle(a, b, c);
            build.Triangle(a, c, d);
        }
        float tall = (to - from) / rows, wide = 2f * Mathf.PI / round;
        for (int row = 0; row < rows; row++)
            for (int i = 0; i < round; i++)
            {
                float low = from + row * tall + Groove, high = from + (row + 1) * tall - Groove;
                // The grooves are as wide at the ends of the egg as at its middle.
                float around = EggRadius((low + high) / 2f, radius, middle, half);
                float left = i * wide + Groove / around, right = (i + 1) * wide - Groove / around, slope = Slope / around;
                Vector3 a = At(left, low, 0f), b = At(right, low, 0f), c = At(right, high, 0f), d = At(left, high, 0f);
                Vector3 e = At(left + slope, low + Slope, Raised), f = At(right - slope, low + Slope, Raised),
                        g = At(right - slope, high - Slope, Raised), h = At(left + slope, high - Slope, Raised);
                Quad(e, f, g, h);
                Quad(a, b, f, e);
                Quad(b, c, g, f);
                Quad(c, d, h, g);
                Quad(d, a, e, h);
            }
        return meshes[name] = build.Done(name);
    }

    static Mesh Ring(string name, float radius, float thickness)
    {
        if (meshes.TryGetValue(name, out var mesh) && mesh != null) return mesh;
        const int Sides = 12, Round = 5;
        var build = new Faces();
        Vector3 At(int side, int round)
        {
            float a = side * 2f * Mathf.PI / Sides, b = -round * 2f * Mathf.PI / Round;
            float out_ = radius + Mathf.Cos(b) * thickness;
            return new Vector3(Mathf.Sin(a) * out_, Mathf.Sin(b) * thickness, Mathf.Cos(a) * out_);
        }
        for (int s = 0; s < Sides; s++)
            for (int r = 0; r < Round; r++)
            {
                Vector3 a = At(s, r + 1), b = At(s + 1, r + 1), c = At(s + 1, r), d = At(s, r);
                build.Triangle(a, b, c);
                build.Triangle(a, c, d);
            }
        return meshes[name] = build.Done(name);
    }

    /// <summary>Triangles with corners of their own, so every face is flat.</summary>
    sealed class Faces
    {
        readonly List<Vector3> corners = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<int> order = new List<int>();

        public void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int first = corners.Count;
            corners.Add(a);
            corners.Add(b);
            corners.Add(c);
            for (int i = 0; i < 3; i++)
            {
                normals.Add(normal);
                order.Add(first + i);
            }
        }

        public Mesh Done(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, new Vector2[corners.Count]);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

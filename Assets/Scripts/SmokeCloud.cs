using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// How a smoke grenade's cloud is drawn: all its puffs are one mesh, drawn in one go, and a small shader of its own
/// (Resources/Shaders/Smoke) makes them grow, breathe and turn. Until 1.22.15 each of its 30 puffs was an object with the
/// map's material, drawn one by one (twice over where there are shadows); weak graphics chips lost a third of their frames
/// next to a cloud. Where the puffs are is not decided here (<see cref="Grenades"/>: every game has them in the same places).
/// </summary>
public sealed class SmokeCloud
{
    static readonly int CloudId = Shader.PropertyToID("_Cloud");

    static Vector3[] ball, rounded;   // one puff, 1 m in radius: its corners and their normals ...
    static int[] faces;               // ... and its faces
    static Material material;
    static bool plain;                // the chip cannot run the shader: the map's own material, and puffs that only grow

    readonly GameObject shown;
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly MaterialPropertyBlock look = new MaterialPropertyBlock();

    /// <summary>
    /// The cloud round <paramref name="root"/>, not yet grown. <paramref name="puffs"/> are places in the world;
    /// <paramref name="random"/> gives each its grey and how it is turned. Null on a server without a screen.
    /// </summary>
    public static SmokeCloud Create(Transform root, List<(Vector3 At, float Radius)> puffs, System.Random random)
    {
        if (puffs.Count == 0 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
        Prepare();
        return new SmokeCloud(root, puffs, random);
    }

    static void Prepare()
    {
        if (ball == null) MakeBall();
        if (material != null) return;
        var shader = Resources.Load<Shader>("Shaders/Smoke");
        plain = shader == null || !shader.isSupported;
        material = plain ? Effects.Mat(new Color(0.8f, 0.8f, 0.8f)) : new Material(shader) { name = "Smoke" };
    }

    SmokeCloud(Transform root, List<(Vector3 At, float Radius)> puffs, System.Random random)
    {
        int count = ball.Length;
        var corners = new Vector3[puffs.Count * count];
        var normals = new Vector3[corners.Length];
        var middles = new Vector4[corners.Length];
        var colors = new Color32[corners.Length];
        var order = new int[puffs.Count * faces.Length];
        var lit = Lit(puffs);
        for (int p = 0; p < puffs.Count; p++)
        {
            byte grey = (byte)(random.Next(3) switch { 0 => 204, 1 => 219, _ => 189 });
            var turn = Quaternion.Euler(Angle(random), Angle(random), Angle(random));
            Vector3 at = puffs[p].At - root.position;
            var middle = new Vector4(at.x, at.y, at.z, p);
            var color = new Color32(grey, (byte)(lit[p] * 255f), (byte)(p % 2 == 0 ? 255 : 0), 255);
            for (int c = 0, i = p * count; c < count; c++, i++)
            {
                corners[i] = turn * ball[c] * puffs[p].Radius + (plain ? at : Vector3.zero);
                normals[i] = turn * rounded[c];
                middles[i] = middle;
                colors[i] = color;
            }
            for (int f = 0, i = p * faces.Length; f < faces.Length; f++, i++) order[i] = faces[f] + p * count;
        }
        mesh = new Mesh { name = "Smoke" };
        mesh.SetVertices(corners);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, middles);
        mesh.SetColors(colors);
        mesh.SetTriangles(order, 0, false);
        mesh.bounds = new Bounds(Vector3.up * 1.5f, new Vector3(10f, 7f, 10f));   // the shader puts the puffs where they are
        mesh.UploadMeshData(true);

        shown = new GameObject("Smoke");
        shown.transform.SetParent(root, false);
        shown.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = shown.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        Show(0f, 0f);
    }

    static float Angle(System.Random random) => (float)random.NextDouble() * 360f;

    /// <summary>How big the puffs are now (0 to 1) and how old the cloud is.</summary>
    public void Show(float size, float age)
    {
        if (renderer == null) return;
        if (plain) shown.transform.localScale = Vector3.one * size;
        look.SetVector(CloudId, new Vector4(size, age, 0f, 0f));
        renderer.SetPropertyBlock(look);
    }

    /// <summary>The mesh is this cloud's own, so it has to go with it (the object goes with its parent).</summary>
    public void Forget()
    {
        if (mesh != null) Object.Destroy(mesh);
    }

    // How much of the sun reaches each puff: none of it behind a wall, as far as the map's shadows go, and at the edge of the
    // shade something in between. Without shadows (Low) all of it.
    static float[] Lit(List<(Vector3 At, float Radius)> puffs)
    {
        var lit = new float[puffs.Count];
        var sun = RenderSettings.sun;
        bool shadows = sun != null && QualitySettings.shadows != ShadowQuality.Disable;
        for (int i = 0; i < lit.Length; i++)
            lit[i] = shadows && Physics.Raycast(puffs[i].At, -sun.transform.forward, 80f, Ballistics.EnvironmentMask | 1 << Ballistics.LeavesLayer, QueryTriggerInteraction.Ignore)
                ? 1f - sun.shadowStrength : 1f;
        if (!shadows) return lit;
        var smooth = new float[lit.Length];
        for (int i = 0; i < lit.Length; i++)
        {
            float sum = lit[i] * 2f, weight = 2f;
            for (int j = 0; j < lit.Length; j++)
            {
                if (j == i || (puffs[i].At - puffs[j].At).sqrMagnitude > 2.6f) continue;
                sum += lit[j];
                weight += 1f;
            }
            smooth[i] = sum / weight;
        }
        return smooth;
    }

    // A ball of 80 faces, its corners a little uneven, softly rounded (its normals point out from the middle).
    static void MakeBall()
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var points = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
        int[] twenty =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        // Each face in four: the corner in the middle of an edge is the same one for both faces that meet there.
        var between = new Dictionary<int, int>();
        int Between(int a, int b)
        {
            int key = Mathf.Min(a, b) * 64 + Mathf.Max(a, b);
            if (between.TryGetValue(key, out int point)) return point;
            points.Add((points[a] + points[b]).normalized);
            return between[key] = points.Count - 1;
        }
        var order = new List<int>();
        void Face(int a, int b, int c)
        {
            // Seen from outside.
            bool turned = Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), points[a] + points[b] + points[c]) < 0f;
            order.Add(a);
            order.Add(turned ? c : b);
            order.Add(turned ? b : c);
        }
        for (int i = 0; i < twenty.Length; i += 3)
        {
            int a = twenty[i], b = twenty[i + 1], c = twenty[i + 2];
            int ab = Between(a, b), bc = Between(b, c), ca = Between(c, a);
            Face(a, ab, ca);
            Face(b, bc, ab);
            Face(c, ca, bc);
            Face(ab, bc, ca);
        }
        rounded = points.ToArray();
        ball = new Vector3[rounded.Length];
        for (int i = 0; i < ball.Length; i++)
        {
            Vector3 p = rounded[i];
            ball[i] = p * (1f + 0.09f * Mathf.Sin(p.x * 7.1f + p.y * 3.3f) * Mathf.Cos(p.z * 5.7f - p.y * 4.1f));
        }
        faces = order.ToArray();
    }
}

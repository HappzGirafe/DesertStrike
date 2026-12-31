using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Paper confetti for the party skins (<see cref="PartyRocket"/>). Every piece in the match is a small two-sided quad of
/// one mesh, painted with the shared palette (<see cref="Effects.PaletteMaterial"/>), so all of it is a single draw call
/// and needs no particle shader (builds keep only the shaders that saved materials use). A piece flies out fast, is
/// stopped by the air, flutters down, lies on the floor for a moment and shrinks away. At most <see cref="Most"/> pieces;
/// fewer on Medium, Low and phones (<see cref="Share"/>). Purely visual: nothing collides, nothing goes over the network.
/// </summary>
public class Confetti : MonoBehaviour
{
    const int Most = 400;
    const float Fall = 3.4f;        // m/s2 pulling a piece down (paper is slowed by the air, so less than a stone's 9.8)
    const float Air = 2.3f;         // how fast the air stops it: Fall / Air is how fast it ends up falling
    const float ShrinkFor = 0.35f;  // seconds, at the end of its life

    static readonly Color[] Colours =
    {
        new Color(1f, 0.31f, 0.6f), new Color(0.21f, 0.71f, 0.95f), new Color(1f, 0.82f, 0.25f), new Color(0.27f, 0.84f, 0.61f),
        new Color(0.56f, 0.36f, 0.95f), new Color(1f, 0.98f, 0.94f), new Color(0.97f, 0.58f, 0.1f),
    };

    struct Piece
    {
        public Vector3 Position, Velocity, Axis;   // Axis: what it tumbles about
        public float Angle, Turn;                  // degrees, and degrees a second
        public float Age, Life, Floor, Width, Height;
        public bool Lies;
    }

    // One vertex, as the mesh's buffer has it (Awake).
    [StructLayout(LayoutKind.Sequential)]
    struct Corner
    {
        public Vector3 Position, Normal;
        public Vector2 Colour;                     // the palette's pixel
    }

    const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

    static Confetti current;
    static Vector2[] slots;                        // the palette's pixel of each colour

    readonly Piece[] pieces = new Piece[Most];
    readonly Corner[] corners = new Corner[Most * 8];   // eight a piece, four for each side
    int count;
    Mesh mesh;
    MeshRenderer look;

    /// <summary>False on a server without a screen: there is nobody to see it.</summary>
    public static bool Shown => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

    /// <summary>How many of <paramref name="most"/> pieces (or coins) this game's graphics quality shows.</summary>
    public static int Share(int most) =>
        Mathf.CeilToInt(most * (GameSettings.Quality == GraphicsQuality.High ? 1f : GameSettings.Quality == GraphicsQuality.Medium ? 0.7f : 0.4f));

    /// <summary>Throws <paramref name="most"/> pieces from a point: <paramref name="push"/> for all of them, up to
    /// <paramref name="spread"/> m/s each its own way, but none back through the surface whose normal is
    /// <paramref name="away"/>. They land at the height <paramref name="floor"/>.</summary>
    public static void Burst(Vector3 from, Vector3 push, float spread, int most, float floor, Vector3 away)
    {
        if (!Shown) return;
        for (int i = Share(most); i > 0; i--)
            Instance.Add(from, Off(push + Random.insideUnitSphere * spread, away), Random.Range(2.2f, 3.6f), floor);
    }

    /// <summary>One piece left behind in the air (a trail). It is gone before it lands.</summary>
    public static void Drop(Vector3 at, Vector3 velocity)
    {
        if (Shown) Instance.Add(at, velocity, Random.Range(0.7f, 1.2f), float.NegativeInfinity);
    }

    /// <summary><paramref name="velocity"/>, turned back if it points into the surface with this normal.</summary>
    public static Vector3 Off(Vector3 velocity, Vector3 normal) =>
        Vector3.Dot(velocity, normal) < 0f ? Vector3.Reflect(velocity, normal) : velocity;

    /// <summary>The height of the floor under a point (far below when there is none).</summary>
    public static float FloorUnder(Vector3 point) =>
        Physics.Raycast(point + Vector3.up * 0.1f, Vector3.down, out var hit, 14f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
            ? hit.point.y
            : float.NegativeInfinity;

    /// <summary>All gone at once (a new round or map).</summary>
    public static void Clear()
    {
        if (current == null) return;
        current.count = 0;
        current.look.enabled = false;
    }

    static Confetti Instance
    {
        get
        {
            if (current == null) current = new GameObject("Confetti").AddComponent<Confetti>();
            return current;
        }
    }

    void Awake()
    {
        slots = new Vector2[Colours.Length];
        for (int i = 0; i < slots.Length; i++) slots[i] = Effects.PaletteUV(Colours[i]);
        mesh = new Mesh { name = "Confetti" };
        mesh.MarkDynamic();
        // Room for all of them once and for all: a frame writes only the pieces there are, and draws only their triangles.
        // (Mesh.SetVertices with fewer vertices than the triangles know of is an error.)
        mesh.SetVertexBufferParams(Most * 8, new VertexAttributeDescriptor(VertexAttribute.Position),
                                   new VertexAttributeDescriptor(VertexAttribute.Normal),
                                   new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
        mesh.SetIndexBufferParams(Most * 12, IndexFormat.UInt16);
        var triangles = new ushort[Most * 12];
        for (int i = 0; i < Most; i++)
            for (int side = 0; side < 2; side++)
            {
                int v = i * 8 + side * 4, t = i * 12 + side * 6;
                triangles[t] = triangles[t + 3] = (ushort)v;
                triangles[t + 1] = (ushort)(v + 1);
                triangles[t + 2] = triangles[t + 4] = (ushort)(v + 2);
                triangles[t + 5] = (ushort)(v + 3);
            }
        mesh.SetIndexBufferData(triangles, 0, 0, triangles.Length);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        look = gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterial = Effects.PaletteMaterial;
        look.shadowCastingMode = ShadowCastingMode.Off;
        look.receiveShadows = false;
        look.enabled = false;
    }

    void OnDestroy() => Destroy(mesh);

    void Add(Vector3 position, Vector3 velocity, float life, float floor)
    {
        if (count >= Most) return;
        pieces[count] = new Piece
        {
            Position = position, Velocity = velocity, Axis = Random.onUnitSphere, Angle = Random.Range(0f, 360f),
            Turn = Random.Range(260f, 760f), Life = life, Floor = floor, Width = Random.Range(0.02f, 0.032f), Height = Random.Range(0.03f, 0.055f),
        };
        Paint(count++, slots[Random.Range(0, slots.Length)]);
        look.enabled = true;
    }

    void Paint(int piece, Vector2 slot)
    {
        for (int k = 0; k < 8; k++) corners[piece * 8 + k].Colour = slot;
    }

    void LateUpdate()
    {
        if (count == 0) return;
        float dt = Time.deltaTime, slowed = Mathf.Exp(-Air * dt);
        var low = Vector3.positiveInfinity;
        var high = Vector3.negativeInfinity;
        for (int i = count - 1; i >= 0; i--)
        {
            ref var p = ref pieces[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                count--;                               // the last piece takes its place (it has moved already)
                if (i == count) continue;
                pieces[i] = pieces[count];
                System.Array.Copy(corners, count * 8, corners, i * 8, 8);
                continue;
            }
            if (!p.Lies)
            {
                p.Velocity *= slowed;
                p.Velocity.y -= Fall * dt;
                p.Position += p.Velocity * dt;
                p.Angle += p.Turn * dt;
                if (p.Position.y < p.Floor + 0.012f)
                {
                    // Lies flat, turned as it fell; each a little higher or lower, so two do not flicker through each other.
                    p.Position.y = p.Floor + 0.006f + 0.008f * (i % 7) / 7f;
                    p.Lies = true;
                }
            }
            float size = 0.5f * Mathf.Clamp01((p.Life - p.Age) / ShrinkFor);
            var turn = p.Lies ? Quaternion.Euler(90f, p.Angle, 0f) : Quaternion.AngleAxis(p.Angle, p.Axis);
            Vector3 right = turn * new Vector3(p.Width * size, 0f, 0f), up = turn * new Vector3(0f, p.Height * size, 0f);
            Vector3 front = turn * Vector3.back;
            int v = i * 8;
            corners[v].Position = corners[v + 7].Position = p.Position - right - up;
            corners[v + 1].Position = corners[v + 6].Position = p.Position - right + up;
            corners[v + 2].Position = corners[v + 5].Position = p.Position + right + up;
            corners[v + 3].Position = corners[v + 4].Position = p.Position + right - up;
            for (int k = 0; k < 4; k++)
            {
                corners[v + k].Normal = front;
                corners[v + 4 + k].Normal = -front;
            }
            low = Vector3.Min(low, p.Position);
            high = Vector3.Max(high, p.Position);
        }
        look.enabled = count > 0;
        if (count == 0) return;
        var bounds = new Bounds();
        bounds.SetMinMax(low - Vector3.one * 0.1f, high + Vector3.one * 0.1f);
        mesh.SetVertexBufferData(corners, 0, 0, count * 8, 0, Quick);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, count * 12) { vertexCount = count * 8, bounds = bounds }, Quick);
        mesh.bounds = bounds;
    }
}

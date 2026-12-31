using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The bits a grenade throws about (<see cref="Effects.GrenadeBurst"/>): dark lumps of earth and iron that fly out, fall, lie
/// there for a moment and shrink away. One object with all the bits of a burst, used again for the next one. Purely visual:
/// they hurt nobody, and nothing goes over the network.
/// </summary>
public class Splinters : MonoBehaviour
{
    const int Most = 16;
    const float Life = 1.5f, ShrinkFor = 0.4f, Fall = 13f;

    static readonly Color[] Colours = { new Color(0.13f, 0.12f, 0.11f), new Color(0.3f, 0.25f, 0.18f), new Color(0.42f, 0.36f, 0.27f) };

    struct Bit
    {
        public Transform Look;
        public Vector3 Velocity, Spin;
        public float Size, WallAfter;   // WallAfter: when it meets a wall on its way (seconds)
    }

    readonly Bit[] bits = new Bit[Most];
    int count;
    float age, floor;

    public static void Burst(Vector3 point) =>
        EffectPool.Take("splinters", () => new GameObject("Splinters").AddComponent<Splinters>().gameObject).GetComponent<Splinters>().Fly(point);

    void Awake()
    {
        for (int i = 0; i < Most; i++)
        {
            var bit = Effects.Shape(PrimitiveType.Cube, transform, Vector3.zero, Vector3.one, Colours[i % Colours.Length], palette: true);
            bit.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            bits[i].Look = bit.transform;
        }
    }

    void Fly(Vector3 point)
    {
        age = 0f;
        count = Confetti.Share(Most);
        floor = Confetti.FloorUnder(point) + 0.02f;
        for (int i = 0; i < Most; i++)
        {
            ref var bit = ref bits[i];
            bit.Look.gameObject.SetActive(i < count);
            if (i >= count) continue;
            Vector3 way = Quaternion.Euler(0f, (i + Random.value) * 360f / count, 0f) * Vector3.forward;
            float speed = Random.Range(3f, 9f);
            bit.Velocity = way * speed + Vector3.up * Random.Range(2.5f, 7.5f);
            bit.Spin = Random.insideUnitSphere * 900f;
            bit.Size = Random.Range(0.04f, 0.11f);
            bit.WallAfter = Physics.Raycast(point, way, out var wall, speed * Life, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0f, wall.distance - 0.1f) / speed : Life;
            bit.Look.SetPositionAndRotation(point, Random.rotation);
            bit.Look.localScale = new Vector3(1f, 0.7f, 0.85f) * bit.Size;
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        if (age >= Life)
        {
            EffectPool.Return(gameObject, "splinters");
            return;
        }
        float left = Mathf.Clamp01((Life - age) / ShrinkFor);
        for (int i = 0; i < count; i++)
        {
            ref var bit = ref bits[i];
            if (left < 1f) bit.Look.localScale = new Vector3(1f, 0.7f, 0.85f) * (bit.Size * left);
            if (bit.Velocity == Vector3.zero) continue;   // it lies
            bit.Velocity.y -= Fall * dt;
            if (age >= bit.WallAfter) bit.Velocity.x = bit.Velocity.z = 0f;
            Vector3 at = bit.Look.position + bit.Velocity * dt;
            if (at.y <= floor)
            {
                at.y = floor;
                bit.Velocity = Vector3.zero;
            }
            bit.Look.position = at;
            bit.Look.Rotate(bit.Spin * dt);
        }
    }
}

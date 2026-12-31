using UnityEngine;

/// <summary>
/// A small copy of a party skin's projectile (the Birthday RPG's bitcoin), thrown out where the big one explodes
/// (<see cref="PartyRocket.Burst"/>): it spins through the air, bounces on the floor, falls flat, lies there for a moment
/// and shrinks away. Only for show: it touches nobody and cannot be picked up. Reused through <see cref="EffectPool"/>.
/// </summary>
public class PartyCoin : MonoBehaviour
{
    const float Size = 0.3f;         // of the full projectile (1.2 m across): 36 cm
    const float LiesAt = 0.024f;     // its middle above the floor, lying
    const float ShrinkFor = 0.35f;   // seconds, at the end of its life

    string kind;                     // in the EffectPool
    Vector3 velocity, axis;
    float turn, floor, age, life;
    bool lies;

    public static void Throw(WeaponSkin skin, Vector3 from, float floor, Vector3 away)
    {
        string kind = "party coin " + skin.WeaponId + "/" + skin.Id;
        var go = EffectPool.Take(kind, () =>
        {
            var made = new GameObject("Party Coin");
            WeaponModels.BuildProjectile(skin, made.transform);
            made.AddComponent<PartyCoin>().kind = kind;
            return made;
        });
        go.GetComponent<PartyCoin>().Fly(from, floor, away);
    }

    void Fly(Vector3 from, float floorHeight, Vector3 away)
    {
        var side = Random.insideUnitCircle.normalized * Random.Range(1.5f, 5.5f);
        velocity = Confetti.Off(new Vector3(side.x, Random.Range(3.5f, 7.5f), side.y), away);
        axis = Random.onUnitSphere;
        turn = Random.Range(500f, 1000f);
        floor = floorHeight;
        age = 0f;
        life = Random.Range(2.4f, 3.4f);
        lies = false;
        transform.SetPositionAndRotation(from, Random.rotation);
        transform.localScale = Vector3.one * Size;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        if (age >= life)
        {
            EffectPool.Return(gameObject, kind);
            return;
        }
        transform.localScale = Vector3.one * (Size * Mathf.Clamp01((life - age) / ShrinkFor));
        if (lies)
        {
            // Its face (+Z, as BuildProjectile lays it) up or down, whichever is nearer.
            Vector3 face = transform.forward;
            var flat = Quaternion.FromToRotation(face, face.y >= 0f ? Vector3.up : Vector3.down) * transform.rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, flat, 1f - Mathf.Exp(-14f * dt));
            return;
        }

        velocity += Physics.gravity * dt;
        Vector3 position = transform.position + velocity * dt;
        transform.Rotate(axis, turn * dt, Space.World);
        // On its edge it is half its width above the floor, lying almost nothing.
        float high = Mathf.Max(LiesAt, 0.6f * Size * new Vector2(transform.forward.x, transform.forward.z).magnitude);
        if (position.y < floor + high && velocity.y < 0f)
        {
            if (velocity.y > -1.8f)
            {
                lies = true;
                position.y = floor + LiesAt;
            }
            else
            {
                position.y = floor + high;
                velocity = new Vector3(velocity.x * 0.6f, velocity.y * -0.42f, velocity.z * 0.6f);
                turn *= 0.7f;
            }
        }
        transform.position = position;
    }
}

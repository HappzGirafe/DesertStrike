using UnityEngine;

/// <summary>
/// How a party skin's projectile flies (skin.json "party": the Birthday RPG and its bitcoin). Only the look and two
/// sounds: the <see cref="Rocket"/> on the same object does everything that counts (its path, its hit, its damage), the
/// same as with any other skin, and the normal shot, explosion and their sounds stay, so nobody mistakes it for less.
/// The coin leaves the launcher's mouth with a pop and a puff of confetti, small as it was in there, and grows on its
/// way (a rocket starts at the shooter's eyes: at its full size it would fill the whole view); it flips end over
/// end like a tossed coin and leaves a trail of confetti. Where it explodes, confetti and small coins fly about.
/// </summary>
public class PartyRocket : MonoBehaviour
{
    const float FlipSpeed = 860f;     // degrees a second
    const float SmallAt = 0.14f;      // its size in the launcher, of the full one
    const float GrownAfter = 9f;      // metres
    const float TrailFrom = 3.5f;     // the first piece of its trail (not in the shooter's face), then one every
    const float TrailEvery = 0.8f;    // metres

    static readonly Vector3 FlipAxis = new Vector3(1f, 0.16f, 0f).normalized;   // not quite level: a real toss wobbles

    Transform coin;                   // holds the projectile, face first as BuildProjectile lays it
    Vector3 start, direction, fromMouth;
    float nextDrop = TrailFrom;

    /// <summary>Takes over the look of <paramref name="projectile"/>, the skin's own, on a rocket just launched.</summary>
    public static void Attach(GameObject rocket, Transform projectile, Combatant shooter, Vector3 direction)
    {
        var party = rocket.AddComponent<PartyRocket>();
        party.start = rocket.transform.position;
        party.direction = direction;
        party.coin = new GameObject("Coin").transform;
        party.coin.SetParent(rocket.transform, false);
        projectile.SetParent(party.coin, false);

        // The launcher's mouth (this player's own in his hands, or the one a body holds); not one left somewhere else.
        if (shooter != null && shooter.Muzzle != null) party.fromMouth = shooter.Muzzle.position - party.start;
        if (party.fromMouth.sqrMagnitude > 9f) party.fromMouth = Vector3.zero;
        party.Place();

        bool own = shooter != null && shooter.IsPlayer;
        SoundFX.Play(SoundFX.PartyPop, party.start, own ? 0.45f : 0.6f, Random.Range(0.96f, 1.05f), !own, 70f);
        Vector3 mouth = party.start + party.fromMouth;
        Confetti.Burst(mouth, direction * 7f, 3.2f, 26, Confetti.FloorUnder(mouth), direction);

        if (GameSettings.DynamicLights)
        {
            var light = rocket.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.25f);
            light.intensity = 2f;
            light.range = 5f;
        }
    }

    /// <summary>What a party skin adds to its explosion at <paramref name="point"/>, next to a surface with this normal.</summary>
    public static void Burst(WeaponSkin skin, Vector3 point, Vector3 normal)
    {
        SoundFX.Play(SoundFX.CoinJingle, point, 0.9f, Random.Range(0.95f, 1.05f), true, 90f);
        if (!Confetti.Shown) return;
        float floor = Confetti.FloorUnder(point);
        Confetti.Burst(point, Vector3.up * 4f + normal * 3f, 13f, 130, floor, normal);
        for (int i = Confetti.Share(12); i > 0; i--) PartyCoin.Throw(skin, point, floor, normal);
    }

    // After Rocket's Update has moved it.
    void LateUpdate()
    {
        Place();
        for (float flown = Vector3.Distance(start, transform.position); nextDrop < flown; nextDrop += TrailEvery)
            Confetti.Drop(start + direction * nextDrop + Random.insideUnitSphere * 0.25f, direction * 3f + Random.insideUnitSphere * 1.6f);
    }

    void Place()
    {
        float flown = Vector3.Distance(start, transform.position), grown = Mathf.Clamp01(flown / GrownAfter);
        coin.localScale = Vector3.one * Mathf.Lerp(SmallAt, 1f, grown);
        coin.position = transform.position + fromMouth * (1f - grown);
        coin.localRotation = Quaternion.AngleAxis(FlipSpeed * flown / Speed, FlipAxis);
    }

    // By the way flown, not by the time: every game sees it turn the same, and a slow frame does not make it jump.
    static float Speed => WeaponData.Rpg.ProjectileSpeed;
}

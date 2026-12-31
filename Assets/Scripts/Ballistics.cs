using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hitscan shooting and line-of-sight checks. A bullet goes on through something thin (a door, a crate's corner, a thin
/// wall) when its gun is strong enough for it (<see cref="WeaponData.Pierce"/>), and does less damage behind it. Explosions
/// are here too (<see cref="Blast"/>).
/// </summary>
public static class Ballistics
{
    // Characters live on the built-in "Ignore Raycast" layer so sight checks only see the map,
    // while bullets (which use an explicit all-layers mask) still hit them.
    public const int CharacterLayer = 2;
    // A map's invisible walls ("Block_...", see ModelMap) are on the built-in "TransparentFX" layer, which nothing else
    // uses: people and bots stop at them, looks, bullets and grenades do not.
    public const int BarrierLayer = 1;
    // Leaves and cloth (ModelMap.HidesBehind) stop nothing, but nobody sees through them: only the bots' eyes meet this layer
    // (CanSee). It has no name in the project's settings; nothing else is on it.
    public const int LeavesLayer = 8;
    // A board across every window (ModelMap.ShutWindow), with glass or boards in it, open or empty: only the bots' bullets meet
    // it, for bots do not shoot through windows. People do, and everyone sees through.
    public const int WindowLayer = 9;
    /// <summary>Layers with nothing solid on them: shapes for one purpose only.</summary>
    public const int ShapesMask = 1 << LeavesLayer | 1 << WindowLayer;
    public const int EnvironmentMask = ~(1 << CharacterLayer | 1 << BarrierLayer | ShapesMask);

    static RaycastHit[] hits = new RaycastHit[64];
    static readonly IComparer<RaycastHit> byDistance =
        Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

    public static Vector3 ApplySpread(Vector3 direction, float degrees)
    {
        if (degrees <= 0f) return direction;
        Vector2 offset = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
        return (Quaternion.LookRotation(direction) * new Vector3(offset.x, offset.y, 1f)).normalized;
    }

    /// <summary>The bullet hitting someone now went through something first (for the kill feed's WALLBANG).</summary>
    public static bool ThroughWall { get; private set; }

    const int MostThings = 3;   // how many things one bullet goes through at most

    public static void Fire(Combatant shooter, Vector3 origin, Vector3 direction, WeaponData weapon, Vector3 tracerFrom)
    {
        var net = GameManager.Instance.Net;
        Vector3 end = origin + direction * weapon.Range;
        Vector3 from = origin;
        float range = weapon.Range, share = 1f;   // what is left of each after the things it went through
        float pierce = GameManager.Instance.Mode == GameMode.HideAndSeek ? 0f : weapon.Pierce;   // no finding people through walls
        for (int things = 0; ; things++)
        {
            if (!FirstHit(from, direction, range, shooter, out var hit)) break;
            end = hit.point;
            if (hit.collider.gameObject.layer == WindowLayer) break;   // a bot's
            var target = hit.collider.GetComponentInParent<Combatant>();
            if (target != null)
            {
                ThroughWall = things > 0;
                var result = target.TakeHit(shooter, weapon, hit.point, out bool headshot, share);
                ThroughWall = false;
                if (result != HitResult.None)
                {
                    Effects.Blood(hit.point);
                    net.RecordBlood(hit.point);
                    GameManager.Instance.ReportHit(shooter, headshot, result == HitResult.Kill);
                }
                break;
            }
            if (weapon.IsMelee) break;
            Effects.BulletHole(hit.point, hit.normal);
            net.RecordImpact(hit.point, hit.normal);
            if (things >= MostThings || !Through(hit.point, direction, pierce, out Vector3 exit, out Vector3 exitNormal, out float depth)) break;
            if (!shooter.IsHuman && WindowBetween(hit.point - direction * 0.05f, exit + direction * 0.05f)) break;   // a window's boards
            // Out of the other side: a hole there too, and what the thing took from the bullet.
            Effects.BulletHole(exit, exitNormal);
            net.RecordImpact(exit, exitNormal);
            share *= 1f - Mathf.Lerp(0.2f, 0.65f, depth / weapon.Pierce);
            pierce -= depth;
            range -= Vector3.Distance(from, exit) + 0.01f;
            from = exit + direction * 0.01f;
            end = from + direction * Mathf.Max(0f, range);
            if (range <= 0f) break;
        }
        if (!weapon.IsMelee)
        {
            Effects.Tracer(tracerFrom, end);
            net.RecordTracer(tracerFrom, end);
        }
    }

    // ----------------------------------------------------------------- through things

    static readonly RaycastHit[] sides = new RaycastHit[32];
    static readonly List<(float At, int Step, Vector3 Point, Vector3 Normal)> marks = new List<(float, int, Vector3, Vector3)>();

    /// <summary>
    /// Whether a bullet that hits the map at <paramref name="entry"/> comes out again within <paramref name="most"/>
    /// metres of solid: where, and how thick it was along its way. Things that touch or overlap (a door in its frame, a
    /// crate's planks) count as one.
    /// </summary>
    public static bool Through(Vector3 entry, Vector3 direction, float most, out Vector3 exit, out Vector3 exitNormal, out float depth)
    {
        exit = exitNormal = default;
        depth = 0f;
        if (most <= 0.01f) return false;
        // A ray only hits the outside of a mesh: the near sides looking forwards, the far sides looking back.
        const float Before = 0.01f;
        Vector3 start = entry - direction * Before;
        float length = most + Before;
        marks.Clear();
        MarkSides(start, direction, length, true);
        MarkSides(start + direction * length, -direction, length, false);
        // At the same place the way in first: two things that touch leave no gap between them.
        marks.Sort((a, b) => Mathf.Abs(a.At - b.At) > 0.004f ? a.At.CompareTo(b.At) : b.Step.CompareTo(a.Step));
        int inside = 0;
        foreach (var (at, step, point, normal) in marks)
        {
            inside += step;
            if (step > 0 || inside > 0) continue;
            exit = point;
            exitNormal = normal;
            depth = Mathf.Max(0f, at - Before);
            return true;
        }
        return false;   // too thick (or open at the back: the ground, an outer wall)
    }

    // Every side of the map's things that a ray meets, not only each thing's first one (one mesh can have several walls).
    static void MarkSides(Vector3 from, Vector3 direction, float length, bool entering)
    {
        int count = Physics.RaycastNonAlloc(from, direction, sides, length, EnvironmentMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = sides[i];
            float at = hit.distance;
            for (int n = 0; n < 8; n++)
            {
                marks.Add((entering ? at : length - at, entering ? 1 : -1, hit.point, hit.normal));
                float next = at + 0.003f;
                if (next >= length || !hit.collider.Raycast(new Ray(from + direction * next, direction), out hit, length - next)) break;
                at = next + hit.distance;
            }
        }
    }

    // Everything along a line, into `hits` (which grows when a crowd is in the way); how many there are, in any order.
    static int AllAlong(Vector3 from, Vector3 direction, float distance, int mask)
    {
        int count = Physics.RaycastNonAlloc(from, direction, hits, distance, mask, QueryTriggerInteraction.Ignore);
        while (count == hits.Length)
        {
            hits = new RaycastHit[2 * count];
            count = Physics.RaycastNonAlloc(from, direction, hits, distance, mask, QueryTriggerInteraction.Ignore);
        }
        return count;
    }

    /// <summary>Nearest hit along the ray, a character or the map (for a bot's bullet or rocket also a window), skipping
    /// <paramref name="ignore"/>'s own colliders: whoever shot.</summary>
    public static bool FirstHit(Vector3 origin, Vector3 direction, float distance, Combatant ignore, out RaycastHit hit)
    {
        int mask = Physics.AllLayers & ~(1 << BarrierLayer | ShapesMask);
        if (WindowsStopBots && ignore != null && !ignore.IsHuman) mask |= 1 << WindowLayer;
        int count = AllAlong(origin, direction, distance, mask);
        System.Array.Sort(hits, 0, count, byDistance);
        for (int i = 0; i < count; i++)
        {
            if (ignore != null && hits[i].collider.GetComponentInParent<Combatant>() == ignore) continue;
            hit = hits[i];
            return true;
        }
        hit = default;
        return false;
    }

    /// <summary>Host: an explosion (a rocket's, a grenade's) hurts everyone within the weapon's blast radius that no wall
    /// protects, its full damage in the middle and none at the edge; whoever caused it takes <paramref name="own"/> times that.
    /// Returns how many others it hurt.</summary>
    public static int Blast(Vector3 point, Combatant shooter, WeaponData weapon, float own = 1f)
    {
        var gm = GameManager.Instance;
        int hurt = 0;
        foreach (var target in gm.Combatants.ToArray())
        {
            if (target == null || !target.IsAlive) continue;
            float distance = Vector3.Distance(point, target.ChestPosition);
            if (distance > weapon.BlastRadius) continue;
            if (!HasLineOfSight(point, target.ChestPosition) && !HasLineOfSight(point, target.HeadPosition)) continue;

            float damage = weapon.Damage * (1f - distance / weapon.BlastRadius);
            if (target == shooter) damage *= own;
            var result = target.TakeExplosion(shooter, weapon, damage);
            if (result == HitResult.None || target == shooter) continue;
            hurt++;
            Effects.Blood(target.ChestPosition);
            gm.Net.RecordBlood(target.ChestPosition);
            gm.ReportHit(shooter, false, result == HitResult.Kill);
        }
        return hurt;
    }

    /// <summary>Whether nothing solid is between two places: a bullet or a blast gets there. Eyes may not: <see cref="CanSee"/>.</summary>
    public static bool HasLineOfSight(Vector3 from, Vector3 to) =>
        !Physics.Linecast(from, to, EnvironmentMask, QueryTriggerInteraction.Ignore);

    /// <summary>
    /// Whether a bot's eyes at one place see the other: nothing solid is in between, and no leaves either (smoke:
    /// <see cref="Grenades.Blocks"/>). A ray only meets the outside of a mesh, as in a player's picture: someone in a bush sees
    /// out of it and is not seen from outside.
    /// </summary>
    public static bool CanSee(Vector3 from, Vector3 to) =>
        !Physics.Linecast(from, to, LeavesHide ? EnvironmentMask | 1 << LeavesLayer : EnvironmentMask, QueryTriggerInteraction.Ignore);

    /// <summary>Whether a window is between two places: a bot does not shoot (nor throw) from one to the other.</summary>
    public static bool WindowBetween(Vector3 from, Vector3 to) =>
        WindowsStopBots && Physics.Linecast(from, to, 1 << WindowLayer, QueryTriggerInteraction.Ignore);

    /// <summary>False: bots see through leaves, or shoot through windows, as until 1.22.15 (tests: -ds-see-through-leaves,
    /// -ds-shoot-through-windows).</summary>
    internal static bool LeavesHide = !Asked("-ds-see-through-leaves"), WindowsStopBots = !Asked("-ds-shoot-through-windows");

    static bool Asked(string name) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

    /// <summary>True when a living teammate stands between the shooter and the point.</summary>
    public static bool FriendInLine(Combatant shooter, Vector3 to)
    {
        Vector3 from = shooter.EyePosition;
        Vector3 delta = to - from;
        int count = AllAlong(from, delta.normalized, delta.magnitude, 1 << CharacterLayer);
        for (int i = 0; i < count; i++)
        {
            var other = hits[i].collider.GetComponentInParent<Combatant>();
            if (other != null && other != shooter && other.IsAlive && other.Team == shooter.Team) return true;
        }
        return false;
    }
}

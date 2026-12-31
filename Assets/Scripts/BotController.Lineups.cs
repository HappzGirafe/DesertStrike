using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Throws that bots have ready before they set off (since 1.22.14), as players know theirs by heart: for each grenade a place on
/// the way and what is thrown from there. They throw at where the other side's people like to stand (SWAT's posts, and what
/// BotKnowledge learned from players), from just before their way comes in sight of it, and round the corners of their way;
/// smoke also on places that see them from afar. SWAT on the way to their posts throw onto the ways the Terrorists come by,
/// when they come by. They are worked out while everyone waits for the round to start, and on the way for what comes next
/// (hunting, retaking the site, Deathmatch), a little in every frame.
/// </summary>
public partial class BotController
{
    sealed class Lineup
    {
        public Vector3 Stand;
        public float From, Until;       // when it is of use
        public Idea Idea;
        public ThrowPlan Plan;
    }

    readonly List<Lineup> lineups = new List<Lineup>();
    IEnumerator<bool> rehearsal;        // working them out, or null
    bool newWay;                        // it goes another way now: they are to be worked out for that one

    const float Stride = 2f, Pace = 5f;     // it looks at its way every two metres; metres per second on foot
    const float InTheWay = 2f;              // so near to the place a throw was worked out for, it may work as well

    // From which step of its way it might throw something at which place: which kinds (a bit for each), when someone comes by
    // there (0: any time), and how good it seems (the lower the better).
    struct Chance
    {
        public int Step, Kinds;
        public Vector3 Place;
        public float When, Order;
        public bool For(GrenadeKind kind) => (Kinds & 1 << (int)kind) != 0;
    }
    const int AnyKind = 0xff, NoFire = AnyKind & ~(1 << (int)GrenadeKind.Molotov), OnlyHides = 1 << (int)GrenadeKind.Smoke | 1 << (int)GrenadeKind.Decoy;

    // What teammates have in mind: not the same twice.
    static readonly List<(Team Team, GrenadeKind Kind, Vector3 Place, float Until)> minds = new List<(Team, GrenadeKind, Vector3, float)>();

    void SetOffAnew()
    {
        lineups.Clear();
        rehearsal = null;
        newWay = true;
    }

    void Rehearse(double share)
    {
        if (newWay)
        {
            newWay = false;
            if (GameManager.Instance.GrenadesOn && Self.GrenadesCarried > 0) rehearsal = WorkOutLineups();
        }
        if (rehearsal != null && GoOn(rehearsal, share)) rehearsal = null;
    }

    // At a place it had in mind for a throw: there it goes, unless a teammate is where it would go off.
    bool ThrowAsPlanned()
    {
        for (int i = lineups.Count - 1; i >= 0; i--)
        {
            var lineup = lineups[i];
            if (Time.time > lineup.Until || Self.GrenadeCount(lineup.Idea.Kind) == 0)
            {
                lineups.RemoveAt(i);
                continue;
            }
            if (Time.time < lineup.From || FlatDistance(transform.position, lineup.Stand) > InTheWay || Mathf.Abs(transform.position.y - lineup.Stand.y) > 1.5f) continue;
            bool may = MayThrow(lineup.Idea.Kind, lineup.Idea.Place);
            if (may && !lineup.Plan.From(Self.EyePosition))
            {
                lineup.From = Time.time + 0.1f;   // a step further, perhaps
                continue;
            }
            lineups.RemoveAt(i);
            if (!may) continue;
            plan = lineup.Plan;
            if (CountGrenades) Note($"takes a {lineup.Idea.Kind} for {lineup.Idea.Place}, {FlatDistance(transform.position, lineup.Idea.Place):0} m away ({lineup.Idea.Why}, as planned{(plan.Near ? ", near" : "")})");
            Begin(lineup.Idea);
            return true;
        }
        return false;
    }

    IEnumerator<bool> WorkOutLineups()
    {
        var gm = GameManager.Instance;
        var map = gm.Map;
        KnowTheWays(map);
        bool retake = Self.Team == Team.Swat && gm.Bomb.State == BombState.Planted;
        bool guard = Self.Team == Team.Swat && !retake && !hunting && gm.Mode == GameMode.Bomb;
        float setOff = Mathf.Max(Time.time, startMovingAt);

        // Its way.
        var way = new List<Vector3>();
        var ahead = new List<Vector3>();
        if (retake) ahead.Add(gm.Bomb.Position);
        else for (int i = routeIndex; i < route.Count; i++) ahead.Add(route[i]);
        Vector3 at = transform.position;
        float next = 0f;
        foreach (var point in ahead)
        {
            next = AddSteps(way, at, point, next, Stride);
            at = point;
            yield return true;
        }
        if (way.Count < 2) yield break;
        var eye = Vector3.up * (Combatant.StandHeight - 0.18f);
        Vector3 end = way[way.Count - 1];

        // The first fights are soon: the sooner on its way the better.
        const float Later = 0.04f;
        var chances = new List<Chance>();
        if (!retake && !hunting && gm.Mode == GameMode.Bomb)
        {
            // Where the others come by on their way, just when they do; from its post SWAT wait for that.
            for (int step = 1; step < way.Count; step += 2)
            {
                if (step == way.Count - 2) step++;
                bool atPost = guard && step == way.Count - 1;
                float arrives = setOff + step * Stride / Pace;
                foreach (var (place, seconds) in comingBy[Self.Team == Team.Terrorists ? 1 : 0])
                {
                    float when = gm.RoundLiveAt + seconds + 0.5f, away = FlatDistance(way[step], place);
                    if (when < arrives + 2f || when > arrives + (atPost ? 15f : 6f) || away < 8f || away > FarthestThrow) continue;
                    chances.Add(new Chance { Step = step, Place = place, When = atPost ? when : 0f, Order = Random.value + step * Later, Kinds = AnyKind });
                }
                yield return true;
            }
        }
        if (!guard)
        {
            // Where someone may stand: just before it comes in sight of that, or somewhat earlier.
            foreach (var place in PlacesToClear(gm, retake))
            {
                int before = -1;
                float nearest = 25f;
                // Not a fire in its own way.
                int which = way.Exists(w => FlatDistance(w, place) < 3.5f) ? NoFire : AnyKind;
                for (int i = 0; i < way.Count; i++)
                {
                    float away = FlatDistance(way[i], place);
                    if (away < 55f && Ballistics.CanSee(way[i] + eye, place + Vector3.up * 1.5f))
                    {
                        before = i - 1;
                        // Seen from afar: smoke there, as soon as it can throw that far.
                        while (i < way.Count && FlatDistance(way[i], place) > 40f) i++;
                        if (i < way.Count) chances.Add(new Chance { Step = i, Place = place, Order = Random.value + i * Later, Kinds = OnlyHides });
                        break;
                    }
                    if (away > nearest) continue;   // never in sight: from where it passes by
                    nearest = away;
                    before = i;
                }
                yield return true;
                float order = Random.value + before * Later;
                for (int i = before, few = 0; i >= 0 && few < 3; i -= 2)
                {
                    float away = FlatDistance(way[i], place);
                    if (away < 8f || away > FarthestThrow) continue;
                    chances.Add(new Chance { Step = i, Place = place, Order = order + few++ * 0.1f, Kinds = which });
                }
            }
            // Round the corners of its way, before it goes there; at the start of a round not so near to its own spawn.
            for (int i = hunting || retake || gm.Mode == GameMode.Deathmatch ? 0 : 5; i < way.Count - 5; i++)
            {
                for (int j = i + 5; j < way.Count && j < i + 11; j++)
                {
                    if (FlatDistance(way[i], way[j]) < 9f || Ballistics.CanSee(way[i] + eye, way[j] + Vector3.up * 1.5f)) continue;
                    chances.Add(new Chance { Step = i, Place = way[Mathf.Min(j + 1, way.Count - 1)], Order = Random.value + 0.2f + i * Later, Kinds = NoFire });
                    i += 3;
                    break;
                }
                yield return true;
            }
        }
        chances.Sort((a, b) => a.Order.CompareTo(b.Order));

        // One for each of its grenades; the one with the bomb keeps its smoke for the plant, and most keep the one that hurts for
        // someone they know of.
        var kinds = new List<GrenadeKind>();
        for (var kind = GrenadeKind.Smoke; kind <= GrenadeKind.Frag; kind++)
            for (int i = 0; i < Self.GrenadeCount(kind); i++)
                if (Random.value < Eager * (kind == GrenadeKind.Frag ? 0.35f : 1f) && !(kind == GrenadeKind.Smoke && gm.Bomb.Carrier == Self)) kinds.Insert(Random.Range(0, kinds.Count + 1), kind);
        foreach (var kind in kinds)
        {
            if (kind == GrenadeKind.Molotov && retake) continue;   // it wants to go there itself
            int plans = 0;
            foreach (var chance in chances)
            {
                int step = chance.Step;
                Vector3 place = chance.Place;
                float away = FlatDistance(way[step], place);
                if (!chance.For(kind) || away < Least(kind) || away > Most(kind) || lineups.Exists(l => FlatDistance(l.Stand, way[step]) < 4f || FlatDistance(l.Idea.Place, place) < 4f)
                    || minds.Exists(m => m.Team == Self.Team && m.Kind == kind && Time.time < m.Until && FlatDistance(m.Place, place) < 6f)) continue;
                if (++plans > 14) break;
                var there = new ThrowPlan(kind, way[step] + eye, place, Within(kind), 0f);
                for (var tries = there.Work(); tries.MoveNext();) yield return true;
                if (!there.Found) continue;
                // When someone comes by: it goes off just then. A second to take it out and throw.
                float from = chance.When > 0f ? chance.When - there.Seconds - 1f : 0f;
                lineups.Add(new Lineup
                {
                    Stand = way[step], From = from, Until = chance.When > 0f ? from + 4f : float.MaxValue, Plan = there,
                    Idea = new Idea { Kind = kind, Place = place, Within = Within(kind), Why = retake ? "for the retake" : guard ? "they come this way" : "someone may be there" },
                });
                minds.RemoveAll(m => Time.time > m.Until);
                minds.Add((Self.Team, kind, place, Time.time + 40f));
                break;
            }
            if (CountGrenades) Note($"has {(plans <= 14 && lineups.Exists(l => l.Idea.Kind == kind) ? "a" : "no")} plan for its {kind} after {plans} tries ({chances.Count} chances on {way.Count} steps)");
        }
    }

    // Where the other side's people may stand: SWAT's posts, what players like, else the map's key places; round the bomb.
    static readonly List<Vector3> toClear = new List<Vector3>();
    List<Vector3> PlacesToClear(GameManager gm, bool retake)
    {
        toClear.Clear();
        var map = gm.Map;
        var enemy = Self.Team == Team.Terrorists ? Team.Swat : Team.Terrorists;
        if (gm.Mode == GameMode.Bomb && enemy == Team.Swat) toClear.AddRange(posts);
        if (Learned) toClear.AddRange(BotKnowledge.Instance.SpotsOf(enemy));
        if (retake)
        {
            toClear.RemoveAll(p => FlatDistance(p, gm.Bomb.Position) > 22f);
            for (int i = 0; i < 6; i++)
                if (NavMesh.SamplePosition(gm.Bomb.Position + Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward * 6f, out var spot, 2f, NavMesh.AllAreas)) toClear.Add(spot.position);
        }
        else if (toClear.Count < 6) toClear.AddRange(map.KeyPoints);
        toClear.RemoveAll(p => map.InClosedSite(p));
        return new List<Vector3>(toClear);
    }

    // The way on foot from one place to another, a point every so many metres; returns how far after its end the next one comes.
    static NavMeshPath stepsPath;
    static float AddSteps(List<Vector3> way, Vector3 from, Vector3 to, float next, float apart)
    {
        stepsPath ??= new NavMeshPath();
        if (!NavMesh.SamplePosition(from, out var start, 3f, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out var end, 3f, NavMesh.AllAreas)
            || !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, stepsPath)) return next;
        var corners = stepsPath.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            float leg = Vector3.Distance(corners[i - 1], corners[i]);
            for (; next < leg; next += apart) way.Add(Vector3.Lerp(corners[i - 1], corners[i], next / leg));
            next -= leg;
        }
        return next;
    }

    static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // ----------------------------------------------------------------- the ways and posts on a map

    static readonly List<Vector3> posts = new List<Vector3>();   // where SWAT's routes end
    // Along the Terrorists' and SWAT's routes: places, and when they come by (seconds after the round goes live).
    static readonly List<(Vector3 Place, float At)>[] comingBy = { new List<(Vector3, float)>(), new List<(Vector3, float)>() };
    static GameMap waysOf;
    static string waysWithout;

    // Without the map's closed side.
    static void KnowTheWays(GameMap map)
    {
        if (!GameManager.Instance.GrenadesOn || (waysOf == map && waysWithout == map.ClosedSite) || map.TerroristSpawns.Count == 0 || map.SwatSpawns.Count == 0) return;
        waysOf = map;
        waysWithout = map.ClosedSite;
        foreach (var ways in comingBy) ways.Clear();
        posts.Clear();
        const float Apart = 3f;
        var way = new List<Vector3>();
        void Follow(List<Vector3> route, Vector3 spawn, List<(Vector3, float)> places)
        {
            way.Clear();
            float next = 0f;
            foreach (var point in route)
            {
                if (map.InClosedSite(point)) continue;
                next = AddSteps(way, spawn, point, next, Apart);
                spawn = point;
            }
            for (int i = 4; i < way.Count; i++) places.Add((way[i], i * Apart / Pace));   // not in their own spawn
        }
        foreach (var post in map.SwatPosts())
        {
            if (post.Route.Count == 0 || map.InClosedSite(post.Route[post.Route.Count - 1])) continue;
            posts.Add(post.Route[post.Route.Count - 1]);
            Follow(post.Route, map.SwatSpawns[0], comingBy[1]);
        }
        for (int site = 0; site < 2; site++)
        {
            if (map.ClosedSite == (site == 0 ? "A" : "B")) continue;
            foreach (var route in map.TerroristRoutes(site == 0)) Follow(route, map.TerroristSpawns[0], comingBy[0]);
        }
        foreach (var place in map.KeyPoints)
        {
            way.Clear();
            if (!map.InClosedSite(place)) AddSteps(way, map.TerroristSpawns[0], place, 0f, Apart);
            if (way.Count > 6) comingBy[0].Add((place, way.Count * Apart / Pace));
        }
        if (CountGrenades) Debug.Log($"[Bots] {comingBy[0].Count} places on the Terrorists' ways, {comingBy[1].Count} on SWAT's, {posts.Count} posts");
    }

    // ----------------------------------------------------------------- their own flashbangs

    // Where and when the flashbangs bots threw go off.
    static readonly List<(Team Team, Vector3 At, float When)> flashes = new List<(Team, Vector3, float)>();

    // One of its team's flashbangs is about to go off in front of it: it looks away, as they call them out.
    void LookAwayFromFlash()
    {
        for (int i = flashes.Count - 1; i >= 0; i--)
        {
            var (team, at, when) = flashes[i];
            if (Time.time > when + 0.15f)
            {
                flashes.RemoveAt(i);
                continue;
            }
            if (team != Self.Team || Time.time < when - 0.6f || !skill.Strafe || targetVisible) continue;
            Vector3 to = Level(at - transform.position);
            if (to.magnitude > 35f || Vector3.Angle(transform.forward, to) > 130f || !Ballistics.HasLineOfSight(Self.EyePosition, at + Vector3.up * 0.1f)) continue;
            TurnTowards(transform.position - to, 600f);
            return;
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>What a grenade does. The network sends them as these numbers: a new one goes at the end.</summary>
public enum GrenadeKind : byte { None, Smoke, Flash, Decoy, Molotov, Frag }

/// <summary>
/// Thrown grenades and what they leave (since 1.22.11):
/// - smoke: once it lies still, a cloud nobody sees through (people and bots) for 16 s; it puts out fire;
/// - flashbang: goes off 1.6 s after the throw and blinds everyone who sees it, longer the nearer and the more straight
///   they look at it, friends and the thrower too;
/// - decoy: where it stops it fires like the gun of whoever threw it for 14 s (bots go and look);
/// - molotov: bursts on the ground and burns there for 7 s; nobody is safe in the fire, and it does not go through walls;
/// - the plain grenade (Frag, since 1.22.12): blows up 1.7 s after the throw and hurts everyone within 7 m that no wall
///   protects, less the farther away; teammates only with friendly fire, the thrower always.
/// They stay on the map: over its outer walls they come back from the edge (<see cref="GameMap.PastEdge"/>, since 1.22.13).
///
/// The host decides where they fly and what they do. A network client flies them along the same way for the picture and
/// takes every change from the host (NetSession.Extras). Everything goes at the start of each round.
/// </summary>
public class Grenades : MonoBehaviour
{
    public const float SmokeTime = 16f, FireTime = 7f, DecoyTime = 14f, FlashFuse = 1.6f, FragFuse = 1.7f;
    const float BurstStays = 0.8f;              // a burst flashbang or grenade stays this long in the list, so that every game hears of it
    // How hard they are thrown, in m/s: with all one's strength (left click, FIRE on a phone), or half of it (right click).
    // Until 1.22.12 it was 18 and 7.5. Where the match runs decides: its throws reach every game with their speed.
    const float FarSpeed = 36f, NearSpeed = FarSpeed / 2f;
    const float Gravity = 12f, Radius = 0.07f, Step = 1f / 60f;
    const float FireDamage = 10f, BurnEvery = 0.25f;
    const float LongestBlind = 4.5f;
    const float Stuck = 0.6f;                   // caught somewhere (between two roofs) where it never lies still: it goes off after this
    const int MostAtOnce = 40;

    public enum Phase : byte { Flying, Active }

    public sealed class Thrown
    {
        public int Id;
        public GrenadeKind Kind;
        public Phase Phase;
        public Vector3 Position, Velocity;
        public float Age;                       // seconds in this phase
        public Combatant Thrower;               // host only
        public Team Team;
        public WeaponData Sounds;               // a decoy: the gun it sounds like
        public bool Resting;
        public float RestedFor;
        internal Vector3 LastPlace;             // it was here when it last moved, and how old it was then (Fuse)
        internal float MovedAt;

        internal float Pending;                 // time not yet flown (whole steps only)
        internal float NextBounceSound;
        internal Transform Model;
        internal Quaternion Turn = Quaternion.identity;
        internal Vector3 Spin;
        // What it leaves: puffs or flames (their places, and the objects that show them).
        internal readonly List<(Vector3 At, float Radius)> Puffs = new List<(Vector3, float)>();
        internal readonly List<Vector3> Flames = new List<Vector3>();
        internal readonly List<Transform> Shown = new List<Transform>();
        internal SmokeCloud Cloud;
        internal GameObject Root;
        internal Light Light;
        internal List<float> Shots;
        internal int NextShot;
    }

    public readonly List<Thrown> Items = new List<Thrown>();

    /// <summary>Host: something was thrown, went off or ended: the others should hear of it at once.</summary>
    public bool News;

    GameManager gm;
    int nextId = 1;
    float nextBurn;
    readonly List<Thrown> blasts = new List<Thrown>();   // host: grenades that blew up this frame

    void Awake() => gm = GetComponent<GameManager>();

    void OnEnable() => Camera.onPreCull += BeforeDrawing;

    void OnDisable() => Camera.onPreCull -= BeforeDrawing;

    public void Clear()
    {
        if (!rehearsed && Confetti.Shown && gm.Map != null && gm.MainCamera != null) StartCoroutine(Rehearse());
        foreach (var g in Items) Forget(g);
        Items.Clear();
        blasts.Clear();
        blindFrom = -1f;
        News = true;
    }

    // How long it flies at most: its fuse, or long enough to come to rest (thrown straight up it is back down after 6 s, and
    // bounces for another four).
    static float FliesFor(GrenadeKind kind) =>
        kind == GrenadeKind.Flash ? FlashFuse : kind == GrenadeKind.Frag ? FragFuse : kind == GrenadeKind.Molotov ? 7f : 11f;

    static float Lasts(GrenadeKind kind) =>
        kind == GrenadeKind.Smoke ? SmokeTime : kind == GrenadeKind.Decoy ? DecoyTime : kind == GrenadeKind.Molotov ? FireTime : BurstStays;

    // ----------------------------------------------------------------- the throw and the flight

    /// <summary>The speed a grenade leaves the hand with: along the view, but a little higher (as an arm throws).</summary>
    public static Vector3 ThrowVelocity(Vector3 direction, bool near)
    {
        direction.Normalize();
        float up = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
        up = Mathf.Min(up + 9f * (1f - Mathf.Abs(up) / 90f), 88f) * Mathf.Deg2Rad;
        var flat = new Vector3(direction.x, 0f, direction.z);
        flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
        return (flat * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up)) * (near ? NearSpeed : FarSpeed);
    }

    static Vector3 LeavesHandAt(Vector3 eye, Vector3 direction)
    {
        const float Ahead = 0.45f;
        return Physics.SphereCast(eye, Radius, direction, out var wall, Ahead, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
            ? eye + direction * Mathf.Max(0f, wall.distance - 0.02f)
            : eye + direction * Ahead;
    }

    /// <summary>Host: a grenade leaves someone's hand.</summary>
    public void Throw(Combatant thrower, WeaponData weapon, Vector3 eye, Vector3 direction, bool near)
    {
        if (gm.IsClient) return;
        if (Items.Count >= MostAtOnce) Remove(Items[0]);
        var g = new Thrown
        {
            Id = nextId, Kind = weapon.Grenade, Position = LeavesHandAt(eye, direction.normalized), Velocity = ThrowVelocity(direction, near),
            Thrower = thrower, Team = thrower.Team,
            Sounds = weapon.Grenade == GrenadeKind.Decoy ? (thrower.Primary ?? thrower.Secondary)?.Data ?? WeaponData.Glock : null,
        };
        nextId = nextId >= 60000 ? 1 : nextId + 1;
        Add(g);
        News = true;
        Debug.Log($"[Grenades] {thrower.DisplayName} throws a {weapon.Name}{(near ? " near" : "")}");
    }

    void Add(Thrown g)
    {
        g.Model = GrenadeModels.Build(g.Kind, null);
        g.Model.name = "Thrown " + g.Kind;
        foreach (var renderer in g.Model.GetComponentsInChildren<Renderer>(true)) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var pin = g.Model.Find(GrenadeModels.Pin);
        if (pin != null) pin.gameObject.SetActive(false);
        var flame = g.Model.Find(GrenadeModels.Flame);
        if (flame != null) flame.gameObject.SetActive(true);
        g.Model.localScale = Vector3.one * 1.25f;
        var random = new System.Random(g.Id * 31 + (int)g.Kind);
        g.Spin = new Vector3((float)random.NextDouble() * 500f + 300f, (float)random.NextDouble() * 200f, (float)random.NextDouble() * 300f - 150f);
        g.Turn = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
        Items.Add(g);
        if (g.Phase == Phase.Flying) g.Model.SetPositionAndRotation(g.Position, g.Turn);
    }

    void Remove(Thrown g)
    {
        Forget(g);
        Items.Remove(g);
        News = true;
    }

    static void Forget(Thrown g)
    {
        if (g.Model != null) Destroy(g.Model.gameObject);
        if (g.Root != null) Destroy(g.Root);
        g.Cloud?.Forget();
    }

    void Update()
    {
        if (Items.Count == 0) return;
        float dt = Time.deltaTime;
        bool decides = !gm.IsClient;
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var g = Items[i];
            g.Age += dt;
            if (g.Phase == Phase.Flying)
            {
                Fly(g, dt);
                if (decides && !Fuse(g)) continue;
            }
            // The host's list ends an effect on the other games; the second more is for when that message is lost.
            else if (g.Age >= Lasts(g.Kind) + (decides ? 0f : 1f))
            {
                Remove(g);
                continue;
            }
            Show(g, dt);
        }
        // Whom they hurt, after all have moved on: a kill can end the round, and with it everything here.
        if (blasts.Count > 0)
        {
            var burst = blasts.ToArray();
            blasts.Clear();
            foreach (var g in burst) Hurt(g);
        }
        if (decides && Time.time >= nextBurn)
        {
            nextBurn = Time.time + BurnEvery;
            Burn();
        }
    }

    // In whole steps of 1/60 s, so that every game flies it along the same way.
    void Fly(Thrown g, float dt)
    {
        g.Pending = Mathf.Min(g.Pending + dt, 0.5f);
        while (g.Pending >= Step && !g.Resting)
        {
            g.Pending -= Step;
            StepOn(g);
        }
        if (g.Resting)
        {
            g.Pending = 0f;
            g.RestedFor += dt;
        }
        else g.Turn *= Quaternion.Euler(g.Spin * dt);
    }

    void StepOn(Thrown g)
    {
        if (!StepOn(g.Kind, ref g.Position, ref g.Velocity, ref g.Resting, out float into)) return;
        g.Spin *= 0.8f;
        if (into == 0f) News = true;   // games before 1.22.13 do not know the map's edge: they hear of it at once
        if (into > 1.2f && Time.time >= g.NextBounceSound)
        {
            g.NextBounceSound = Time.time + 0.08f;
            SoundFX.Play(SoundFX.GrenadeBounce, g.Position, Mathf.Clamp01(0.25f + into * 0.06f), Random.Range(0.92f, 1.08f), true, 30f);
        }
    }

    // One step of a flight. True when it bounced off something, and how hard (0: at the map's edge, over the outer walls).
    static bool StepOn(GrenadeKind kind, ref Vector3 position, ref Vector3 velocity, ref bool resting, out float into)
    {
        into = 0f;
        velocity += Vector3.down * (Gravity * Step);
        Vector3 move = velocity * Step;
        float length = move.magnitude;
        if (length < 1e-5f) return false;
        if (!Physics.SphereCast(position, Radius, move / length, out var hit, length + 0.01f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore))
        {
            position += move;
            if (!GameManager.Instance.Map.PastEdge(position, out var outwards, out float by)) return false;
            float leaving = Vector3.Dot(velocity, outwards);
            if (leaving <= 0f) return false;
            position -= outwards * by;
            velocity = (velocity - outwards * leaving) * 0.74f - outwards * (leaving * 0.42f);
            return true;
        }
        position += move / length * Mathf.Max(0f, hit.distance - 0.01f);
        bool floor = hit.normal.y > 0.6f;
        into = -Vector3.Dot(velocity, hit.normal);
        Vector3 along = velocity + hit.normal * into;
        if (kind == GrenadeKind.Molotov && floor)
        {
            // It bursts here (on the host: Fuse); no game lets it bounce on.
            velocity = Vector3.zero;
            resting = true;
            return false;
        }
        if (floor && into < 1.4f)
        {
            // Rolling to a stop.
            velocity = along * 0.955f;
            if (along.magnitude < 0.55f)
            {
                velocity = Vector3.zero;
                resting = true;
            }
            return false;
        }
        velocity = along * 0.74f + hit.normal * (Mathf.Max(0f, into) * 0.42f);
        return true;
    }

    // Host: whether it goes off now. False when it is gone.
    bool Fuse(Thrown g)
    {
        bool off = g.Age >= FliesFor(g.Kind);
        if (g.Kind != GrenadeKind.Flash && g.Kind != GrenadeKind.Frag)
        {
            off |= g.Resting && (g.Kind == GrenadeKind.Molotov || g.RestedFor > 0.15f);
            if (g.Age < 0.1f || (g.Position - g.LastPlace).sqrMagnitude > 0.04f)
            {
                g.LastPlace = g.Position;
                g.MovedAt = g.Age;
            }
            else off |= g.Age - g.MovedAt > Stuck;
        }
        if (g.Position.y < -60f)
        {
            Remove(g);
            return false;
        }
        if (!off) return true;
        if (g.Kind == GrenadeKind.Molotov)
        {
            // On the ground under it (it may have burst in the air), unless there is smoke, which puts it out at once.
            if (!Physics.Raycast(g.Position + Vector3.up * 0.2f, Vector3.down, out var ground, 5f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
                || InsideSmoke(ground.point + Vector3.up * 0.5f) > 0f)
            {
                SoundFX.Play(SoundFX.GlassBreak, g.Position, 0.8f, 1f, true, 45f);
                Remove(g);
                return false;
            }
            g.Position = ground.point;
        }
        Activate(g, 0f);
        News = true;
        return true;
    }

    // ----------------------------------------------------------------- going off

    /// <summary>It goes off where it is (<paramref name="age"/> seconds ago: a player who joined late sees it as it is now).</summary>
    void Activate(Thrown g, float age)
    {
        g.Phase = Phase.Active;
        g.Age = age;
        g.Velocity = Vector3.zero;
        g.Resting = true;
        bool host = !gm.IsClient;
        bool fresh = age < 0.7f;
        g.Root = new GameObject(g.Kind + " effect");
        g.Root.transform.position = g.Position;
        switch (g.Kind)
        {
            case GrenadeKind.Smoke:
                PlacePuffs(g);
                if (fresh) SoundFX.Play(SoundFX.SmokeHiss, g.Position, 0.8f, 1f, true, 40f);
                if (host)
                {
                    gm.ReportNoise(g.Position, g.Team, 10f);
                    // It puts out the fires it reaches.
                    foreach (var fire in Items.FindAll(f => f.Kind == GrenadeKind.Molotov && f.Phase == Phase.Active && Vector3.Distance(f.Position, g.Position) < 4.2f))
                        Remove(fire);
                }
                break;
            case GrenadeKind.Flash:
                if (fresh) GoFlash(g);
                if (host) gm.ReportNoise(g.Position, g.Team, 45f);
                break;
            case GrenadeKind.Frag:
                if (fresh)
                {
                    Effects.GrenadeBurst(BlastPoint(g));
                    SoundFX.Play(SoundFX.GrenadeBlast, g.Position, 1f, Random.Range(0.94f, 1.05f), true, 140f);
                }
                if (host)
                {
                    gm.ReportNoise(g.Position, g.Team, 60f);
                    blasts.Add(g);
                }
                break;
            case GrenadeKind.Decoy:
                PlanShots(g);
                break;
            case GrenadeKind.Molotov:
                PlaceFlames(g);
                if (fresh)
                {
                    SoundFX.Play(SoundFX.GlassBreak, g.Position, 0.8f, 1f, true, 45f);
                    SoundFX.Play(SoundFX.FireBurst, g.Position, 0.9f, 1f, true, 60f);
                }
                if (host) gm.ReportNoise(g.Position, g.Team, 22f);
                break;
        }
        if (g.Kind != GrenadeKind.Decoy && g.Kind != GrenadeKind.Smoke && g.Model != null)
        {
            Destroy(g.Model.gameObject);
            g.Model = null;
        }
        if (host) Debug.Log($"[Grenades] {g.Kind} at {g.Position.x:0.0}, {g.Position.y:0.0}, {g.Position.z:0.0}" +
                            (g.Kind == GrenadeKind.Smoke ? $": {g.Puffs.Count} puffs" : g.Kind == GrenadeKind.Molotov ? $": {g.Flames.Count} flames" : ""));
    }

    // Everything shown from one frame to the next.
    void Show(Thrown g, float dt)
    {
        if (g.Model != null) g.Model.SetPositionAndRotation(g.Position + Vector3.up * (g.Resting ? -0.03f : 0f), Lying(g));
        if (g.Phase != Phase.Active) return;
        if (g.Kind == GrenadeKind.Smoke) g.Cloud?.Show(SmokeSize(g), g.Age);
        else if (g.Kind == GrenadeKind.Molotov) ShowFire(g);
        else if (g.Kind == GrenadeKind.Decoy) FireDecoy(g);
    }

    // Lying on its side once it has stopped.
    static Quaternion Lying(Thrown g)
    {
        if (!g.Resting) return g.Turn;
        g.Turn = Quaternion.RotateTowards(g.Turn, Quaternion.Euler(90f, g.Turn.eulerAngles.y, 0f), 900f * Time.deltaTime);
        return g.Turn;
    }

    // ----------------------------------------------------------------- smoke

    // The puffs' places: round the middle in rings and on top of each other, each pulled back to this side of a wall. Every
    // game works them out the same way, so what a player sees is what hides from the bots.
    static void PlacePuffs(Thrown g)
    {
        g.Puffs.Clear();
        var random = new System.Random(g.Id * 131 + 7);
        float Some(float from, float to) => from + (float)random.NextDouble() * (to - from);
        Vector3 middle = g.Position + Vector3.up * 0.95f;
        if (Physics.Raycast(g.Position + Vector3.up * 0.05f, Vector3.up, out var roof, 1.2f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore))
            middle = g.Position + Vector3.up * Mathf.Max(0.3f, roof.distance - 0.3f);
        g.Puffs.Add((middle, 1.5f));
        void Ring(int count, float distance, float height, float radius, float turn)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (i + turn + Some(-0.2f, 0.2f)) * 2f * Mathf.PI / count;
                Vector3 offset = new Vector3(Mathf.Cos(angle) * distance, height - 0.95f + Some(-0.15f, 0.15f), Mathf.Sin(angle) * distance);
                float far = offset.magnitude, r = radius * Some(0.92f, 1.08f);
                Vector3 way = offset / far;
                if (Physics.Raycast(middle, way, out var wall, far + r * 0.4f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    far = wall.distance - r * 0.4f;
                    if (far < 0.5f) continue;   // nothing of it on this side
                }
                g.Puffs.Add((middle + way * far, r));
            }
        }
        Ring(6, 1.5f, 0.95f, 1.35f, 0f);
        Ring(10, 2.75f, 0.85f, 1.2f, 0.5f);
        Ring(5, 1.25f, 2.25f, 1.25f, 0.3f);
        Ring(7, 2.5f, 2f, 0.95f, 0.1f);
        Ring(1, 0.1f, 3.05f, 1f, 0f);

        g.Cloud = SmokeCloud.Create(g.Root.transform, g.Puffs, random);
    }

    // The first cloud must not make the game stumble in the middle of a fight: as a match starts one is drawn that has not
    // grown yet, so there is nothing to see, but its shader and its mesh have been made and all of this has run once.
    static bool rehearsed;

    IEnumerator Rehearse()
    {
        rehearsed = true;
        var view = gm.MainCamera.transform;
        var g = new Thrown { Kind = GrenadeKind.Smoke, Position = view.position + view.forward * 4f, Root = new GameObject("Smoke rehearsal") };
        g.Root.transform.position = g.Position;
        PlacePuffs(g);
        for (int frame = 0; frame < 4 && g.Root != null; frame++)
        {
            g.Root.transform.position = view.position + view.forward * 4f;   // where the camera looks, or it is not drawn at all
            yield return null;
        }
        Forget(g);
    }

    // How big the cloud is now, 0 to 1: it grows in a second and shrinks away in the last two.
    static float SmokeSize(Thrown g) =>
        Mathf.SmoothStep(0f, 1f, g.Age / 1.1f) * Mathf.SmoothStep(0f, 1f, (SmokeTime - g.Age) / 2f);

    /// <summary>Whether smoke hides one place from the other.</summary>
    public bool Blocks(Vector3 from, Vector3 to)
    {
        foreach (var g in Items)
        {
            if (g.Kind != GrenadeKind.Smoke || g.Phase != Phase.Active) continue;
            float size = SmokeSize(g);
            if (size < 0.5f || Near(from, to, g.Position + Vector3.up * 1.3f) > CloudReach) continue;
            foreach (var (at, radius) in g.Puffs)
                if (Near(from, to, at) < radius * size * 0.88f) return true;
        }
        return false;
    }

    // The distance from a point to the line between two others.
    static float Near(Vector3 a, Vector3 b, Vector3 point)
    {
        Vector3 along = b - a;
        float length = along.sqrMagnitude;
        float t = length > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, along) / length) : 0f;
        return Vector3.Distance(point, a + along * t);
    }

    /// <summary>How deep in smoke a pair of eyes is: 0 outside to 1.</summary>
    public float InsideSmoke(Vector3 eye)
    {
        float deepest = 0f;
        foreach (var g in Items)
        {
            if (g.Kind != GrenadeKind.Smoke || g.Phase != Phase.Active || (eye - g.Position - Vector3.up * 1.3f).sqrMagnitude > CloudReach * CloudReach) continue;
            float size = SmokeSize(g);
            foreach (var (at, radius) in g.Puffs)
                deepest = Mathf.Max(deepest, Mathf.Clamp01((radius * size - Vector3.Distance(eye, at)) / 0.45f));
        }
        return deepest;
    }

    const float CloudReach = 5f;   // from the middle of a cloud no puff reaches farther

    /// <summary>How deep in smoke the picture's camera is, 0 to 1: the display covers it with that much grey.</summary>
    public float ViewInSmoke { get; private set; }

    // Deep in a cloud the whole picture is grey, so the camera does not draw the map behind it at all.
    void BeforeDrawing(Camera camera)
    {
        if (camera != gm.MainCamera) return;
        ViewInSmoke = InsideSmoke(camera.transform.position);
        camera.cullingMask = ViewInSmoke >= 1f ? 0 : ~0;
    }

    // ----------------------------------------------------------------- flashbang

    float blindFrom = -1f, blindFor, blindMost;

    /// <summary>How white the player's screen is now, 0 to 1.</summary>
    public float Blind
    {
        get
        {
            if (blindFrom < 0f || blindFor <= 0f) return 0f;
            float t = (Time.time - blindFrom) / blindFor;
            return t >= 1f ? 0f : blindMost * (t < 0.42f ? 1f : Mathf.Pow(1f - (t - 0.42f) / 0.58f, 1.6f));
        }
    }

    /// <summary>How many seconds a flash at <paramref name="at"/> blinds eyes at <paramref name="eye"/> that look along
    /// <paramref name="look"/> (0: not at all).</summary>
    public float BlindsFor(Vector3 at, Vector3 eye, Vector3 look)
    {
        at += Vector3.up * 0.12f;
        float distance = Vector3.Distance(at, eye);
        if (distance > 45f || !Ballistics.HasLineOfSight(eye, at) || Blocks(eye, at)) return 0f;
        float angle = Vector3.Angle(look, at - eye);
        float facing = angle < 48f ? 1f : angle < 95f ? Mathf.Lerp(1f, 0.35f, (angle - 48f) / 47f) : angle < 140f ? 0.24f : 0.12f;
        return LongestBlind * facing * Mathf.Clamp01(1.12f - distance / 45f);
    }

    void GoFlash(Thrown g)
    {
        SoundFX.Play(SoundFX.FlashBang, g.Position, 1f, 1f, true, 130f);
        var ball = Effects.Shape(PrimitiveType.Sphere, null, g.Position + Vector3.up * 0.15f, Vector3.one * 1.3f, Color.white);
        var renderer = ball.GetComponent<Renderer>();
        renderer.sharedMaterial = Effects.Glow(Color.white);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ball.AddComponent<ShrinkAndDie>().Lifetime = 0.22f;
        if (GameSettings.DynamicLights)
        {
            var light = g.Root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.98f, 0.92f);
            light.intensity = 8f;
            light.range = 22f;
            Destroy(light, 0.12f);
        }

        var me = gm.Player != null ? gm.Player.Self : null;
        if (me != null && me.IsAlive && !FreeCam.On)
        {
            var eye = gm.MainCamera.transform;
            float seconds = BlindsFor(g.Position, eye.position, eye.forward);
            // One that goes off while another still blinds only counts when it is longer.
            float left = blindFrom >= 0f ? blindFrom + blindFor - Time.time : 0f;
            if (seconds > 0.25f && seconds > left)
            {
                blindFrom = Time.time;
                blindFor = seconds;
                blindMost = Mathf.Clamp01(0.35f + seconds / 1.4f);
                SoundFX.Play(SoundFX.EarRing, Vector3.zero, Mathf.Clamp01(seconds / LongestBlind) * 0.55f, 1f, false);
            }
            if (seconds > 0f) Debug.Log($"[Grenades] The flash blinds you for {seconds:0.0} s");
        }
        if (gm.IsClient) return;
        foreach (var c in gm.Combatants)
        {
            if (!c.IsAlive || !c.TryGetComponent<BotController>(out var bot)) continue;
            float seconds = BlindsFor(g.Position, c.EyePosition, c.transform.forward);
            if (c == g.Thrower) seconds *= 0.3f;   // it knew
            if (seconds > 0.3f) bot.Blind(seconds, g.Thrower);
        }
    }

    // ----------------------------------------------------------------- the plain grenade

    // A little above where it lies (less under something low), so that a kerb does not stop the blast.
    static Vector3 BlastPoint(Thrown g)
    {
        const float Above = 0.3f;
        float room = Physics.Raycast(g.Position, Vector3.up, out var low, Above + 0.1f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)
            ? Mathf.Min(Above, low.distance * 0.5f) : Above;
        return g.Position + Vector3.up * room;
    }

    // Host. Like a rocket's, it does nothing any more once whoever threw it has left the match.
    static void Hurt(Thrown g)
    {
        if (g.Thrower == null) return;
        int hurt = Ballistics.Blast(BlastPoint(g), g.Thrower, WeaponData.Frag);
        if (hurt > 0) Debug.Log($"[Grenades] {g.Thrower.DisplayName}'s Frag hurts {hurt}");
    }

    // ----------------------------------------------------------------- decoy

    // Its shots: bursts and pauses like someone's in a fight, the same on every game.
    static void PlanShots(Thrown g)
    {
        var gun = g.Sounds ?? WeaponData.Glock;
        var random = new System.Random(g.Id * 7919);
        g.Shots = new List<float>();
        float t = 0.5f;
        while (t < DecoyTime - 0.8f)
        {
            int burst = gun.Automatic ? random.Next(2, 6) : gun.FireInterval > 0.8f || gun.Explosive ? 1 : random.Next(1, 4);
            for (int i = 0; i < burst && t < DecoyTime - 0.8f; i++)
            {
                g.Shots.Add(t);
                t += gun.FireInterval * (gun.Automatic ? 1.03f : 1.35f);
            }
            t += 0.45f + (float)random.NextDouble() * 1.5f;
        }
        while (g.NextShot < g.Shots.Count && g.Shots[g.NextShot] < g.Age - 0.3f) g.NextShot++;   // joined late: those are over
    }

    void FireDecoy(Thrown g)
    {
        var gun = g.Sounds ?? WeaponData.Glock;
        while (g.NextShot < g.Shots.Count && g.Age >= g.Shots[g.NextShot])
        {
            g.NextShot++;
            SoundFX.PlayShot(gun, g.Position, false);
            Effects.MuzzleFlash(g.Position + Vector3.up * 0.08f, true);
            if (!gm.IsClient) gm.ReportNoise(g.Position, g.Team, gun.ShotNoise);
            g.Turn *= Quaternion.Euler(Random.Range(-14f, 14f), Random.Range(-25f, 25f), 0f);
        }
    }

    // ----------------------------------------------------------------- molotov

    // The fire spreads over the ground from where it burst: outwards step by step, stopping at walls and edges.
    static void PlaceFlames(Thrown g)
    {
        g.Flames.Clear();
        g.Flames.Add(g.Position);
        const int Ways = 10;
        var random = new System.Random(g.Id * 57 + 3);
        for (int way = 0; way < Ways; way++)
        {
            float angle = way * 2f * Mathf.PI / Ways;
            var ahead = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 place = g.Position;
            for (int step = 1; step <= 3; step++)
            {
                float reach = step == 1 ? 1.1f : 1f;
                Vector3 from = place + Vector3.up * 0.4f;
                if (Physics.Raycast(from, ahead, reach + 0.15f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
                if (!Physics.Raycast(from + ahead * reach + Vector3.up * 0.3f, Vector3.down, out var ground, 1.8f, Ballistics.EnvironmentMask,
                                     QueryTriggerInteraction.Ignore) || ground.normal.y < 0.6f) break;
                place = ground.point;
                if (step == 1 && way % 2 == 1) continue;   // close to the middle every second way is enough
                g.Flames.Add(place + new Vector3(((float)random.NextDouble() - 0.5f) * 0.4f, 0f, ((float)random.NextDouble() - 0.5f) * 0.4f));
            }
        }
        foreach (var place in g.Flames)
        {
            var flame = new GameObject("Flame").transform;
            flame.SetParent(g.Root.transform, false);
            flame.localPosition = place - g.Position;
            flame.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
            float size = 0.75f + (float)random.NextDouble() * 0.5f;
            GrenadeModels.Glowing(flame, GrenadeModels.FlameMesh, new Color(1f, 0.36f, 0.06f), Vector3.zero, new Vector3(0.62f, 1f, 0.62f) * size);
            GrenadeModels.Glowing(flame, GrenadeModels.FlameMesh, new Color(1f, 0.72f, 0.18f), new Vector3(0f, 0.01f, 0f), new Vector3(0.36f, 0.62f, 0.36f) * size);
            g.Shown.Add(flame);
            // The burnt ground under it.
            var burnt = Effects.Shape(PrimitiveType.Cylinder, g.Root.transform, place - g.Position + Vector3.up * 0.006f,
                                      new Vector3(1.15f * size, 0.003f, 1.15f * size), new Color(0.07f, 0.06f, 0.05f), palette: true);
            burnt.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (GameSettings.DynamicLights)
        {
            var lamp = new GameObject("Fire light");
            lamp.transform.SetParent(g.Root.transform, false);
            lamp.transform.localPosition = Vector3.up * 1.1f;
            g.Light = lamp.AddComponent<Light>();
            g.Light.type = LightType.Point;
            g.Light.color = new Color(1f, 0.55f, 0.2f);
            g.Light.range = 9f;
        }
        var sound = g.Root.AddComponent<AudioSource>();
        sound.clip = SoundFX.FireLoop;
        sound.loop = true;
        sound.spatialBlend = 1f;
        sound.rolloffMode = AudioRolloffMode.Linear;
        sound.minDistance = 2f;
        sound.maxDistance = 32f;
        sound.dopplerLevel = 0f;
        sound.volume = 0.75f;
        sound.Play();
    }

    static void ShowFire(Thrown g)
    {
        float left = FireTime - g.Age;
        float size = Mathf.SmoothStep(0f, 1f, g.Age / 0.35f) * Mathf.Clamp01(left / 1.2f);
        for (int i = 0; i < g.Shown.Count; i++)
        {
            var flame = g.Shown[i];
            if (flame == null) continue;
            float lick = 0.62f + 0.62f * Mathf.PerlinNoise(g.Age * 3.4f, i * 3.1f);
            float wide = 0.85f + 0.3f * Mathf.PerlinNoise(i * 1.9f, g.Age * 2.6f);
            flame.localScale = new Vector3(wide, lick, wide) * size;
            flame.Rotate(0f, (40f + i * 7f) * Time.deltaTime, 0f);
        }
        if (g.Light != null) g.Light.intensity = (2f + 0.9f * Mathf.PerlinNoise(g.Age * 6f, 0f)) * size;
        if (g.Root.TryGetComponent<AudioSource>(out var sound)) sound.volume = 0.75f * Mathf.Clamp01(left / 0.8f);
    }

    /// <summary>Whether feet at <paramref name="place"/> stand in a fire (or within <paramref name="margin"/> metres of it).</summary>
    public bool InFire(Vector3 place, float margin = 0f)
    {
        foreach (var g in Items)
        {
            if (g.Kind != GrenadeKind.Molotov || g.Phase != Phase.Active || FireTime - g.Age < 0.4f) continue;
            if (Mathf.Abs(place.x - g.Position.x) > 5f + margin || Mathf.Abs(place.z - g.Position.z) > 5f + margin) continue;
            if (Burns(g, place, 0.8f + margin)) return true;
        }
        return false;
    }

    static bool Burns(Thrown g, Vector3 place, float within)
    {
        foreach (var flame in g.Flames)
        {
            float x = place.x - flame.x, z = place.z - flame.z;
            if (x * x + z * z < within * within && Mathf.Abs(place.y - flame.y) < 1.3f) return true;
        }
        return false;
    }

    // Host: whoever stands in a fire is burnt four times a second (one fire at a time).
    void Burn()
    {
        foreach (var g in Items.ToArray())
        {
            if (g.Kind != GrenadeKind.Molotov || g.Phase != Phase.Active || FireTime - g.Age < 0.4f) continue;
            foreach (var c in gm.Combatants.ToArray())
            {
                if (c == null || !c.IsAlive || Time.time - c.BurntAt < BurnEvery * 0.6f || !Burns(g, c.transform.position, 0.8f)) continue;
                var result = c.TakeExplosion(g.Thrower, WeaponData.Molotov, FireDamage);
                if (result == HitResult.None) continue;
                c.BurntAt = Time.time;
                if (result == HitResult.Kill) gm.ReportHit(g.Thrower, false, true);
                if (!Items.Contains(g)) return;   // the round ended with that
            }
        }
    }

    // ----------------------------------------------------------------- network

    /// <summary>Host: every grenade as it is now, 17 bytes each (positions in 2 cm steps).</summary>
    public void Write(BinaryWriter w)
    {
        int count = Mathf.Min(Items.Count, MostAtOnce);
        w.Write((byte)count);
        for (int i = 0; i < count; i++)
        {
            var g = Items[i];
            w.Write((ushort)g.Id);
            w.Write((byte)((int)g.Kind | ((int)g.Phase << 4) | (g.Resting ? 32 : 0)));
            w.Write((byte)WeaponData.IndexOf(g.Sounds));
            WriteShort(w, g.Position.x * 50f);
            WriteShort(w, g.Position.y * 50f);
            WriteShort(w, g.Position.z * 50f);
            WriteShort(w, g.Velocity.x * 200f);
            WriteShort(w, g.Velocity.y * 200f);
            WriteShort(w, g.Velocity.z * 200f);
            w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(g.Age * 10f), 0, 255));
        }
    }

    static void WriteShort(BinaryWriter w, float value) => w.Write((short)Mathf.Clamp(Mathf.RoundToInt(value), short.MinValue, short.MaxValue));

    /// <summary>Client: new ones appear, those that went off do so here too, and those the host no longer has go.</summary>
    public void Read(BinaryReader r)
    {
        int count = r.ReadByte();
        var there = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int id = r.ReadUInt16();
            int kindAndPhase = r.ReadByte();
            var sounds = WeaponData.FromIndex(r.ReadByte());
            var position = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 50f;
            var velocity = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 200f;
            float age = r.ReadByte() / 10f;
            var kind = (GrenadeKind)(kindAndPhase & 15);
            var phase = (Phase)((kindAndPhase >> 4) & 1);
            if (kind < GrenadeKind.Smoke || kind > GrenadeKind.Frag) continue;   // a newer game's
            there.Add(id);
            var g = Items.Find(item => item.Id == id && item.Kind == kind);
            if (g == null)
            {
                g = new Thrown { Id = id, Kind = kind, Position = position, Velocity = velocity, Age = age, Sounds = sounds, Resting = (kindAndPhase & 32) != 0 };
                Add(g);
            }
            else if (g.Phase == Phase.Flying && (g.Position - position).sqrMagnitude > 0.36f)
            {
                g.Position = position;   // it went another way here: back on the host's
                g.Velocity = velocity;
                g.Resting = (kindAndPhase & 32) != 0;
            }
            if (phase != Phase.Active || g.Phase == Phase.Active) continue;
            g.Position = position;
            Activate(g, age);
        }
        foreach (var gone in Items.FindAll(item => !there.Contains(item.Id)))
        {
            // A fire that smoke put out, or an effect that is over; a flashbang or grenade is done when it has gone off.
            Forget(gone);
            Items.Remove(gone);
        }
    }

    // ----------------------------------------------------------------- for the bots

    /// <summary>Where a grenade thrown like this goes off: the same flight as the real one's, with every bounce, up to its fuse
    /// or until it lies still. False when it does neither (it fell off the map), or when it flies past <paramref name="most"/>
    /// metres away, will not get as far as <paramref name="least"/> or takes more than <paramref name="longest"/> seconds: whoever
    /// asks does not want that one, and it saves time.</summary>
    public static bool GoesOff(GrenadeKind kind, Vector3 eye, Vector3 direction, bool near, float least, float most, float longest, out Vector3 at, out float seconds,
                               bool bot = false)
    {
        const int Stride = 4;   // steps at a time where nothing is in the way
        var ahead = new Vector3(direction.x, 0f, direction.z).normalized;
        bool fuse = kind == GrenadeKind.Flash || kind == GrenadeKind.Frag;
        int steps = Mathf.RoundToInt(Mathf.Min(FliesFor(kind), longest) / Step), step = 0;
        at = LeavesHandAt(eye, direction.normalized);
        Vector3 velocity = ThrowVelocity(direction, near);
        bool resting = false;
        seconds = 0f;
        var map = GameManager.Instance.Map;
        Vector3 lastPlace = at;
        int movedAt = 0;
        while (step < steps && !resting)
        {
            if (step == 0 || (at - lastPlace).sqrMagnitude > 0.04f)
            {
                lastPlace = at;
                movedAt = step;
            }
            else if (!fuse && (step - movedAt) * Step > Stuck) break;
            float far = Vector3.Dot(at - eye, ahead);
            // At most this much longer: until the fuse, or up and down again, the last bounces and the rolling.
            float left = fuse ? (steps - step) * Step : 2f * Mathf.Max(0f, velocity.y) / Gravity + 1.8f;
            if (far > most || far + Vector3.Dot(velocity, ahead) * left < least) return false;
            int stride = Mathf.Min(Stride, steps - step);
            Vector3 after = velocity, next = at;
            for (int i = 0; i < stride; i++)
            {
                after += Vector3.down * (Gravity * Step);
                next += after * Step;
            }
            Vector3 way = next - at, before = at;
            float length = way.magnitude;
            if (bot && Ballistics.WindowBetween(at, next)) return false;
            if (length > 1e-3f && !map.PastEdge(next, out _, out _)
                && !Physics.SphereCast(at, Radius, way / length, out _, length + 0.01f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                at = next;
                velocity = after;
                step += stride;
                continue;
            }
            for (int i = 0; i < stride && !resting; i++, step++) StepOn(kind, ref at, ref velocity, ref resting, out _);
            if (bot && Ballistics.WindowBetween(before, at)) return false;
        }
        seconds = step * Step;
        return resting || fuse || step < steps;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Bots and grenades (since 1.22.11). They buy up to three with the money left after gun and armor (some take them instead of
/// armor in the first round), and throw them where they help: smoke to cover the plant or the defuse, something on a bomb being
/// defused, at an enemy out of sight (their teammates tell them where they see someone), and the throws they have ready for
/// their way (BotController.Lineups). Not where a teammate is, nor a flashbang that a teammate would look into, nor the same as
/// a teammate just threw there. They do not see through smoke, a flashbang blinds them, and they stay out of fire (or run out
/// of it). Working throws out is spread over the frames.
/// </summary>
public partial class BotController
{
    // ----------------------------------------------------------------- blinded

    float blindUntil = -99f;
    bool IsBlind => Time.time < blindUntil;

    /// <summary>A flashbang went off in its eyes: it sees nobody for that long.</summary>
    public void Blind(float seconds, Combatant thrower)
    {
        blindUntil = Mathf.Max(blindUntil, Time.time + seconds);
        targetVisible = false;
        CallOffThrow();
        if (CountGrenades) Note($"is blinded for {seconds:0.0} s by {(thrower == null ? "someone" : thrower == Self ? "its own flash" : thrower.Team == Self.Team ? "a friend" : "an enemy")}");
    }

    // Blind: it dodges about (or ducks), as people do, until it sees again.
    bool WaitOutBlindness()
    {
        if (!IsBlind) return false;
        if (skill.Strafe) Strafe();
        else Halt();
        return true;
    }

    // ----------------------------------------------------------------- fire

    Vector3? wayOutOfFire;
    float nextFireCheck;

    /// <summary>In a fire: out of it, the shortest way, before anything else.</summary>
    bool RunOutOfFire()
    {
        var grenades = GameManager.Instance.Grenades;
        if (grenades.Items.Count == 0 && !wayOutOfFire.HasValue) return false;
        bool burning = grenades.InFire(transform.position, 0.15f);
        if (!burning)
        {
            wayOutOfFire = null;
            return false;
        }
        if (!wayOutOfFire.HasValue || Time.time >= nextFireCheck)
        {
            nextFireCheck = Time.time + 0.6f;
            wayOutOfFire = OutOfFire(grenades);
        }
        if (!(wayOutOfFire is Vector3 place) || !agent.isOnNavMesh) return false;
        still = false;
        agent.isStopped = false;
        agent.updateRotation = !targetVisible;
        if (!agent.hasPath || (agent.destination - place).sqrMagnitude > 0.2f) agent.SetDestination(place);
        // It fires back while it runs.
        if (targetVisible && target != null && target.IsAlive) ShootAtTarget();
        return true;
    }

    // The nearest walkable place that does not burn (tried in rings).
    Vector3? OutOfFire(Grenades grenades)
    {
        coverPath ??= new NavMeshPath();
        for (float radius = 1.5f; radius <= 6f; radius += 0.9f)
        {
            Vector3? best = null;
            float bestLength = float.MaxValue;
            for (int i = 0; i < 12; i++)
            {
                float angle = (i + 0.5f * Random.value) * Mathf.PI / 6f;
                Vector3 point = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (!NavMesh.SamplePosition(point, out var ground, 0.8f, NavMesh.AllAreas) || grenades.InFire(ground.position, 0.35f)) continue;
                if (!NavMesh.CalculatePath(transform.position, ground.position, NavMesh.AllAreas, coverPath) || coverPath.status != NavMeshPathStatus.PathComplete) continue;
                float length = 0f;
                var corners = coverPath.corners;
                for (int c = 1; c < corners.Length; c++) length += Vector3.Distance(corners[c - 1], corners[c]);
                if (length >= bestLength) continue;
                bestLength = length;
                best = ground.position;
            }
            if (best.HasValue && bestLength < radius * 2f + 1.5f) return best;
        }
        return null;
    }

    // The next steps would lead into a fire: it waits in front of it.
    bool FireAhead(Vector3 destination)
    {
        var grenades = GameManager.Instance.Grenades;
        if (grenades.Items.Count == 0) return false;
        Vector3 way = (agent.hasPath ? agent.steeringTarget : destination) - transform.position;
        way.y = 0f;
        if (way.sqrMagnitude < 0.01f || grenades.InFire(transform.position, 0.15f)) return false;
        return grenades.InFire(transform.position + way.normalized * Mathf.Min(1.2f, way.magnitude), 0.25f);
    }

    // ----------------------------------------------------------------- buying

    // After gun and armor: up to three, of different kinds (or two flashbangs), leaving something for the next round.
    void BuyGrenades()
    {
        var gm = GameManager.Instance;
        if (!gm.GrenadesOn || (OnlyFor.HasValue && Self.Team != OnlyFor.Value)) return;
        // In Deathmatch everyone has the money for them in every life: only some take one, or there would be nothing but bangs.
        int wanted = gm.Mode == GameMode.Deathmatch ? (Random.value < 0.45f ? 1 : 0)
                     : Random.value < (skill.Strafe ? 0.85f : 0.4f) ? 1 + Random.Range(0, 5) / 2 : 0;
        for (int i = 0, tries = 0; i < wanted && tries < 6; tries++)
        {
            var grenade = GrenadeToBuy(gm);
            if (Self.Money < grenade.Price + 150)
            {
                // Little money left: a cheap one, or none.
                bool flash = Self.Money >= WeaponData.Flash.Price + 50;
                if (Random.value < (flash ? 0.4f : 0.75f)) break;
                grenade = flash ? WeaponData.Flash : WeaponData.Decoy;
            }
            if (!Self.TryBuy(grenade)) continue;   // it has that one already
            i++;
            if (CountGrenades) Note($"buys a {grenade.Grenade}");
        }
    }

    /// <summary>-ds-bot-grenades-for t|swat: only that team's bots buy any (tests: do they win more with them?).</summary>
    static readonly Team? OnlyFor = OnlyForTeam();
    static Team? OnlyForTeam()
    {
        var args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-ds-bot-grenades-for");
        return at < 0 || at + 1 >= args.Length ? (Team?)null : args[at + 1] == "t" ? Team.Terrorists : Team.Swat;
    }

    // The first round's money is enough for armor or for grenades: some take those.
    bool GrenadesForArmor => Self.Primary == null && Self.Money < 1000 && GameManager.Instance.Mode == GameMode.Bomb && Random.value < (skill.Strafe ? 0.4f : 0.2f);

    // All of them now and then; in Deathmatch only what does something at once.
    static WeaponData GrenadeToBuy(GameManager gm)
    {
        float pick = Random.value;
        var grenade = gm.Mode == GameMode.Deathmatch
            ? pick < 0.4f ? WeaponData.Frag : pick < 0.7f ? WeaponData.Flash : WeaponData.Molotov
            : pick < 0.3f ? WeaponData.Frag : pick < 0.5f ? WeaponData.Smoke : pick < 0.74f ? WeaponData.Flash : pick < 0.95f ? WeaponData.Molotov : WeaponData.Decoy;
        return gm.InPlay(grenade) ? grenade : WeaponData.Flash;
    }

    // ----------------------------------------------------------------- throwing

    // A throw under way: which one, along which line, and by when it must have left (0: none).
    GrenadeKind throwing;
    Vector3 throwAlong;
    bool throwNear, throwWhoever, thrown;
    float throwBy, nextThrowLook, nextThrow;
    bool smokedSite;                    // this round's smoke for the plant or the defuse is thrown
    bool knowsBombDown;                 // SWAT: on its way to the planted bomb, with its throws for that
    // Where it last saw or heard someone, or a teammate did, for a while also after it gave up: something is thrown there on
    // the way.
    Vector3 trouble;
    float troubleUntil = -99f;

    /// <summary>-ds-bot-grenades: writes down what the bots do with their grenades (tests).</summary>
    public static readonly bool CountGrenades = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ds-bot-grenades") >= 0;
    void Note(string what) => Debug.Log($"[Bots] {Time.time - GameManager.Instance.RoundLiveAt:0.0} s: {Self.DisplayName} {what}");

    void ForgetGrenades()
    {
        blindUntil = -99f;
        wayOutOfFire = null;
        throwing = GrenadeKind.None;
        work = null;
        thrown = smokedSite = knowsBombDown = false;
        SetOffAnew();
        newWay = false;
        hopeless.Clear();
        troubleUntil = -99f;
        nextThrow = nextThrowLook = 0f;
    }

    /// <summary>A throw under way is called off (someone is in sight): the gun again.</summary>
    void CallOffThrow()
    {
        work = null;
        if (throwing == GrenadeKind.None) return;
        if (!thrown && CountGrenades) Note($"puts the {throwing} away{(targetVisible ? " (someone in sight)" : "")}");
        throwing = GrenadeKind.None;
        nextThrow = Mathf.Max(nextThrow, Time.time + 1.5f);
        if (!thrown && Self.HeldGrenade != GrenadeKind.None) Self.Equip(Self.BestSlot());
        thrown = false;
    }

    /// <summary>Standing still for a throw, from taking the grenade out until the gun is back. False when none is under way
    /// (it goes on with what it does while it works one out).</summary>
    bool ThrowGrenades()
    {
        if (throwing != GrenadeKind.None) return GoOnThrowing();
        var gm = GameManager.Instance;
        if (gm.Crowded && work == null && (Time.frameCount + Self.NetId) % 4 != 0) return false;   // hundreds of bots take turns
        if (targetVisible || Self.IsReloading || Self.GrenadesCarried == 0 || gm.State != MatchState.Live || !gm.GrenadesOn)
        {
            work = null;
            return false;
        }
        if (!knowsBombDown && Self.Team == Team.Swat && gm.Bomb.State == BombState.Planted)
        {
            knowsBombDown = true;
            SetOffAnew();
        }
        Rehearse(0.6);
        if (ThrowAsPlanned()) return GoOnThrowing();
        if (work != null) return GoOnPlanning() && GoOnThrowing();
        if (Time.time < nextThrowLook || Time.time < nextThrow) return false;
        nextThrowLook = Time.time + 0.4f;
        ideas.Clear();
        ThinkOfThrows();
        if (ideas.Count > 0) StartPlanning();
        return false;
    }

    bool GoOnThrowing()
    {
        if (targetVisible && !thrown || Time.time > throwBy)
        {
            CallOffThrow();
            return false;
        }
        Halt();
        if (thrown)
        {
            // Until the gun is back in its hands (Combatant.PutAwayAfterThrow).
            if (Self.HeldGrenade == GrenadeKind.None)
            {
                throwing = GrenadeKind.None;
                thrown = false;
                return false;
            }
            return true;
        }
        if (Self.HeldGrenade != throwing && !Self.EquipGrenade(throwing))
        {
            throwing = GrenadeKind.None;
            return false;
        }
        TurnTowards(transform.position + throwAlong, skill.TurnSpeed);
        var flat = new Vector3(throwAlong.x, 0f, throwAlong.z);
        if (Vector3.Angle(transform.forward, flat) > 4f) return true;
        if (!throwWhoever && HarmsFriends(throwing, plan.Where))   // one of them has just come there
        {
            CallOffThrow();
            return false;
        }
        if (!Self.TryFire(throwAlong, throwNear ? 1f : 0f)) return true;
        thrown = true;
        nextThrow = Time.time + Random.Range(3f, 7f);
        if (throwing == GrenadeKind.Flash) flashes.Add((Self.Team, plan.Where, Time.time + plan.Seconds));
        return true;
    }

    // ----------------------------------------------------------------- what to throw, and where

    // Something a grenade would be good for right now: which one, where it should go off and how near to that, and what for.
    struct Idea
    {
        public GrenadeKind Kind;
        public Vector3 Place;
        public float Within;
        public string Why;
        public bool Whoever;       // also with a teammate there
    }
    readonly List<Idea> ideas = new List<Idea>();

    // Hard and Extreme bots miss few chances, easy ones most.
    float Eager => skill.SightRange >= 140f ? 1f : skill.Strafe ? 0.8f : 0.35f;

    const string AtSomeone = "someone there", ForPlant = "covers the plant", ForDefuse = "covers the defuse";

    // What would do some good, the most useful first; nothing most of the time.
    void ThinkOfThrows()
    {
        var gm = GameManager.Instance;
        var bomb = gm.Bomb;
        bool bombDown = bomb.State == BombState.Planted, terrorist = Self.Team == Team.Terrorists;
        float eager = Eager;

        if (terrorist)
        {
            // Someone defuses: blow them up, or burn (or blind) them off it.
            if (bombDown && bomb.User != null && bomb.User.Team == Team.Swat)
            {
                Offer(GrenadeKind.Frag, bomb.Position, 3f, "the defuser", true);
                Offer(GrenadeKind.Molotov, bomb.Position, 2.2f, "the defuser", true);
                Offer(GrenadeKind.Flash, bomb.Position, 5f, "the defuser", true);
                if (ideas.Count > 0) return;
            }
            // On the site with the bomb, or with whoever has it: smoke in the way the others come from.
            if (!smokedSite && goingFor != null && bomb.State == BombState.Carried && gm.Map.SiteAt(transform.position) == goingFor)
            {
                Vector3 from = gm.Map.TerroristWatch(goingFor == "A") - transform.position;
                from.y = 0f;
                if (from.magnitude > 6f) Offer(GrenadeKind.Smoke, transform.position + from.normalized * Mathf.Clamp(from.magnitude * 0.6f, 7f, 14f), 4f, ForPlant, true);
                if (ideas.Count > 0) return;
            }
        }
        else if (bombDown && !smokedSite && FlatDistance(transform.position, bomb.Position) < 26f)
        {
            // Smoke on the bomb, to defuse in it.
            Offer(GrenadeKind.Smoke, bomb.Position, 2.2f, ForDefuse, true);
            if (ideas.Count > 0) return;
        }
        if (bombDown && !terrorist && bomb.TimeLeft < 15f) return;   // no time for more

        // Someone it knows of: one of them there before going there. Most are seen from much farther than one can throw, so the
        // place is kept in mind for the way there.
        FindKnown();
        if (known.Count > 0)
        {
            trouble = known[0];
            troubleUntil = Time.time + 15f;
        }
        bool someone = Time.time < troubleUntil;
        if (someone && Random.value < 0.6f * eager)
        {
            if (known.Count == 0) known.Add(trouble);
            for (int i = 0; i < known.Count && i < 3; i++)
            {
                OfferAny(known[i], AtSomeone);
                // From afar: smoke in between, to get nearer.
                Vector3 to = Level(known[i] - transform.position);
                if (to.magnitude > 20f) Offer(GrenadeKind.Smoke, transform.position + to.normalized * Mathf.Clamp(to.magnitude * 0.45f, 10f, 18f), 4f, "in between");
            }
            if (ideas.Count > 0) return;
        }

        // On its way, or coming to help, or after someone: round the next corner. The one that hurts only if someone was near there
        // (thrown at nobody in particular it hardly ever hits), and no fire where it wants to go itself.
        if (Random.value < (someone ? 0.5f : 0.2f) * eager && NextCorner(out Vector3 corner))
        {
            const string Corner = "round the corner";
            Offer(GrenadeKind.Flash, corner, Within(GrenadeKind.Flash), Corner);
            Offer(GrenadeKind.Smoke, corner, Within(GrenadeKind.Smoke), Corner);
            Offer(GrenadeKind.Decoy, corner, Within(GrenadeKind.Decoy), Corner);
            if (someone && FlatDistance(trouble, corner) < 10f) Offer(GrenadeKind.Frag, corner, Within(GrenadeKind.Frag), Corner);
        }
    }

    // Where the way it is on goes out of its sight, 9 to 24 m away.
    bool NextCorner(out Vector3 place)
    {
        place = default;
        if (still || !agent.isOnNavMesh || !agent.hasPath) return false;
        var corners = agent.path.corners;
        float walked = 0f;
        bool hidden = false;
        for (int i = 1; i < corners.Length; i++)
        {
            float leg = Vector3.Distance(corners[i - 1], corners[i]);
            for (float along = Stride - walked % Stride; along <= leg; along += Stride)
            {
                Vector3 at = Vector3.Lerp(corners[i - 1], corners[i], along / leg);
                float away = FlatDistance(transform.position, at);
                if (away > 24f || walked + along > 36f) return hidden;
                if (away < 9f) continue;
                if (hidden)
                {
                    place = at;   // a step round it
                    return true;
                }
                hidden = !Ballistics.CanSee(Self.EyePosition, at + Vector3.up * 1.5f);
                if (hidden) place = at;
            }
            walked += leg;
        }
        return hidden;
    }

    // How far away they still throw at someone, and from where they are there soon enough to make use of a flash; and how near
    // to where it is meant for each must go off (a flashbang only has to be seen).
    const float FarthestThrow = 45f, SoonThere = 28f;
    static float Most(GrenadeKind kind) => kind == GrenadeKind.Flash ? SoonThere : FarthestThrow;
    static float Least(GrenadeKind kind) => kind == GrenadeKind.Frag ? WeaponData.Frag.BlastRadius + 1f : kind == GrenadeKind.Smoke ? 5f : 8f;
    static float Within(GrenadeKind kind) => kind == GrenadeKind.Flash ? 9f : kind == GrenadeKind.Decoy ? 6f : kind == GrenadeKind.Smoke ? 3f : kind == GrenadeKind.Frag ? 3.5f : 2.6f;

    // Where the others are, as far as it knows, the nearest first: the one it lost sight of a moment ago, whoever a teammate
    // sees or saw just now (they call it out), and who makes a noise.
    void FindKnown()
    {
        known.Clear();
        var mates = Everyone.Alive(Self.Team);
        for (int i = 0; i < mates.Count && known.Count < 24; i++)   // (in a crowd that is enough)
        {
            var mate = mates.Spots[i].Bot;
            if (ReferenceEquals(mate, null)) continue;
            bool own = ReferenceEquals(mate, this);
            float since = Time.time - mate.lastSeenTime;
            if (since > (own ? 4f : 3f) || (own && since < 0.6f) || mate.target == null || !mate.target.IsAlive || !mate.Self.IsAlive) continue;
            Know(mate.lastSeenPosition);
        }
        if (Time.time < alertUntil) Know(alertPosition);
        known.Sort((a, b) => FlatDistance(transform.position, a).CompareTo(FlatDistance(transform.position, b)));
    }

    void Know(Vector3 place)
    {
        float away = FlatDistance(transform.position, place);
        if (away > 7f && away < FarthestThrow + 15f && !known.Exists(k => (k - place).sqrMagnitude < 9f)) known.Add(place);
    }
    static readonly List<Vector3> known = new List<Vector3>();

    // A grenade, a flashbang or a molotov to a place, whichever of them it has, in any order.
    void OfferAny(Vector3 place, string why)
    {
        int first = ideas.Count;
        Offer(GrenadeKind.Frag, place, Within(GrenadeKind.Frag), why);
        Offer(GrenadeKind.Flash, place, Within(GrenadeKind.Flash), why);
        Offer(GrenadeKind.Molotov, place, Within(GrenadeKind.Molotov), why);
        for (int i = first; i < ideas.Count; i++)
        {
            int other = Random.Range(i, ideas.Count);
            (ideas[i], ideas[other]) = (ideas[other], ideas[i]);
        }
    }

    // One idea, if it has that grenade, the place is neither too near nor too far, and it does no harm to its own team.
    void Offer(GrenadeKind kind, Vector3 place, float within, string why, bool whoeverIsThere = false)
    {
        if (Self.GrenadeCount(kind) == 0) return;
        float away = FlatDistance(transform.position, place);
        if (away < Least(kind) || away > Most(kind)) return;
        if (hopeless.Exists(h => h.Kind == kind && Time.time < h.Until && FlatDistance(h.Place, place) < 2.5f && FlatDistance(h.From, transform.position) < 3f)) return;
        if (MayThrow(kind, place, whoeverIsThere)) ideas.Add(new Idea { Kind = kind, Place = place, Within = within, Why = why, Whoever = whoeverIsThere });
    }

    // Not the same as a teammate just threw there, and nothing that harms them.
    bool MayThrow(GrenadeKind kind, Vector3 place, bool whoeverIsThere = false)
    {
        if (lately.Exists(t => t.Team == Self.Team && t.Kind == kind && Time.time < t.Until && FlatDistance(t.Place, place) < 7f)) return false;
        if (whoeverIsThere || !HarmsFriends(kind, place)) return true;
        if (CountGrenades) Note($"would throw a {kind}, but a friend is where it would go off ({FlatDistance(transform.position, place):0} m away)");
        return false;
    }

    bool HarmsFriends(GrenadeKind kind, Vector3 place) =>
        FriendNear(place, kind == GrenadeKind.Frag ? (GameManager.Instance.FriendlyFire ? WeaponData.Frag.BlastRadius : 3.5f) : 4.5f)
        || (kind == GrenadeKind.Flash && BlindsFriends(place));

    // What teammates threw where just now: not the same again. And what this bot found no way to throw from here.
    static readonly List<(Team Team, GrenadeKind Kind, Vector3 Place, float Until)> lately = new List<(Team, GrenadeKind, Vector3, float)>();
    readonly List<(GrenadeKind Kind, Vector3 From, Vector3 Place, float Until)> hopeless = new List<(GrenadeKind, Vector3, Vector3, float)>();

    static bool FriendNear(Combatant of, Vector3 place, float within)
    {
        var mates = Everyone.Alive(of.Team);
        for (int i = 0; i < mates.Count; i++)
            if ((mates.Spots[i].Feet - place).sqrMagnitude < within * within && !ReferenceEquals(mates.Spots[i].Who, of) && mates.Spots[i].Who.IsAlive) return true;
        return false;
    }

    bool FriendNear(Vector3 place, float within) => FriendNear(Self, place, within);

    // A flashbang there would go off in a teammate's eyes. People mind that more than bots do.
    bool BlindsFriends(Vector3 place)
    {
        var gm = GameManager.Instance;
        var mates = Everyone.Alive(Self.Team);
        float reach = gm.Crowded ? 15f : 50f;   // it blinds as far as 45 m; in a crowd they would never throw one
        for (int i = 0; i < mates.Count; i++)
        {
            var c = mates.Spots[i].Who;
            if ((mates.Spots[i].Feet - place).sqrMagnitude < reach * reach && !ReferenceEquals(c, Self) && c != null && c.IsAlive
                && gm.Grenades.BlindsFor(place + Vector3.up * 0.5f, c.EyePosition, c.transform.forward) > (c.IsHuman ? 0.6f : 1.2f)) return true;
        }
        return false;
    }

    // ----------------------------------------------------------------- how to throw it there

    // For each idea it tries to throw straight there, then a little to a side, past a corner or off a wall, while it goes on
    // with what it does.
    static readonly float[] Asides = { 0f, -14f, 14f, -28f, 28f };

    // All bots together take two thousandths of a second in every frame for working throws out.
    const double ThinkPerFrame = 2.0;
    static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    static int clockFrame = -1;

    // Goes on with something while this frame has time left for it (or that share of the time). True when it is finished.
    static bool GoOn(IEnumerator<bool> with, double share = 1.0)
    {
        if (clockFrame != Time.frameCount)
        {
            clockFrame = Time.frameCount;
            clock.Reset();
        }
        double until = ThinkPerFrame * share * System.Math.Max(1f, Time.timeScale);
        while (clock.Elapsed.TotalMilliseconds < until)
        {
            clock.Start();
            bool more = with.MoveNext();
            clock.Stop();
            if (!more) return true;
        }
        return false;
    }

    ThrowPlan plan;
    IEnumerator<bool> work;      // the plan being worked out, or null
    int attempt;                 // which idea (attempt % ideas) and which side (attempt / ideas)
    float planBy;

    void StartPlanning()
    {
        attempt = 0;
        planBy = Time.time + 1.8f;
        StartPlan();
    }

    void StartPlan()
    {
        var idea = ideas[attempt % ideas.Count];
        plan = new ThrowPlan(idea.Kind, Self.EyePosition, idea.Place, idea.Within, Asides[attempt / ideas.Count]);
        work = plan.Work();
    }

    // True when it has found a throw and takes the grenade out.
    bool GoOnPlanning()
    {
        if (Time.time > planBy)
        {
            if (CountGrenades) Note($"is out of time after {attempt} of {ideas.Count * (still ? Asides.Length : 3)} ways to throw");
            work = null;
            return false;
        }
        while (GoOn(work))
        {
            var idea = ideas[attempt % ideas.Count];
            bool found = plan.Found && plan.From(Self.EyePosition);   // it walked on meanwhile
            if (CountGrenades)
                Note($"{(found ? "takes a " : "finds no way to throw a ")}{idea.Kind} for {idea.Place}, {FlatDistance(transform.position, idea.Place):0} m away "
                     + $"({idea.Why}{(plan.Aside != 0f ? $", {plan.Aside:0} degrees aside" : "")}{(found && plan.Near ? ", near" : "")})");
            if (found)
            {
                Begin(idea);
                return true;
            }
            // Standing still it has the time to try every side.
            if (++attempt >= ideas.Count * (still ? Asides.Length : 3))
            {
                foreach (var no in ideas) hopeless.Add((no.Kind, transform.position, no.Place, Time.time + 6f));
                hopeless.RemoveAll(h => Time.time > h.Until);
                work = null;
                return false;
            }
            StartPlan();
        }
        return false;
    }

    void Begin(Idea idea)
    {
        work = null;
        throwing = idea.Kind;
        throwAlong = plan.Along;
        throwNear = plan.Near;
        throwWhoever = idea.Whoever;
        thrown = false;
        throwBy = Time.time + 2.5f;
        if (idea.Why == AtSomeone) troubleUntil = -99f;
        else if (idea.Why == ForPlant || idea.Why == ForDefuse) smokedSite = true;
        lately.RemoveAll(t => Time.time > t.Until);
        float lasts = idea.Kind == GrenadeKind.Smoke ? 16f : idea.Kind == GrenadeKind.Molotov || idea.Kind == GrenadeKind.Decoy ? 9f : 4f;
        lately.Add((Self.Team, idea.Kind, idea.Place, Time.time + lasts));
    }

    /// <summary>A throw being worked out: what, from where, to where and how near to that (metres), so many degrees aside of
    /// the straight way; and the best found so far, by where the grenade would go off after all its bounces.</summary>
    internal sealed class ThrowPlan
    {
        readonly GrenadeKind kind;
        readonly Vector3 place;
        readonly float within;
        public readonly float Aside;
        Vector3 eye, flat;               // from where, and which way (level)
        float away, up, score;

        public bool Found { get; private set; }
        public bool Near { get; private set; }
        public Vector3 Along => Way(up);
        public Vector3 Where { get; private set; }     // where it goes off, and how long after the throw
        public float Seconds { get; private set; }

        public ThrowPlan(GrenadeKind kind, Vector3 eye, Vector3 place, float within, float aside)
        {
            this.kind = kind;
            this.place = place;
            this.within = within;
            Aside = aside;
            Stand(eye);
        }

        void Stand(Vector3 at)
        {
            eye = at;
            flat = place - eye;
            flat.y = 0f;
            away = flat.magnitude;
            if (away > 0.01f) flat = Quaternion.Euler(0f, Aside, 0f) * (flat / away);
        }

        Vector3 Way(float degreesUp) => flat * Mathf.Cos(degreesUp * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(degreesUp * Mathf.Deg2Rad);

        bool Fuse => kind == GrenadeKind.Frag || kind == GrenadeKind.Flash;   // these would go off in the air when thrown very high

        // Follows one grenade. One that is there sooner is a little better; what blinds, blows up or burns must have the place in
        // sight (someone's eyes there, their chest).
        void Try(float degreesUp, bool near)
        {
            if (!Grenades.GoesOff(kind, eye, Way(degreesUp), near, away - within, away + within, 5f, out var at, out float seconds, bot: true)) return;
            float miss = Vector3.Distance(at, place), sum = miss + 0.25f * seconds;
            if (miss >= within || (Found && sum >= score)) return;
            if ((Fuse || kind == GrenadeKind.Molotov) && !Ballistics.HasLineOfSight(at + Vector3.up * 0.2f, place + Vector3.up * (kind == GrenadeKind.Flash ? 1.6f : 1f))) return;
            Found = true;
            Near = near;
            up = degreesUp;
            score = sum;
            Where = at;
            Seconds = seconds;
        }

        /// <summary>Tries how high to throw, in steps and then finer round the best, with half the strength and with all of it;
        /// gives way after every try.</summary>
        public IEnumerator<bool> Work()
        {
            if (away < 0.5f) yield break;
            for (int turn = 0; turn < 2 && !Found; turn++)
            {
                // Half the strength is enough for 25 m. With all of it one degree more is 4 m farther, so they look closer there.
                bool near = (turn == 0) == (away < 25f), close = away < 13f;   // close: steeply onto the ground, or high up
                float step = near ? 6f : 1.5f;
                float lowest = !near ? -15f : close ? -78f : Fuse ? -36f : -24f, highest = !near ? 15f : Fuse ? 60f : close ? 84f : 78f;
                for (float degrees = lowest; degrees <= highest; degrees += step)
                {
                    Try(degrees, near);
                    yield return true;
                }
                for (float finer = step / 2f; finer > step / 5f && Found; finer /= 2f)
                {
                    float middle = up;
                    Try(middle - finer, near);
                    yield return true;
                    Try(middle + finer, near);
                    yield return true;
                }
            }
        }

        /// <summary>The same throw, or nearly the same, from another place nearby.</summary>
        public bool From(Vector3 now)
        {
            if ((now - eye).sqrMagnitude < 0.01f) return Found;
            Stand(now);
            Found = false;
            float middle = up, step = Near ? 1.5f : 0.5f;
            for (int i = 0; i < 7; i++) Try(middle + (i + 1) / 2 * (i % 2 == 0 ? step : -step), Near);
            return Found;
        }
    }

    /// <summary>All of it at once (tests).</summary>
    internal static bool Aim(GrenadeKind kind, Vector3 eye, Vector3 place, float within, float aside, out Vector3 along, out bool near)
    {
        var plan = new ThrowPlan(kind, eye, place, within, aside);
        for (var work = plan.Work(); work.MoveNext();) { }
        along = plan.Along;
        near = plan.Near;
        return plan.Found;
    }
}

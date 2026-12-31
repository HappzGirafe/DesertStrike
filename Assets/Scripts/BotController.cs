using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum BotDifficulty { Easy, Normal, Hard, Extreme }   // Extreme needs an account (see Accounts)

/// <summary>
/// CS-style bot. Each round it follows a plan from <see cref="PlanRound"/> (rush a site or hold an
/// angle, then hunt), reacts to what it sees, hears and gets shot by, and fights with the same
/// weapons and rules as the player. How it reloads is in BotController.Cover.cs, its grenades in
/// BotController.Grenades.cs, what it does about windows in BotController.Windows.cs.
/// </summary>
[RequireComponent(typeof(Combatant))]
public partial class BotController : MonoBehaviour, ICombatantController
{
    struct Skill
    {
        public float Reaction;    // seconds before the first shot at a new target
        public float AimError;    // degrees of extra spread once settled on a target
        public float HeadChance;  // chance to aim for the head
        public float TurnSpeed;   // degrees per second
        public float SightRange;
        public bool Strafe;
    }

    public Combatant Self { get; private set; }

    NavMeshAgent agent;
    CharacterBody body;
    Skill skill;

    // Round plan
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    float waypointDeadline;
    Vector3 holdLook;
    float holdUntil = -1f;
    Vector3? bombGuardPost;
    float startMovingAt;
    bool hunting;
    string goingFor;   // a Terrorist's site this round ("A" or "B"): the bomb goes there
    bool plantThisRound = true;   // false: this round the Terrorists play for kills and do not plant
    bool crouchHolding;   // crouches while holding the angle at the end of its route

    // Combat and awareness
    Combatant target;
    bool targetVisible, headVisible, chestVisible, aimForHead;
    float sightingStarted;
    float lastSeenTime = -99f;
    Vector3 lastSeenPosition;
    Vector3 alertPosition;
    float alertUntil = -1f;
    float nextScan;
    int burstLeft = 4;
    float holdFireUntil;
    Vector3 strafeDirection;
    float strafeChangeAt;

    // What real players do (BotKnowledge): the spot to have the aim on, and whether a target came out right there.
    Vector3? preAim;
    float nextPreAim;
    bool preAimedSighting;

    // A real player's style (PlayerTactics): their ways, sites and guns. A way's places have the time the player left
    // each (seconds after the round went live): the bot does not leave one sooner, so it keeps their pace.
    public TacticStyle Style { get; private set; }
    public bool StyleChosen;          // PlayerTactics gave it one (or decided on none)
    public string StandInAccount;     // a bot playing for a person who left: their account (online), else null
    public int StandInKills;          // their kills when the bot took over (theirs, not the bot's)
    readonly List<float> routeTimes = new List<float>();
    float liveAt, waitUntil;
    bool? holdCrouched;               // the player's way: crouched or not at its end

    /// <summary>The round's site of the Terrorist bots ("A", "B", or null: no plant), for a bot that joins mid-round.</summary>
    public static string RoundTarget;

    // At its post watching an angle (not while it has walked off for a gun: no crouch or holding bonuses on the way).
    bool HoldingAngle => routeIndex >= route.Count && !hunting && !gunHuntOn && weaponToFetch == null;
    static bool Learned => BotKnowledge.Instance != null && BotKnowledge.Instance.Active;

    static Skill SkillFor(BotDifficulty difficulty)
    {
        switch (difficulty)
        {
            case BotDifficulty.Easy:
                return new Skill { Reaction = 0.75f, AimError = 4.5f, HeadChance = 0.08f, TurnSpeed = 220f, SightRange = 70f };
            case BotDifficulty.Hard:
                return new Skill { Reaction = 0.22f, AimError = 1.3f, HeadChance = 0.35f, TurnSpeed = 540f, SightRange = 140f, Strafe = true };
            case BotDifficulty.Extreme:
                return new Skill { Reaction = 0.12f, AimError = 0.7f, HeadChance = 0.55f, TurnSpeed = 760f, SightRange = 170f, Strafe = true };
            default:
                return new Skill { Reaction = 0.42f, AimError = 2.4f, HeadChance = 0.18f, TurnSpeed = 360f, SightRange = 100f, Strafe = true };
        }
    }

    public void Setup(BotDifficulty difficulty)
    {
        Self = GetComponent<Combatant>();
        Self.Bot = this;
        skill = SkillFor(difficulty);
        Self.SkinSeed = Random.Range(0, 1000);   // bots show off random (but consistent) skins

        // A bot taking over a person's player keeps its body.
        body = GetComponent<CharacterBody>();
        if (body == null)
        {
            body = gameObject.AddComponent<CharacterBody>();
            body.Setup();
        }

        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.8f;
        agent.speed = 5f;
        agent.acceleration = 30f;
        agent.angularSpeed = 600f;
        agent.stoppingDistance = 0.3f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;

        var eye = new GameObject("Eye").transform;
        eye.SetParent(transform, false);
        eye.localPosition = new Vector3(0f, 1.62f, 0f);
        Self.Eye = eye;

        Self.WeaponChanged += OnWeaponChanged;
        Self.Damaged += OnDamaged;
        Self.Died += OnDied;
    }

    void OnWeaponChanged()
    {
        if (agent != null) agent.speed = Self.Current != null ? Self.Current.Data.MoveSpeed * 0.92f : 5f;
    }

    /// <summary>Plays the way a real player does (PlayerTactics); their headshots count for its aim too.</summary>
    public void UseStyle(TacticStyle style)
    {
        Style = style;
        if (style == null) return;
        int kills = style.t.killCount + style.swat.killCount;
        if (kills >= 5)
        {
            float rate = (style.t.headshots + style.swat.headshots) / (float)kills;
            skill.HeadChance = Mathf.Clamp(Mathf.Lerp(skill.HeadChance, rate, 0.5f), 0.05f, 0.7f);
        }
    }

    /// <summary>Took over a person's player (GameManager.StandIn): onto the navmesh where it stands, if alive.</summary>
    public void TakeOver()
    {
        enemySeenAt = Time.time;   // the person may have been fighting a moment ago: its own 15 s before a gun hunt
        agent.enabled = false;
        if (!Self.IsAlive) return;   // dead: it comes back with the next round (Respawn)
        Vector3 p = transform.position;
        if (NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas)) p = hit.position;
        transform.position = p;
        agent.enabled = true;
        agent.Warp(p);
    }

    /// <summary>Gives the combatant back (its person came back): no agent or eye of its own any more.</summary>
    public void Release()
    {
        if (Self.Eye != null) Destroy(Self.Eye.gameObject);
        Self.Eye = null;
        if (agent != null) DestroyImmediate(agent);
        agent = null;
    }

    void OnDestroy()
    {
        if (Self == null) return;
        if (ReferenceEquals(Self.Bot, this)) Self.Bot = null;   // the person it played for is back
        Self.WeaponChanged -= OnWeaponChanged;
        Self.Damaged -= OnDamaged;
        Self.Died -= OnDied;
    }

    // ----------------------------------------------------------------- round setup

    public void Respawn(Vector3 position, float yaw)
    {
        body.Revive();
        crouchHolding = false;
        ForgetCover();
        ForgetGrenades();
        float size = Self.Size;   // half in hide and seek, for whoever hides
        Self.Height = Combatant.StandHeight * size;
        Self.Eye.localPosition = new Vector3(0f, Self.Height - 0.18f * size, 0f);
        agent.radius = 0.35f * size;
        agent.height = Combatant.StandHeight * size;
        agent.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        agent.enabled = true;
        agent.Warp(position);

        target = null;
        targetVisible = false;
        lastSeenTime = -99f;
        enemySeenAt = -99f;
        upgrade = null;
        gunHuntOn = false;
        holdUntil = -1f;
        bombGuardPost = null;
        failedGuns.Clear();
        alertUntil = -1f;
        preAim = null;
        preAimedSighting = false;
        route.Clear();
        routeTimes.Clear();
        waitUntil = 0f;
        postReAdded = false;
        routeIndex = 0;
        hunting = false;
        Halt();
    }

    void Plan(List<Vector3> waypoints, Vector3 lookAt, float startTime)
    {
        route.Clear();
        routeTimes.Clear();
        holdCrouched = null;
        waitUntil = 0f;
        postReAdded = false;
        foreach (var point in waypoints) route.Add(Jitter(point));
        routeIndex = 0;
        waypointDeadline = startTime + 30f;
        holdLook = lookAt;
        holdUntil = -1f;
        startMovingAt = startTime;
        hunting = false;
        SetOffAnew();
    }

    /// <summary>
    /// A real player's way (from <paramref name="from"/> on): its places, left no sooner than the player left them
    /// (seconds after <paramref name="roundLive"/>), then holding where and how they held.
    /// </summary>
    void PlanPath(TacticPath path, int from, float roundLive)
    {
        route.Clear();
        routeTimes.Clear();
        for (int i = from; i < path.Count; i++)
        {
            route.Add(Jitter(path.Point(i)));
            routeTimes.Add(path.Time(i));
        }
        routeIndex = 0;
        liveAt = roundLive;
        waitUntil = 0f;
        postReAdded = false;
        startMovingAt = Mathf.Max(Time.time, roundLive);
        waypointDeadline = startMovingAt + 30f;
        Vector3 end = path.Point(path.Count - 1);
        holdLook = end + new Vector3(path.lookX, 0f, path.lookZ) * 12f;
        holdUntil = -1f;
        holdCrouched = path.crouch;
        hunting = false;
        SetOffAnew();
    }

    /// <summary>One of the style's ways for a side (to <paramref name="site"/> when it has one), or null.</summary>
    TacticPath PickPath(GameMap map, string site)
    {
        if (Style == null) return null;
        var all = Style.Of(Self.Team).paths.FindAll(p => p.Count >= 2 && !CrossesClosedSite(p, map));
        var fitting = Self.Team == Team.Terrorists ? all.FindAll(p => p.site == (site ?? "")) : all;
        if (fitting.Count == 0 && Self.Team == Team.Terrorists && site != null)
            fitting = all.FindAll(p => p.site.Length == 0);   // ways that did not get to a site: ok, the bomb finds its site after
        if (fitting.Count == 0) return null;
        // The latest rounds a little more often.
        int index = Mathf.Min(Mathf.FloorToInt(Random.value * Random.value * fitting.Count), fitting.Count - 1);
        return fitting[index];
    }

    static bool CrossesClosedSite(TacticPath path, GameMap map)
    {
        if (map.ClosedSite == null) return false;
        for (int i = 0; i < path.Count; i++)
            if (map.InClosedSite(path.Point(i))) return true;
        return false;
    }

    /// <summary>
    /// A bot that just took over a person's player (GameManager.StandIn), any time in a round: it goes on from where
    /// it stands, the way the person plays (the rest of one of their ways), or else to the round's site (Terrorists)
    /// or the nearest post (SWAT).
    /// </summary>
    public void PlanTakeover(GameMap map, float roundLive)
    {
        target = null;
        targetVisible = false;
        if (Self.Team == Team.Terrorists)
        {
            goingFor = RoundTarget;
            if (goingFor == null && GameManager.Instance.Bomb.Carrier == Self && Style != null)
                goingFor = Style.t.siteB > Style.t.siteA ? "B" : "A";
            if (goingFor == map.ClosedSite) goingFor = null;
            plantThisRound = goingFor != null || GameManager.Instance.Bomb.Carrier == Self;
        }
        var path = PickPath(map, goingFor);
        if (path != null)
        {
            // Go on from the place nearest to here.
            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < path.Count; i++)
            {
                float d = FlatDistance(transform.position, path.Point(i));
                if (d < best)
                {
                    best = d;
                    nearest = i;
                }
            }
            PlanPath(path, nearest, roundLive);
            return;
        }
        if (Self.Team == Team.Terrorists)
        {
            bool towardsA = goingFor != null ? goingFor == "A" : map.ClosedSite == "B" || (map.ClosedSite == null && Random.value < 0.5f);
            Plan(new List<Vector3> { map.SitePoint(towardsA) }, map.TerroristWatch(towardsA), Mathf.Max(Time.time, roundLive));
            return;
        }
        var posts = map.SwatPosts().FindAll(p => p.Route.Count > 0 && !map.InClosedSite(p.Route[p.Route.Count - 1]));
        if (posts.Count == 0)
        {
            StartHunting();
            return;
        }
        var post = posts[0];
        foreach (var p in posts)
            if (FlatDistance(transform.position, p.Route[p.Route.Count - 1]) < FlatDistance(transform.position, post.Route[post.Route.Count - 1])) post = p;
        Plan(new List<Vector3> { post.Route[post.Route.Count - 1] }, post.LookAt, Mathf.Max(Time.time, roundLive));
    }

    /// <summary>Spends money like a simple CS bot: rifle if affordable, otherwise SMG or pistol, then armor.</summary>
    public void BuyGear()
    {
        var me = Self;
        var copied = Style?.Of(me.Team);
        if (copied != null && copied.rounds < 3) copied = null;   // too few rounds to tell how they buy
        if (copied != null) BuyFavourite(copied);
        if (me.Primary == null)
        {
            var rifle = me.Team == Team.Terrorists ? WeaponData.Ak47 : WeaponData.M4a1;
            if (me.Money >= WeaponData.Rpg.Price + WeaponData.KevlarHelmetPrice && Random.value < 0.15f) me.TryBuy(WeaponData.Rpg);
            else if (me.Money >= WeaponData.Awp.Price + WeaponData.KevlarHelmetPrice && Random.value < 0.2f) me.TryBuy(WeaponData.Awp);
            else if (me.Money >= WeaponData.Svd.Price + WeaponData.KevlarPrice && Random.value < 0.15f) me.TryBuy(WeaponData.Svd);
            else if (me.Money >= rifle.Price + WeaponData.KevlarPrice) me.TryBuy(rifle);
            else if (me.Money >= WeaponData.Mp5.Price + WeaponData.KevlarPrice)
            {
                float pick = Random.value;
                me.TryBuy(pick < 0.25f ? WeaponData.Shotgun : pick < 0.55f ? WeaponData.Uzi : WeaponData.Mp5);
            }
            else if (me.Money >= WeaponData.Uzi.Price + WeaponData.KevlarPrice && Random.value < 0.5f) me.TryBuy(WeaponData.Uzi);
        }
        bool starterPistol = me.Secondary.Data == WeaponData.Glock || me.Secondary.Data == WeaponData.Usp;
        if (me.Primary == null && starterPistol)
        {
            var machinePistol = me.Team == Team.Terrorists ? WeaponData.TecDc9 : WeaponData.M1911;
            if (me.Money >= WeaponData.Deagle.Price + WeaponData.KevlarPrice && Random.value < 0.4f) me.TryBuy(WeaponData.Deagle);
            else if (me.Money >= machinePistol.Price + WeaponData.KevlarPrice && Random.value < 0.6f) me.TryBuy(machinePistol);
        }

        // Copying a player: armor, helmet and kit as often as they start a round with them.
        bool armor = copied == null || Random.value < copied.armor / (float)copied.rounds + 0.1f;
        bool helmet = copied == null || Random.value < copied.helmet / (float)Mathf.Max(1, copied.armor) + 0.1f;
        bool kit = copied == null || Random.value < copied.kit / (float)copied.rounds + 0.1f;
        if (GrenadesForArmor) BuyGrenades();
        if (armor && helmet && me.Money >= WeaponData.KevlarHelmetPrice) me.TryBuyArmor(true);
        else if (armor && me.Money >= WeaponData.KevlarPrice) me.TryBuyArmor(false);
        if (kit && me.Money >= WeaponData.DefuseKitPrice + 500) me.TryBuyDefuseKit();
        BuyGrenades();
        me.Equip(me.BestSlot(), instant: true);
    }

    // The guns the copied player starts rounds with, picked by how often (only those it can afford, with armor left).
    void BuyFavourite(TeamTactics copied)
    {
        var me = Self;
        bool starterPistol = me.Secondary == null || me.Secondary.Data == WeaponData.Glock || me.Secondary.Data == WeaponData.Usp;
        var choices = new List<(WeaponData Weapon, int Count)>();
        int total = 0;
        for (int i = 0; i + 1 < copied.buys.Count; i += 2)
        {
            var weapon = WeaponData.FromIndex(copied.buys[i]);
            if (weapon == null || weapon.IsMelee || !weapon.AvailableTo(me.Team) || copied.buys[i + 1] <= 0) continue;
            if (weapon.Slot == WeaponSlot.Primary ? me.Primary != null : !starterPistol) continue;
            if (me.Money < weapon.Price + WeaponData.KevlarPrice) continue;
            choices.Add((weapon, copied.buys[i + 1]));
            total += copied.buys[i + 1];
        }
        if (total == 0) return;
        int pick = Random.Range(0, total);
        foreach (var (weapon, count) in choices)
        {
            if ((pick -= count) >= 0) continue;
            me.TryBuy(weapon);
            return;
        }
    }

    /// <summary>-ds-attack a|b: the Terrorists always go for that site (tests); null = decided every round.</summary>
    public static bool? ForcedSiteA;

    /// <summary>
    /// Once a round the Terrorist bots decide together: plant on A (45%), plant on B (45%), or not plant at all and
    /// play for kills (10%). With one site walled off (small matches): plant on the open one (95%) or not (5%).
    /// Each bot takes one of the map's routes towards the target (the bomb goes with its carrier); SWAT spread over
    /// the defensive posts, leaving out those at a closed site.
    /// </summary>
    public static void PlanRound(List<BotController> terrorists, List<BotController> swat, GameMap map, float startTime)
    {
        string target;
        if (ForcedSiteA.HasValue) target = ForcedSiteA.Value ? "A" : "B";
        else if (map.ClosedSite != null) target = Random.value < 0.95f ? (map.ClosedSite == "A" ? "B" : "A") : null;
        else
        {
            float roll = Random.value;
            target = roll < 0.45f ? "A" : roll < 0.9f ? "B" : null;
        }
        // Bots copying players: mostly the site those players go for.
        if (!ForcedSiteA.HasValue && map.ClosedSite == null && Random.value < 0.75f)
        {
            int a = 0, b = 0;
            foreach (var bot in terrorists)
                if (bot.Style != null)
                {
                    a += bot.Style.t.siteA;
                    b += bot.Style.t.siteB;
                }
            if (a + b >= 2) target = Random.value < a / (float)(a + b) ? "A" : "B";
        }
        if (target == map.ClosedSite) target = null;
        RoundTarget = target;
        KnowTheWays(map);
        minds.Clear();
        flashes.Clear();

        var routesA = map.TerroristRoutes(true);
        var routesB = map.TerroristRoutes(false);
        for (int i = 0; i < terrorists.Count; i++)
        {
            terrorists[i].goingFor = target;
            terrorists[i].plantThisRound = target != null;
            // Copying a player: one of their ways to that site.
            var path = terrorists[i].PickPath(map, target);
            if (path != null)
            {
                terrorists[i].PlanPath(path, 0, startTime);
                continue;
            }
            // Without a plan to plant they still push, by the routes to the open site(s), and hunt from there.
            bool towardsA = target != null ? target == "A" : map.ClosedSite != null ? map.ClosedSite == "B" : i % 2 == 0;
            var routes = towardsA ? routesA : routesB;
            // Small matches: no waypoint on the closed side (its walls are in the way).
            var route = routes[i % routes.Count].FindAll(p => !map.InClosedSite(p));
            terrorists[i].Plan(route, map.TerroristWatch(towardsA), startTime + Random.Range(0f, 2f));
        }
        if (terrorists.Count > 0)
            Debug.Log(target != null ? $"[Bots] This round the Terrorists go for site {target}" : "[Bots] This round the Terrorists do not plant");

        var posts = map.SwatPosts();
        var knowledge = Learned ? BotKnowledge.Instance : null;
        if (map.ClosedSite != null)
        {
            // Posts on the closed side are no use; keep the rest (all of them if none is left).
            var open = posts.FindAll(p => p.Route.Count == 0 || !map.InClosedSite(p.Route[p.Route.Count - 1]));
            if (open.Count > 0) posts = open;
        }
        for (int i = 0; i < swat.Count; i++)
        {
            // Copying a player: their way to where they hold.
            var path = swat[i].PickPath(map, null);
            if (path != null)
            {
                swat[i].PlanPath(path, 0, startTime);
                continue;
            }
            // Learned: some take a spot SWAT players like to hold, instead of the map's own post.
            if (knowledge != null && Random.value < 0.35f
                && knowledge.FavouredSpot(Team.Swat, swat[i].transform.position, out var spot) && !map.InClosedSite(spot.Position))
            {
                swat[i].Plan(new List<Vector3> { spot.Position }, spot.Position + spot.Direction * 12f,
                             startTime + Random.Range(0f, 0.5f));
                continue;
            }
            var post = posts[i % posts.Count];
            swat[i].Plan(post.Route.FindAll(p => !map.InClosedSite(p)), post.LookAt, startTime + Random.Range(0f, 0.5f));
        }
        int copying = terrorists.FindAll(b => b.routeTimes.Count > 0).Count + swat.FindAll(b => b.routeTimes.Count > 0).Count;
        if (copying > 0) Debug.Log($"[Bots] This round {copying} bot(s) take a real player's way");
    }

    // ----------------------------------------------------------------- per-frame brain

    void Update()
    {
        if (!Self.IsAlive || Time.timeScale == 0f) return;
        var gm = GameManager.Instance;
        if (gm.State != MatchState.Live && gm.State != MatchState.RoundEnd)
        {
            Halt();
            if (gm.State == MatchState.Freeze) Rehearse(1.0);
            return;
        }

        // Crouched while holding an angle, or to reload; up again to move on. Eyes (and the gun) come down with the body.
        bool hideAndSeek = gm.Mode == GameMode.HideAndSeek;
        bool crouched = hideAndSeek ? CrouchesToHide : (HoldingAngle && crouchHolding && !RunsToCover) || CrouchesToReload;
        float height = (crouched ? Combatant.CrouchHeight : Combatant.StandHeight) * Self.Size;
        if (Self.Height != height)
        {
            Self.Height = Mathf.MoveTowards(Self.Height, height, 3f * Self.Size * Time.deltaTime);
            Self.Eye.localPosition = new Vector3(0f, Self.Height - 0.18f * Self.Size, 0f);
        }

        if (hideAndSeek)
        {
            if (gm.State != MatchState.Live) Halt();
            else if (Self.Team == Team.Swat) PlaySeeker(gm);
            else PlayHider(gm);
            return;
        }

        if (Time.time >= nextScan)
        {
            nextScan = Time.time + gm.Seldom(0.12f);
            Scan();
        }

        CountExposure();
        if (RunOutOfFire()) { }
        else if (WaitOutBlindness()) { }
        else if (HideFromEnemy()) { }
        else if (DuckFromWindow()) { }
        else if (ThrowGrenades()) { }
        else if (target != null && target.IsAlive && targetVisible) Fight();
        else if (target != null && target.IsAlive && Time.time - lastSeenTime < ChaseFor) Chase();
        else if (Time.time < alertUntil && !BombIsUrgent()) Investigate();
        else
        {
            target = null;
            if (PlayBomb())
            {
                // A bomb job takes over (often for the rest of the round): the gun hunt ends, without going back to a post.
                gunHuntPost = null;
                EndGunHunt();
            }
            else if (!FetchWeapon() && !FetchBetterWeapon()) FollowRoute();
        }

        LookAwayFromFlash();
        ManageAmmo();
    }

    // ----------------------------------------------------------------- the bomb

    /// <summary>Planted bomb: SWAT drop everything to defuse it, and Terrorists stay to guard it.</summary>
    bool BombIsUrgent() => GameManager.Instance.Bomb.State == BombState.Planted;

    /// <summary>Bomb jobs that override the round plan. Returns false when there is nothing to do.</summary>
    bool PlayBomb()
    {
        var gm = GameManager.Instance;
        var bomb = gm.Bomb;
        if (gm.State != MatchState.Live) return false;

        if (Self.Team == Team.Swat)
        {
            if (bomb.State != BombState.Planted) return false;
            agent.updateRotation = true;
            if (FlatDistance(transform.position, bomb.Position) > BombManager.DefuseRadius * 0.6f)
            {
                MoveTo(bomb.Position);
                return true;
            }
            Halt();
            bomb.HoldUse(Self);
            return true;
        }

        switch (bomb.State)
        {
            case BombState.Carried when bomb.Carrier == Self && plantThisRound:
                // Plant as soon as we stand on the team's site (walking over the other one on the way does not
                // count); the round plan walks us there, and after it we head for that site.
                string site = gm.Map.SiteAt(transform.position);
                if (site == null || (goingFor != null && site != goingFor))
                {
                    if (postReAdded && routeIndex == route.Count - 1)
                    {
                        // Carrying the bomb now: it goes to plant, not back to the post it left for a gun.
                        route.RemoveAt(route.Count - 1);
                        postReAdded = false;
                    }
                    if (routeIndex < route.Count || Time.time < startMovingAt) return false;
                    MoveTo(gm.Map.SitePoint(goingFor != "B"));
                    return true;
                }
                Halt();
                bomb.HoldUse(Self);
                return true;

            case BombState.Dropped when IsClosestTerroristTo(bomb.Position):
                agent.updateRotation = true;
                MoveTo(bomb.Position);
                return true;

            case BombState.Planted:
                if (bombGuardPost.HasValue)
                {
                    if (FlatDistance(transform.position, bombGuardPost.Value) > 1.5f)
                    {
                        agent.updateRotation = true;
                        MoveTo(bombGuardPost.Value);
                        return true;
                    }
                    bombGuardPost = null;
                }
                // Guard: stay within a few metres of the bomb and watch around it.
                if (FlatDistance(transform.position, bomb.Position) > 9f)
                {
                    holdUntil = -1f;
                    agent.updateRotation = true;
                    MoveTo(bomb.Position);
                    return true;
                }
                Halt();
                if (QuietHoldFinished())
                    bombGuardPost = GuardPosition(bomb.Position);
                TurnTowards(transform.position + Quaternion.Euler(0f, Time.time * 25f + GetInstanceID(), 0f) * Vector3.forward, 120f);
                return true;
        }
        return false;
    }

    // No enemy seen for UpgradeAfter seconds (its own clock: losing sight of one and walking to where it was does not
    // count as 15 s): walk to the nearest gun on the ground that is better than the one carried, and swap for it.
    // Seeing an enemy on the way calls it off (Scan). A bot that left its post for the gun goes back to hold it.
    const float UpgradeAfter = 15f;
    WeaponDrops.Dropped upgrade;
    float nextUpgradeLook, enemySeenAt = -99f;
    bool gunHuntOn;
    Vector3? gunHuntPost;              // the post it left for the gun (null: it was on its way, and carries on from there)
    float gunHuntStart, gunHuntDeadline, huntTick;
    bool postReAdded;                  // the last waypoint is the post it left for a gun (dropped if it gets the bomb)
    readonly HashSet<int> failedGuns = new HashSet<int>();   // guns it could not get this round: not tried again

    bool FetchBetterWeapon()
    {
        var gm = GameManager.Instance;
        if (gm.State != MatchState.Live || gm.Warmup || Time.time - Mathf.Max(enemySeenAt, gm.RoundLiveAt) < UpgradeAfter)
        {
            EndGunHunt();
            return false;
        }
        // Something else had the bot for a while (a noise, a fight, the bomb): plan the walk again from where it is, so
        // the time limit only counts the walk itself.
        if (upgrade != null && Time.time - huntTick > 0.5f)
        {
            upgrade = null;
            nextUpgradeLook = 0f;
        }
        huntTick = Time.time;
        if (upgrade != null && (!gm.Drops.Items.Contains(upgrade) || !IsBetter(upgrade) || Time.time > gunHuntDeadline))
        {
            // Someone took it first, it is no longer better (another gun was picked up on the way), or it cannot be reached.
            if (Time.time > gunHuntDeadline) failedGuns.Add(upgrade.Id);
            upgrade = null;
            nextUpgradeLook = 0f;   // look for another at once
        }
        if (upgrade == null && Time.time >= nextUpgradeLook)
        {
            nextUpgradeLook = Time.time + 1.5f;
            var found = BetterWeaponOnGround(out float pathLength);
            if (found == null) EndGunHunt();
            else
            {
                if (!gunHuntOn) Debug.Log($"[Bots] {Self.DisplayName} saw no enemy for {UpgradeAfter:0} s: going for the {found.Data.Name}");
                StartGunHunt(found, pathLength);
            }
        }
        if (upgrade == null) return false;
        agent.updateRotation = true;
        if (FlatDistance(transform.position, upgrade.Position) < WeaponDrops.SwapRadius - 0.6f
            && Mathf.Abs(transform.position.y - upgrade.Position.y) < 1.8f)   // within PickUp's reach
        {
            var gun = upgrade;
            if (gm.Drops.PickUp(Self, gun.Id)) Self.Equip(Self.BestSlot());
            else failedGuns.Add(gun.Id);
            EndGunHunt();
            return true;
        }
        MoveTo(upgrade.Position);
        return true;
    }

    void StartGunHunt(WeaponDrops.Dropped gun, float pathLength)
    {
        bool holding = HoldingAngle;
        upgrade = gun;
        gunHuntDeadline = Time.time + pathLength / Mathf.Max(1f, agent.speed) + 5f;   // the walk, and some time to spare
        if (gunHuntOn) return;
        gunHuntOn = true;
        gunHuntStart = Time.time;
        gunHuntPost = null;
        if (holding)
        {
            gunHuntPost = transform.position;
            holdUntil = -1f;
        }
    }

    // The gun hunt is over (got it, called off, or nothing left to get): back to the round plan.
    void EndGunHunt()
    {
        upgrade = null;
        if (!gunHuntOn) return;
        gunHuntOn = false;
        waypointDeadline += Time.time - gunHuntStart;   // the time away does not count against the waypoint it was going to
        if (gunHuntPost is Vector3 post && routeIndex >= route.Count && GameManager.Instance.Bomb.Carrier != Self)
        {
            route.Add(post);   // back to its post, to hold it for the rest of its time (AdvanceWaypoint)
            postReAdded = true;
            waitUntil = 0f;
            waypointDeadline = Time.time + 30f;
        }
    }

    // What a carried gun is worth to a bot: its price, or nothing once it is out of ammo.
    static int Worth(WeaponInstance weapon) => weapon != null && weapon.Mag + weapon.Reserve > 0 ? weapon.Data.Price : 0;

    // Better than what is carried: a dearer main gun, or with no usable main gun a dearer pistol too; and loaded (at least
    // a magazine's worth, two rockets), so a bot does not swap a full rifle for an AWP with one round left.
    bool IsBetter(WeaponDrops.Dropped d)
    {
        if (d.Data.IsMelee || d.Mag + d.Reserve < Mathf.Max(2, d.Data.MagSize) || (d.DroppedBy == Self && Time.time < d.NoPickupUntil))
            return false;
        int primary = Worth(Self.Primary);
        return d.Data.Slot == WeaponSlot.Primary ? d.Data.Price > primary : primary == 0 && d.Data.Price > Worth(Self.Secondary);
    }

    // The nearest better gun on the ground by the way there on foot (not through walls) that it has not failed to get
    // this round; pathLength is the length of that way.
    WeaponDrops.Dropped BetterWeaponOnGround(out float pathLength)
    {
        pathLength = 0f;
        var candidates = new List<WeaponDrops.Dropped>();
        foreach (var d in GameManager.Instance.Drops.Items)
            if (!failedGuns.Contains(d.Id) && IsBetter(d)) candidates.Add(d);
        candidates.Sort((a, b) => FlatDistance(transform.position, a.Position).CompareTo(FlatDistance(transform.position, b.Position)));
        WeaponDrops.Dropped best = null;
        float bestLength = float.MaxValue;
        var path = new NavMeshPath();
        for (int i = 0; i < candidates.Count && i < 6; i++)
        {
            if (FlatDistance(transform.position, candidates[i].Position) >= bestLength) break;   // no shorter way on foot from here
            // Near the walkable ground, so that standing there the gun is in reach (PickUp).
            if (!NavMesh.SamplePosition(candidates[i].Position, out var hit, 1.2f, NavMesh.AllAreas)) continue;
            if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                continue;
            float length = 0f;
            var corners = path.corners;
            for (int c = 1; c < corners.Length; c++) length += Vector3.Distance(corners[c - 1], corners[c]);
            if (length < bestLength)
            {
                bestLength = length;
                best = candidates[i];
            }
        }
        if (best != null) pathLength = bestLength;
        return best;
    }

    // No main gun: go for one lying near (a fallen player's), when in sight and not far.
    float nextWeaponLook;
    Vector3? weaponToFetch;

    bool FetchWeapon()
    {
        var gm = GameManager.Instance;
        if (Self.Primary != null || gm.State != MatchState.Live)
        {
            weaponToFetch = null;
            return false;
        }
        if (Time.time >= nextWeaponLook)
        {
            nextWeaponLook = Time.time + 1f;
            weaponToFetch = null;
            float best = 14f;
            foreach (var d in gm.Drops.Items)
            {
                if (d.Data.Slot != WeaponSlot.Primary || d.Mag + d.Reserve <= 0) continue;   // an empty one is no use
                float distance = FlatDistance(transform.position, d.Position);
                if (distance < best && Ballistics.CanSee(Self.EyePosition, d.Position + Vector3.up * 0.3f))
                {
                    best = distance;
                    weaponToFetch = d.Position;
                }
            }
        }
        if (weaponToFetch == null) return false;
        agent.updateRotation = true;
        MoveTo(weaponToFetch.Value);
        return true;
    }

    // Of the bots. All of them ask in every frame: worked out once for all.
    bool IsClosestTerroristTo(Vector3 position)
    {
        if (closest.Frame != Time.frameCount || closest.To != position)
        {
            closest = (Time.frameCount, position, null);
            float best = float.MaxValue;
            var all = Everyone.Alive(Team.Terrorists);
            for (int i = 0; i < all.Count; i++)
            {
                if (all.Spots[i].Who.IsHuman || !all.Spots[i].Who.IsAlive) continue;
                float distance = FlatDistance(all.Spots[i].Feet, position);
                if (distance >= best) continue;
                best = distance;
                closest.Who = all.Spots[i].Who;
            }
        }
        return ReferenceEquals(closest.Who, Self);
    }
    static (int Frame, Vector3 To, Combatant Who) closest;

    public void HearNoise(Vector3 position)
    {
        if (!Self.IsAlive || targetVisible || Time.time - lastSeenTime < 2f) return;
        alertPosition = position;
        alertUntil = Time.time + 6f;
    }

    // The enemies it could see if nothing were in between, the nearest first (its target counts as five metres nearer).
    static readonly List<(float Score, float Distance, Combatant Who)> ahead = new List<(float, float, Combatant)>();

    // Of many ahead: the nearest ones and, of the others, every so many in turn, all from near to far (what sorting them all and
    // passing over most of them would come to, only quicker).
    void PickFromCrowd(int turns)
    {
        for (int k = 0; k < WatchedAlways; k++)
        {
            int nearest = k;
            for (int i = k + 1; i < ahead.Count; i++)
                if (ahead[i].Score < ahead[nearest].Score) nearest = i;
            (ahead[k], ahead[nearest]) = (ahead[nearest], ahead[k]);
        }
        int kept = WatchedAlways;
        for (int i = WatchedAlways; i < ahead.Count; i++)
            if ((i + watchTurn) % turns == 0 || ReferenceEquals(ahead[i].Who, target)) ahead[kept++] = ahead[i];
        ahead.RemoveRange(kept, ahead.Count - kept);
        ahead.Sort(WatchedAlways, kept - WatchedAlways, NearestFirst.Order);
    }

    class NearestFirst : IComparer<(float Score, float Distance, Combatant Who)>
    {
        public static readonly NearestFirst Order = new NearestFirst();
        public int Compare((float Score, float Distance, Combatant Who) a, (float Score, float Distance, Combatant Who) b) => a.Score.CompareTo(b.Score);
    }

    // In a crowd (matches without the player limit) it watches the nearest ones all the time and as many others in turn.
    const int WatchedAlways = 8;
    int watchTurn;

    void Scan()
    {
        Combatant best = null, behind = null;   // behind: a window is between them
        bool bestHead = false, bestChest = false;
        Vector3 eye = Self.EyePosition;
        var grenades = GameManager.Instance.Grenades;

        ahead.Clear();
        if (!IsBlind)
        {
            // Only sums in here: with hundreds of enemies this is the part that counts.
            var enemies = Everyone.EnemiesOf(Self.Team);
            var spots = enemies.Spots;
            float sight = GameManager.Instance.Mode == GameMode.HideAndSeek ? SeekingSight : skill.SightRange;
            float widest = Mathf.Cos((HoldingAngle ? 85f : 65f) * Mathf.Deg2Rad);   // a bot holding an angle is watching more carefully
            Vector3 forward = transform.forward;
            bool sawTarget = Time.time - lastSeenTime < 1f;
            for (int i = 0; i < enemies.Count; i++)
            {
                ref var spot = ref spots[i];
                float x = spot.Chest.x - eye.x, y = spot.Chest.y - eye.y, z = spot.Chest.z - eye.z;
                float flat = x * x + z * z, all = flat + y * y;
                if (all > sight * sight) continue;
                bool isTarget = ReferenceEquals(spot.Who, target);
                float along = forward.x * x + forward.z * z;
                bool inView = all < 16f || (along > 0f && along * along > widest * widest * flat) || (isTarget && sawTarget);
                if (!inView) continue;
                var other = spot.Who;
                if (other == null || !other.IsAlive || other.Team == Self.Team) continue;
                float distance = Mathf.Sqrt(all);
                ahead.Add((distance - (isTarget ? 5f : 0f), distance, other));
            }
        }
        watchTurn++;
        int turns = Mathf.Max(1, (ahead.Count - 1) / WatchedAlways);
        if (ahead.Count > 4 * WatchedAlways)
        {
            PickFromCrowd(turns);
            turns = 1;
        }
        else ahead.Sort(NearestFirst.Order);

        for (int i = 0; i < ahead.Count; i++)
        {
            var (_, distance, other) = ahead[i];
            if (i >= WatchedAlways && other != target && (i + watchTurn) % turns != 0) continue;

            // Neither through leaves nor through smoke, but it notices whoever is within its reach.
            bool near = distance <= 1.6f;
            bool chest = near ? Ballistics.HasLineOfSight(eye, other.ChestPosition) : Ballistics.CanSee(eye, other.ChestPosition);
            bool head = near ? Ballistics.HasLineOfSight(eye, other.HeadPosition) : Ballistics.CanSee(eye, other.HeadPosition);
            if (!chest && !head) continue;
            if (!near && grenades.Blocks(eye, other.ChestPosition)) continue;

            chest = chest && !Ballistics.WindowBetween(eye, other.ChestPosition);
            head = head && !Ballistics.WindowBetween(eye, other.HeadPosition);
            if (!chest && !head)
            {
                if (behind == null) behind = other;
                continue;
            }
            best = other;
            bestHead = head;
            bestChest = chest;
            break;   // whoever is farther would not be chosen
        }

        bool wasVisible = targetVisible;
        targetVisible = best != null;
        if (best == null)
        {
            if (behind != null) NoticeBehindWindow(behind);
            return;
        }
        holdUntil = -1f;
        bombGuardPost = null;

        // A new target (or one that was out of sight for a while) costs a reaction delay.
        if (best != target || (!wasVisible && Time.time - lastSeenTime > 1f))
        {
            sightingStarted = Time.time;
            aimForHead = Random.value < skill.HeadChance;
            // Out right where it was already aiming (a spot players shoot from): it reacts sooner.
            Vector3 toTarget = best.transform.position - transform.position;
            toTarget.y = 0f;
            preAimedSighting = preAim.HasValue && Vector3.Angle(transform.forward, toTarget) < 15f;
        }
        EndGunHunt();   // an enemy in sight: no time for a better gun now
        enemySeenAt = Time.time;
        target = best;
        headVisible = bestHead;
        chestVisible = bestChest;
        lastSeenTime = Time.time;
        lastSeenPosition = best.transform.position;
        alertUntil = -1f;
    }

    /// <summary>Tests: whom it sees from where it stands, if it had not seen anybody before.</summary>
    internal Combatant LookOnce()
    {
        target = null;
        targetVisible = false;
        lastSeenTime = -99f;
        Scan();
        return targetVisible ? target : null;
    }

    void Fight()
    {
        Vector3 aimPoint = (aimForHead && headVisible) || !chestVisible ? target.HeadPosition : target.ChestPosition;
        TurnTowards(aimPoint, skill.TurnSpeed);
        var current = Self.Current;
        var weapon = current.Data;
        float distance = FlatDistance(transform.position, target.transform.position);
        if (weapon.IsGrenade)
        {
            Self.Equip(Self.BestSlot());   // someone came into sight: the gun
            return;
        }

        // Too close for a rocket: pull the pistol instead of blowing ourselves up.
        if (weapon.Explosive && distance < 7f && Self.Secondary != null && Self.Secondary.Mag + Self.Secondary.Reserve > 0)
        {
            Self.Equip(WeaponSlot.Secondary);
            return;
        }
        if (weapon.SelectFire) current.AutoMode = distance < 15f;

        if (weapon.IsMelee) MoveTo(target.transform.position);
        else if (skill.Strafe && Time.time < holdFireUntil) Strafe();
        else Halt();

        // Holding an angle (or pre-aiming the spot it came out of) means already being aimed at it: the first shot
        // comes sooner.
        float reaction = HoldingAngle || preAimedSighting ? skill.Reaction * 0.6f : skill.Reaction;
        if (Time.time - sightingStarted < reaction) return;
        Fire(current, weapon, aimPoint, distance, reaction);
    }

    // While it does something else with its feet (out of a fire): turns to the target and shoots.
    void ShootAtTarget()
    {
        var current = Self.Current;
        if (current == null || current.Data.IsMelee || current.Data.IsGrenade || current.Data.Explosive) return;
        Vector3 aimPoint = (aimForHead && headVisible) || !chestVisible ? target.HeadPosition : target.ChestPosition;
        TurnTowards(aimPoint, skill.TurnSpeed);
        if (Time.time - sightingStarted >= skill.Reaction) Fire(current, current.Data, aimPoint, FlatDistance(transform.position, target.transform.position), skill.Reaction);
    }

    void Fire(WeaponInstance current, WeaponData weapon, Vector3 aimPoint, float distance, float reaction)
    {
        Vector3 flat = aimPoint - transform.position;
        flat.y = 0f;
        if (Vector3.Angle(transform.forward, flat) > 10f) return;
        if (weapon.IsMelee && distance > 1.8f) return;
        if (Time.time < holdFireUntil || Ballistics.WindowBetween(Self.EyePosition, aimPoint)) return;   // it walks on past a window
        if (Ballistics.FriendInLine(Self, aimPoint))
        {
            holdFireUntil = Time.time + 0.3f;
            return;
        }

        float settle = Mathf.Clamp01((Time.time - sightingStarted - reaction) / 1.5f);
        float error = skill.AimError * Mathf.Lerp(1.5f, 0.6f, settle);
        Vector3 direction = (aimPoint - Self.EyePosition).normalized;
        // A rested gun's first shot has no spread; the bot's own aim error stays.
        float spread = current.FirstShotReady ? 0f : current.Spread * current.RestFactor();
        if (!Self.TryFire(direction, spread + error)) return;

        if (current.IsAutomatic)
        {
            if (--burstLeft <= 0)
            {
                burstLeft = Random.Range(3, 7);
                holdFireUntil = Time.time + Random.Range(0.2f, 0.45f);
            }
        }
        else
        {
            holdFireUntil = Time.time + Random.Range(0.05f, 0.25f);
        }
    }

    void Strafe()
    {
        if (!agent.isOnNavMesh) return;
        if (Time.time >= strafeChangeAt)
        {
            strafeChangeAt = Time.time + Random.Range(0.3f, 0.8f);
            strafeDirection = Random.value < 0.5f ? transform.right : -transform.right;
        }
        agent.isStopped = true;
        still = false;
        agent.Move(strafeDirection * 3f * Time.deltaTime);
    }

    void Chase()
    {
        agent.updateRotation = true;
        MoveTo(lastSeenPosition);
        if (FlatDistance(transform.position, lastSeenPosition) < 1.5f) lastSeenTime = -99f;
    }

    void Investigate()
    {
        if (HoldingAngle && (FlatDistance(transform.position, alertPosition) < 20f || WatchesWindow))
        {
            // Defenders near the fight keep their post and turn towards it; the rest rotate to help.
            Halt();
            TurnTowards(alertPosition, skill.TurnSpeed * 0.6f);
            return;
        }
        agent.updateRotation = true;
        MoveTo(alertPosition);
        if (FlatDistance(transform.position, alertPosition) < 2f) alertUntil = -1f;
    }

    void FollowRoute()
    {
        if (Time.time < startMovingAt)
        {
            Halt();
            return;
        }
        if (routeIndex < route.Count && Time.time < waitUntil)
        {
            // A player's way: they waited here, so does the bot (watching where it goes next).
            Halt();
            UpdatePreAim(route[routeIndex] - transform.position, 100f);
            TurnTowards(preAim ?? route[routeIndex], skill.TurnSpeed * 0.5f);
            return;
        }
        if (routeIndex < route.Count)
        {
            MoveTo(route[routeIndex]);
            // Learned: on the way, the gun is on the spot enemy players shoot from, as a player clears an angle.
            Vector3 heading = agent.velocity.sqrMagnitude > 0.5f ? agent.velocity : route[routeIndex] - transform.position;
            UpdatePreAim(heading, 100f);
            if (preAim.HasValue) TurnTowards(preAim.Value, skill.TurnSpeed * 0.5f);
            else agent.updateRotation = true;
            if (FlatDistance(transform.position, route[routeIndex]) < 1.6f || Time.time > waypointDeadline)
                AdvanceWaypoint();
            return;
        }

        if (GameManager.Instance.Mode == GameMode.Deathmatch)
        {
            Roam();   // got there: on to the next place
            return;
        }

        // Holding: watch the chosen angle with a slow sweep (learned: the spot enemy players come from), then go hunting.
        if (HideAtPost()) return;
        Halt();
        float sweep = Mathf.Sin(Time.time * 0.7f + GetInstanceID() * 0.37f) * 25f;
        UpdatePreAim(holdLook - transform.position, 70f);
        if (preAim.HasValue) TurnTowards(preAim.Value, 160f, sweep * 0.3f);
        else TurnTowards(holdLook, 160f, sweep);
        if (QuietHoldFinished()) StartHunting();
    }

    void UpdatePreAim(Vector3 facing, float maxAngle)
    {
        if (Time.time < nextPreAim) return;
        nextPreAim = Time.time + 0.5f;
        preAim = Learned ? BotKnowledge.Instance.PreAim(Self.Team, Self.EyePosition, facing, maxAngle) : null;
    }

    void AdvanceWaypoint()
    {
        postReAdded = false;
        // A player's way: not off again before the time they left this place.
        bool timed = routeIndex < routeTimes.Count;
        if (timed) waitUntil = liveAt + routeTimes[routeIndex];
        routeIndex++;
        waypointDeadline = Mathf.Max(Time.time, waitUntil) + 30f;
        if (routeIndex >= route.Count)
        {
            holdUntil = -1f;
            crouchHolding = holdCrouched ?? Random.value < 0.4f;   // some hold their angle crouched, as players do
        }
    }

    void StartHunting()
    {
        routeTimes.Clear();
        holdCrouched = null;
        waitUntil = 0f;
        postReAdded = false;
        // Copying a player: hold one of the spots they get their kills from, looking their way.
        var copied = Style?.Of(Self.Team);
        if (copied != null && copied.kills.Count >= 5 && Random.value < 0.5f)
        {
            var spots = new List<BotKnowledge.Spot>();
            for (int i = 0; i + 4 < copied.kills.Count; i += 5)
                spots.Add(new BotKnowledge.Spot
                {
                    Position = new Vector3(copied.kills[i], copied.kills[i + 1], copied.kills[i + 2]), Weight = 1f - i / (float)copied.kills.Count * 0.5f,
                    Direction = new Vector3(copied.kills[i + 3], 0f, copied.kills[i + 4]).normalized,
                });
            var gameMap = GameManager.Instance.Map;
            spots.RemoveAll(s => gameMap.InClosedSite(s.Position));
            if (BotKnowledge.PickReachable(spots, transform.position, out var own) && FlatDistance(transform.position, own.Position) > 4f)
            {
                route.Clear();
                route.Add(own.Position);
                routeIndex = 0;
                waypointDeadline = Time.time + 30f;
                holdLook = own.Position + own.Direction * 12f;
                hunting = true;
                SetOffAnew();
                return;
            }
        }
        // Learned: hold a spot players of this team like, or check a place where enemy players often are.
        if (Learned && Random.value < 0.6f)
        {
            var knowledge = BotKnowledge.Instance;
            bool hold = Random.value < 0.5f;
            if ((hold ? knowledge.FavouredSpot(Self.Team, transform.position, out var spot) : knowledge.EnemyHaunt(Self.Team, transform.position, out spot))
                && FlatDistance(transform.position, spot.Position) > 4f)
            {
                route.Clear();
                route.Add(spot.Position);
                routeIndex = 0;
                waypointDeadline = Time.time + 30f;
                holdLook = hold ? spot.Position + spot.Direction * 12f : spot.Position + (spot.Position - transform.position).normalized * 8f;
                hunting = true;
                SetOffAnew();
                return;
            }
        }
        var map = GameManager.Instance.Map;
        var points = map.KeyPoints.FindAll(p => !map.InClosedSite(p) && FlatDistance(transform.position, p) > 4f);
        if (points.Count == 0 || !agent.isOnNavMesh) return;
        var routePath = new NavMeshPath();
        int first = Random.Range(0, points.Count);
        Vector3? next = null;
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 candidate = Jitter(points[(first + i) % points.Count]);
            if (!map.InClosedSite(candidate) && FlatDistance(transform.position, candidate) > 4f &&
                agent.CalculatePath(candidate, routePath) && routePath.status == NavMeshPathStatus.PathComplete)
            {
                next = candidate;
                break;
            }
        }
        if (!next.HasValue) return;
        route.Clear();
        route.Add(next.Value);
        routeIndex = 0;
        waypointDeadline = Time.time + 30f;
        holdLook = points[Random.Range(0, points.Count)];
        hunting = true;
        SetOffAnew();
    }

    bool QuietHoldFinished()
    {
        if (holdUntil < 0f) holdUntil = Time.time + Random.Range(10f, 20f);
        if (Time.time < holdUntil) return false;
        holdUntil = -1f;
        return true;
    }

    Vector3? GuardPosition(Vector3 bomb)
    {
        if (!agent.isOnNavMesh) return null;
        var path = new NavMeshPath();
        for (int i = 0; i < 8; i++)
        {
            Vector2 offset = Random.insideUnitCircle * 7f;
            Vector3 point = bomb + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(point, out var hit, 1.5f, NavMesh.AllAreas)
                && FlatDistance(transform.position, hit.position) > 3f && FlatDistance(bomb, hit.position) < 9f
                && agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
                return hit.position;
        }
        return null;
    }

    void ManageAmmo()
    {
        var weapon = Self.Current;
        if (weapon == null || weapon.Data.IsMelee || Self.IsReloading) return;
        if (weapon.Data.IsGrenade)
        {
            if (throwing == GrenadeKind.None) Self.Equip(Self.BestSlot());
            return;
        }

        if (weapon.Mag == 0)
        {
            bool pistolReady = weapon.Data.Slot == WeaponSlot.Primary && Self.Secondary != null && Self.Secondary.Mag > 0;
            if (targetVisible && pistolReady) Self.Equip(WeaponSlot.Secondary);
            else if (weapon.Reserve > 0) Self.StartReload();
            else Self.Equip(Self.BestSlot());
            return;
        }

        bool calm = !targetVisible && Time.time - lastSeenTime > 2.5f;
        if (!calm) return;
        if (weapon.Data.Slot != WeaponSlot.Primary && Self.Primary != null && Self.Primary.Mag + Self.Primary.Reserve > 0)
            Self.Equip(WeaponSlot.Primary);
        else if (weapon.Mag < weapon.Data.MagSize / 2 && weapon.Reserve > 0)
            Self.StartReload();
    }

    // ----------------------------------------------------------------- events

    void OnDamaged(Combatant attacker, int amount)
    {
        if (attacker == null || attacker == Self || targetVisible) return;
        if (GameManager.Instance.Grenades.InFire(transform.position, 0.3f)) return;   // it burns: that does not say where they are
        alertPosition = attacker.transform.position;
        alertUntil = Time.time + 5f;
        hurtAt = Time.time;
        // Snap partly towards the shooter so being shot in the back is not a free kill.
        Vector3 flat = attacker.transform.position - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), 90f);
        ShotThroughWindow(attacker);
    }

    void OnDied(Combatant killer)
    {
        Halt();
        agent.enabled = false;
        target = null;
        targetVisible = false;
        CountDeath();
        ForgetCover();
        ForgetGrenades();
    }

    // ----------------------------------------------------------------- helpers

    void MoveTo(Vector3 destination)
    {
        if (!agent.isOnNavMesh) return;
        if (FireAhead(destination))
        {
            Halt();
            return;
        }
        still = false;
        agent.isStopped = false;
        // A place nobody can stand on (a noise from the top of a car): it goes as near as it can get. Asked for in every frame, the
        // same way would be worked out again and again.
        bool same = (askedFor - destination).sqrMagnitude < 0.01f && (agent.destination - askedGot).sqrMagnitude < 0.01f;
        bool noWay = !agent.hasPath && !agent.pathPending;
        if (same ? !noWay || Time.time < askedAt + 0.25f : !noWay && (agent.destination - destination).sqrMagnitude <= 1f) return;
        agent.SetDestination(destination);
        askedFor = destination;
        askedGot = agent.destination;
        askedAt = Time.time;
    }

    Vector3 askedFor, askedGot;                    // MoveTo: the place it asked for last, and where that way ends
    float askedAt;

    void Halt()
    {
        still = true;
        if (!agent.isOnNavMesh) return;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    void TurnTowards(Vector3 point, float degreesPerSecond, float yawOffset = 0f)
    {
        agent.updateRotation = false;
        Vector3 flat = point - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.01f) return;
        Quaternion want = Quaternion.LookRotation(flat) * Quaternion.Euler(0f, yawOffset, 0f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, degreesPerSecond * Time.deltaTime);
    }

    static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    /// <summary>Spreads bots around a waypoint so they do not all stand on the same spot.</summary>
    static Vector3 Jitter(Vector3 point)
    {
        Vector3 candidate = point + new Vector3(Random.Range(-1.2f, 1.2f), 0f, Random.Range(-1.2f, 1.2f));
        return NavMesh.SamplePosition(candidate, out var hit, 2.5f, NavMesh.AllAreas) ? hit.position : point;
    }
}

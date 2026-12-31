using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

/// <summary>How a match is played (chosen in the menu, the LAN lobby or an online room's settings).</summary>
public enum GameMode { Bomb, Deathmatch, HideAndSeek }

/// <summary>
/// The match's rules beyond the bomb (since 1.22.11): whether grenades are in play, and the other two modes.
///
/// Deathmatch: Terrorists against SWAT without the bomb and without rounds. Whoever dies is back after two seconds somewhere
/// away from the enemy, with armor, all the ammo and $16000; the shop is open everywhere. The first team with
/// <see cref="KillsToWin"/> kills wins, or the one with more after ten minutes (as many: the next kill decides).
///
/// Hide and seek: one player seeks (as SWAT, with a pistol), everyone else hides (as Terrorists, with only the knife, which
/// hurts nobody here, and half as big since 1.22.14). They have two minutes for it while the seeker sees and does nothing, less when all of them say they
/// are ready (E). One hit finds someone; they are out until the next round. The first one found seeks next. When the time
/// is up and someone was not found, the hiders get a point; when everyone was found, the seeker does.
/// The hiders' points are counted as the Terrorists' wins, the seekers' as SWAT's, and each player's own in their money.
///
/// Both need a game of 1.22.11 or later from everyone (NetSession.HostHello sends older ones away).
/// </summary>
public partial class GameManager
{
    static bool Asked(string argument) => Array.IndexOf(Environment.GetCommandLineArgs(), argument) >= 0;   // tests
    static readonly bool NoGrenades = Asked("-ds-no-grenades");

    // ----------------------------------------------------------------- which mode

    const string ModeKey = "DesertStrike.mode";
    /// <summary>As the online API writes them (online-server: MODES).</summary>
    static readonly string[] ModeIds = { "bomb", "deathmatch", "hideseek" };
    public static readonly string[] ModeNames = { "Bomb", "Deathmatch", "Hide and seek" };
    static readonly int[] ModeRounds = { 8, 5, 3 };   // what a mode starts with in the menu: rounds, tens of kills, points

    GameMode chosenMode, hostMode;

    /// <summary>The mode being played (in someone else's game: the host's), or the one chosen in the menu.</summary>
    public GameMode Mode => Tutorial != null ? GameMode.Bomb : IsClient ? hostMode : chosenMode;

    public static string ModeId(GameMode mode) => ModeIds[(int)mode];
    public static GameMode ModeOf(string id) => (GameMode)Mathf.Max(0, Array.IndexOf(ModeIds, id));

    /// <summary>The menu's choice (saved). Each mode begins with its own usual length.</summary>
    public void SetMode(GameMode mode)
    {
        if (mode == chosenMode) return;
        UseMode(mode);
        PlayerPrefs.SetInt(ModeKey, (int)mode);
    }

    void UseMode(GameMode mode)
    {
        chosenMode = mode;
        RoundsToWin = ModeRounds[(int)mode];
    }

    public static int UsualLength(GameMode mode) => ModeRounds[(int)mode];

    /// <summary>What "first to" can be in a mode's menus: rounds, tens of kills, points.</summary>
    public static int[] LengthsOf(GameMode mode) => mode == GameMode.HideAndSeek ? new[] { 2, 3, 5, 8 } : new[] { 3, 5, 8, 16 };

    // ----------------------------------------------------------------- grenades

    /// <summary>Grenades may be bought and thrown (this round). In a network game only while every player's game knows them.</summary>
    public bool GrenadesOn { get; private set; }

    /// <summary>The plain grenade too, which came one version later (1.22.12): only while every player's game knows it.</summary>
    bool fragsOn;

    /// <summary>Whether this kind may be bought and thrown (this round).</summary>
    public bool InPlay(WeaponData grenade) => GrenadesOn && (grenade != WeaponData.Frag || fragsOn);

    /// <summary>The shop has a row for grenades: not in the tutorial, nor on a host whose game is older than 1.22.11.</summary>
    public bool GrenadesInShop => IsClient ? hostKnowsGrenades : Tutorial == null && !NoGrenades;
    bool hostKnowsGrenades;

    // Host, as a round starts (before anyone gets their gear).
    void DecideGrenades()
    {
        bool on = !NoGrenades && Tutorial == null && Mode != GameMode.HideAndSeek && Net.EveryoneKnowsExtras;
        if (on != GrenadesOn && Net.IsHost && Mode != GameMode.HideAndSeek)
            Debug.Log($"[Grenades] {(on ? "on" : "off")} from this round{(on ? "" : $" ({Net.OlderPlayer ?? "?"} has an older game)")}");
        GrenadesOn = on;
        bool frags = on && Net.EveryoneKnowsFrags;
        if (frags != fragsOn && Net.IsHost && on)
            Debug.Log($"[Grenades] the plain one is {(frags ? "on" : "off")} from now on{(frags ? "" : " (someone's game is 1.22.11)")}");
        fragsOn = frags;
    }

    // Host, in Deathmatch, where no new round comes to decide it: someone whose game does not know the plain grenade came or left.
    void DecideFragsAgain()
    {
        if (!GrenadesOn || Net.EveryoneKnowsFrags == fragsOn) return;
        DecideGrenades();
        if (fragsOn) return;
        foreach (var c in Combatants) c.TakeGrenades(GrenadeKind.Frag);
    }

    /// <summary>Client: what the end of the host's snapshot says (<paramref name="known"/> false: an older host, without it).</summary>
    public void ApplyNetMode(bool known, bool grenades, bool frags, GameMode mode, bool hiding, bool small)
    {
        smallHiders = small;
        hostKnowsGrenades = known;
        GrenadesOn = known && grenades;
        fragsOn = GrenadesOn && frags;
        if (hiding != Hiding && mode == GameMode.HideAndSeek) SoundFX.Play(SoundFX.RoundStart, Vector3.zero, 0.4f, 1f, false);
        hostMode = mode;
        Hiding = hiding;
    }

    // ----------------------------------------------------------------- both modes

    /// <summary>The round that just ended was the match's last one.</summary>
    bool MatchDecided => Mode == GameMode.Deathmatch || TerroristWins >= RoundsToWin || SwatWins >= RoundsToWin;

    /// <summary>Who won the match, as far as this player is concerned (for the Tokens): their team, and in hide and seek,
    /// where the teams change every round, whoever has the most points of their own.</summary>
    public bool WonMatch(Combatant c)
    {
        if (c == null) return false;
        if (Mode != GameMode.HideAndSeek) return c.Team == (TerroristWins > SwatWins ? Team.Terrorists : Team.Swat);
        return c.Money > 0 && !Combatants.Exists(other => other.Money > c.Money);
    }

    // What both begin with: no bomb, nothing on the ground, everyone's game told what is going on.
    void ClearForMode(float seconds)
    {
        State = MatchState.Live;
        roundStartedAt = Time.time;
        StateEndsAt = Time.time + seconds;
        Banner = null;
        Message = null;
        BuyMenuOpen = false;
        Spectated = null;
        PlayerAmmoResupply = null;
        respawnAt.Clear();
        Effects.ClearDecals();
        Drops.Clear();
        Grenades.Clear();
        DecideGrenades();
        Bomb.Clear();
        SoundFX.Play(SoundFX.RoundStart, Vector3.zero, 0.4f, 1f, false);
    }

    void ForgetModes()
    {
        Hiding = smallHiders = false;
        lastKill = false;
        nextSeeker = firstFound = null;
        places.Clear();
        hidingPlaces.Clear();
    }

    readonly List<Vector3> places = new List<Vector3>();   // all over the map: where people come back to life, and where bots go
    static NavMeshPath walk;

    /// <summary>Random places on the walkable ground, some metres apart, with room to stand up (none on a closed side).</summary>
    internal List<Vector3> RandomGround(int count, float apart)
    {
        var found = new List<Vector3>();
        var mesh = NavMesh.CalculateTriangulation();
        int triangles = mesh.indices.Length / 3;
        if (triangles == 0) return found;
        var upTo = new float[triangles];   // their areas added up: a big one is picked more often than a small one
        float area = 0f;
        for (int t = 0; t < triangles; t++)
        {
            Vector3 a = mesh.vertices[mesh.indices[3 * t]];
            area += Vector3.Cross(mesh.vertices[mesh.indices[3 * t + 1]] - a, mesh.vertices[mesh.indices[3 * t + 2]] - a).magnitude;
            upTo[t] = area;
        }
        for (int tries = count * 8; tries > 0 && found.Count < count; tries--)
        {
            int t = Array.BinarySearch(upTo, Random.value * area);
            t = Mathf.Min(t < 0 ? ~t : t, triangles - 1);
            float u = Random.value, v = Random.value;
            if (u + v > 1f) (u, v) = (1f - u, 1f - v);
            Vector3 a = mesh.vertices[mesh.indices[3 * t]];
            Vector3 p = a + (mesh.vertices[mesh.indices[3 * t + 1]] - a) * u + (mesh.vertices[mesh.indices[3 * t + 2]] - a) * v;
            if (Map.InClosedSite(p)) continue;
            if (!Physics.Raycast(p + Vector3.up, Vector3.down, out var ground, 2f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
            p = ground.point;
            if (found.Exists(other => (other - p).sqrMagnitude < apart * apart)) continue;
            if (Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.45f, 0.36f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
            found.Add(p);
        }
        return found;
    }

    /// <summary>On foot from the Terrorists' spawn (the roofs have walkable ground too, but no way up).</summary>
    internal bool Reachable(Vector3 place)
    {
        walk ??= new NavMeshPath();
        return NavMesh.CalculatePath(Map.TerroristSpawns[0], place, NavMesh.AllAreas, walk) && walk.status == NavMeshPathStatus.PathComplete;
    }

    // Which way there is the most to see from a place: nobody comes back to life with their nose to a wall.
    static float OpenYaw(Vector3 place)
    {
        float farthest = -1f, yaw = 0f;
        for (int i = 0; i < 12; i++)
        {
            Vector3 way = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward;
            float far = Physics.Raycast(place + Vector3.up * 1.5f, way, out var wall, 60f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore) ? wall.distance : 60f;
            if (far <= farthest) continue;
            farthest = far;
            yaw = i * 30f;
        }
        return yaw;
    }

    /// <summary>Somewhere on the map, not too near (a bot's next walk in Deathmatch).</summary>
    public Vector3? SomePlace(Vector3 from, float atLeast)
    {
        for (int i = 0; i < 10 && places.Count > 0; i++)
        {
            Vector3 place = places[Random.Range(0, places.Count)];
            if ((place - from).sqrMagnitude > atLeast * atLeast) return place;
        }
        return places.Count > 0 ? places[Random.Range(0, places.Count)] : (Vector3?)null;
    }

    // ----------------------------------------------------------------- Deathmatch

    public const float DeathmatchTime = 600f;
    const float DeathmatchRespawn = 2f, SpawnProtection = 1.5f;
    static readonly float TestModeTime = TestSeconds("-ds-mode-time");   // tests: how long a Deathmatch or a search lasts
    bool lastKill;   // the time is up with as many kills on both sides: the next one decides

    /// <summary>Deathmatch: how many kills a team needs.</summary>
    public int KillsToWin => RoundsToWin * 10;

    static float TestSeconds(string argument)
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, argument);
        return at >= 0 && at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float,
                                                                System.Globalization.CultureInfo.InvariantCulture, out float seconds) ? seconds : 0f;
    }

    void StartDeathmatch()
    {
        Round = 1;
        ClearForMode(TestModeTime > 0f ? TestModeTime : DeathmatchTime);
        places.Clear();
        foreach (var p in RandomGround(110, 4f))
            if (Reachable(p)) places.Add(p);
        ForgetStarts();
        var terroristSpawns = Shuffled(Map.TerroristSpawns);
        var swatSpawns = Shuffled(Map.SwatSpawns);
        int t = 0, s = 0;
        foreach (var c in Combatants)
        {
            bool terrorist = c.Team == Team.Terrorists;
            BackToLife(c, terrorist ? StartPlace(terroristSpawns, t++, Map.TerroristBuyZone) : StartPlace(swatSpawns, s++, Map.SwatBuyZone),
                       terrorist ? Map.TerroristSpawnYaw : Map.SwatSpawnYaw, false);
        }
        ShowMessage($"DEATHMATCH: FIRST TO {KillsToWin} KILLS", 4f);
        Debug.Log($"[Deathmatch] Started: first to {KillsToWin} kills, {places.Count} places to come back to life at");
    }

    // People keep their guns from one life to the next (with all the ammo); bots buy other ones.
    void BackToLife(Combatant c, Vector3 place, float yaw, bool keepGuns)
    {
        var bot = c.GetComponent<BotController>();
        c.ResetForRound(keepGuns && bot == null);
        c.FillGuns();
        c.Armor = 100;
        c.Helmet = true;
        c.Money = MaxMoney;
        c.ProtectedUntil = Time.time + SpawnProtection;
        c.SpawnCount++;
        c.GetComponent<ICombatantController>().Respawn(place, yaw);
        if (bot != null)
        {
            bot.BuyGear();
            bot.Roam();
        }
        if (c.IsPlayer) Spectated = null;
    }

    // Away from the enemies, out of their sight, and not on top of a friend.
    Vector3 PlaceToComeBack(Combatant c)
    {
        var spawns = c.Team == Team.Terrorists ? Map.TerroristSpawns : Map.SwatSpawns;
        Vector3 best = spawns[Random.Range(0, spawns.Count)];
        float bestScore = float.MinValue;
        for (int i = 0; i < 14 && places.Count > 0; i++)
        {
            Vector3 place = places[Random.Range(0, places.Count)];
            float nearest = 35f, score = Random.Range(0f, 6f);
            bool seen = false;
            foreach (var other in Combatants)
            {
                if (other == c || !other.IsAlive) continue;
                float away = Vector3.Distance(other.transform.position, place);
                if (away < 2.5f) score -= 60f;
                if (other.Team == c.Team) continue;
                nearest = Mathf.Min(nearest, away);
                seen = seen || (away < 70f && Ballistics.CanSee(other.EyePosition, place + Vector3.up * 1.5f));
            }
            score += nearest - (seen ? 40f : 0f);
            if (score <= bestScore) continue;
            bestScore = score;
            best = place;
        }
        return best;
    }

    void RunDeathmatch()
    {
        DecideFragsAgain();
        foreach (var c in Combatants)
        {
            if (c.IsAlive)
            {
                respawnAt.Remove(c);
                continue;
            }
            if (!respawnAt.TryGetValue(c, out float at)) respawnAt[c] = Time.time + DeathmatchRespawn;
            else if (Time.time >= at)
            {
                respawnAt.Remove(c);
                Vector3 place = PlaceToComeBack(c);
                BackToLife(c, place, OpenYaw(place), true);
            }
        }
        bool timeUp = Time.time >= StateEndsAt;
        if (TerroristWins >= KillsToWin || SwatWins >= KillsToWin || (timeUp && TerroristWins != SwatWins)) EndDeathmatch();
        else if (timeUp && !lastKill)
        {
            lastKill = true;
            ShowMessage("TIME IS UP: THE NEXT KILL WINS", 5f);
        }
    }

    // A kill of an enemy: a point for the team, and the killer's spare ammo is full again.
    void CountDeathmatchKill(Combatant killer)
    {
        if (State != MatchState.Live) return;
        if (killer.Team == Team.Terrorists) TerroristWins++;
        else SwatWins++;
        killer.FillSpareAmmo();
    }

    void EndDeathmatch()
    {
        State = MatchState.RoundEnd;
        StateEndsAt = Time.time + RoundEndDelay;
        BuyMenuOpen = false;
        LastWinner = TerroristWins > SwatWins ? Team.Terrorists : Team.Swat;
        Combatant best = null;
        foreach (var c in Combatants)
            if (best == null || c.Kills > best.Kills || (c.Kills == best.Kills && c.Deaths < best.Deaths)) best = c;
        Banner = LastWinner == Team.Terrorists ? "TERRORISTS WIN" : "SWAT WIN";
        if (best != null) Banner += $"\nMost kills: {best.DisplayName}, {best.Kills}";
        Debug.Log($"[Deathmatch] Over after {Time.time - matchStartedAt:0} s: T {TerroristWins} - {SwatWins} SWAT, most kills {best?.DisplayName} {best?.Kills}");
    }

    // ----------------------------------------------------------------- hide and seek

    public const float HideTime = 120f;
    const float HideTimeOfBots = 30f;   // when only bots hide: they do not need two minutes, and nobody likes to wait
    static readonly float TestHideTime = TestSeconds("-ds-hide-time");

    /// <summary>Hide and seek: the others are still hiding, the seeker waits.</summary>
    public bool Hiding { get; private set; }

    /// <summary>Hide and seek: who seeks now (all of SWAT): one as the round begins, and every fourth one found after that
    /// (<see cref="OnFound"/>). Looked up once a frame.</summary>
    public List<Combatant> Seekers
    {
        get
        {
            if (seekersFrame == Time.frameCount) return seekers;
            seekersFrame = Time.frameCount;
            seekers.Clear();
            if (Mode != GameMode.HideAndSeek) return seekers;
            foreach (var c in Combatants)
                if (c.Team == Team.Swat) seekers.Add(c);
            return seekers;
        }
    }
    readonly List<Combatant> seekers = new List<Combatant>();
    int seekersFrame = -1;

    /// <summary>The seeker, or one of them.</summary>
    public Combatant Seeker => Mode == GameMode.HideAndSeek ? Combatants.Find(c => c.Team == Team.Swat) : null;

    /// <summary>The seeker, while the others hide: sees nothing and cannot move.</summary>
    public bool SeekerWaits(Combatant c) => Hiding && c != null && c.Team == Team.Swat && Mode == GameMode.HideAndSeek && State == MatchState.Live;

    /// <summary>Hide and seek: those who hide are half as big (<see cref="Combatant.Size"/>). In a network game only while every
    /// player's game knows it: an older one would show them, and let them be shot, as big as ever.</summary>
    public bool SmallHiders => smallHiders && Mode == GameMode.HideAndSeek;
    bool smallHiders;
    static readonly bool NoSmallHiders = Asked("-ds-no-small-hiders");

    // Host, before a round: their size, and the places that hide someone of that size.
    void DecideHiderSize()
    {
        bool small = !NoSmallHiders && Net.EveryoneKnowsSmallHiders;
        if (small == smallHiders && hidingPlaces.Count > 0) return;
        smallHiders = small;
        if (Net.IsHost) Debug.Log($"[Hide] Those who hide are {(small ? "half as big" : "as big as everyone (someone's game is older than 1.22.14)")}");
        FindHidingPlaces();
    }

    Combatant firstFound, nextSeeker;

    /// <summary>A place where one is hard to see, and what there is to watch from it.</summary>
    public struct HidingPlace
    {
        public Vector3 Place, Look;
        public float Open;   // how far one can be seen from, about (metres; less is better)
    }

    float lowestGround;
    readonly List<HidingPlace> hidingPlaces = new List<HidingPlace>();
    public IReadOnlyList<HidingPlace> HidingPlaces => hidingPlaces;

    void StartHideAndSeek()
    {
        foreach (var c in Combatants)
        {
            c.Kills = c.Deaths = 0;
            c.Money = 0;   // their points
        }
        StartHideRound();
    }

    // Corners, gaps and nooks: the places on the ground with the least to see around them.
    void FindHidingPlaces()
    {
        hidingPlaces.Clear();
        float size = SmallHiders ? Combatant.HiderSize : 1f;
        var spots = new List<HidingPlace>();
        lowestGround = Map.TerroristSpawns[0].y;
        foreach (var p in RandomGround(450, 1.2f))
        {
            lowestGround = Mathf.Min(lowestGround, p.y);
            float sum = 0f, farthest = -1f;
            int walls = 0;
            Vector3 look = Vector3.forward;
            for (int i = 0; i < 16; i++)
            {
                Vector3 way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                float far = Physics.Raycast(p + Vector3.up * (0.6f * size), way, out var wall, 16f, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore) ? wall.distance : 16f;
                sum += far;
                if (far < 1.3f) walls++;
                if (far <= farthest) continue;
                farthest = far;
                look = way;
            }
            spots.Add(new HidingPlace { Place = p, Look = p + look * 8f, Open = sum / 16f - 0.35f * walls });
        }
        spots.Sort((a, b) => a.Open.CompareTo(b.Open));
        foreach (var spot in spots)
        {
            if (hidingPlaces.Count >= 60) break;
            if (!hidingPlaces.Exists(other => (other.Place - spot.Place).sqrMagnitude < 9f) && Reachable(spot.Place)) hidingPlaces.Add(spot);
        }
    }

    /// <summary>A hiding place for a bot: one of the good ones, not near <paramref name="from"/> nor where another bot
    /// hides. With <paramref name="outOfSight"/> none that the seeker sees from there.</summary>
    public HidingPlace? PickHidingPlace(BotController bot, Vector3 from, float atLeast, bool outOfSight = false)
    {
        HidingPlace? best = null;
        float bestScore = float.MaxValue, chest = 0.8f * (SmallHiders ? Combatant.HiderSize : 1f);
        for (int i = 0; i < 16 && hidingPlaces.Count > 0; i++)
        {
            var spot = hidingPlaces[Random.Range(0, hidingPlaces.Count)];
            if ((spot.Place - from).sqrMagnitude < atLeast * atLeast) continue;
            if (Taken(spot.Place, bot)) continue;
            if (outOfSight && Ballistics.CanSee(from + Vector3.up * 1.6f, spot.Place + Vector3.up * chest)) continue;
            float score = spot.Open + Random.Range(0f, 3f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = spot;
        }
        return best;
    }

    // Another bot hides there, or is on its way.
    bool Taken(Vector3 place, BotController except)
    {
        foreach (var bot in bots)
            if (bot != except && bot.Self.IsAlive && bot.Self.Team == Team.Terrorists && (bot.HidesAt - place).sqrMagnitude < 9f) return true;
        return false;
    }

    readonly List<(float Cost, HidingPlace Spot)> escapes = new List<(float, HidingPlace)>();

    /// <summary>Where a bot runs that saw these seekers: to a hiding place out of their sight, by a way that is soon out of it
    /// too and does not lead past them (when every way does, the best of those). Null: there is nowhere to go.</summary>
    public HidingPlace? PickEscape(BotController bot, List<Combatant> from)
    {
        walk ??= new NavMeshPath();
        Vector3 me = bot.transform.position, chest = Vector3.up * (0.8f * bot.Self.Size);
        escapes.Clear();
        foreach (var spot in hidingPlaces)
        {
            Vector3 way = spot.Place - me;
            float far = way.magnitude;
            if (far < 5f || Taken(spot.Place, bot)) continue;
            float nearest = 45f, ahead = -1f;
            bool seen = false;
            foreach (var seeker in from)
            {
                Vector3 them = seeker.transform.position;
                nearest = Mathf.Min(nearest, Vector3.Distance(spot.Place, them));
                ahead = Mathf.Max(ahead, Vector3.Dot(way / far, (them - me).normalized));
                seen = seen || Ballistics.CanSee(seeker.EyePosition, spot.Place + chest);
            }
            // Near, well hidden, far from them and not behind them; and it does not change its mind for nothing.
            float cost = 0.3f * far + 0.6f * spot.Open - 0.4f * nearest + 12f * ahead + (nearest < 12f ? 15f : 0f) + (seen ? 20f : 0f)
                         + (spot.Place == bot.HidesAt ? -6f : Random.Range(0f, 5f));
            escapes.Add((cost, spot));
        }
        // The most likely ones are looked at closely: the whole way there.
        escapes.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        HidingPlace? best = null;
        float least = float.MaxValue;
        for (int i = 0; i < escapes.Count && i < 5; i++)
        {
            var (cost, spot) = escapes[i];
            if (!NavMesh.CalculatePath(me, spot.Place, NavMesh.AllAreas, walk) || walk.status != NavMeshPathStatus.PathComplete) continue;
            cost += Risk(walk.corners, from, chest);
            if (cost >= least) continue;
            least = cost;
            best = spot;
        }
        return best;
    }

    // The first 30 metres of a way: how much of it they see from where they are, and whether one of them could be there first.
    static float Risk(Vector3[] corners, List<Combatant> from, Vector3 chest)
    {
        const float Step = 2f, Far = 30f;
        float along = 0f, next = Step, seen = 0f, late = 0f;
        for (int i = 1; i < corners.Length && next <= Far; i++)
        {
            Vector3 way = corners[i] - corners[i - 1];
            float length = way.magnitude;
            for (; next <= along + length && next <= Far; next += Step)
            {
                Vector3 at = corners[i - 1] + way * ((next - along) / length);
                bool visible = false;
                foreach (var seeker in from)
                {
                    visible = visible || Ballistics.CanSee(seeker.EyePosition, at + chest);
                    late = Mathf.Max(late, next + 2f - Vector3.Distance(at, seeker.transform.position));
                }
                if (visible) seen += Step;
            }
            along += length;
        }
        return seen + 3f * late;
    }

    // Tests: -ds-seeker me, bot, guest or a name.
    static readonly string TestSeeker = TestWord("-ds-seeker");
    static string TestWord(string argument)
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, argument);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

    Combatant PickSeeker()
    {
        if (TestSeeker != null)
        {
            var asked = Combatants.Find(c => TestSeeker == "me" ? c.IsPlayer : TestSeeker == "bot" ? !c.IsHuman
                                                  : TestSeeker == "guest" ? c.IsHuman && !c.IsPlayer : c.DisplayName == TestSeeker);
            if (asked != null) return asked;
        }
        if (nextSeeker != null && Combatants.Contains(nextSeeker)) return nextSeeker;
        return Combatants[Random.Range(0, Combatants.Count)];
    }

    void StartHideRound()
    {
        Round++;
        LetCome(BeforeRound, 5 * Few);
        DecideHiderSize();
        var seeker = PickSeeker();
        nextSeeker = firstFound = null;
        foundInRound = 0;
        bool people = Combatants.Exists(c => c.IsHuman && c != seeker);
        Hiding = true;
        ClearForMode(TestHideTime > 0f ? TestHideTime : people ? HideTime : HideTimeOfBots);
        FreeCam.TurnOff(this);

        ForgetStarts();
        var spawns = Shuffled(Map.TerroristSpawns);
        int hiders = 0;
        foreach (var c in Combatants)
        {
            if (c == seeker)
            {
                PutInRound(c, true, Map.SwatSpawns[Random.Range(0, Map.SwatSpawns.Count)]);
                continue;
            }
            PutInRound(c, false, StartPlace(spawns, hiders++, Map.TerroristBuyZone));
        }
        foreach (var bot in bots)
        {
            if (bot.Self == seeker) bot.StartSeeking();
            else bot.StartHiding(seeker.transform.position);
        }
        Debug.Log($"[Hide] Round {Round}: {seeker.DisplayName} seeks, {hiders} hide ({hidingPlaces.Count} hiding places known), {StateEndsAt - Time.time:0} s to hide");
    }

    // On that side, at that place, with what one has there: a seeker the pistol, the others only the knife.
    void PutInRound(Combatant c, bool seeks, Vector3 place)
    {
        ChangeTeam(c, seeks ? Team.Swat : Team.Terrorists);
        c.Ready = false;
        c.ResetForHiding(seeks);
        c.SpawnCount++;
        c.GetComponent<ICombatantController>().Respawn(place, seeks ? Map.SwatSpawnYaw : Map.TerroristSpawnYaw);
    }

    readonly List<Vector3> startsTaken = new List<Vector3>();   // as a round (or a Deathmatch) begins: where the others are put ...
    readonly HashSet<(int, int, int)> metresTaken = new HashSet<(int, int, int)>();   // ... and which square metres that takes

    void ForgetStarts()
    {
        startsTaken.Clear();
        metresTaken.Clear();
    }

    static (int, int, int) Metre(Vector3 place) => (Mathf.FloorToInt(place.x), Mathf.FloorToInt(place.y / 2f), Mathf.FloorToInt(place.z));

    const int NearTheStart = 120;   // so many of a side begin within 3.5 m of its places; there is no room for more

    // Where the index-th player of a side begins: at one of the map's ten places, and when there are more of them than that,
    // beside one, where the others leave the most room (and where one can still buy). With hundreds of them the later ones
    // stand farther and farther away, each on a square metre of their own as long as one is found.
    Vector3 StartPlace(List<Vector3> spawns, int index, Bounds zone)
    {
        Vector3 best = spawns[index % spawns.Count];
        float mostRoom = -1f;
        bool far = index >= NearTheStart;
        float reach = far ? 3.5f * Mathf.Sqrt(index / (float)NearTheStart) : 3.5f;
        for (int i = 0; i < 14 && index >= spawns.Count; i++)
        {
            Vector3 from = spawns[Random.Range(0, spawns.Count)];
            Vector2 off = Random.insideUnitCircle * reach;
            if (!NavMesh.SamplePosition(from + new Vector3(off.x, 0f, off.y), out var ground, 0.6f, NavMesh.AllAreas)
                || !far && !zone.Contains(ground.position + Vector3.up * 0.5f)
                || !Ballistics.HasLineOfSight(from + Vector3.up, ground.position + Vector3.up)) continue;
            if (far)
            {
                best = ground.position;
                if (metresTaken.Contains(Metre(best))) continue;
                break;
            }
            float room = float.MaxValue;
            foreach (var taken in startsTaken) room = Mathf.Min(room, (taken - ground.position).sqrMagnitude);
            if (room <= mostRoom) continue;
            mostRoom = room;
            best = ground.position;
        }
        startsTaken.Add(best);
        metresTaken.Add(Metre(best));
        return best;
    }

    // To the other side for a round, in its clothes.
    void ChangeTeam(Combatant c, Team team)
    {
        if (c.Team == team) return;
        var remote = c.GetComponent<RemotePlayerController>();
        string character = c.IsPlayer ? testCharacter != null && IsOfflineMatch ? testCharacter : CharacterSkins.Equipped(team)
                         : remote != null ? remote.Peer.CharacterSkinFor(team)
                         : Net.IsHost ? CharacterSkins.DefaultId : CharacterSkins.Equipped(team);
        c.ChangeTeam(team, character);
    }

    /// <summary>E while hiding: this player is hidden. When everyone is, the search begins.</summary>
    public void SayReady()
    {
        if (!Hiding || Player == null || !Player.Self.IsAlive || Player.Self.Ready || Player.Self.Team != Team.Terrorists) return;
        Player.Self.Ready = true;
        SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.5f, 1.2f, false);
        if (IsClient) Net.SendAction(NetAction.Ready, 0);
    }

    /// <summary>How long the search may take: longer with more of them to find.</summary>
    static float SeekTime(int hiders) => TestModeTime > 0f ? TestModeTime : Mathf.Clamp(90f + 30f * hiders, 120f, 300f);

    void RunHideAndSeek()
    {
        if (Seeker == null && respawnAt.Count == 0)
        {
            // They left, and no bot plays for them: the round starts again with someone else.
            if (Combatants.Count < 2) return;
            Round--;
            StartHideRound();
            return;
        }
        if (Hiding)
        {
            PutBackTheFallen();
            // Everyone is hidden: five seconds more.
            if (StateEndsAt - Time.time > 5f && Combatants.TrueForAll(c => c.Team == Team.Swat || !c.IsAlive || c.Ready))
            {
                StateEndsAt = Time.time + 5f;
                ShowMessage("EVERYONE IS READY", 3f);
            }
            if (Time.time < StateEndsAt) return;
            Hiding = false;
            StateEndsAt = Time.time + SeekTime(AliveCount(Team.Terrorists));
            ShowMessage($"THE SEARCH BEGINS: {Seeker.DisplayName} SEEKS", 3f);
            SoundFX.Play(SoundFX.RoundStart, Vector3.zero, 0.4f, 1f, false);
            Debug.Log($"[Hide] The search begins: {AliveCount(Team.Terrorists)} to find in {StateEndsAt - Time.time:0} s");
            return;
        }
        PutBackTheFallen();
        LetFoundOnesSeek();
        foreach (var c in Combatants)
            if (c.Team == Team.Swat && c.Secondary != null) c.FillSpareAmmo();   // looking in every corner takes many bullets
        if (AliveCount(Team.Terrorists) == 0) EndHideRound(true);
        else if (Time.time >= StateEndsAt) EndHideRound(false);
    }

    // The small ones fit through gaps nobody did before: whoever finds a way out of the map and falls is back at the spawn.
    void PutBackTheFallen()
    {
        foreach (var c in Combatants)
        {
            if (!c.IsAlive || c.transform.position.y > lowestGround - 6f || c.GetComponent<BotController>() != null) continue;
            Debug.Log($"[Hide] {c.DisplayName} fell out of the map at {c.transform.position}: back at the spawn");
            bool seeks = c.Team == Team.Swat;
            var spawns = seeks ? Map.SwatSpawns : Map.TerroristSpawns;
            c.SpawnCount++;
            c.GetComponent<ICombatantController>().Respawn(spawns[Random.Range(0, spawns.Count)], seeks ? Map.SwatSpawnYaw : Map.TerroristSpawnYaw);
        }
    }

    /// <summary>Of those found in a round every fourth one seeks too, until it ends (since 1.22.17) ...</summary>
    public const int SeeksTooEvery = 4;
    const float SeeksTooAfter = 2.5f;   // ... seconds after they were found
    int foundInRound;
    float lastAlive = -99f;

    /// <summary>Hide and seek: this player was found a moment ago and may be back any time, to seek too. Until that is known
    /// they are not shown where the others hide.</summary>
    public bool JustFound => Mode == GameMode.HideAndSeek && Player != null && !Player.Self.IsAlive && Time.time - lastAlive < SeeksTooAfter + 0.5f;

    // Someone was hit: out until the next round; every fourth of them is back in a moment and seeks too.
    void OnFound(Combatant found)
    {
        if (firstFound == null) firstFound = found;
        foundInRound++;
        int left = AliveCount(Team.Terrorists);
        bool seeksToo = left > 0 && foundInRound % SeeksTooEvery == 0;
        if (seeksToo) respawnAt[found] = Time.time + SeeksTooAfter;
        if (left > 0) ShowMessage(seeksToo ? $"{found.DisplayName} IS FOUND AND SEEKS TOO: {left} LEFT" : $"{found.DisplayName} IS FOUND: {left} LEFT", seeksToo ? 3.5f : 2.5f);
        Debug.Log($"[Hide] {found.DisplayName} is found{(seeksToo ? " and seeks too" : "")}, {left} left, {StateEndsAt - Time.time:0} s to go");
    }

    // They come back where the seeker began, as big as a seeker is: where they hid there may be no room for that.
    void LetFoundOnesSeek()
    {
        if (respawnAt.Count == 0) return;
        foreach (var c in Combatants)
        {
            if (!respawnAt.TryGetValue(c, out float at) || Time.time < at) continue;
            respawnAt.Remove(c);
            PutInRound(c, true, Map.SwatSpawns[Random.Range(0, Map.SwatSpawns.Count)]);
            if (c.TryGetComponent<BotController>(out var bot)) bot.StartSeeking();
            if (c.IsPlayer) Spectated = null;
            Debug.Log($"[Hide] {c.DisplayName} seeks too: {AliveCount(Team.Swat)} seek now, {AliveCount(Team.Terrorists)} hide");
        }
    }

    void EndHideRound(bool foundAll)
    {
        State = MatchState.RoundEnd;
        StateEndsAt = Time.time + RoundEndDelay;
        Message = null;
        var seeking = Combatants.FindAll(c => c.Team == Team.Swat);
        if (foundAll)
        {
            SwatWins++;
            foreach (var c in seeking) c.Money++;   // whoever seeks at the end
            LastWinner = Team.Swat;
            Banner = seeking.Count == 1 ? $"EVERYONE IS FOUND: {seeking[0].DisplayName} GETS A POINT" : "EVERYONE IS FOUND: THE SEEKERS GET A POINT";
        }
        else
        {
            TerroristWins++;
            foreach (var c in Combatants)
                if (c.IsAlive && c.Team == Team.Terrorists) c.Money++;
            LastWinner = Team.Terrorists;
            Banner = "TIME IS UP: THE HIDERS GET A POINT";
        }
        nextSeeker = firstFound != null && Combatants.Contains(firstFound) ? firstFound : null;
        if (nextSeeker == null)
        {
            // Nobody was found: someone else has a go.
            var others = Combatants.FindAll(c => c.Team != Team.Swat);
            if (others.Count > 0) nextSeeker = others[Random.Range(0, others.Count)];
        }
        if (!MatchDecided && nextSeeker != null) Banner += $"\nNext seeker: {nextSeeker.DisplayName}";
        Debug.Log($"[Hide] Round {Round}: {(foundAll ? "everyone found" : $"{AliveCount(Team.Terrorists)} not found")} (hiders {TerroristWins} - {SwatWins} seekers), next seeker {nextSeeker?.DisplayName}");
    }
}

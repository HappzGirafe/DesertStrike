using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Checks of the rules that a match alone hardly shows, started with -ds-test &lt;name&gt; (never in a player's game):
/// each writes what it finds to the log (and takes pictures, with -ds-capture). "wallbang": every gun through the doors on
/// Dune and the corners of its crates. "grenades": the shop, the throw and what each of them does; "frag": whom the plain one
/// hurts, and how much; "aim": how well bots throw each kind; "throws": where throws from all over the map end up.
/// "mode": Deathmatch or hide and seek (-ds-mode) as this player has it, on the host's computer or a guest's. "walk": where on the map (-ds-map) a
/// person can get to, where they would be stuck, and with -ds-closed-site every way onto the closed side. "stickers": that turned ones are kept and shown as they were put. "small":
/// how big whoever hides in hide and seek is, for the seeker's shots or in a narrow gap (whichever this player is).
/// </summary>
public static partial class SelfTests
{
    static string running;
    static float nextAt;
    static int step;

    /// <summary>The test asked for on the command line, or null.</summary>
    public static readonly string Wanted = Argument("-ds-test");

    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static void Log(string text) => Debug.Log("[SelfTest] " + text);

    /// <summary>Called every frame while a test is wanted.</summary>
    public static void Update(GameManager gm)
    {
        if (Wanted == null || gm.State != MatchState.Live || gm.Warmup) return;
        if (running == null && Wanted == "net-grenades" && (gm.Player == null || !gm.Player.Self.IsAlive || gm.BuyTimeLeft < 6f)) return;
        if (running == null)
        {
            running = Wanted;
            step = 0;
            nextAt = Time.time + 1f;
            Log($"start: {running}");
        }
        if (Time.time < nextAt) return;
        switch (running)
        {
            case "wallbang": Wallbang(gm); break;
            case "grenades":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestGrenades(gm));
                break;
            case "frag":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestFrag(gm));
                break;
            case "aim":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestAim(gm));
                break;
            case "smoke":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestSmoke(gm));
                break;
            case "leaves":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestLeaves(gm));
                break;
            case "knives":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestKnives(gm));
                break;
            case "windows":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestWindows(gm));
                break;
            case "net-grenades":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestNetGrenades(gm));
                break;
            case "walk":
                Walk(gm);
                Finish();
                break;
            case "small":
                nextAt = float.MaxValue;
                gm.StartCoroutine(gm.Net.Role != NetSession.Mode.Off ? TestSizes(gm) : gm.Player.Self.Team == Team.Swat ? TestShotsAtSmall(gm) : TestBeingSmall(gm));
                break;
            case "stickers":
                Stickers(gm);
                Finish();
                break;
            case "throws":
                nextAt = float.MaxValue;
                gm.StartCoroutine(TestThrows(gm));
                break;
            case "mode":
                nextAt = float.MaxValue;
                gm.StartCoroutine(gm.Mode == GameMode.HideAndSeek ? TestHideAndSeek(gm) : TestDeathmatch(gm));
                break;
            default:
                nextAt = float.MaxValue;
                if (MoreTests(gm) is IEnumerator test) gm.StartCoroutine(test);   // SelfTests.Modes.cs
                break;
        }
    }

    static void Finish()
    {
        Log($"done: {running}");
        nextAt = float.MaxValue;
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-quit-done") > 0) Application.Quit();   // long ones need no fixed time
    }

    // ----------------------------------------------------------------- the modes

    static string Guns(Combatant c) =>
        $"{c.Primary?.Data.Name ?? "no gun"} {c.Primary?.Mag}/{c.Primary?.Reserve}, {c.Secondary?.Data.Name ?? "no pistol"} {c.Secondary?.Mag}/{c.Secondary?.Reserve}, {c.Current?.Data.Name} in hand";

    // Buys a gun, and tells what it has in every life.
    static IEnumerator TestDeathmatch(GameManager gm)
    {
        var me = gm.Player.Self;
        gm.BuyWeapon(me.Team == Team.Terrorists ? WeaponData.Ak47 : WeaponData.M4a1);
        yield return new WaitForSeconds(1f);
        me.TryFire(gm.Player.transform.forward, 0f);
        int life = -1;
        bool alive = false;
        while (gm.State == MatchState.Live)
        {
            if (life != me.SpawnCount || alive != me.IsAlive)
            {
                yield return new WaitForSeconds(0.4f);
                life = me.SpawnCount;
                alive = me.IsAlive;
                Log($"{(alive ? "alive" : "dead")} at {me.transform.position:0}: {Guns(me)}, {me.Health} HP, {me.Armor} armor, ${me.Money}, shop {gm.CanShop(me)}, {me.Kills}:{me.Deaths}, T {gm.TerroristWins} - {gm.SwatWins} SWAT");
            }
            yield return null;
        }
        Log($"over: {gm.Banner?.Replace('\n', '|')}");
        Finish();
    }

    // Says "ready" when hiding; when seeking it goes from one to the next (wherever they are) and shoots each once.
    static IEnumerator TestHideAndSeek(GameManager gm)
    {
        while (gm.State != MatchState.MatchOver && gm.State != MatchState.Menu)
        {
            int round = gm.Round;
            var me = gm.Player.Self;
            yield return new WaitForSeconds(1f);
            Log($"round {round}: I am {me.Team}, {gm.Seeker?.DisplayName} seeks, hiding {gm.Hiding}, I wait {gm.SeekerWaits(me)}, {Guns(me)}, shop {gm.CanShop(me)}, points {me.Money}");
            if (gm.SeekerWaits(me))
            {
                bool fired = me.TryFire(gm.Player.transform.forward, 0f);
                Log($"a shot while waiting: {(fired ? "fired here" : "refused")}");
            }
            else gm.SayReady();
            while (gm.Hiding && gm.State == MatchState.Live) yield return null;
            Log($"the search: {gm.AliveCount(Team.Terrorists)} hidden, {gm.StateEndsAt - Time.time:0} s");
            if (me.Team == Team.Swat)
                foreach (var c in new List<Combatant>(gm.Combatants))
                {
                    if (c == null || c == me || !c.IsAlive || c.Team != Team.Terrorists || gm.State != MatchState.Live) continue;
                    for (int i = 0; i < 40; i++)
                    {
                        Vector2 off = UnityEngine.Random.insideUnitCircle.normalized * 3f;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(c.transform.position + new Vector3(off.x, 0f, off.y), out var ground, 1f, UnityEngine.AI.NavMesh.AllAreas)
                            || !Ballistics.HasLineOfSight(ground.position + Vector3.up * 1.6f, c.ChestPosition)) continue;
                        Vector3 way = c.transform.position - ground.position;
                        gm.Player.Respawn(ground.position, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
                        break;
                    }
                    yield return new WaitForSeconds(0.5f);
                    int health = c.Health;
                    me.TryFire((c.ChestPosition - me.EyePosition).normalized, 0f);
                    yield return new WaitForSeconds(0.5f);
                    Log($"one shot at {c.DisplayName} ({health} HP): {(c.IsAlive ? "NOT FOUND" : "found")}, {gm.AliveCount(Team.Terrorists)} hidden, found by me {me.Kills}");
                }
            while (gm.State == MatchState.Live && gm.Round == round) yield return null;
            Log($"round {round} is over: {gm.Banner?.Replace('\n', '|')}  points: {string.Join(", ", gm.Combatants.ConvertAll(c => $"{c.DisplayName} {c.Money}"))}");
            while (gm.Round == round && gm.State != MatchState.MatchOver && gm.State != MatchState.Menu) yield return null;
        }
        Finish();
    }

    // ----------------------------------------------------------------- the small ones of hide and seek

    // The seeker with two of them in front, one crouched: how high and wide one can be hit, and shots over and into the first.
    // In a LAN or online game: how big everyone is in this copy of it, now and then; each tests its own player and the others.
    static IEnumerator TestSizes(GameManager gm)
    {
        while (true)
        {
            var text = new System.Text.StringBuilder();
            foreach (var c in gm.Combatants)
            {
                if (!c.IsAlive) continue;
                float up = 0f;
                Vector3 feet = c.transform.position;
                Physics.SyncTransforms();
                for (float at = 0.02f; at < 2.2f; at += 0.02f)
                    foreach (var hit in Physics.RaycastAll(feet + Vector3.up * at - c.transform.right * 0.8f, c.transform.right, 1.6f, 1 << Ballistics.CharacterLayer))
                        if (hit.collider.GetComponentInParent<Combatant>() == c) up = at;
                text.Append($" | {c.DisplayName}{(c.IsPlayer ? " (me)" : "")} {(c.Team == Team.Swat ? "seeks" : "hides")} size {c.Size}, {c.Height:0.00} m, hit up to {up:0.00}, eye {c.EyePosition.y - feet.y:0.00}");
            }
            Log($"sizes, round {gm.Round}{(gm.Hiding ? " (hiding)" : "")}{text}");
            yield return new WaitForSeconds(6f);
        }
    }

    static IEnumerator TestShotsAtSmall(GameManager gm)
    {
        while (gm.Hiding) yield return null;
        var me = gm.Player.Self;
        var hiders = FreezeBots(gm);
        Vector3 start = gm.Map.TerroristSpawns[0], way = OpenWay(start, out _), aside = Vector3.Cross(Vector3.up, way);
        float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        gm.Player.Respawn(start, yaw);
        for (int i = 0; i < hiders.Count; i++)
        {
            Vector3 place = i < 2 ? OnGround(start + way * 3f + aside * (i == 0 ? -0.6f : 0.6f)) : OnGround(start - way * (4f + i));
            hiders[i].transform.SetPositionAndRotation(place, Quaternion.Euler(0f, yaw + 180f, 0f));
        }
        var (standing, crouched) = (hiders[0], hiders[1]);
        crouched.Height = Combatant.CrouchHeight * crouched.Size;
        yield return new WaitForSeconds(4f);
        Picture("small_ones");
        Physics.SyncTransforms();
        foreach (var c in new[] { standing, crouched })
        {
            float high = 0f, wide = 0f;
            Vector3 feet = c.transform.position;
            bool Hit(float up, float side) => Physics.Raycast(feet - way * 1.5f + Vector3.up * up + aside * side, way, out var hit, 3f, 1 << Ballistics.CharacterLayer) && hit.collider.GetComponentInParent<Combatant>() == c;
            for (float up = 0.01f; up < 2.2f; up += 0.01f) if (Hit(up, 0f)) high = up;
            for (float side = 0f; side < 0.6f; side += 0.01f) if (Hit(c.Height / 2f, side)) wide = side;
            Log($"{(c == standing ? "standing" : "crouched")}: size {c.Size}, {c.Height:0.00} m tall, hit up to {high:0.00} m and {wide:0.00} m to a side; eye {c.EyePosition.y - feet.y:0.00}, head {c.HeadPosition.y - feet.y:0.00}, chest {c.ChestPosition.y - feet.y:0.00}");
        }
        foreach (float up in new[] { 1f, 0.94f, 0.86f, 0.5f })
        {
            if (!standing.IsAlive) break;
            Vector3 eye = me.EyePosition, to = standing.transform.position + Vector3.up * up - eye;
            int before = standing.Health;
            Ballistics.Fire(me, eye, to.normalized, me.Current.Data, eye);
            yield return null;
            Log($"a shot at {up:0.00} m: {(standing.IsAlive ? standing.Health == before ? "missed" : "HURT BUT NOT FOUND" : "found")}");
        }
        yield return new WaitForSeconds(1.5f);
        Picture("small_found");
        yield return new WaitForSeconds(1f);
        Finish();
    }

    // One of them: how big, through a gap of half a metre, and under a roof 70 cm up (crouched, and it stays so there).
    static IEnumerator TestBeingSmall(GameManager gm)
    {
        var me = gm.Player.Self;
        FreezeBots(gm);
        Vector3 start = gm.Map.TerroristSpawns[0], way = OpenWay(start, out _), aside = Vector3.Cross(Vector3.up, way);
        float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        var body = gm.Player.GetComponent<CharacterController>();
        var hold = GameInput.Fake = new GameInput.Pretend();
        gm.Player.Respawn(start, yaw);
        yield return new WaitForSeconds(0.5f);
        Log($"size {me.Size}: {body.height:0.00} m tall, {body.radius:0.000} m to a side, eyes {me.EyePosition.y - me.transform.position.y:0.00}, height sent {me.Height:0.00}; standing {me.transform.position.y - start.y:0.00} m over the ground's {start.y:0.00}");
        float top = 0f;
        hold.Jump = true;
        yield return null;
        hold.Jump = false;
        for (float until = Time.time + 1f; Time.time < until; top = Mathf.Max(top, me.transform.position.y - start.y)) yield return null;
        Log($"jumps {top:0.00} m high");

        GameObject Box(Vector3 middle, Vector3 size)
        {
            var box = Effects.Shape(PrimitiveType.Cube, null, middle, size, Color.gray, collider: true, euler: new Vector3(0f, yaw, 0f));
            box.layer = 0;
            return box;
        }
        float Far() => Vector3.Dot(me.transform.position - start, way);
        var left = Box(start + way * 2.5f - aside * 1.25f + Vector3.up, new Vector3(2f, 2f, 0.6f));
        var right = Box(start + way * 2.5f + aside * 1.25f + Vector3.up, new Vector3(2f, 2f, 0.6f));
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.2f);
        Picture("gap");
        hold.Move = Vector2.up;
        yield return new WaitForSeconds(1.2f);
        hold.Move = Vector2.zero;
        Log($"a gap of 0.50 m, 2.5 m ahead: got {Far():0.0} m far");
        UnityEngine.Object.Destroy(left);
        UnityEngine.Object.Destroy(right);

        gm.Player.Respawn(start, yaw);
        var roof = Box(start + way * 3.5f + Vector3.up * 1.2f, new Vector3(4f, 1f, 3f));   // from 2 to 5 m ahead, its underside 0.7 m up
        Physics.SyncTransforms();
        yield return new WaitForSeconds(0.2f);
        hold.Move = Vector2.up;
        yield return new WaitForSeconds(1f);
        Log($"upright towards a roof 0.70 m up, 2 m ahead: got {Far():0.0} m far");
        hold.Crouch = true;
        for (float until = Time.time + 3f; Time.time < until && Far() < 3.5f;) yield return null;
        hold.Move = Vector2.zero;
        hold.Crouch = false;
        yield return new WaitForSeconds(1f);
        Picture("under");
        Log($"crouched: got {Far():0.0} m far; the key let go under it: {me.Height:0.00} m tall, {me.transform.position.y - start.y:0.00} m over the ground");
        hold.Move = Vector2.up;
        for (float until = Time.time + 4f; Time.time < until && Far() < 6f;) yield return null;
        hold.Move = Vector2.zero;
        yield return new WaitForSeconds(0.5f);
        Log($"out of it again at {Far():0.0} m: {me.Height:0.00} m tall");
        UnityEngine.Object.Destroy(roof);

        // Out of the map: back at the spawn.
        gm.Player.transform.position += Vector3.down * 30f;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(1f);
        Log($"30 m under the map, a second later: {me.transform.position:0.0}, alive {me.IsAlive}");
        GameInput.Fake = null;
        Finish();
    }

    // ----------------------------------------------------------------- stickers

    // Every turn in every place comes back from the saved text as it went in, and on every gun's model a letter is turned by
    // that much (measured on the sticker's mesh, on its left side, on top and on the right).
    static void Stickers(GameManager gm)
    {
        int wrong = 0, tried = 0, moved = 0;
        float worst = 0f;
        for (int slot = 0; slot < WeaponStickers.Slots; slot++)
            foreach (var normal in new[] { Vector3.zero, Vector3.left, Vector3.right, Vector3.up, Vector3.down, new Vector3(-0.6f, 0.75f, 0.28f).normalized, new Vector3(0.3f, -0.2f, 0.93f).normalized })
                foreach (float size in new[] { 0.5f, 1f, 1.35f, 2f })
                    for (float turn = 0f; turn < 360f; turn += WeaponStickers.TurnStep)
                    {
                        var put = new WeaponStickers.Placement { OnSurface = normal != Vector3.zero, Normal = normal, Anchor = new Vector3(0.1f, 0.7f, 0.35f), Size = size, Turn = turn };
                        string text = WeaponStickers.WithPlacement("ABCD", slot, put);
                        var back = WeaponStickers.AtPlacement(text, slot);
                        tried++;
                        float shown = back.Size > 0f ? back.Size : 1f;
                        bool same = text.Length <= 49 && Mathf.Approximately(back.Turn, turn) && Mathf.Abs(shown - size) < 0.006f && back.OnSurface == put.OnSurface;
                        if (put.OnSurface)
                        {
                            worst = Mathf.Max(worst, Vector3.Angle(back.Normal, normal));
                            same &= (back.Anchor - put.Anchor).magnitude < 0.005f;
                        }
                        for (int other = 0; other < WeaponStickers.Slots; other++) same &= other == slot || WeaponStickers.AtPlacement(text, other).Turn == 0f && !WeaponStickers.AtPlacement(text, other).OnSurface;
                        if (!same) wrong++;
                        if (WeaponStickers.Clean(text) != text) moved++;
                    }
        Log($"{tried} texts read back: {wrong} wrong, the direction at most {worst:0.00} degrees off, {moved} written a little differently the second time");

        var holder = new GameObject("Stickers test").transform;
        holder.position = new Vector3(0f, -900f, 0f);
        foreach (var (weapon, skin) in StickerSpots.OwnModels())
        {
            var text = new System.Text.StringBuilder();
            float most = 0f;
            int none = 0, measured = 0;
            foreach (var normal in new[] { Vector3.zero, Vector3.left, Vector3.up, Vector3.right })
                for (float turn = 0f; turn < 360f; turn += 45f)
                {
                    var put = new WeaponStickers.Placement { OnSurface = normal != Vector3.zero, Normal = normal, Anchor = new Vector3(normal.x > 0f ? 1f : normal.x < 0f ? 0f : 0.5f, normal.y > 0f ? 1f : 0.6f, 0.45f), Size = 1f, Turn = turn };
                    if (put.OnSurface)
                    {
                        // Where a ray from that side meets the gun first.
                        var look = WeaponModels.Build(weapon, holder, false, out _, skin);
                        var box = new Bounds();
                        bool any = false;
                        foreach (var part in StickerSpots.PartsOf(look))
                            foreach (var point in part.Points) { if (any) box.Encapsulate(point); else box = new Bounds(point, Vector3.zero); any = true; }
                        Vector3 at = box.min + Vector3.Scale(box.size, new Vector3(0.5f, weapon.Slot == WeaponSlot.Primary ? 0.6f : 0.85f, 0.45f));
                        var ray = new Ray(look.TransformPoint(at + normal * 2f), look.TransformDirection(-normal));
                        bool met = StickerSpots.Pick(look, weapon, skin, ray, out var hit);
                        UnityEngine.Object.DestroyImmediate(look.gameObject);
                        if (!met) { none++; continue; }
                        hit.Turn = turn;
                        put = hit;
                    }
                    var gun = WeaponModels.Build(weapon, holder, false, out _, skin, WeaponStickers.WithPlacement("A", 0, put));
                    var filter = gun.Find("Sticker 1")?.GetComponent<MeshFilter>();
                    if (filter == null) none++;
                    else if (filter.sharedMesh.isReadable)
                    {
                        // Where the picture's top points on the gun, from its corners' places and uv (least squares, around the middle).
                        var points = filter.sharedMesh.vertices;
                        var uv = filter.sharedMesh.uv;
                        Vector3 centre = Vector3.zero;
                        Vector2 middle = Vector2.zero;
                        for (int i = 0; i < points.Length; i++) { centre += points[i] / points.Length; middle += uv[i] / points.Length; }
                        Vector3 pu = Vector3.zero, pv = Vector3.zero;
                        float uu = 0f, uw = 0f, ww = 0f;
                        for (int i = 0; i < points.Length; i++)
                        {
                            Vector2 d = uv[i] - middle;
                            pu += (points[i] - centre) * d.x; pv += (points[i] - centre) * d.y;
                            uu += d.x * d.x; uw += d.x * d.y; ww += d.y * d.y;
                        }
                        float det = uu * ww - uw * uw;
                        Vector3 top = (pv * uu - pu * uw) / det, across = (pu * ww - pv * uw) / det, faces = Vector3.Cross(across, top).normalized * -1f;
                        var (right, up) = StickerSurface.Axes(faces);
                        float angle = Mathf.Atan2(Vector3.Dot(top, right), Vector3.Dot(top, up)) * Mathf.Rad2Deg;
                        float off = Mathf.Abs(Mathf.DeltaAngle(angle, turn));
                        measured++;
                        if (off > 6f) text.Append($" {(normal == Vector3.zero ? "own" : normal.x < 0f ? "left" : normal.y > 0f ? "top" : "right")} {turn:0}: {angle:0} (looks to {faces:0.00}, put on {put.Normal:0.00})");
                        most = Mathf.Max(most, off);
                    }
                    UnityEngine.Object.DestroyImmediate(gun.gameObject);
                }
            Log($"{weapon.Name} / {WeaponSkins.ModelPath(weapon, skin ?? WeaponSkins.DefaultFor(weapon)) ?? "boxes"}: {measured} turned stickers measured, {none} not there, at most {most:0.0} degrees off{text}");
        }
        UnityEngine.Object.Destroy(holder.gameObject);
    }

    // ----------------------------------------------------------------- everywhere a person can walk

    // A player's 0.35 m, and some of the gap a CharacterController keeps; the small ones of hide and seek are half as big
    // (they fit through much narrower gaps, so the squares are smaller too).
    static float walker = 1f;
    static float Square => 0.2f * walker;
    static float FitRadius => 0.38f * walker;
    static float WalkerHeight => Combatant.CrouchHeight * walker;
    const float HighJump = 1.5f, SureJump = 1.05f;  // 1.09 m, and the step a player may make in the air; what always works
    const int WalkMask = ~(1 << Ballistics.CharacterLayer | Ballistics.ShapesMask);

    static bool Fits(float x, float y, float z) => !Physics.CheckCapsule(new Vector3(x, y + FitRadius, z), new Vector3(x, y + WalkerHeight - FitRadius, z), FitRadius, WalkMask, QueryTriggerInteraction.Ignore);

    /// <summary>Works out on squares of 20 cm, each with all its levels, where a person can get to from the player's place by
    /// walking, jumping and falling, and from where there is no sure way back: there they would be stuck. Draws walk.png (from
    /// above: grey what can be reached, brighter the higher; red where one is stuck).</summary>
    static void Walk(GameManager gm)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        FreezeBots(gm);
        Physics.SyncTransforms();
        walker = gm.Player.Self.Size;
        Bounds all = default;
        foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger || !c.enabled || (WalkMask & 1 << c.gameObject.layer) == 0) continue;
            if (all.size == Vector3.zero) all = c.bounds;
            else all.Encapsulate(c.bounds);
        }
        int nx = Mathf.CeilToInt(all.size.x / Square), nz = Mathf.CeilToInt(all.size.z / Square);
        float X(int cell) => all.min.x + (cell % nx + 0.5f) * Square;
        float Z(int cell) => all.min.z + (cell / nx + 0.5f) * Square;
        var first = new int[nx * nz + 1];
        var ys = new List<float>();
        var cells = new List<int>();
        for (int cell = 0; cell < nx * nz; cell++)
        {
            first[cell] = ys.Count;
            float x = X(cell), z = Z(cell), from = all.max.y + 1f;
            for (int level = 0; level < 16; level++)
            {
                if (!Physics.Raycast(new Vector3(x, from, z), Vector3.down, out var hit, from - all.min.y + 1f, WalkMask, QueryTriggerInteraction.Ignore)) break;
                for (float up = 0.02f; up < 1.7f; up += 0.08f)   // on this level, or on what stands so near that nobody fits beside it
                {
                    float y = hit.point.y + up;
                    if (!Fits(x, y, z)) continue;
                    bool known = false;
                    for (int k = first[cell]; k < ys.Count; k++) known |= Mathf.Abs(ys[k] - y) < 0.12f;
                    if (!known)
                    {
                        ys.Add(y);
                        cells.Add(cell);
                    }
                    break;
                }
                from = hit.point.y - 0.02f;
            }
        }
        first[nx * nz] = ys.Count;
        long found = watch.ElapsedMilliseconds;

        // Whether a body can move straight up or down there: also past what nobody can stand on.
        bool Free(float x, float z, float from, float to) => Mathf.Abs(to - from) < 0.3f ||
            !Physics.CapsuleCast(new Vector3(x, from + 0.35f * walker, z), new Vector3(x, from + WalkerHeight - 0.35f * walker, z), 0.3f * walker, to > from ? Vector3.up : Vector3.down, Mathf.Abs(to - from) - 0.1f, WalkMask, QueryTriggerInteraction.Ignore);

        // A step, a jump or a fall from one place to another in a square beside it.
        bool Move(int a, int b, float jump)
        {
            float rise = ys[b] - ys[a];
            if (rise > jump) return false;
            if (Mathf.Abs(rise) < 0.06f) return true;
            float high = Mathf.Max(ys[a], ys[b]) + 0.03f;
            if (rise > 0f) return Fits(X(cells[a]), high, Z(cells[a])) && Free(X(cells[a]), Z(cells[a]), ys[a], high);
            for (int k = first[cells[b]]; k < first[cells[b] + 1]; k++)
                if (ys[k] > ys[b] + 0.05f && ys[k] <= ys[a] + 0.1f) return false;   // they land on that one
            return Fits(X(cells[b]), high, Z(cells[b])) && Free(X(cells[b]), Z(cells[b]), high, ys[b]);
        }
        IEnumerable<int> Beside(int a)
        {
            int cx = cells[a] % nx, cz = cells[a] / nx;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0 || cx + dx < 0 || cx + dx >= nx || cz + dz < 0 || cz + dz >= nz) continue;
                    int cell = (cz + dz) * nx + cx + dx;
                    for (int k = first[cell]; k < first[cell + 1]; k++) yield return k;
                }
        }
        // Where they come down who leave a ledge: with a running jump over the gap, up to three metres away, or with a mere step
        // over its edge (that is all there is under a low ceiling).
        IEnumerable<int> Leaps(int a, float step)
        {
            bool ledge = false;
            int cx = cells[a] % nx, cz = cells[a] / nx;
            for (int d = 0; d < 8 && !ledge; d++)
            {
                int away = Mathf.RoundToInt(0.4f / Square);
                int sx = cx + Mathf.RoundToInt(Mathf.Cos(d * Mathf.PI / 4f)) * away, sz = cz + Mathf.RoundToInt(Mathf.Sin(d * Mathf.PI / 4f)) * away;
                if (sx < 0 || sx >= nx || sz < 0 || sz >= nz) continue;
                float high = float.MinValue;
                for (int k = first[sz * nx + sx]; k < first[sz * nx + sx + 1]; k++) if (ys[k] < ys[a] + 0.5f) high = Mathf.Max(high, ys[k]);
                ledge = high < ys[a] - 0.6f && high > float.MinValue;
            }
            if (!ledge) yield break;
            for (int d = 0; d < 16; d++)
            {
                float wx = Mathf.Cos(d * Mathf.PI / 8f), wz = Mathf.Sin(d * Mathf.PI / 8f);
                for (float far = Square; far <= 0.9f; far += Square)
                {
                    float x = X(cells[a]) + wx * far, z = Z(cells[a]) + wz * far, y = ys[a] + 0.03f;
                    int px = Mathf.FloorToInt((x - all.min.x) / Square), pz = Mathf.FloorToInt((z - all.min.z) / Square);
                    if (px < 0 || px >= nx || pz < 0 || pz >= nz || !Fits(x, y, z)) break;
                    int below = -1, cell = pz * nx + px;
                    for (int k = first[cell]; k < first[cell + 1]; k++) if (ys[k] < ys[a] - 0.3f && (below < 0 || ys[k] > ys[below])) below = k;
                    if (below < 0 || !Free(x, z, y, ys[below])) continue;
                    yield return below;
                    break;
                }
                for (float far = Square; far <= 3f; far += Square)   // every step of it: a small one is hardly wider than a wall and a bit
                {
                    float x = X(cells[a]) + wx * far, z = Z(cells[a]) + wz * far, t = far / 5f, y = ys[a] + 6.6f * t - 10f * t * t;
                    int px = Mathf.FloorToInt((x - all.min.x) / Square), pz = Mathf.FloorToInt((z - all.min.z) / Square);
                    if (px < 0 || px >= nx || pz < 0 || pz >= nz || !Fits(x, y + 0.02f, z)) break;
                    int best = -1, cell = pz * nx + px;
                    for (int k = first[cell]; k < first[cell + 1]; k++) if (ys[k] <= y + step && (best < 0 || ys[k] > ys[best])) best = k;
                    if (far > 0.35f && best >= 0 && Free(x, z, y, ys[best])) yield return best;
                }
            }
        }

        var me = gm.Player.transform.position;
        int start = 0;
        for (int k = 0; k < ys.Count; k++)
            if ((new Vector3(X(cells[k]), ys[k], Z(cells[k])) - me).sqrMagnitude < (new Vector3(X(cells[start]), ys[start], Z(cells[start])) - me).sqrMagnitude) start = k;
        var reached = new bool[ys.Count];
        var back = new bool[ys.Count];
        var came = new int[ys.Count];
        var queue = new Queue<int>();
        // The side a small match shuts (-ds-closed-site): every step or leap onto it from the open side, by those who have
        // not been there before (been). A roof in the middle of the open side is not a part of it: only what is big.
        bool[] shut = new bool[ys.Count], been = new bool[ys.Count];
        if (gm.Map.ClosedSite != null)
        {
            var seen = new bool[ys.Count];
            for (int k = 0; k < ys.Count; k++) shut[k] = gm.Map.InClosedSite(new Vector3(X(cells[k]), ys[k], Z(cells[k])));
            for (int k = 0; k < ys.Count; k++)
            {
                if (seen[k] || !shut[k]) continue;
                var part = new List<int>();
                seen[k] = true;
                queue.Enqueue(k);
                while (queue.Count > 0)
                {
                    int a = queue.Dequeue();
                    part.Add(a);
                    foreach (int b in Beside(a))
                        if (!seen[b] && shut[b] && Mathf.Abs(ys[a] - ys[b]) < 0.7f) { seen[b] = true; queue.Enqueue(b); }
                }
                if (part.Count * Square * Square < 25f) foreach (int a in part) shut[a] = false;
            }
        }
        var across = new List<(int From, int To)>();
        reached[start] = true;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int a = queue.Dequeue();
            foreach (int b in Beside(a))
            {
                bool onto = shut[b] && !been[a];
                if (reached[b] && !onto || !Move(a, b, HighJump)) continue;
                if (onto) across.Add((a, b));
                if (reached[b]) continue;
                reached[b] = true;
                been[b] = been[a] || shut[b];
                came[b] = a;
                queue.Enqueue(b);
            }
            foreach (int b in Leaps(a, 0.4f))
            {
                if (shut[b] && !been[a]) across.Add((a, b));
                if (reached[b]) continue;
                reached[b] = true;
                been[b] = been[a] || shut[b];
                came[b] = a;
                queue.Enqueue(b);
            }
        }
        void Back()
        {
            while (queue.Count > 0)
            {
                int b = queue.Dequeue();
                foreach (int a in Beside(b))
                    if (reached[a] && !back[a] && Move(a, b, SureJump)) { back[a] = true; queue.Enqueue(a); }
            }
        }
        back[start] = true;
        queue.Enqueue(start);
        Back();
        for (bool more = true; more;)   // a jump over a gap is a way back too
        {
            more = false;
            for (int a = 0; a < ys.Count; a++)
            {
                if (!reached[a] || back[a]) continue;
                foreach (int b in Leaps(a, 0f))
                    if (back[b]) { back[a] = more = true; queue.Enqueue(a); break; }
            }
            Back();
        }

        // The jumps that lead to a place, the last ones.
        string Way(int k)
        {
            var jumps = new List<string>();
            for (int at = k; at != start && jumps.Count < 7; at = came[at])
            {
                int from = came[at];
                float far = new Vector2(X(cells[at]) - X(cells[from]), Z(cells[at]) - Z(cells[from])).magnitude, rise = ys[at] - ys[from];
                if (rise > 0.3f || far > 0.35f)
                    jumps.Insert(0, $"{X(cells[from]):0.0},{ys[from]:0.0},{Z(cells[from]):0.0} > {X(cells[at]):0.0},{ys[at]:0.0},{Z(cells[at]):0.0}");
            }
            return string.Join(" | ", jumps);
        }

        // What was found, spot by spot.
        List<string> Spots(Predicate<int> wanted, int most)
        {
            var seen = new bool[ys.Count];
            var spots = new List<(int Size, string Text)>();
            for (int k = 0; k < ys.Count; k++)
            {
                if (seen[k] || !wanted(k)) continue;
                var box = new Bounds(new Vector3(X(cells[k]), ys[k], Z(cells[k])), Vector3.zero);
                int size = 0, low = k;
                seen[k] = true;
                queue.Enqueue(k);
                while (queue.Count > 0)
                {
                    int a = queue.Dequeue();
                    size++;
                    for (int at = a; at != start && wanted(at); at = came[at]) low = at;
                    box.Encapsulate(new Vector3(X(cells[a]), ys[a], Z(cells[a])));
                    foreach (int b in Beside(a))
                        if (!seen[b] && wanted(b) && Mathf.Abs(ys[a] - ys[b]) < 0.7f) { seen[b] = true; queue.Enqueue(b); }
                }
                spots.Add((size, $"{size} at {box.center.x:0.0},{box.center.y:0.0},{box.center.z:0.0} ({box.size.x:0.0} x {box.size.z:0.0} m)" + (size > 3 ? $" by {Way(low)}" : "")));
            }
            spots.Sort((a, b) => b.Size.CompareTo(a.Size));
            var texts = new List<string> { $"{spots.Count} spots" };
            for (int i = 0; i < spots.Count && i < most; i++) texts.Add(spots[i].Text);
            return texts;
        }
        int count = 0, stuck = 0;
        Bounds area = new Bounds(new Vector3(X(cells[start]), ys[start], Z(cells[start])), Vector3.zero);
        for (int k = 0; k < ys.Count; k++)
        {
            if (!reached[k]) continue;
            count++;
            if (!back[k]) stuck++;
            area.Encapsulate(new Vector3(X(cells[k]), ys[k], Z(cells[k])));
        }
        Log($"walk: {nx} x {nz} squares, {ys.Count} places to stand (found in {found} ms), {count} can be reached, {stuck} of them have no way back ({watch.ElapsedMilliseconds} ms); from {area.min:0.0} to {area.max:0.0}");
        foreach (string spot in Spots(k => reached[k] && !back[k], 40)) Log("walk, no way back: " + spot);
        foreach (string spot in Spots(k => reached[k] && gm.Map.PastEdge(new Vector3(X(cells[k]), ys[k], Z(cells[k])), out _, out float by) && by > 0.6f, 30)) Log("walk, past the edge: " + spot);
        foreach (string spot in Spots(k => reached[k] && ys[k] > 2.2f, 30)) Log("walk, above 2.2 m: " + spot);
        if (gm.Map.ClosedSite != null) Across();
        // Those within two metres of each other are one place.
        void Across()
        {
            var places = new List<(Vector3 From, Vector3 To, int Number)>();
            foreach (var (a, b) in across)
            {
                Vector3 from = new Vector3(X(cells[a]), ys[a], Z(cells[a])), to = new Vector3(X(cells[b]), ys[b], Z(cells[b]));
                int near = places.FindIndex(p => (p.To - to).sqrMagnitude < 4f);
                if (near < 0) places.Add((from, to, 1));
                else places[near] = (places[near].From, places[near].To, places[near].Number + 1);
            }
            places.Sort((a, b) => b.Number.CompareTo(a.Number));
            Log($"walk, onto the closed side: {places.Count} places, {across.Count} steps; started at {me:0.0}, {(shut[start] ? "on the closed side!" : "on the open side")}");
            for (int i = 0; i < places.Count && i < 40; i++)
                Log($"walk, onto the closed side: {places[i].Number} at {places[i].From:0.0} > {places[i].To:0.0}");
        }
        if (pictures == null) return;
        var picture = new Texture2D(nx * 2, nz * 2, TextureFormat.RGB24, false);
        for (int cell = 0; cell < nx * nz; cell++)
        {
            var color = new Color(0.1f, 0.1f, 0.13f);
            for (int k = first[cell]; k < first[cell + 1]; k++)
                if (reached[k] && (color.r < 1f || !back[k]))
                {
                    float light = Mathf.Clamp(0.35f + ys[k] * 0.13f, 0.3f, 0.95f);
                    if (back[k]) color = light > color.r || color.b < 0.2f ? new Color(light, light, light * 0.9f + 0.05f) : color;
                    else color = new Color(1f, 0.1f, 0.1f);
                }
            for (int i = 0; i < 4; i++) picture.SetPixel(cell % nx * 2 + (i & 1), cell / nx * 2 + (i >> 1), color);
        }
        File.WriteAllBytes(Path.Combine(pictures, "walk.png"), picture.EncodeToPNG());
        UnityEngine.Object.Destroy(picture);
    }

    // ----------------------------------------------------------------- through doors and corners

    // A bot that stands still where it is put, for shooting at.
    static Combatant Target(GameManager gm)
    {
        foreach (var c in gm.Combatants)
        {
            if (c == gm.Player.Self || c.Team == gm.Player.Self.Team) continue;
            if (c.TryGetComponent<BotController>(out var bot)) bot.enabled = false;
            if (c.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent)) agent.enabled = false;
            return c;
        }
        return null;
    }

    static void Wallbang(GameManager gm)
    {
        var places = new (string Name, Vector3 At, float From)[]
        {
            ("middle door", new Vector3(4.4f, 0f, -26.7f), 2.2f), ("middle door 2", new Vector3(0.8f, 0f, -26.9f), 2.2f),
            ("big door", new Vector3(-46.2f, 0f, 27.2f), 6f), ("big door 2", new Vector3(-53.3f, 0f, 27.3f), 6f),
        };
        var target = Target(gm);
        foreach (var (name, at, far) in places) Shoot(gm, target, name, at, far);
        Corners(gm, target);
        Finish();
    }

    // Along lines that cut a crate's corner off: how much of it each gun shoots through.
    static void Corners(GameManager gm, Combatant target)
    {
        int found = 0;
        foreach (var part in gm.Map.Root.GetComponentsInChildren<MeshCollider>())
        {
            var box = part.bounds;
            if ((1 << part.gameObject.layer & Ballistics.ShapesMask) != 0) continue;
            if (found >= 2 || box.size.x < 1.8f || box.size.x > 2.3f || box.size.z < 1.8f || box.size.z > 2.3f || box.size.y < 1.8f || box.size.y > 2.3f) continue;
            float y = box.min.y;
            for (int corner = 0; corner < 4; corner++)
            {
                var out1 = new Vector3(corner % 2 == 0 ? 1f : -1f, 0f, corner < 2 ? 1f : -1f).normalized;   // from the middle to the corner
                var way = new Vector3(-out1.z, 0f, out1.x);
                Vector3 edge = new Vector3(box.center.x + Mathf.Sign(out1.x) * box.extents.x, y + 1.1f, box.center.z + Mathf.Sign(out1.z) * box.extents.z);
                Vector3 from = edge - way * 2.5f, to = edge + way * 1.6f;
                if (Physics.CheckSphere(from, 0.3f, Ballistics.EnvironmentMask) || Physics.CheckSphere(to, 0.3f, Ballistics.EnvironmentMask)
                    || !Ballistics.HasLineOfSight(from + out1 * 0.1f, to + out1 * 0.1f)) continue;
                found++;
                foreach (float deep in new[] { 0.06f, 0.12f, 0.2f, 0.3f, 0.5f })
                {
                    Vector3 eye = from - out1 * deep, stand = to - out1 * deep;
                    target.transform.position = new Vector3(stand.x, y, stand.z);
                    Physics.SyncTransforms();
                    string line = $"corner of {part.name} at {edge.x:0.0}, {edge.z:0.0}, {deep:0.00} m from its edge:";
                    if (Physics.Raycast(eye, way, out var hit, 5f, Ballistics.EnvironmentMask) && Ballistics.Through(hit.point, way, 3f, out _, out _, out float depth))
                        line += $" {depth:0.00} m of {hit.collider.name};";
                    else line += " (nothing in the way, or too thick);";
                    foreach (var weapon in new[] { WeaponData.Glock, WeaponData.Deagle, WeaponData.Shotgun, WeaponData.Mp5, WeaponData.Ak47, WeaponData.Svd, WeaponData.Awp })
                    {
                        target.Health = 1000;
                        target.Armor = 0;
                        Ballistics.Fire(gm.Player.Self, eye, way, weapon, eye);
                        line += $" {weapon.Name} {1000 - target.Health}";
                    }
                    Log(line);
                }
                break;
            }
        }
        target.Health = 100;
        if (found == 0) Log("no crate with a free corner found");
    }

    static void Shoot(GameManager gm, Combatant target, string name, Vector3 at, float far)
    {
        // The floor there, and the thinnest way through at chest height.
        if (!Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out var floor, 20f, Ballistics.EnvironmentMask)) { Log(name + ": no floor"); return; }
        float y = floor.point.y;
        float best = float.MaxValue;
        Vector3 bestWay = Vector3.zero, bestExit = Vector3.zero, bestEntry = Vector3.zero;
        string collider = "";
        for (int angle = 0; angle < 360; angle += 5)
        {
            Vector3 way = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Vector3 from = new Vector3(at.x, y + 1.3f, at.z) - way * far;
            if (Physics.CheckSphere(from, 0.2f, Ballistics.EnvironmentMask)) continue;
            if (!Physics.Raycast(from, way, out var hit, far + 1f, Ballistics.EnvironmentMask)) continue;
            if (name.StartsWith("big") && !hit.collider.name.StartsWith("Cube_210")) continue;   // thin trims stand next to them
            if (!Ballistics.Through(hit.point, way, 1f, out var exit, out _, out float depth) || depth >= best) continue;
            best = depth;
            bestWay = way;
            bestEntry = hit.point;
            bestExit = exit;
            collider = hit.collider.name;
        }
        if (best > 10f) { Log($"{name}: no way through within 1 m of solid"); return; }
        Log($"{name}: {collider}, {best:0.000} m thick at the thinnest, floor {y:0.00}");
        // The shooter in front, the target 1 m behind it.
        Vector3 stand = bestExit + bestWay * 1f;
        target.transform.position = new Vector3(stand.x, y, stand.z);
        Physics.SyncTransforms();
        Vector3 eye = bestEntry - bestWay * (far - 0.5f);
        foreach (var weapon in WeaponData.All)
        {
            if (weapon.Explosive) continue;
            target.Health = 1000;
            target.Armor = 0;
            for (int i = 0; i < 1; i++) Ballistics.Fire(gm.Player.Self, eye, bestWay, weapon, eye);
            float through = 1000 - target.Health;
            // The same shot with nothing in between.
            target.Health = 1000;
            Ballistics.Fire(gm.Player.Self, bestExit + bestWay * 0.05f, bestWay, weapon, eye);
            float open = 1000 - target.Health;
            Log($"  {weapon.Name}: through {through:0} of {open:0}  (reach {weapon.Pierce:0.00} m)");
        }
        target.Health = 100;
    }

    // ----------------------------------------------------------------- grenades

    static readonly string pictures = Argument("-ds-capture");

    static void Picture(string name)
    {
        if (pictures != null) ScreenCapture.CaptureScreenshot(Path.Combine(pictures, name + ".png"));
    }

    // Everyone but the player stands still where they are put.
    static List<Combatant> FreezeBots(GameManager gm)
    {
        var bots = new List<Combatant>();
        foreach (var c in gm.Combatants)
        {
            if (c == gm.Player.Self) continue;
            if (c.TryGetComponent<BotController>(out var bot)) bot.enabled = false;
            if (c.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent)) agent.enabled = false;
            bots.Add(c);
        }
        return bots;
    }

    // The way with the most room at eye height.
    static Vector3 OpenWay(Vector3 from, out float room)
    {
        Vector3 best = Vector3.forward;
        room = 0f;
        for (int angle = 0; angle < 360; angle += 5)
        {
            Vector3 way = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            float far = Physics.SphereCast(from + Vector3.up * 1.2f, 0.5f, way, out var hit, 60f, Ballistics.EnvironmentMask) ? hit.distance : 60f;
            if (far <= room) continue;
            room = far;
            best = way;
        }
        return best;
    }

    // A grenade let go there, and not thrown: it stays about where it falls.
    static void Drop(GameManager gm, Combatant thrower, WeaponData grenade, Vector3 place)
    {
        gm.Grenades.Throw(thrower, grenade, place, Vector3.down, true);
        gm.Grenades.Items[gm.Grenades.Items.Count - 1].Velocity = Vector3.down * 7.5f;
    }

    static Vector3 OnGround(Vector3 place) =>
        Physics.Raycast(place + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, Ballistics.EnvironmentMask) ? hit.point : place;

    // On a guest in a LAN game: each kind bought and thrown through the host, and what this game is told about them.
    static IEnumerator TestNetGrenades(GameManager gm)
    {
        var me = gm.Player.Self;
        var hold = GameInput.Fake = new GameInput.Pretend();
        string Carried()
        {
            string text = "";
            foreach (var grenade in WeaponData.Grenades) text += $" {grenade.Id} {me.GrenadeCount(grenade.Grenade)}";
            return text;
        }
        string Flying()
        {
            string text = "";
            foreach (var g in gm.Grenades.Items) text += $" {g.Kind} {g.Phase} at {g.Position:0.0} ({g.Age:0.0} s, {g.Puffs.Count} puffs, {g.Flames.Count} flames)";
            return text.Length > 0 ? text : " none";
        }
        Log($"client: {gm.IsClient}, grenades on: {gm.GrenadesOn}, in the shop: {gm.GrenadesInShop}, ${me.Money}");
        hold.Buy = true;
        yield return null;
        hold.Buy = false;
        yield return new WaitForSeconds(0.4f);
        Picture("net_shop");
        yield return new WaitForSeconds(0.2f);
        hold.Buy = true;
        yield return null;
        hold.Buy = false;
        foreach (var grenade in WeaponData.GrenadesShown)
            if (grenade != WeaponData.Decoy) gm.BuyWeapon(grenade);
        yield return new WaitForSeconds(0.8f);
        Log($"bought:{Carried()}; ${me.Money} left");
        foreach (var grenade in WeaponData.GrenadesShown)
        {
            if (me.GrenadeCount(WeaponData.Decoy.Grenade) == 0) gm.BuyWeapon(WeaponData.Decoy);   // only four fit: once there is room
            if (me.GrenadeCount(grenade.Grenade) == 0) continue;
            me.EquipGrenade(grenade.Grenade);
            yield return new WaitForSeconds(0.8f);
            string held = me.Current.Data.Name;
            hold.Fire = true;
            yield return new WaitForSeconds(0.5f);
            hold.Fire = false;
            yield return new WaitForSeconds(0.9f);
            Log($"{grenade.Id}: held {held}, now {me.Current.Data.Name}; left:{Carried()}; in the world:{Flying()}");
            yield return new WaitForSeconds(1.6f);
            Log($"{grenade.Id} later:{Flying()}; blind {gm.Grenades.Blind:0.00}, health {me.Health}");
            Picture("net_" + grenade.Id);
        }
        yield return new WaitForSeconds(4f);
        Log($"at the end:{Flying()}");
        GameInput.Fake = null;
        Finish();
    }

    // The plain grenade on open ground: its fuse, everyone's health at several distances with and without armor, behind a wall,
    // the thrower and a teammate, a kill; then one thrown by hand.
    static IEnumerator TestFrag(GameManager gm)
    {
        var me = gm.Player.Self;
        var bots = FreezeBots(gm);
        var enemies = bots.FindAll(b => b.Team != me.Team);
        var friend = bots.Find(b => b.Team == me.Team);
        Vector3 start = gm.Map.TerroristSpawns[0], away = gm.Map.SwatSpawns[0];
        Vector3 way = OpenWay(start, out float room);
        float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        Vector3 spot = OnGround(start + way * 10f), side = Vector3.Cross(Vector3.up, way);
        Log($"at {start}, {room:0} m of room; in play: {gm.InPlay(WeaponData.Frag)}");
        void Aside()
        {
            foreach (var b in bots)
            {
                b.transform.position = away + Vector3.right * b.NetId;
                b.Health = 100;
                b.Armor = 0;
            }
            gm.Player.Respawn(start, yaw);
            me.Health = 100;
            me.Armor = 0;
        }
        IEnumerator Blast(string picture = null)
        {
            gm.Grenades.Clear();
            Physics.SyncTransforms();
            Drop(gm, me, WeaponData.Frag, spot + Vector3.up * 0.4f);
            var g = gm.Grenades.Items[0];
            float at = Time.time;
            while (g.Phase == Grenades.Phase.Flying && Time.time - at < 4f) yield return null;
            float took = Time.time - at;
            for (int i = 0; picture != null && i < 4; i++)
            {
                yield return new WaitForSeconds(i == 0 ? 0.04f : i == 1 ? 0.1f : 0.22f);
                Picture(picture + "_" + i);
            }
            yield return null;
            if (picture != null) Log($"it blew up after {took:0.00} s, {Vector3.Distance(g.Position, spot):0.0} m from where it was dropped");
        }

        // Everyone round it at once, on the free half of the circle.
        float[] distances = { 0.6f, 2f, 3.5f, 5f, 6.5f };
        for (int armor = 0; armor <= 100; armor += 100)
        {
            Aside();
            string text = "";
            for (int i = 0; i < distances.Length && i < enemies.Count; i++)
            {
                enemies[i].transform.position = OnGround(spot + Quaternion.AngleAxis(-60f + 30f * i, Vector3.up) * way * distances[i]);
                enemies[i].Armor = armor;
            }
            yield return Blast(armor == 0 ? "blast" : null);
            for (int i = 0; i < distances.Length && i < enemies.Count; i++)
                text += $"  {distances[i]:0.0} m: {100 - enemies[i].Health}{(Ballistics.HasLineOfSight(spot + Vector3.up * 0.3f, enemies[i].ChestPosition) ? "" : " (something between)")}";
            Log($"damage with armor {armor}:{text}");
            yield return new WaitForSeconds(0.9f);
        }

        // Behind a wall; the thrower; a teammate with and without friendly fire; a kill.
        Aside();
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.SetPositionAndRotation(spot + way * 1.2f + Vector3.up * 1.4f, Quaternion.LookRotation(way));
        wall.transform.localScale = new Vector3(4f, 3f, 0.15f);
        enemies[0].transform.position = OnGround(spot + way * 2.4f);
        enemies[1].transform.position = OnGround(spot - way * 2.4f);
        yield return Blast();
        Log($"a wall between, 2.4 m: {100 - enemies[0].Health}; without one: {100 - enemies[1].Health}");
        UnityEngine.Object.Destroy(wall);
        yield return new WaitForSeconds(0.9f);
        bool friendly = gm.FriendlyFire;
        for (int turn = 0; turn < 2; turn++)
        {
            Aside();
            gm.FriendlyFire = turn == 1;
            gm.Player.Respawn(OnGround(spot - way * 2f), yaw);
            if (friend != null) friend.transform.position = OnGround(spot + side * 2f);
            yield return Blast();
            Log($"friendly fire {(gm.FriendlyFire ? "on" : "off")}: thrower 2 m away {100 - me.Health}, teammate {(friend != null ? (100 - friend.Health).ToString() : "-")}");
            yield return new WaitForSeconds(0.9f);
        }
        gm.FriendlyFire = friendly;
        Aside();
        enemies[0].transform.position = OnGround(spot + way * 1.5f);
        enemies[0].Health = 40;
        me.Money = 1000;
        int kills = me.Kills, money = me.Money;
        yield return Blast("kill");
        Log($"a kill: alive {enemies[0].IsAlive}, kills +{me.Kills - kills}, money +{me.Money - money}, the feed says {(gm.KillFeed.Count > 0 ? gm.KillFeed[gm.KillFeed.Count - 1].Weapon : "-")}");
        yield return new WaitForSeconds(1f);

        // A rocket does its damage the same way, but only half of it to whoever fired it.
        Aside();
        enemies[0].transform.position = OnGround(spot + way * 3f);
        gm.Player.Respawn(OnGround(spot - way * 3f), yaw);
        Physics.SyncTransforms();
        Rocket.Launch(me, spot + Vector3.up * 1.6f, Vector3.down, WeaponData.Rpg);
        yield return new WaitForSeconds(0.5f);
        Log($"a rocket 3 m away: enemy {100 - enemies[0].Health}, who fired it {100 - me.Health}");
        yield return new WaitForSeconds(1f);

        // By hand.
        Aside();
        var hold = GameInput.Fake = new GameInput.Pretend();
        me.TakeAllGrenades();
        me.AddGrenade(WeaponData.Frag);
        hold.Grenade = true;
        yield return null;
        hold.Grenade = false;
        yield return new WaitForSeconds(0.8f);
        Picture("hand");
        hold.Fire = true;
        yield return new WaitForSeconds(0.5f);
        Picture("pin");
        yield return null;
        hold.Fire = false;
        float thrownAt = Time.time;
        while (gm.Grenades.Items.Count == 0 && Time.time - thrownAt < 2f) yield return null;
        var thrown = gm.Grenades.Items.Count > 0 ? gm.Grenades.Items[0] : null;
        yield return new WaitForSeconds(0.25f);
        Picture("flying");
        while (thrown != null && thrown.Phase == Grenades.Phase.Flying && Time.time - thrownAt < 5f) yield return null;
        yield return new WaitForSeconds(0.05f);
        Picture("far");
        if (thrown != null) Log($"by hand: {Vector3.Distance(thrown.Position, start):0.0} m far, {Time.time - thrownAt:0.0} s after letting go; now in hand {me.Current.Data.Name}");
        yield return new WaitForSeconds(0.8f);
        GameInput.Fake = null;

        Finish();
    }

    // The bots' aim on this map, from the Terrorists' spawn along the way with the most room.
    static IEnumerator TestAim(GameManager gm)
    {
        var me = gm.Player.Self;
        FreezeBots(gm);
        Vector3 start = gm.Map.TerroristSpawns[0], way = OpenWay(start, out float room);
        gm.Player.Respawn(start, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        yield return new WaitForSeconds(0.5f);
        Log($"at {start}, {room:0} m of room");
        // Where each kind goes off, seen from where it should, and how long they had to think.
        foreach (var weapon in WeaponData.GrenadesShown)
        {
            string aimed = "";
            foreach (float far in new[] { 8f, 11f, 14f, 18f, 22f, 26f, 32f, 38f, 44f })
            {
                if (far > room - 1f) break;
                Vector3 place = OnGround(start + way * far);
                gm.Grenades.Clear();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                bool found = BotController.Aim(weapon.Grenade, me.EyePosition, place, 3f, 0f, out var along, out bool near);
                aimed += $"  {far:0} m ({clock.Elapsed.TotalMilliseconds:0.0} ms): ";
                if (!found)
                {
                    aimed += "no way";
                    continue;
                }
                Grenades.GoesOff(weapon.Grenade, me.EyePosition, along, near, 0f, 99f, 99f, out var expected, out float seconds);
                gm.Grenades.Throw(me, weapon, me.EyePosition, along, near);
                var g = gm.Grenades.Items[0];
                Time.timeScale = 3f;
                while (g.Phase == Grenades.Phase.Flying) yield return null;
                Time.timeScale = 1f;
                aimed += $"{Vector3.Dot(g.Position - place, way):+0.0;-0.0}{(near ? " near" : "")}, as foreseen to {Vector3.Distance(g.Position, expected):0.00}, {seconds:0.0} s";
                yield return null;
            }
            Log($"bots' aim, {weapon.Name}:{aimed}");
        }
        gm.Grenades.Clear();
        Finish();
    }

    // Where throws from all over the map end up, for both strengths and every way of looking: on the ground people walk on,
    // somewhere else on the map (a roof), or off the map. Then some for real, which must end where they were foreseen.
    static IEnumerator TestThrows(GameManager gm)
    {
        FreezeBots(gm);
        Physics.SyncTransforms();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var places = gm.RandomGround(40, 4f).FindAll(gm.Reachable);
        Bounds round = new Bounds(places[0], Vector3.zero);
        foreach (var place in places) round.Encapsulate(place);
        Log($"{gm.Map.Name}: throws from {places.Count} places, x {round.min.x:0} to {round.max.x:0}, z {round.min.z:0} to {round.max.z:0}");
        foreach (bool near in new[] { true, false })
            foreach (float up in new[] { -10f, 0f, 10f, 20f, 35f, 50f, 70f })
            {
                int all = 0, ground = 0, elsewhere = 0, off = 0;
                float sum = 0f, most = 0f, longest = 0f;
                string lost = "";
                foreach (var place in places)
                    for (int turn = 0; turn < 360; turn += 30)
                    {
                        Vector3 eye = place + Vector3.up * 1.62f, way = Quaternion.Euler(-up, turn, 0f) * Vector3.forward;
                        all++;
                        if (!Grenades.GoesOff(GrenadeKind.Smoke, eye, way, near, -999f, 999f, 99f, out var at, out float seconds))
                        {
                            off++;
                            if (off <= 3) lost += $" {place:0}>{turn}>{at:0}";
                            continue;
                        }
                        float far = Vector2.Distance(new Vector2(place.x, place.z), new Vector2(at.x, at.z));
                        sum += far;
                        most = Mathf.Max(most, far);
                        longest = Mathf.Max(longest, seconds);
                        if (UnityEngine.AI.NavMesh.SamplePosition(at, out var walkable, 1.2f, UnityEngine.AI.NavMesh.AllAreas) && gm.Reachable(walkable.position)) ground++;
                        else elsewhere++;
                    }
                Log($"{(near ? "half" : "full")} strength, {up:0} degrees up: {100f * ground / all:0.0}% where people walk, {100f * elsewhere / all:0.0}% elsewhere, " +
                    $"{100f * off / all:0.0}% off the map; {sum / Mathf.Max(1, all - off):0.0} m far on average, {most:0} at most, {longest:0.0} s at most{lost}");
            }
        Log($"{watch.ElapsedMilliseconds} ms");
        yield return null;
        var me = gm.Player.Self;
        var foreseen = new Dictionary<int, (string What, Vector3 At, float After)>();
        gm.Grenades.Clear();
        for (int i = 0; i < 24; i++)
        {
            var kind = i % 3 == 2 ? WeaponData.Molotov : WeaponData.Smoke;
            bool near = i % 4 == 3;
            Vector3 eye = places[i * 5 % places.Count] + Vector3.up * 1.62f, way = Quaternion.Euler(-10f - 9f * (i % 7), i * 47f, 0f) * Vector3.forward;
            bool ends = Grenades.GoesOff(kind.Grenade, eye, way, near, -999f, 999f, 99f, out var at, out float seconds);
            gm.Grenades.Throw(me, kind, eye, way, near);
            var thrown = gm.Grenades.Items[gm.Grenades.Items.Count - 1];
            foreseen[thrown.Id] = ($"{kind.Id}{(near ? " near" : "")} {10 + 9 * (i % 7)} degrees up from {places[i * 5 % places.Count]:0}{(ends ? "" : " (no end foreseen)")}", at, seconds);
        }
        Time.timeScale = 2f;
        float from = Time.time, worst = 0f, highest = 0f;
        int went = 0;
        while (foreseen.Count > 0 && Time.time - from < 14f)
        {
            yield return null;
            foreach (var g in gm.Grenades.Items)
            {
                highest = Mathf.Max(highest, g.Position.y);
                if (g.Phase == Grenades.Phase.Flying || !foreseen.TryGetValue(g.Id, out var told)) continue;
                foreseen.Remove(g.Id);
                went++;
                float apart = Vector3.Distance(g.Position, told.At);
                worst = Mathf.Max(worst, apart);
                if (apart > 0.5f) Log($"{told.What}: went off at {g.Position:0.0}, foreseen {told.At:0.0} after {told.After:0.0} s");
            }
        }
        Time.timeScale = 1f;
        foreach (var left in foreseen.Values) Log($"{left.What}: never seen to go off, foreseen {left.At:0.0} after {left.After:0.0} s");
        Log($"for real: {went} of 24 went off, at most {worst:0.00} m from where that was foreseen; the highest was {highest:0} m up");
        gm.Grenades.Clear();
        Finish();
    }

    // Leaves: for each kind of thing that hides (ModelMap.HidesBehind) someone behind it, and a bot that looks from the other side
    // with its own eyes, as now and as until 1.22.15 (it saw through them); a shot through it; and someone in front of it. Then how
    // many lines of sight all over the map leaves close.
    static IEnumerator TestLeaves(GameManager gm)
    {
        var bots = FreezeBots(gm);
        var looker = bots.Find(b => b.Team != gm.Player.Self.Team);
        var target = bots.Find(b => b.Team == gm.Player.Self.Team);
        if (looker == null || target == null) { Log("leaves: needs a bot on each side (-ds-players 2v2)"); Finish(); yield break; }
        var eyes = looker.GetComponent<BotController>();
        foreach (var b in bots) b.transform.position = Vector3.down * 300f + Vector3.right * 5f * b.NetId;
        var hides = new List<MeshCollider>();
        int triangles = 0;
        foreach (var c in gm.Map.Root.GetComponentsInChildren<MeshCollider>())
            if (c.gameObject.layer == Ballistics.LeavesLayer)
            {
                hides.Add(c);
                triangles += (int)c.sharedMesh.GetIndexCount(0) / 3;
            }
        Log($"{hides.Count} things hide, {triangles} triangles");
        void Size(Combatant c, float height)
        {
            c.Height = height;
            c.Eye.localPosition = new Vector3(0f, height - 0.18f, 0f);
        }
        var tried = new Dictionary<string, int>();
        int found = 0, seenNow = 0, seenBefore = 0, hurt = 0, inFront = 0;
        foreach (var c in hides)
        {
            string kind = System.Text.RegularExpressions.Regex.Replace(c.transform.parent.name, @"[_ .]*\d+", "");
            tried.TryGetValue(kind, out int times);
            if (times >= 3) continue;
            Bounds box = c.bounds;
            if (Mathf.Max(box.extents.x, box.extents.z) > 7f)
            {
                // All of the map's trees in one: through places on it, up in the air.
                var mesh = c.sharedMesh;
                var (points, order) = (mesh.vertices, mesh.triangles);
                for (int tries = 0; tries < 400 && times < 6; tries++)
                {
                    int t = UnityEngine.Random.Range(0, order.Length / 3) * 3;
                    Vector3 a = c.transform.TransformPoint(points[order[t]]), b = c.transform.TransformPoint(points[order[t + 1]]), d = c.transform.TransformPoint(points[order[t + 2]]);
                    Vector3 out1 = Vector3.Cross(b - a, d - a);
                    out1.y = 0f;
                    if (out1.sqrMagnitude < 0.01f) continue;
                    Vector3 on = (a + b + d) / 3f, eye = on + out1.normalized * 4f, chest = on - out1.normalized * UnityEngine.Random.Range(2f, 7f), head = chest + Vector3.up * 0.41f;
                    if (Physics.CheckSphere(eye, 0.3f, Ballistics.EnvironmentMask) || Physics.CheckSphere(chest, 0.6f, Ballistics.EnvironmentMask)
                        || !Ballistics.HasLineOfSight(eye, chest) || Ballistics.CanSee(eye, chest) || Ballistics.CanSee(eye, head)) continue;
                    times++;
                    yield return Behind(c, eye - Vector3.up * 1.62f, chest - Vector3.up * 1.22f, Combatant.StandHeight, "up high", times == 1 ? kind : null);
                }
                continue;
            }
            bool lies = UnityEngine.AI.NavMesh.SamplePosition(new Vector3(box.center.x, box.min.y, box.center.z), out var floor, 3f, UnityEngine.AI.NavMesh.AllAreas)
                        && box.min.y - floor.position.y < 1.2f;
            float ground = lies ? floor.position.y : box.center.y - 1.2f, radius = Mathf.Max(box.extents.x, box.extents.z);
            float height = lies && box.max.y - ground < 1.9f ? Combatant.CrouchHeight : Combatant.StandHeight;
            bool done = false;
            for (int angle = 0; angle < 360 && !done; angle += 15)
            {
                Vector3 way = Quaternion.Euler(0f, angle, 0f) * Vector3.forward, middle = new Vector3(box.center.x, ground, box.center.z);
                Vector3 from = middle - way * (radius + 2.5f), to = middle + way * (radius + 0.5f);
                if (lies)
                {
                    if (!UnityEngine.AI.NavMesh.SamplePosition(from, out var a, 0.6f, UnityEngine.AI.NavMesh.AllAreas)
                        || !UnityEngine.AI.NavMesh.SamplePosition(to, out var b, 0.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    (from, to) = (a.position, b.position);
                }
                Vector3 eye = from + Vector3.up * 1.62f, chest = to + Vector3.up * height * 0.68f, head = to + Vector3.up * (height - 0.17f);
                if (!Ballistics.HasLineOfSight(eye, chest) || Ballistics.CanSee(eye, chest) || Ballistics.CanSee(eye, head)) continue;
                done = true;
                yield return Behind(c, from, to, height, lies ? "on the ground" : "up high", times == 0 ? kind : null);
            }
            if (done) tried[kind] = times + 1;
        }

        IEnumerator Behind(MeshCollider c, Vector3 from, Vector3 to, float height, string where, string picture)
        {
            Vector3 way = (to - from).normalized, eye = from + Vector3.up * 1.62f, chest = to + Vector3.up * height * 0.68f;
            looker.transform.SetPositionAndRotation(from, Quaternion.LookRotation(new Vector3(way.x, 0f, way.z)));
            target.transform.SetPositionAndRotation(to, Quaternion.LookRotation(new Vector3(-way.x, 0f, -way.z)));
            Size(looker, Combatant.StandHeight);
            Size(target, height);
            target.Health = 100;
            target.Armor = 0;
            Physics.SyncTransforms();
            bool now = eyes.LookOnce() == target;
            Ballistics.LeavesHide = false;
            bool before = eyes.LookOnce() == target;
            Ballistics.LeavesHide = true;
            if (picture != null && pictures != null)
            {
                // What a person sees from there.
                var view = gm.MainCamera.transform;
                var (parent, at, turn) = (view.parent, view.localPosition, view.localRotation);
                view.SetParent(null);
                view.SetPositionAndRotation(eye, Quaternion.LookRotation(chest - eye));
                yield return null;
                view.SetPositionAndRotation(eye, Quaternion.LookRotation(chest - eye));
                Picture("leaves_" + picture.Replace(' ', '_'));
                yield return null;
                view.SetParent(parent);
                view.SetLocalPositionAndRotation(at, turn);
            }
            Ballistics.Fire(looker, eye, (chest - eye).normalized, WeaponData.Ak47, eye);
            int lost = 100 - target.Health;
            target.Health = 100;
            target.transform.position = from + way * 2f;
            Physics.SyncTransforms();
            bool front = eyes.LookOnce() == target;
            string other = !front && Physics.Linecast(eye, target.ChestPosition, out var between, 1 << Ballistics.LeavesLayer) ? $" ({between.collider.transform.parent.name} is between)" : "";
            found++;
            if (now) seenNow++;
            if (before) seenBefore++;
            if (lost > 0) hurt++;
            if (front) inFront++;
            Log($"{c.transform.parent.name}: {where}, {(height < 1.5f ? "crouched" : "standing")} {Vector3.Distance(from, to):0.0} m away behind it: " +
                $"seen now {now}, until 1.22.15 {before}; a shot through it takes {lost}; in front of it seen {front}{other}");
        }
        Log($"behind {found} things: seen {seenNow} (until 1.22.15 {seenBefore}), hurt through them {hurt}, seen in front of them {inFront}");
        foreach (var b in bots) b.transform.position = Vector3.down * 300f + Vector3.right * 5f * b.NetId;
        Physics.SyncTransforms();

        // Lines of sight between any two places on the ground.
        var places = gm.RandomGround(400, 1f);
        int lines = 0, open = 0, closed = 0, openLow = 0, closedLow = 0;
        var solid = new System.Diagnostics.Stopwatch();
        var leaves = new System.Diagnostics.Stopwatch();
        for (int i = 0; i < places.Count; i++)
            for (int j = i + 1; j < places.Count; j += 7)
            {
                float far = Vector3.Distance(places[i], places[j]);
                if (far < 4f || far > 60f) continue;
                lines++;
                Vector3 eye = places[i] + Vector3.up * 1.62f;
                bool Sight(System.Func<Vector3, Vector3, bool> see, float height) =>
                    see(eye, places[j] + Vector3.up * height * 0.68f) || see(eye, places[j] + Vector3.up * (height - 0.17f));
                solid.Start();
                bool stands = Sight(Ballistics.HasLineOfSight, Combatant.StandHeight), crouches = Sight(Ballistics.HasLineOfSight, Combatant.CrouchHeight);
                solid.Stop();
                leaves.Start();
                bool standsSeen = Sight(Ballistics.CanSee, Combatant.StandHeight), crouchesSeen = Sight(Ballistics.CanSee, Combatant.CrouchHeight);
                leaves.Stop();
                if (stands) open++;
                if (stands && !standsSeen) closed++;
                if (crouches) openLow++;
                if (crouches && !crouchesSeen) closedLow++;
            }
        Log($"{lines} lines of sight between {places.Count} places: {open} open to someone standing, leaves close {closed} of them; " +
            $"{openLow} to someone crouched, leaves close {closedLow}; {solid.Elapsed.TotalMilliseconds * 1000f / Mathf.Max(1, lines):0.0} us each without leaves, {leaves.Elapsed.TotalMilliseconds * 1000f / Mathf.Max(1, lines):0.0} with them");
        Finish();
    }

    // The Bayonet's and the Kukri's own moves (-ds-equip Knife Kukri -ds-hold knife): every draw, trick on F and hit in turn,
    // with pictures at even steps of the way (<name>_NNN; -ds-knife <name> takes only one, -ds-knife-steps <n> how many,
    // -ds-knife-fps <n> that many a second instead, for a film). -ds-knife-busy: KnifeInterrupted instead.
    static IEnumerator TestKnives(GameManager gm)
    {
        var args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-ds-knife-busy") > 0)
        {
            FreezeBots(gm);
            yield return KnifeInterrupted(gm);
            Finish();
            yield break;
        }
        int only = Array.IndexOf(args, "-ds-knife"), count = Array.IndexOf(args, "-ds-knife-steps"), film = Array.IndexOf(args, "-ds-knife-fps");
        int steps = count > 0 ? int.Parse(args[count + 1]) : 12;
        FreezeBots(gm);
        yield return new WaitForSeconds(1.5f);   // its own draw
        foreach (string what in new[] { "draw", "inspect", "hit" })
            for (int i = 0; ; i++)
            {
                var move = gm.Player.ShowTrick(what, i);
                if (move == null) break;
                var (name, length) = move.Value;
                if (only > 0 && !name.Contains(args[only + 1])) continue;
                if (film > 0) steps = Mathf.RoundToInt(length * int.Parse(args[film + 1]));
                Log($"{name}: {length:0.00} s");
                Time.captureDeltaTime = length / steps;   // every frame is one step
                for (int s = 1; s <= steps + 1; s++)
                {
                    yield return new WaitForEndOfFrame();
                    Picture($"{name.Replace(' ', '_')}_{s:000}");
                    yield return null;
                }
                Time.captureDeltaTime = 0f;
                yield return new WaitForSeconds(0.3f);
            }
        Finish();
    }

    // In real time: F over a draw and over itself, and a hit, another weapon, a grenade or death in the middle of a trick. A hit
    // has the knife in the hand at once, and afterwards the knife and both hands are where they were. (Without -ds-hold: that
    // would not let it take anything else.)
    static IEnumerator KnifeInterrupted(GameManager gm)
    {
        var me = gm.Player.Self;
        var hold = GameInput.Fake = new GameInput.Pretend();
        KnifeTricks Tricks() => gm.Player.GetComponentInChildren<KnifeTricks>(true);
        // Each part's place in the view and two points off it, so that turns count too.
        List<Vector3> Points(Transform of)
        {
            var view = Tricks().transform.parent;
            var points = new List<Vector3>();
            foreach (var part in of.GetComponentsInChildren<Transform>(true))
                foreach (var off in new[] { Vector3.zero, Vector3.up, Vector3.forward })
                    points.Add(view.InverseTransformPoint(part.position + part.rotation * off * 0.1f));
            return points;
        }
        float Off(List<Vector3> a, List<Vector3> b)
        {
            if (a.Count != b.Count) return 99f;
            float most = 0f;
            for (int i = 0; i < a.Count; i++) most = Mathf.Max(most, float.IsNaN(b[i].x + b[i].y + b[i].z) ? 99f : Vector3.Distance(a[i], b[i]));
            return most;
        }
        me.Equip(WeaponSlot.Knife);
        yield return new WaitForSeconds(3f);   // its own draw
        var rest = Points(Tricks().transform.parent);
        var held = Points(Tricks().transform);
        IEnumerator Settled(string what)
        {
            me.Equip(WeaponSlot.Knife);
            yield return new WaitForSeconds(4f);   // longer than any trick
            Log($"{what}: afterwards {Off(rest, Points(Tricks().transform.parent)) * 1000f:0.00} mm off");
        }
        IEnumerator Hit(string what)
        {
            hold.Fire = true;
            float from = Time.time;
            do yield return null; while (me.Current.LastShotAt < from && Time.time - from < 1f);
            hold.Fire = false;
            Log($"{what}: hit after {Time.time - from:0.00} s, the knife then {Off(held, Points(Tricks().transform)) * 1000f:0.00} mm off");
        }

        int tricks = Tricks().Count("inspect");
        for (int i = 0; i < tricks; i++)
            foreach (float after in new[] { 0.1f, 0.45f, 0.8f, 1.3f })
            {
                gm.Player.ShowTrick("inspect", i);
                yield return new WaitForSeconds(after);
                yield return Hit($"trick {i} for {after:0.00} s");
                yield return new WaitForSeconds(0.7f);
            }
        yield return Settled("tricks cut by hits");
        for (int i = 0; i < 12; i++)
        {
            gm.Player.ShowTrick("inspect", i % tricks);
            yield return new WaitForSeconds(0.07f + 0.11f * i);
        }
        yield return Settled("F again and again");
        for (int i = 0; i < 6; i++)
        {
            gm.Player.ShowTrick("inspect", i % tricks);
            yield return new WaitForSeconds(0.2f + 0.25f * i);
            me.Equip(WeaponSlot.Secondary);
            yield return new WaitForSeconds(0.12f * i);
            me.Equip(WeaponSlot.Knife);
            yield return null;
            if (i % 2 == 0) yield return Hit($"draw {i}");
            else gm.Player.ShowTrick("inspect", i % tricks);   // F over the draw
            yield return new WaitForSeconds(0.3f);
        }
        yield return Settled("other weapons and hits over the draw");
        me.AddGrenade(WeaponData.Smoke);
        gm.Player.ShowTrick("inspect", 1);
        yield return new WaitForSeconds(0.6f);
        hold.Grenade = true;
        yield return null;
        hold.Grenade = false;
        yield return new WaitForSeconds(0.5f);
        Log($"4 in the middle of a trick: {me.Current.Data.Name} in hand");
        yield return Settled("a grenade");
        gm.Player.ShowTrick("inspect", 1);
        yield return new WaitForSeconds(0.7f);
        Vector3 here = gm.Player.transform.position;
        me.TakeHit(gm.Combatants.Find(c => c.Team != me.Team), WeaponData.Awp, me.ChestPosition, out _);
        bool died = !me.IsAlive;
        yield return new WaitForSeconds(0.5f);
        gm.Drops.Clear();   // it would pick its pistol up again
        me.ResetForRound(true);
        gm.Player.Respawn(here, gm.Player.transform.eulerAngles.y);
        yield return null;
        Log($"shot in the middle of a trick: died {died}, alive again {me.IsAlive}");
        yield return Settled("death");

        // Anything at any moment.
        int things = 0, wild = 0;
        float farthest = 0f, next = 0f;
        for (float until = Time.time + 12f; Time.time < until;)
        {
            hold.Fire = hold.Jump = hold.Grenade = false;
            if (Time.time >= next)
            {
                next = Time.time + UnityEngine.Random.Range(0.03f, 0.5f);
                things++;
                switch (UnityEngine.Random.Range(0, 9))
                {
                    case 0: case 1: case 2: gm.Player.ShowTrick("inspect", UnityEngine.Random.Range(0, tricks)); break;
                    case 3: case 4: hold.Fire = me.Current.Data.IsMelee; break;
                    case 5: me.Equip(WeaponSlot.Secondary); break;
                    case 6: me.Equip(WeaponSlot.Knife); break;
                    case 7: hold.Jump = true; break;
                    default: hold.Crouch = !hold.Crouch; break;
                }
            }
            yield return null;
            var now = Tricks();
            if (now == null) continue;   // the pistol
            foreach (var point in Points(now.transform))
                if (float.IsNaN(point.x + point.y + point.z)) wild++;
                else farthest = Mathf.Max(farthest, point.magnitude);
        }
        hold.Fire = hold.Jump = hold.Crouch = false;
        Log($"{things} things at any moment: {wild} places that are none, the knife at most {farthest:0.00} m from the view's middle");
        yield return Settled("after them");
        GameInput.Fake = null;
    }

    // Windows: a bot on one side of each and someone on the other. First whom it would shoot at, now and as until 1.22.15, and
    // what its shot and a person's through the window take. Then it thinks for itself, at its post or on its way (-ds-windows
    // <first> <how many>), while I stand behind the window: does it ever shoot through it, does it hide when I do, and does it
    // come round?
    static IEnumerator TestWindows(GameManager gm)
    {
        var me = gm.Player.Self;
        var bots = FreezeBots(gm);
        var bot = bots.Find(b => b.Team != me.Team);
        var brain = bot.GetComponent<BotController>();
        foreach (var b in bots) b.transform.position = Vector3.down * 300f + Vector3.right * 5f * b.NetId;
        var boards = new List<BoxCollider>();
        foreach (var c in gm.Map.Root.GetComponentsInChildren<BoxCollider>())
            if (c.gameObject.layer == Ballistics.WindowLayer) boards.Add(c);
        boards.Sort((a, b) => string.CompareOrdinal(a.transform.parent.name, b.transform.parent.name));
        Log($"{boards.Count} windows");
        var places = new List<(string Name, Vector3 Bot, Vector3 Me)>();
        int shutNow = 0, shotBefore = 0, known = 0, stopped = 0, passed = 0;
        foreach (var board in boards)
        {
            string name = board.transform.parent.name;
            Vector3 size = Vector3.Scale(board.size, board.transform.lossyScale), middle = board.bounds.center;
            int thin = Mathf.Abs(size.x) < Mathf.Abs(size.y) ? (Mathf.Abs(size.x) < Mathf.Abs(size.z) ? 0 : 2) : Mathf.Abs(size.y) < Mathf.Abs(size.z) ? 1 : 2;
            Vector3 across = board.transform.TransformDirection(thin == 0 ? Vector3.right : thin == 1 ? Vector3.up : Vector3.forward), aside = Vector3.Cross(Vector3.up, across).normalized;
            bool any = false;
            for (int side = 0; side < 2 && !any; side++)
                for (int tries = 0; tries < 300 && !any; tries++)
                {
                    Vector3 way = side == 0 ? across : -across;
                    Vector3 Spot(float away) => middle - Vector3.up * 1.2f + way * away + aside * UnityEngine.Random.Range(-1f, 1f);
                    if (!UnityEngine.AI.NavMesh.SamplePosition(Spot(-UnityEngine.Random.Range(1.5f, 6f)), out var from, 1f, UnityEngine.AI.NavMesh.AllAreas)
                        || !UnityEngine.AI.NavMesh.SamplePosition(Spot(UnityEngine.Random.Range(1.2f, 4f)), out var to, 1f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    Vector3 eye = from.position + Vector3.up * 1.62f, chest = to.position + Vector3.up * 1.22f;
                    if (!Ballistics.HasLineOfSight(eye, chest) || !Ballistics.HasLineOfSight(to.position + Vector3.up * 1.62f, from.position + Vector3.up * 1.22f)
                        || !board.Raycast(new Ray(eye, (chest - eye).normalized), out _, Vector3.Distance(eye, chest))
                        || !board.Raycast(new Ray(eye, (chest + Vector3.up * 0.41f - eye).normalized), out _, Vector3.Distance(eye, chest))) continue;
                    any = true;
                    places.Add((name, from.position, to.position));
                    gm.Player.Respawn(to.position, Quaternion.LookRotation(from.position - to.position).eulerAngles.y);
                    yield return null;
                    bot.transform.SetPositionAndRotation(from.position, Quaternion.LookRotation(new Vector3(way.x, 0f, way.z)));
                    Physics.SyncTransforms();
                    bool now = brain.LookOnce() == me, knows = brain.KnowsBehindWindow;
                    Ballistics.WindowsStopBots = false;
                    bool before = brain.LookOnce() == me;
                    Ballistics.WindowsStopBots = true;
                    me.Health = bot.Health = 100;
                    me.Armor = bot.Armor = 0;
                    me.ProtectedUntil = bot.ProtectedUntil = 0f;
                    Ballistics.Fire(bot, bot.EyePosition, (me.ChestPosition - bot.EyePosition).normalized, WeaponData.Ak47, bot.EyePosition);
                    int fromBot = 100 - me.Health;
                    Ballistics.Fire(me, me.EyePosition, (bot.ChestPosition - me.EyePosition).normalized, WeaponData.Ak47, me.EyePosition);
                    int fromMe = 100 - bot.Health;
                    me.Health = bot.Health = 100;
                    if (!now) shutNow++;
                    if (before) shotBefore++;
                    if (knows) known++;
                    if (fromBot == 0) stopped++;
                    if (fromMe > 0) passed++;
                    Log($"{name}: {Vector3.Distance(from.position, to.position):0.0} m: it would shoot at me now {now}, until 1.22.15 {before}; knows I am there {knows}; its shot takes {fromBot}, mine through it {fromMe}");
                    bot.transform.position = Vector3.down * 300f;
                }
            if (!any) Log($"{name}: no two places with it between them");
        }
        Log($"of {places.Count} windows: it does not shoot {shutNow} (until 1.22.15 it did {shotBefore}), knows {known}; its shots stop {stopped}, a person's pass {passed}");

        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-ds-windows");
        int first = at > 0 ? int.Parse(args[at + 1]) : 0, many = at > 0 ? int.Parse(args[at + 2]) : 0;
        int through = 0, all = 0;
        for (int i = first; i < first + many * 2 && places.Count > 0; i++)
        {
            var place = places[i / 2 % places.Count];
            bool atPost = i % 2 == 0;
            gm.Player.Respawn(place.Me, Quaternion.LookRotation(place.Bot - place.Me).eulerAngles.y);
            bot.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = true;
            brain.enabled = true;
            brain.Respawn(place.Bot, Quaternion.LookRotation(place.Me - place.Bot).eulerAngles.y);
            if (!atPost) brain.WalkTo(place.Bot + (place.Bot - place.Me).normalized * 12f);
            if (bot.Primary == null) bot.GiveWeapon(new WeaponInstance(WeaponData.M4a1));
            bot.Equip(bot.BestSlot(), instant: true);
            float start = Time.time, hitAt = -1f, hidAt = -1f, seesMeAt = -1f, firstShot = -1f, walked = 0f;
            int shots = 0, wrong = 0;
            Vector3 last = place.Bot;
            while (Time.time - start < 14f && firstShot < 0f)
            {
                yield return null;
                me.Health = 100;
                me.Armor = 100;
                bot.Health = 100;
                float t = Time.time - start;
                if (bot.Current != null && bot.Current.LastShotAt == Time.time)
                {
                    shots++;
                    bool window = Ballistics.WindowBetween(bot.EyePosition, me.ChestPosition) && Ballistics.WindowBetween(bot.EyePosition, me.HeadPosition);
                    if (window)
                    {
                        wrong++;
                        Log($"  through it at {t:0.00} s: from {bot.EyePosition} to {me.ChestPosition}, chest {Ballistics.HasLineOfSight(bot.EyePosition, me.ChestPosition)}, head {Ballistics.HasLineOfSight(bot.EyePosition, me.HeadPosition)}");
                    }
                    else firstShot = t;
                }
                walked += Vector3.Distance(bot.transform.position, last);
                last = bot.transform.position;
                bool mySight = Ballistics.HasLineOfSight(me.EyePosition, bot.ChestPosition) || Ballistics.HasLineOfSight(me.EyePosition, bot.HeadPosition);
                if (t > 2.5f && hitAt < 0f && mySight)
                {
                    // I shoot at it through the window.
                    hitAt = t;
                    Ballistics.Fire(me, me.EyePosition, (bot.ChestPosition - me.EyePosition).normalized, WeaponData.Ak47, me.EyePosition);
                }
                if (hitAt >= 0f && hidAt < 0f && !mySight) hidAt = t;
            }
            all += shots;
            through += wrong;
            Log($"{place.Name}, {(atPost ? "at its post" : "on its way")}: shots through it {wrong}; I shoot at {hitAt:0.0} s, out of my sight at {hidAt:0.0} s; walked {walked:0} m; shoots at me past it at {firstShot:0.0} s");
            brain.enabled = false;
            bot.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            bot.transform.position = Vector3.down * 300f;
        }
        if (many > 0) Log($"thinking for itself: {all} shots, {through} of them through a window");
        Finish();
    }

    // What smoke costs (run it alone, with -ds-fps 0): the same view without any, with a cloud 9 m away, one that fills the
    // screen, from inside one, and with five at once; and the longest frame while they go off. Last, one by a fire (its light).
    static IEnumerator TestSmoke(GameManager gm)
    {
        var me = gm.Player.Self;
        var bots = FreezeBots(gm);
        Vector3 start = gm.Map.TerroristSpawns[0];
        Vector3 way = OpenWay(start, out float room);
        foreach (var b in bots) b.transform.position = gm.Map.SwatSpawns[0] + Vector3.right * b.NetId;
        gm.Player.Respawn(start, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        yield return new WaitForSeconds(1.5f);
        Log($"at {start}, {room:0} m of room, {GameSettings.Quality}, {PerfStats.Device}");
        var cases = new (string Name, float[] Ahead)[]
        {
            ("none", new float[0]), ("far", new[] { 9f }), ("near", new[] { 4.4f }), ("inside", new[] { 0f }),
            ("five", new[] { 7f, 9f, 11f, 13f, 15f }), ("none_again", new float[0]),
        };
        foreach (var (name, ahead) in cases)
        {
            gm.Grenades.Clear();
            yield return new WaitForSeconds(0.5f);
            foreach (float far in ahead) Drop(gm, me, WeaponData.Smoke, OnGround(start + way * far) + Vector3.up * 0.4f);
            float from = Time.time, longest = 0f;
            while (gm.Grenades.Items.Exists(g => g.Phase == Grenades.Phase.Flying) && Time.time - from < 4f) yield return null;
            for (float until = Time.realtimeSinceStartup + 0.4f; Time.realtimeSinceStartup < until;)
            {
                yield return null;
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
            }
            yield return new WaitForSeconds(1.2f);
            Picture("smoke_" + name);
            yield return new WaitForSeconds(0.8f);   // a picture takes time too
            int frames = 0;
            float since = Time.realtimeSinceStartup, cpu = 0f, gpu = 0f;
            while (Time.realtimeSinceStartup - since < 3f)
            {
                yield return null;
                frames++;
                cpu += PerfStats.CpuMs;
                gpu += PerfStats.GpuMs;
            }
            int puffs = 0;
            foreach (var g in gm.Grenades.Items) puffs += g.Puffs.Count;
            Log($"{name}: {frames / (Time.realtimeSinceStartup - since):0.0} fps, CPU {cpu / frames:0.00} ms, GPU {gpu / frames:0.00} ms, " +
                $"batches {PerfStats.Batches}, setpass {PerfStats.SetPassCalls}, tris {PerfStats.Triangles}, {gm.Grenades.Items.Count} clouds of {puffs} puffs; " +
                $"longest frame going off {longest * 1000f:0.0} ms");
        }
        gm.Grenades.Clear();
        yield return null;
        Vector3 side = Vector3.Cross(Vector3.up, way);
        Drop(gm, me, WeaponData.Smoke, OnGround(start + way * 9f) + Vector3.up * 0.4f);
        yield return new WaitForSeconds(2f);
        foreach (float aside in new[] { 6.5f, -6.5f }) Drop(gm, me, WeaponData.Molotov, OnGround(start + way * 8.5f + side * aside) + Vector3.up * 0.4f);
        yield return new WaitForSeconds(2f);
        Log($"by a fire: {gm.Grenades.Items.FindAll(g => g.Kind == GrenadeKind.Molotov && g.Phase == Grenades.Phase.Active).Count} fires, {GameSettings.DynamicLights} lights");
        Picture("smoke_by_fire");
        yield return new WaitForSeconds(0.5f);
        gm.Grenades.Clear();
        Finish();
    }

    static IEnumerator TestGrenades(GameManager gm)
    {
        var me = gm.Player.Self;
        var bots = FreezeBots(gm);
        Combatant enemy = bots.Find(b => b.Team != me.Team);
        Vector3 start = gm.Map.TerroristSpawns[0];
        Vector3 way = OpenWay(start, out float room);
        float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        Log($"at {start}, {room:0} m of room, grenades on: {gm.GrenadesOn}");
        foreach (var b in bots) b.transform.position = gm.Map.SwatSpawns[0] + Vector3.right * b.NetId;
        gm.Player.Respawn(start, yaw);
        var hold = GameInput.Fake = new GameInput.Pretend();
        yield return new WaitForSeconds(0.5f);

        // The shop.
        me.Money = 16000;
        string bought = "";
        foreach (var grenade in new[] { WeaponData.Smoke, WeaponData.Smoke, WeaponData.Flash, WeaponData.Flash, WeaponData.Flash, WeaponData.Frag, WeaponData.Molotov })
            bought += $" {grenade.Id}:{(me.TryBuy(grenade) ? "yes" : "no")}";
        Log($"buying:{bought}; carried {me.GrenadesCarried}, ${me.Money} left (from 16000); in hand still {me.Current.Data.Name}; " +
            $"sold: {me.TrySell(WeaponSlot.Grenade)}, dropped: {gm.Drops.Drop(me, WeaponSlot.Grenade)}");
        hold.Buy = true;   // B
        yield return null;
        hold.Buy = false;
        yield return new WaitForSeconds(0.4f);
        Picture("shop");
        yield return new WaitForSeconds(0.2f);
        hold.Buy = true;
        yield return null;
        hold.Buy = false;

        // In the hand, each kind.
        me.TakeAllGrenades();
        foreach (var grenade in WeaponData.Grenades) me.AddGrenade(grenade);
        foreach (var grenade in WeaponData.Grenades)
        {
            hold.Grenade = true;
            yield return null;
            hold.Grenade = false;
            yield return new WaitForSeconds(0.8f);
            Log($"key 4: {me.Current.Data.Name}");
            Picture("hand_" + me.Current.Data.Id);
            yield return new WaitForSeconds(0.1f);
        }

        // The throw: held, let go; far and near.
        for (int turn = 0; turn < 2; turn++)
        {
            me.EquipGrenade(GrenadeKind.Decoy);
            if (me.GrenadeCount(GrenadeKind.Decoy) == 0) me.AddGrenade(WeaponData.Decoy);
            me.EquipGrenade(GrenadeKind.Decoy);
            yield return new WaitForSeconds(0.6f);
            hold.Fire = turn == 0;
            hold.AltFire = turn == 1;
            yield return new WaitForSeconds(0.6f);
            Picture(turn == 0 ? "arm_far" : "arm_near");
            Log($"held for 0.6 s: thrown {gm.Grenades.Items.Count}, in hand {me.Current.Data.Name} x{me.Current.Mag}");
            yield return null;
            hold.Fire = hold.AltFire = false;
            float at = Time.time;
            yield return new WaitForSeconds(0.12f);
            Picture(turn == 0 ? "thrown_far" : "thrown_near");
            Log($"let go: thrown {gm.Grenades.Items.Count}, in hand {me.Current.Data.Name} x{me.Current.Mag}");
            while (me.Current.Data.IsGrenade && Time.time - at < 3f) yield return null;
            Log($"the gun is back after {Time.time - at:0.00} s: {me.Current.Data.Name}");
            var item = gm.Grenades.Items.Find(g => g.Kind == GrenadeKind.Decoy);
            while (item != null && item.Phase == Grenades.Phase.Flying && Time.time - at < 6f) yield return null;
            if (item != null) Log($"{(turn == 0 ? "far" : "near")}: lies {Vector3.Distance(item.Position, start):0.0} m away after {Time.time - at:0.0} s");
            yield return new WaitForSeconds(1.5f);
            Picture(turn == 0 ? "decoy_far" : "decoy_near");
            yield return null;
            gm.Grenades.Clear();
        }

        // Smoke, 9 m ahead, with someone behind it.
        Vector3 eye = me.EyePosition, spot = OnGround(start + way * 9f), behind = OnGround(start + way * 16f);
        enemy.transform.position = behind;
        Log($"before the smoke: line of sight {Ballistics.HasLineOfSight(eye, enemy.ChestPosition)}, blocked {gm.Grenades.Blocks(eye, enemy.ChestPosition)}");
        Drop(gm, me, WeaponData.Smoke, spot + Vector3.up * 0.4f);
        yield return new WaitForSeconds(3f);
        float smokeAt = Time.time - 2.6f;
        Log($"smoke: blocked {gm.Grenades.Blocks(eye, enemy.ChestPosition)}, past it on the side {gm.Grenades.Blocks(eye, eye + Quaternion.Euler(0f, 40f, 0f) * way * 14f)}");
        Picture("smoke");
        yield return new WaitForSeconds(0.1f);
        gm.Player.Respawn(spot, yaw);
        yield return new WaitForSeconds(0.4f);
        Log($"inside it: {gm.Grenades.InsideSmoke(me.EyePosition):0.00}");
        Picture("smoke_inside");
        yield return new WaitForSeconds(0.1f);
        gm.Player.Respawn(OnGround(start + way * 4.2f), yaw);
        yield return new WaitForSeconds(0.3f);
        Picture("smoke_edge");
        yield return new WaitForSeconds(0.1f);
        gm.Player.Respawn(start, yaw);
        // Fire into smoke goes out.
        Drop(gm, me, WeaponData.Molotov, spot + Vector3.up * 0.6f);
        yield return new WaitForSeconds(0.6f);
        Log($"a molotov into the smoke: {gm.Grenades.Items.FindAll(g => g.Kind == GrenadeKind.Molotov).Count} fires");
        while (gm.Grenades.Items.Exists(g => g.Kind == GrenadeKind.Smoke) && Time.time - smokeAt < 25f) yield return null;
        Log($"the smoke was there for {Time.time - smokeAt:0.0} s; blocked now {gm.Grenades.Blocks(eye, enemy.ChestPosition)}");

        // Fire at someone's feet, then smoke on it.
        enemy.transform.position = spot;
        enemy.Health = 100;
        enemy.Armor = 100;
        Drop(gm, me, WeaponData.Molotov, spot + Vector3.up * 0.6f + way * 0.5f);
        string burning = "";
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSeconds(0.4f);
            burning += $" {enemy.Health}";
            if (i == 2) Picture("fire");
        }
        Log($"in the fire, health every 0.4 s:{burning}; armor {enemy.Armor}; the feed says {(gm.KillFeed.Count > 0 ? gm.KillFeed[gm.KillFeed.Count - 1].Weapon : "-")}");
        Drop(gm, me, WeaponData.Smoke, spot + Vector3.up * 0.4f + way * 1f);
        yield return new WaitForSeconds(1.2f);
        Log($"smoke on the fire: {gm.Grenades.Items.FindAll(g => g.Kind == GrenadeKind.Molotov).Count} fires left");
        gm.Grenades.Clear();

        // Flashes: ahead, beside, behind.
        foreach (var (name, angle) in new[] { ("ahead", 0f), ("beside", 90f), ("behind", 180f) })
        {
            gm.Player.Respawn(start, yaw + angle);
            yield return new WaitForSeconds(0.3f);
            Drop(gm, enemy, WeaponData.Flash, start + way * 6f + Vector3.up * 1f);
            float from = Time.time;
            while (gm.Grenades.Blind <= 0f && Time.time - from < 2.2f) yield return null;
            float most = gm.Grenades.Blind;
            yield return new WaitForSeconds(0.1f);
            if (name == "ahead") Picture("flash");
            float since = Time.time;
            while (gm.Grenades.Blind > 0.02f && Time.time - since < 6f) yield return null;
            Log($"flash {name}: {most:0.00} white, sees again after {Time.time - since + 0.1f:0.0} s");
            gm.Grenades.Clear();
        }

        // Someone else holding each kind, seen from in front.
        gm.Player.Respawn(start, yaw);
        enemy = bots.Find(b => b.IsAlive && b.Team != me.Team) ?? bots.Find(b => b.IsAlive);
        if (enemy != null)
        {
            enemy.transform.SetPositionAndRotation(OnGround(start + way * 2.1f), Quaternion.Euler(0f, yaw + 150f, 0f));
            enemy.TakeAllGrenades();
            foreach (var grenade in WeaponData.Grenades) enemy.AddGrenade(grenade);
            foreach (var grenade in WeaponData.Grenades)
            {
                enemy.EquipGrenade(grenade.Grenade);
                yield return new WaitForSeconds(0.35f);
                Picture("other_" + grenade.Id);
                yield return new WaitForSeconds(0.1f);
            }
        }
        GameInput.Fake = null;
        Finish();
    }
}

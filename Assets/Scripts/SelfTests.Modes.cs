using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// More checks for -ds-test. "run": what each hiding bot of hide and seek does when the seeker (this player, -ds-seeker me)
/// stands behind it, and then in its view. "fourth": everyone is found one after the other, and every fourth one seeks too (this
/// player, or a guest, is the fourth when a bot seeks). "free": the kills that unlock free skins. "big": a match with many
/// players (-ds-players 30v30, or 500v500, with the warm-up): how long it takes until everyone is there, whether anyone starts
/// inside another, how fast it runs, and its scoreboard. "limit": how many players this account may have in a team, with the
/// admins' setting off and on (without -ds-players). "volume": how loud the game and a voice come out at several volumes (as the
/// host of a LAN game with a guest in it: elsewhere no voices are played).
/// </summary>
public static partial class SelfTests
{
    static IEnumerator MoreTests(GameManager gm) =>
        running == "run" ? TestRun(gm) : running == "fourth" ? TestFourth(gm) : running == "free" ? TestFree(gm)
        : running == "big" ? TestBig(gm) : running == "limit" ? TestLimit(gm) : running == "volume" ? TestVolume(gm) : null;

    // ----------------------------------------------------------------- the game's volume

    // How loud the game's own sounds and a voice are in the mix that goes to the loudspeaker, with the volume set to several
    // values: the voice must stay as loud as it is. The loudspeaker itself is silent meanwhile, and time runs as fast as it can.
    static IEnumerator TestVolume(GameManager gm)
    {
#if UNITY_WEBGL
        yield return null;
#else
        FreezeBots(gm);
        float before = GameSettings.Volume;
        yield return new WaitForSeconds(1f);
        int channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
        Time.captureFramerate = 50;
        AudioRenderer.Start();
        foreach (int percent in new[] { 100, 75, 50, 25, 10, 0, 100 })
        {
            GameSettings.VolumeThisRun(percent / 100f);
            string text = $"volume {percent}% (listener {AudioListener.volume:0.000}):";
            for (int voice = 0; voice < 2; voice++)
            {
                double sum = 0;
                int count = 0;
                float phase = 0f, next = 0f;
                for (float from = Time.time; Time.time - from < 2f;)   // the last 0.6 s are for the sounds to die away
                {
                    float now = Time.time - from;
                    if (now < 1.4f && voice == 1)
                    {
                        var frame = new byte[Mathf.RoundToInt(Time.deltaTime * VoiceChat.SampleRate)];
                        for (int i = 0; i < frame.Length; i++) frame[i] = MuLaw.Encode(0.3f * Mathf.Sin(phase += 2f * Mathf.PI * 440f / VoiceChat.SampleRate));
                        VoiceChat.Instance.Receive("Tester", frame, 0, frame.Length);
                    }
                    else if (now < 1.4f && Time.time >= next)
                    {
                        next = Time.time + 0.08f;
                        SoundFX.Play(SoundFX.Beep, Vector3.zero, 0.8f, 1f, false);
                    }
                    var heard = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * channels, Unity.Collections.Allocator.Temp);
                    AudioRenderer.Render(heard);
                    if (now > 0.4f && now < 1.4f)
                    {
                        foreach (float s in heard) sum += s * s;
                        count += heard.Length;
                    }
                    heard.Dispose();
                    yield return null;
                }
                text += $"  {(voice == 1 ? "a voice" : "the game")} {Math.Sqrt(sum / Math.Max(1, count)):0.0000}";
            }
            Log(text);
        }
        AudioRenderer.Stop();
        Time.captureFramerate = 0;
        GameSettings.VolumeThisRun(before);
#endif
        Finish();
    }

    // ----------------------------------------------------------------- hide and seek

    // Ground near someone, that far away and that far (degrees) from where they look, from where both see each other.
    static Vector3? PlaceNear(Combatant c, float least, float most, float fromAngle, float toAngle)
    {
        for (int i = 0; i < 500; i++)
        {
            float angle = UnityEngine.Random.Range(fromAngle, toAngle) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            Vector3 way = Quaternion.Euler(0f, c.transform.eulerAngles.y + angle, 0f) * Vector3.forward;
            if (NavMesh.SamplePosition(c.transform.position + way * UnityEngine.Random.Range(least, most), out var ground, 1f, NavMesh.AllAreas)
                && Ballistics.CanSee(c.EyePosition, ground.position + Vector3.up * 1.2f)) return ground.position;
        }
        return null;
    }

    static IEnumerator TestRun(GameManager gm)
    {
        var me = gm.Player.Self;
        while (gm.Hiding) yield return null;
        Vector3 home = me.transform.position;
        int runs = 0, seen = 0, stays = 0, behind = 0;
        float reactions = 0f, gained = 0f;
        foreach (var c in new List<Combatant>(gm.Combatants))
        {
            if (c == me || !c.IsAlive || c.Team != Team.Terrorists || !c.TryGetComponent<BotController>(out var bot)) continue;
            gm.Player.Respawn(home, 0f);
            for (float until = Time.time + 25f; Time.time < until && !(bot.IsHidden && !bot.RunsFromSeeker);) yield return null;
            string text = $"{c.DisplayName}, hidden {bot.IsHidden}";
            if (PlaceNear(c, 6f, 12f, 130f, 180f) is Vector3 back)
            {
                Vector3 was = c.transform.position;
                gm.Player.Respawn(back, 0f);
                yield return new WaitForSeconds(2.5f);
                bool stayed = !bot.RunsFromSeeker && (c.transform.position - was).magnitude < 0.5f;
                behind++;
                if (stayed) stays++;
                text += $"; me {(back - was).magnitude:0} m behind it: {(stayed ? "stays" : $"MOVES {(c.transform.position - was).magnitude:0.0} m, runs {bot.RunsFromSeeker}")}";
                if (!stayed)
                {
                    gm.Player.Respawn(home, 0f);
                    for (float until = Time.time + 25f; Time.time < until && !(bot.IsHidden && !bot.RunsFromSeeker);) yield return null;
                }
            }
            if (!(PlaceNear(c, 9f, 28f, 0f, 35f) is Vector3 front))
            {
                Log(text + "; no place in its view");
                continue;
            }
            Vector3 from = c.transform.position;
            float at = Time.time, reaction = -1f, hiddenAfter = -1f, nearest = float.MaxValue;
            gm.Player.Respawn(front, Mathf.Atan2(from.x - front.x, from.z - front.z) * Mathf.Rad2Deg);
            seen++;
            while (Time.time < at + 7f && c.IsAlive)
            {
                if (reaction < 0f && bot.RunsFromSeeker && (c.transform.position - from).sqrMagnitude > 0.04f) reaction = Time.time - at;
                nearest = Mathf.Min(nearest, (c.transform.position - front).magnitude);
                if (reaction >= 0f && hiddenAfter < 0f && !Ballistics.CanSee(me.EyePosition, c.ChestPosition)) hiddenAfter = Time.time - at;
                yield return null;
            }
            float before = (from - front).magnitude, after = (c.transform.position - front).magnitude;
            if (reaction >= 0f) { runs++; reactions += reaction; gained += after - before; }
            Log($"{text}; me {before:0} m in front: {(reaction < 0f ? "DOES NOT RUN" : $"runs after {reaction:0.00} s")}, {(hiddenAfter < 0f ? "STILL IN SIGHT" : $"out of sight after {hiddenAfter:0.0} s")}, "
                + $"7 s later {after:0} m from me (nearest {nearest:0}), {(c.transform.position - from).magnitude:0} m from where it was");
        }
        var watch = new System.Diagnostics.Stopwatch();
        int asked = 0;
        foreach (var c in gm.Combatants)
            if (c != me && c.IsAlive && c.TryGetComponent<BotController>(out var bot))
                for (int i = 0; i < 5; i++, asked++)
                {
                    watch.Start();
                    gm.PickEscape(bot, new List<Combatant> { me });
                    watch.Stop();
                }
        Log($"{gm.Difficulty} bots on {gm.Map.Name}: {runs} of {seen} ran from a seeker in view (after {reactions / Mathf.Max(1, runs):0.00} s, {gained / Mathf.Max(1, runs):0} m farther away 7 s later), {stays} of {behind} stayed with one behind them; choosing where to: {watch.Elapsed.TotalMilliseconds / Mathf.Max(1, asked):0.0} ms");
        Finish();
    }

    static string Who(GameManager gm, Team team) => string.Join(", ", gm.Combatants.FindAll(c => c.Team == team && c.IsAlive).ConvertAll(c => c.DisplayName));

    static IEnumerator TestFourth(GameManager gm)
    {
        var me = gm.Player != null ? gm.Player.Self : null;
        for (int rounds = 0; rounds < 2 && gm.State != MatchState.MatchOver; rounds++)
        {
            int round = gm.Round;
            while (gm.Hiding) yield return null;
            yield return new WaitForSeconds(0.5f);
            var order = gm.Combatants.FindAll(c => c.Team == Team.Terrorists && c.IsAlive);
            var person = order.Find(c => c.IsHuman && !c.IsPlayer) ?? order.Find(c => c.IsPlayer);
            if (person != null && order.Count > 3)
            {
                order.Remove(person);
                order.Insert(3, person);
            }
            Log($"round {round}: {Who(gm, Team.Swat)} seeks, {order.Count} hide");
            for (int i = 0; i < order.Count && gm.State == MatchState.Live; i++)
            {
                var c = order[i];
                var seekers = gm.Seekers;
                c.TakeExplosion(seekers[i % seekers.Count], WeaponData.Usp, 500f);
                float at = Time.time;
                yield return new WaitForSeconds(0.2f);
                Log($"found {i + 1}: {c.DisplayName}{(c == me ? " (me)" : "")}, alive {c.IsAlive}: \"{(Time.time < gm.MessageUntil ? gm.Message : gm.Banner?.Replace('\n', '|'))}\"; hidden: {Who(gm, Team.Terrorists)}");
                if (c == me) Picture($"found_{round}");
                if (i % 4 != 3 || gm.State != MatchState.Live) continue;
                while (Time.time < at + 6f && !(c.IsAlive && c.Team == Team.Swat)) yield return null;
                float near = float.MaxValue;
                foreach (var spawn in gm.Map.SwatSpawns) near = Mathf.Min(near, (spawn - c.transform.position).magnitude);
                Log($"... {(c.IsAlive && c.Team == Team.Swat ? $"seeks after {Time.time - at:0.0} s" : "DOES NOT COME BACK")}: size {c.Size}, {Guns(c)}, {c.Health} HP, {near:0.0} m from a SWAT place; seekers: {Who(gm, Team.Swat)}");
                yield return new WaitForSeconds(0.5f);
                if (c == me) Picture($"seeks_{round}");
            }
            while (gm.State == MatchState.Live && gm.Round == round) yield return null;
            Log($"round {round} is over: \"{gm.Banner?.Replace('\n', '|')}\"; points: {string.Join(", ", gm.Combatants.ConvertAll(c => $"{c.DisplayName} {c.Money}"))}; T {gm.TerroristWins} - {gm.SwatWins} SWAT");
            Picture($"over_{round}");
            while (gm.Round == round && gm.State != MatchState.MatchOver && gm.State != MatchState.Menu) yield return null;
        }
        yield return new WaitForSeconds(1f);
        Log($"next: {Who(gm, Team.Swat)} seeks, sizes {string.Join(" ", gm.Combatants.ConvertAll(c => c.Size.ToString()))}");
        Finish();
    }

    // ----------------------------------------------------------------- the free skins

    static IEnumerator TestFree(GameManager gm)
    {
        var me = gm.Player.Self;
        FreezeBots(gm);
        string State(WeaponData weapon) => $"{FreeSkins.Kills(weapon)}/{FreeSkins.Needed(weapon)}, ready {FreeSkins.Ready(weapon)}, saved \"{WeaponSkins.Saved(FreeSkins.KeyOf(weapon))}\", wears {WeaponSkins.Equipped(weapon)?.Name}";
        Combatant Alive(Team team) => gm.Combatants.Find(c => c != me && c.IsAlive && c.Team == team);
        Team enemies = me.Team == Team.Swat ? Team.Terrorists : Team.Swat;
        foreach (var weapon in new[] { WeaponData.Ak47, WeaponData.Knife })
        {
            var free = WeaponSkins.For(weapon).FindAll(FreeSkins.IsFree);
            Log($"{weapon.Name}: {free.Count} free ({string.Join(", ", free.ConvertAll(s => s.Name + (WeaponSkins.CanUse(s) ? " (his)" : "")))}); {State(weapon)}");
            for (int i = 1; i <= FreeSkins.Needed(weapon) + 1; i++)
            {
                Alive(enemies)?.TakeExplosion(me, weapon, 500f);
                yield return new WaitForSeconds(0.3f);
                Log($"kill {i}: {State(weapon)}");
                if (i == FreeSkins.Needed(weapon)) Picture("note_" + weapon.Id);
            }
            var locked = free.FindAll(s => !WeaponSkins.CanUse(s));
            if (locked.Count < 2) continue;
            Log($"putting on {locked[1].Name} without unlocking it: {WeaponSkins.Equip(weapon, locked[1])}");
            Log($"unlock {locked[1].Name}: {FreeSkins.Unlock(locked[1])}, put on: {WeaponSkins.Equip(weapon, locked[1])}; {State(weapon)}");
            bool again = FreeSkins.Unlock(locked[0]);
            Log($"unlock {locked[0].Name} at once: {again}; {State(weapon)}");
            WeaponSkins.Equip(weapon, WeaponSkins.DefaultFor(weapon));
            Log($"the default look on again; {locked[1].Name} stays his: {WeaponSkins.CanUse(locked[1])}; {State(weapon)}");
        }
        var friend = Alive(me.Team);
        int kills = FreeSkins.Kills(WeaponData.Ak47);
        if (friend != null) gm.OnKilled(friend, me, WeaponData.Ak47, false);
        Log($"a teammate killed: {FreeSkins.Kills(WeaponData.Ak47) - kills} more");
        yield return new WaitForSeconds(1f);
        Finish();
    }

    // ----------------------------------------------------------------- many players

    static IEnumerator TestLimit(GameManager gm)
    {
        bool was = GameSettings.NoPlayerLimit;
        int t = gm.TerroristCount, s = gm.SwatCount;
        foreach (bool off in new[] { false, true, false })
        {
            GameSettings.SetNoPlayerLimit(off);
            if (off || !was) gm.SetTeamCounts(30, 25);
            string typed = $"{gm.TerroristCount} against {gm.SwatCount}";
            gm.StartMatch();
            yield return new WaitForSeconds(1f);
            Log($"admin {gm.Online.IsAdmin}, the setting {(off ? "on" : "off")}: up to {gm.MaxInTeam} in a team; 30 against 25 becomes {typed}, and the match has "
                + $"{gm.Combatants.FindAll(c => c.Team == Team.Terrorists).Count} against {gm.Combatants.FindAll(c => c.Team == Team.Swat).Count}");
        }
        GameSettings.SetNoPlayerLimit(true);
        gm.SetTeamCounts(30, 25);
        GameSettings.SetNoPlayerLimit(false);   // 30 against 25 is still in the menu when the limit comes back
        gm.StartMatch();
        yield return new WaitForSeconds(1f);
        Log($"the setting off again with those numbers still there: {gm.TerroristCount} against {gm.SwatCount}, the match has {gm.Combatants.Count} players");
        GameSettings.SetNoPlayerLimit(was);
        gm.SetTeamCounts(t, s);
        Finish();
    }

    static IEnumerator TestBig(GameManager gm)
    {
        GameInput.Fake = new GameInput.Pretend();
        float started = Time.realtimeSinceStartup, slowest = 0f;
        gm.StartMatch();   // again, to look at the start places before anyone walks away
        Log($"started in {Time.realtimeSinceStartup - started:0.0} s: {gm.Combatants.Count} players are there, {gm.StillToCome} still to come");
        yield return null;
        if (gm.StillToCome > 0)
        {
            Picture("coming");
            while (gm.StillToCome > 0 && Time.realtimeSinceStartup - started < 240f)
            {
                yield return null;
                slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
            }
            Log($"{gm.Combatants.Count} are there after {Time.realtimeSinceStartup - started:0.0} s, the slowest frame until then {slowest * 1000f:0} ms; {gm.StillToCome} still to come");
        }
        while (gm.Warmup && gm.State != MatchState.Freeze) yield return null;
        yield return null;
        var all = gm.Combatants;
        float nearest = float.MaxValue, outside = 0f;
        int inside = 0;
        for (int i = 0; i < all.Count; i++)
        {
            bool terrorist = all[i].Team == Team.Terrorists;
            var zone = terrorist ? gm.Map.TerroristBuyZone : gm.Map.SwatBuyZone;
            outside = Mathf.Max(outside, (zone.ClosestPoint(all[i].transform.position) - all[i].transform.position).magnitude);
            for (int j = 0; j < i; j++)
            {
                float apart = (all[i].transform.position - all[j].transform.position).magnitude;
                nearest = Mathf.Min(nearest, apart);
                if (apart < 0.5f) inside++;
            }
        }
        int t = all.FindAll(c => c.Team == Team.Terrorists).Count;
        Log($"{t} against {all.Count - t} ({gm.Mode}) on {gm.Map.Name}: the nearest two start {nearest:0.00} m apart, {inside} pairs inside each other; at most {outside:0.0} m outside the buy zone");
        yield return new WaitForSeconds(1f);
        Picture("start");
        while (gm.State == MatchState.Freeze || gm.Hiding) yield return null;
        yield return new WaitForSeconds(4f);
        float longest = 0f, began = Time.realtimeSinceStartup;
        int frames = 0;
        while (Time.realtimeSinceStartup < began + 12f)
        {
            yield return null;
            frames++;
            longest = Mathf.Max(longest, Time.unscaledDeltaTime);
        }
        Log($"{frames / (Time.realtimeSinceStartup - began):0} frames a second, the longest {longest * 1000f:0} ms; alive {gm.AliveCount(Team.Terrorists)} against {gm.AliveCount(Team.Swat)}");
        Picture("play");
        yield return null;
        GameInput.Fake.Scores = true;
        yield return new WaitForSeconds(0.5f);
        Picture("scores");
        yield return new WaitForSeconds(0.5f);
        GameInput.Fake = null;
        Finish();
    }
}

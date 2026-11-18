using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// The Christmas plan's climbing game test (Tools/christmas/plan.json, climbing.game_test), played by pretend
/// controls instead of by hand: -ds-climb-test [screenshot folder]. A test tool kept OUTSIDE Assets (it is not part of
/// the game): copy it into Assets/Scripts for a test build (DesertStrikeSetup.BuildWindowsWithHiddenMaps), then run
///     LowStrike.exe -ds-map christmas -ds-autostart -ds-side terrorists -ds-players 1v1 -ds-closed-site off
///                   -ds-no-warmup -ds-hold knife -ds-background -ds-climb-test C:\shots -ds-quit-after 300
/// The enemy bot is switched off, the player kept alive, and the bots' copying of players (PlayerTactics) switched
/// off, so the teleporting test player is not saved as a "real player's way" in the game's data folder. Three kinds of
/// tries, each logged as "[ClimbTest] ...":
///  - stays: the player is put just above a hut's roof, a tier of the big tree, a lamp's ball, a snowman's hat, the
///    crib's roof and a stall's cloth (as if he had flown there and stopped flying): does he stay up there?
///  - jump: how high one jump lifts the feet on flat snow (the plan's model says 1.09 m);
///  - reach: running jumps (knife out, the fastest) from the best places to start from (the ground, the 0.8 m crates,
///    the hay cart's load, the tree's plinth) towards a hut's roof, the tree, a lamp and a stall's cloth, each with a
///    short and a long run-up: does he get onto it? He stops running as soon as he lands, and a try counts as "UP
///    THERE" if he ever stood at the goal's height. (The model says only the 0.8 m crate and the cart's load are
///    reachable here: those two tries check that the test itself works.)
/// Positions are in the village file's Blender metres (x east, y north, z up) and turned into the game's here.
/// </summary>
public class ClimbTest : MonoBehaviour
{
    // A try: where the player starts (feet), towards where he runs, how far he runs before jumping (0: no jump, he only
    // drops onto the spot), and the height his feet must stay at or above to count as "up there".
    struct Try
    {
        public string Name;
        public Vector3 Start, Towards;
        public float RunUp, Goal;
        public Try(string name, Vector3 start, Vector3 towards, float runUp, float goal)
        {
            Name = name; Start = start; Towards = towards; RunUp = runUp; Goal = goal;
        }
    }

    string shots;
    int shot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartIfAsked()
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-ds-climb-test");
        if (at < 0) return;
        var test = new GameObject("ClimbTest").AddComponent<ClimbTest>();
        if (at + 1 < args.Length && !args[at + 1].StartsWith("-")) test.shots = args[at + 1];
        DontDestroyOnLoad(test.gameObject);
    }

    /// <summary>The game's position of a Blender point (the map is turned half round and centred: T spawn (90, -9)
    /// is (40, 41) in the game).</summary>
    static Vector3 G(float x, float y, float z) => new Vector3(x - 50f, z, y + 50f);

    static List<Try> Tries()
    {
        var all = new List<Try>
        {
            // Stays: dropped 0.3 m above the spot (RunUp 0), "up" if his feet stay above Goal.
            new Try("stays on hut_1's front roof", G(42.95f, -38.72f, 4.25f), G(42.53f, -38.04f, 0f), 0f, 2.5f),
            new Try("stays on hut_5's back roof", G(66.13f, -45.67f, 4.35f), G(65.55f, -45.83f, 0f), 0f, 2.5f),
            new Try("stays on the big tree's lowest tier", G(52.8f, -50.2f, 3.7f), G(51f, -50.2f, 0f), 0f, 2.5f),
            new Try("stays on market lamp 4's ball", G(61.49f, -50.5f, 2.95f), G(61f, -50.5f, 0f), 0f, 2.3f),
            new Try("stays on the market snowman's hat", G(53.42f, -35.19f, 2.25f), G(53f, -35f, 0f), 0f, 1.6f),
            new Try("stays on the crib's roof", G(13.0f, -9.9f, 4.1f), G(13f, -10.6f, 0f), 0f, 2.5f),
            new Try("stays on the NW stall's cloth", G(44.0f, -44.5f, 2.8f), G(44f, -45f, 0f), 0f, 2.2f),
            // Jump: on flat snow west of the market, straight up (RunUp -1).
            new Try("jump on flat snow", G(27f, -57f, 0.05f), G(27f, -50f, 0f), -1f, 99f),
            // Reach (should work): onto the 0.8 m crate and onto the hay cart (its bed 1.3 m, the load on it 1.8 m).
            new Try("reach crate_ne from the ground", G(57.8f, -50.0f, 0.05f), G(57.8f, -47.0f, 0f), 2.4f, 0.7f),
            new Try("reach the hay cart from the ground", G(48.0f, -58.0f, 0.05f), G(44.5f, -56.0f, 0f), 3.2f, 1.2f),
            // Reach (should fail): the plan keeps these out of a jump from everything round them.
            new Try("reach the big tree from the hay cart's load", G(44.3f, -56.2f, 1.85f), G(51f, -50.2f, 0f), 1.0f, 2.5f),
            new Try("reach hut_3's roof from the hay cart's load", G(44.9f, -56.1f, 1.85f), G(36.28f, -52.79f, 0f), 1.0f, 2.5f),
            new Try("reach market lamp 3 from the hay cart's load", G(44.2f, -55.6f, 1.85f), G(47.51f, -61.23f, 0f), 1.0f, 2.3f),
            new Try("reach the NW stall's cloth from crate_nw", G(42.82f, -46.98f, 0.85f), G(44f, -44.5f, 0f), 0.8f, 2.2f),
            new Try("reach the NE stall's cloth from crate_ne", G(58.02f, -47.34f, 0.85f), G(56.5f, -45f, 0f), 0.8f, 2.2f),
            new Try("reach the big tree from its plinth", G(51f, -53.05f, 0.4f), G(51f, -50.2f, 0f), 0.3f, 2.5f),
            new Try("reach market lamp 1 from the ground", G(46.24f, -41.2f, 0.05f), G(46.24f, -38.08f, 0f), 2.9f, 2.3f),
            new Try("reach hut_5's roof from the ground", G(62.0f, -44.9f, 0.05f), G(65.55f, -45.83f, 0f), 2.6f, 2.5f),
            new Try("reach hut_1's roof from its gift pile", G(44.05f, -37.09f, 0.55f), G(42.53f, -38.04f, 0f), 0.5f, 2.5f),
        };
        return all;
    }

    IEnumerator Start()
    {
        // Every reach try from the ground twice: with its own run-up and with one twice as long, started further back
        // (full speed before the jump). From a raised start the edge decides where he jumps.
        var tries = new List<Try>();
        foreach (var t in Tries())
        {
            tries.Add(t);
            Vector3 back = t.Towards - t.Start;
            back.y = 0f;
            if (t.RunUp > 0f && t.Start.y < 0.2f)
                tries.Add(new Try(t.Name + " (long run-up)", t.Start - back.normalized * t.RunUp, t.Towards, 2f * t.RunUp, t.Goal));
        }
        Debug.Log($"[ClimbTest] {tries.Count} tries");
        int done = 0;
        while (done < tries.Count)
        {
            var gm = GameManager.Instance;
            if (PlayerTactics.Instance != null) PlayerTactics.Instance.enabled = false;
            if (gm == null || gm.State != MatchState.Live || gm.Player == null || !gm.Player.Self.IsAlive)
            {
                yield return null;
                continue;
            }
            int round = gm.Round;
            var result = new string[1];
            yield return Play(tries[done], result);
            if (gm.Round != round || gm.State != MatchState.Live) continue;   // the round ended under it: again
            Debug.Log($"[ClimbTest] {tries[done].Name}: {result[0]}");
            if (shots != null) ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"climb_{shot++:00}.png"));
            done++;
            yield return new WaitForSeconds(0.3f);
        }
        GameInput.Fake = null;
        Debug.Log("[ClimbTest] done");
        yield return new WaitForSeconds(1f);
        GameManager.Instance.QuitGame();
    }

    // Plays one try with pretend controls and writes what happened into result[0].
    IEnumerator Play(Try t, string[] result)
    {
        var player = GameManager.Instance.Player;
        var body = player.GetComponent<CharacterController>();
        Vector3 flat = t.Towards - t.Start;
        flat.y = 0f;
        float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        var input = new GameInput.Pretend();
        GameInput.Fake = input;
        player.Respawn(t.Start, yaw);
        float ground = t.Start.y, highest = t.Start.y, stood = float.MinValue;
        // Feet height every frame: the highest at all, and the highest he stood at (on the ground, not in a jump).
        System.Action<float> note = h =>
        {
            highest = Mathf.Max(highest, h);
            if (body.isGrounded) stood = Mathf.Max(stood, h);
        };
        if (t.RunUp == 0f)
        {
            // Stays: no input at all; wait and see where he ends up.
            yield return new WaitForSeconds(0.5f);
            stood = float.MinValue;
            yield return Watch(player, 2f, note);
        }
        else
        {
            yield return new WaitForSeconds(0.4f);
            ground = player.transform.position.y;
            stood = float.MinValue;
            Vector3 from = player.transform.position;
            if (t.RunUp > 0f) input.Move = new Vector2(0f, 1f);
            float jumpedAt = -1f, began = Time.time;
            while (Time.time - began < 4f)
            {
                note(player.transform.position.y);
                if (jumpedAt < 0f && body.isGrounded && (t.RunUp < 0f || TimeToJump(player.transform, from, t.RunUp)))
                {
                    input.Jump = true;
                    jumpedAt = Time.time;
                }
                else if (jumpedAt >= 0f)
                {
                    input.Jump = false;
                    input.Crouch = Time.time - jumpedAt > 0.15f && !body.isGrounded;   // a crouch-jump, as players do
                    // Landed: stop running, so he does not run on and off the far side of what he landed on.
                    if (Time.time - jumpedAt > 0.25f && body.isGrounded) input.Move = Vector2.zero;
                    if (Time.time - jumpedAt > 1.5f) break;
                }
                yield return null;
            }
            input.Move = Vector2.zero;
            input.Crouch = false;
            yield return Watch(player, 1f, note);
        }
        Vector3 end = player.transform.position;
        string where = $"stood at most at {stood:0.00} m, feet at most {highest:0.00} m ({highest - ground:0.00} above the start), " +
                       $"ends at ({end.x + 50f:0.00}, {end.z - 50f:0.00}, {end.y:0.00}) {(body.isGrounded ? "standing" : "in the air")}";
        // A stays try counts where he ends (still up there after 2.5 s); a reach try whether he ever stood up there.
        bool up = t.RunUp == 0f ? end.y >= t.Goal && body.isGrounded : stood >= t.Goal;
        result[0] = t.RunUp < 0f ? $"jump lifts the feet {highest - ground:0.00} m" : up ? $"UP THERE ({where})" : $"not up ({where})";
        GameInput.Fake = null;
    }

    // Jump at an edge (no floor 0.45 m ahead within 0.3 m down), before an obstacle (something 0.9 m ahead at knee
    // height), or after running RunUp metres, whichever comes first.
    static bool TimeToJump(Transform player, Vector3 from, float runUp)
    {
        Vector3 p = player.position, ahead = player.forward;
        const int mask = Ballistics.EnvironmentMask;
        bool floorAhead = Physics.Raycast(p + ahead * 0.45f + Vector3.up * 0.3f, Vector3.down, 0.6f, mask, QueryTriggerInteraction.Ignore);
        bool blocked = Physics.Raycast(p + Vector3.up * 0.3f, ahead, 0.9f, mask, QueryTriggerInteraction.Ignore);
        Vector3 gone = p - from;
        gone.y = 0f;
        return !floorAhead || blocked || gone.magnitude >= runUp;
    }

    static IEnumerator Watch(PlayerController player, float seconds, Action<float> height)
    {
        for (float end = Time.time + seconds; Time.time < end;)
        {
            height(player.transform.position.y);
            yield return null;
        }
    }

    // The enemy bot stands still and the player cannot die: nothing but the tries happens.
    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Player == null) return;
        if (gm.Player.Self.IsAlive) gm.Player.Self.Health = 100;
        foreach (var bot in FindObjectsByType<BotController>(FindObjectsSortMode.None)) bot.enabled = false;
    }
}

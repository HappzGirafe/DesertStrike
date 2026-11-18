using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// The Christmas map's contrast check (the gameplay reviews: at night a player is dark on dark in front of the big
/// tree's skirt, the huts' plank walls, the barn behind site A, and the crates and the church's south wall behind
/// site B): -ds-contrast-test [screenshot folder]. A test tool
/// kept OUTSIDE Assets like ClimbTest: copy it into Assets/Scripts for a test build, then run
///     LowStrike.exe -ds-map christmas -ds-autostart -ds-side terrorists -ds-players 1v1 -ds-closed-site off
///                   -ds-no-warmup -ds-give awp -ds-hold primary -ds-background -ds-contrast-test C:\shots
///                   -ds-quit-after 120
/// (-ds-side swat shows a Terrorist instead of a SWAT; the AWP, unscoped, has no crosshair over the bot). The enemy
/// bot is stood, switched off, in front of each background and the player looks at him from a lane 7-10 m away,
/// with the mouse and keys shut out; each pose is a screenshot and a
///     [Contrast] pose: body x,y,w,h head x,y,w,h left x,y,w,h right x,y,w,h
/// line with the picture's pixel boxes (top-left origin) of his chest, his head and the background beside him on both
/// sides from 0.6 to 1.9 m up, for sample.ps1 to measure (the review asked for the background to be at least twice as
/// bright as the player). The bots' copying of players is switched off, so nothing is saved in the game's data folder.
/// Positions are in the village file's Blender metres (x east, y north), as in ClimbTest.
/// </summary>
public class ContrastTest : MonoBehaviour
{
    struct Pose
    {
        public string Name;
        public Vector3 Bot, Eye;
        public Pose(string name, float botX, float botY, float eyeX, float eyeY)
        {
            Name = name;
            Bot = G(botX, botY, 0.1f);
            Eye = G(eyeX, eyeY, 0.1f);
        }
    }

    // Where the bot stands (just in front of the background) and where the player looks at him from.
    static readonly Pose[] Poses =
    {
        new Pose("tree skirt from the SWAT lane (south-west)", 49.75f, -53.26f, 47f, -60f),
        new Pose("tree skirt from the T lane (north-east)", 53.18f, -47.72f, 60f, -40f),
        new Pose("tree skirt from the lane to A (east)", 53.98f, -51.63f, 61f, -55f),
        new Pose("tree skirt from huts 2 and 3 (west)", 47.78f, -49.49f, 41f, -48f),
        new Pose("hut 5's front", 63.71f, -46.32f, 55.89f, -48.42f),
        new Pose("hut 5's south side", 66.15f, -48.05f, 68.4f, -56.4f),
        new Pose("hut 5's north side", 64.95f, -43.61f, 62.7f, -35.2f),
        new Pose("hut 1's west side", 40.83f, -39.1f, 34.05f, -43.34f),
        new Pose("hut 3's south side", 35.7f, -54.95f, 37.3f, -62.8f),
        new Pose("the barn behind site A", 81f, -82.2f, 81f, -73f),
        // Site B from the lane that comes from the market (fix round 2): the crates stacked on B, with the church's
        // south wall beyond them, and a player on B with only the church's south wall behind him.
        new Pose("B crates against the church, from the market lane", 28.28f, -29.88f, 33.43f, -37.86f),
        new Pose("the church's south wall behind site B", 17f, -27f, 22.83f, -34.5f),
    };

    string shots;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartIfAsked()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-ds-contrast-test");
        if (at < 0) return;
        var test = new GameObject("ContrastTest").AddComponent<ContrastTest>();
        if (at + 1 < args.Length && !args[at + 1].StartsWith("-")) test.shots = args[at + 1];
        DontDestroyOnLoad(test.gameObject);
    }

    /// <summary>The game's position of a Blender point (the map is turned half round and centred).</summary>
    static Vector3 G(float x, float y, float z) => new Vector3(x - 50f, z, y + 50f);

    static float Yaw(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

    IEnumerator Start()
    {
        Debug.Log($"[Contrast] {Poses.Length} poses");
        int done = 0;
        while (done < Poses.Length)
        {
            var gm = GameManager.Instance;
            if (PlayerTactics.Instance != null) PlayerTactics.Instance.enabled = false;
            var bot = FindAnyObjectByType<BotController>();
            if (gm == null || gm.State != MatchState.Live || gm.Player == null || !gm.Player.Self.IsAlive || bot == null)
            {
                yield return null;
                continue;
            }
            GameInput.Fake ??= new GameInput.Pretend();   // the real mouse would turn the view away from the bot
            int round = gm.Round;
            var pose = Poses[done];
            bot.Respawn(pose.Bot, Yaw(pose.Bot, pose.Eye));
            gm.Player.Respawn(pose.Eye, Yaw(pose.Eye, pose.Bot));
            yield return new WaitForSeconds(0.8f);
            if (gm.Round != round || gm.State != MatchState.Live) continue;   // the round ended under it: again
            var cam = Camera.main;
            Vector3 feet = bot.transform.position;
            Debug.Log($"[Contrast] {pose.Name}: body {Box(cam, feet, 0f, 0.12f, 0.95f, 1.4f)} head {Box(cam, feet, 0f, 0.08f, 1.55f, 1.72f)} " +
                      $"left {Box(cam, feet, -0.75f, 0.2f, 0.6f, 1.9f)} right {Box(cam, feet, 0.75f, 0.2f, 0.6f, 1.9f)} " +
                      $"at {Vector3.Distance(cam.transform.position, feet):0.0} m");
            if (shots != null) ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"contrast_{done:00}.png"));
            done++;
            yield return new WaitForSeconds(0.3f);
        }
        GameInput.Fake = null;
        Debug.Log("[Contrast] done");
        yield return new WaitForSeconds(1f);
        GameManager.Instance.QuitGame();
    }

    // The pixel box (x, y, w, h; the picture's top-left origin) round a part of the bot or beside him: `side` metres to
    // the camera's right of his middle, `half` metres either side of that, from `low` to `high` metres above his feet.
    // Through the viewport (0..1), because the camera may draw a smaller picture than the screen (RenderScaler).
    static string Box(Camera cam, Vector3 feet, float side, float half, float low, float high)
    {
        Vector3 right = cam.transform.right;
        right.y = 0f;
        right.Normalize();
        Vector3 a = cam.WorldToViewportPoint(feet + right * (side - half) + Vector3.up * high);
        Vector3 b = cam.WorldToViewportPoint(feet + right * (side + half) + Vector3.up * low);
        int x0 = Mathf.RoundToInt(Mathf.Min(a.x, b.x) * Screen.width), x1 = Mathf.RoundToInt(Mathf.Max(a.x, b.x) * Screen.width);
        int y0 = Mathf.RoundToInt((1f - Mathf.Max(a.y, b.y)) * Screen.height), y1 = Mathf.RoundToInt((1f - Mathf.Min(a.y, b.y)) * Screen.height);
        return $"{x0},{y0},{Mathf.Max(1, x1 - x0)},{Mathf.Max(1, y1 - y0)}";
    }

    // The bot stands still and the player cannot die: nothing but the poses happens.
    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Player == null) return;
        if (gm.Player.Self.IsAlive) gm.Player.Self.Health = 100;
        foreach (var bot in FindObjectsByType<BotController>(FindObjectsSortMode.None)) bot.enabled = false;
    }
}

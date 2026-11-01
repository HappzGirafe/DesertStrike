using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Gyro aim on phones and tablets (Settings, off to start with): turning the phone turns the view, on top of the finger
/// look. Turned left (anticlockwise about the world's vertical, seen from above) the player turns left; tipped so its
/// back points higher, the view looks up. It works however the phone is held, landscape either way or portrait: the
/// world's vertical comes from gravity as the phone feels it, and the tip is about the screen's level axis, so the
/// phone's own roll does nothing. At sensitivity 1 a degree of the phone is a degree of the view
/// (<see cref="LookSettings.GyroSensitivity"/>; scoped, times the scope's share too). The app reads Unity's gyroscope,
/// on only while gyro aim is (it costs battery); the browser version, where Unity's gyroscope does not work, reads the
/// page's orientation events (Plugins/WebGL/WebGyro.jslib), which an iPhone or iPad sends only once the player allowed
/// them during a touch.
/// </summary>
public static class GyroAim
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void WebGyroStart();
    [DllImport("__Internal")] static extern void WebGyroStop();
    [DllImport("__Internal")] static extern int WebGyroState();
    [DllImport("__Internal")] static extern float WebGyroTakeYaw();
    [DllImport("__Internal")] static extern float WebGyroTakePitch();
    static bool Web => true;
#else
    static void WebGyroStart() { }
    static void WebGyroStop() { }
    static int WebGyroState() => 0;
    static float WebGyroTakeYaw() => 0f;
    static float WebGyroTakePitch() => 0f;
    static bool Web => false;
#endif

    // What the browser says (WebGyroState), as WebGyro.jslib numbers it.
    const int WebNeedsTap = 1, WebAsking = 2, WebDenied = 5, WebNoData = 6;

    const float SettleTime = 0.3f;    // seconds after switching on before the readings are trusted
    const float Deadband = 0.5f;      // degrees a second the app's gyroscope may creep by with the phone held still
    const float MaxStep = 0.1f;       // the longest frame counted whole (a hitch is not a big turn)

    static bool running;              // the gyroscope (or the browser's events) on
    static float settleUntil;
    static int takenFrame = -10;      // the last frame the view took a turn

    /// <summary>Gyro aim can be set: on a phone or tablet (the app, or the browser version on one).</summary>
    public static bool Offered => TouchControls.TouchScreen && !Application.isBatchMode;

    /// <summary>False on a phone or tablet without a gyroscope (the browser version finds out by listening).</summary>
    public static bool Supported => Web || SystemInfo.supportsGyroscope;

    /// <summary>The gyroscope on or off to match the setting (at start, and whenever the setting changes).</summary>
    public static void Sync()
    {
        bool want = LookSettings.GyroOn && Offered && Supported;
        if (want == running) return;
        running = want;
        settleUntil = Time.unscaledTime + SettleTime;   // its first readings can be old or empty
        takenFrame = -10;
        if (Web)
        {
            if (want) WebGyroStart();
            else WebGyroStop();
        }
        else Input.gyro.enabled = want;
    }

    /// <summary>
    /// What the player should know about gyro aim, shown with the setting: why it cannot work or what it waits for, or
    /// null when all is well. <paramref name="problem"/>: it cannot work as things are (rather than waiting for a tap).
    /// </summary>
    public static string Note(out bool problem)
    {
        problem = true;
        if (!Offered) return null;
        if (!Supported) return "This device has no gyroscope.";
        int state = Web && LookSettings.GyroOn ? WebGyroState() : 0;
        problem = state == WebDenied || state == WebNoData;
        switch (state)
        {
            case WebNeedsTap: return "Tap the screen once to allow motion.";
            case WebAsking: return "Allow motion in the browser's question.";
            // Only an iPhone or iPad asks. It keeps the answer for the site until the browser app quits (a reload is
            // answered "no" at once, without asking), so the note must say to close the app. Short: two lines in Settings.
            case WebDenied: return "Motion was not allowed. Close the browser app fully, then open the game again.";
            case WebNoData: return "This browser gives no motion data.";
            default: return null;
        }
    }

    /// <summary>
    /// How far the phone turned since the last frame, as a turn of the view in degrees (x to the right, y up) times
    /// <paramref name="sensitivity"/>; zero without gyro aim. Only the player's view asks, and only while it may turn
    /// (alive, in a round, no menu, not paused), so after a frame it did not ask in it starts afresh: what the phone did
    /// meanwhile is dropped, not made up for with a jump.
    /// </summary>
    public static Vector2 Take(float sensitivity)
    {
        if (!running || !GameInput.Touch || GameInput.Fake != null)
        {
            takenFrame = -10;
            return Vector2.zero;
        }
        bool carriesOn = takenFrame == Time.frameCount - 1 && Time.unscaledTime >= settleUntil;
        takenFrame = Time.frameCount;
        // Read every frame (the browser's turns add up until taken), and kept only when carrying on.
        Vector2 turn = Web ? new Vector2(-WebGyroTakeYaw(), WebGyroTakePitch()) : AppTurn();
        if (!carriesOn || !float.IsFinite(turn.x) || !float.IsFinite(turn.y)) return Vector2.zero;
        return turn * sensitivity;
    }

    // The app: the gyroscope's rate now (radians a second about the phone's own axes: x to the screen's right, y to its
    // top, z out of it; positive is anticlockwise looking down from the axis's tip, the right-hand rule) over this
    // frame, split into the turn about the world's vertical and the tip about the screen's level axis. Turning left
    // is negative x (the view's yaw grows to the right), the back pointing higher positive y.
    static Vector2 AppTurn()
    {
        var gyro = Input.gyro;
        // Unity gives gravity pointing down (in g), as the accelerometer: should a phone give it the other way, the
        // accelerometer settles which way is down; without a gravity sensor it does on its own (it shakes more).
        Vector3 down = gyro.gravity, felt = Input.acceleration;
        if (down.sqrMagnitude < 0.01f) down = felt;
        else if (Vector3.Dot(down, felt) < 0f) down = -down;
        if (down.sqrMagnitude < 0.01f) return Vector2.zero;
        Vector3 up = -down.normalized;
        Vector3 rate = gyro.rotationRateUnbiased * Mathf.Rad2Deg;
        float dt = Mathf.Min(Time.unscaledDeltaTime, MaxStep);

        // Anticlockwise about the vertical, seen from above, is a turn to the left.
        float yaw = -Still(Vector3.Dot(rate, up)) * dt;
        // The screen's level axis, pointing to its right: the vertical crossed with the axis out of the screen. A phone
        // lying (almost) flat has none, and its tipping is left alone. About it, anticlockwise brings the top edge
        // towards the player, so the back points higher: the view looks up.
        Vector3 right = Vector3.Cross(up, Vector3.forward);
        float pitch = right.sqrMagnitude > 0.04f ? Still(Vector3.Dot(rate, right.normalized)) * dt : 0f;
        return new Vector2(yaw, pitch);
    }

    // A phone held still does not creep the view; a real turn loses only this little.
    static float Still(float rate) => Mathf.Sign(rate) * Mathf.Max(0f, Mathf.Abs(rate) - Deadband);
}

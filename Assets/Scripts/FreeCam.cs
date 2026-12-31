using UnityEngine;

/// <summary>
/// "/freecam" in the console, for every player (not only admins): the camera leaves the player and flies on its own.
/// WASD (a phone's stick) moves it the way it looks, Space / Ctrl (jump / crouch) up and down, Shift slowly; the mouse
/// (a drag on a phone) turns it. It goes through walls. The player stays where they stood and does nothing meanwhile
/// (bots can still shoot them). "/freecam" again, or "/freecam off", brings the view back. Not in the tutorial.
/// Against bots it flies anywhere. In LAN games and online rooms it stays on a leash round the player (their eyes, or
/// where it started once they are dead): at most Reach metres away sideways, Reach up and Below down, so it cannot
/// be flown across the map to find the enemy.
/// </summary>
public static class FreeCam
{
    const float Speed = 8f, SlowSpeed = 2.5f, ClimbSpeed = 6f, Fov = 75f;
    public const float Reach = 10f;      // LAN and online: how far sideways and up from the player
    const float Below = 1.5f;            // and how far down (from the eyes: about the floor)

    public static bool On { get; private set; }
    static float yaw, pitch;
    static Vector3 anchor;               // the leash's middle (LAN and online)

    /// <summary>Why freecam cannot be used right now (an English text; GameUI translates it), or null.</summary>
    public static string Refusal(GameManager gm)
    {
        if (gm == null || gm.State == MatchState.Menu) return "Freecam works in a match.";
        if (gm.Tutorial != null) return "No freecam in the tutorial.";
        if (gm.Mode == GameMode.HideAndSeek) return "No freecam in hide and seek.";
        return null;
    }

    /// <summary>A LAN game or an online room (this game hosts it or joined it): the camera stays near the player.</summary>
    public static bool Leashed(GameManager gm) => gm != null && gm.Net != null && gm.Net.Role != NetSession.Mode.Off;

    /// <summary>The console's "/freecam" (<paramref name="turnOn"/> null: on or off), "/freecam on" and "/freecam off".</summary>
    public static string Command(GameManager gm, bool? turnOn)
    {
        if (!(turnOn ?? !On))
        {
            if (!On) return "Freecam is off.";
            TurnOff(gm);
            return "Freecam off.";
        }
        if (On) return "Freecam is on: type /freecam again to go back.";
        string refusal = Refusal(gm);
        if (refusal != null) return refusal;
        // It starts where the view is, looking the same way.
        var view = gm.MainCamera.transform;
        anchor = view.position;
        yaw = view.eulerAngles.y;
        pitch = Mathf.Clamp(view.eulerAngles.x > 180f ? view.eulerAngles.x - 360f : view.eulerAngles.x, -89f, 89f);
        On = true;
        gm.ConsoleOpen = false;   // straight into flying: an open console would take the keys
        Debug.Log($"[FreeCam] On{(Leashed(gm) ? " (within 10 m: LAN or online)" : "")}");
        // In a browser C, not Ctrl: Ctrl + W would close the tab (GameInput.CrouchOnC).
        string keys = GameInput.Touch ? "Freecam on: the stick flies, JUMP goes up, CROUCH down. /freecam again goes back."
                    : GameInput.CrouchOnC ? "Freecam on: WASD flies, Space goes up, C down, Shift slowly. /freecam again goes back."
                    : "Freecam on: WASD flies, Space goes up, Ctrl down, Shift slowly. /freecam again goes back.";
        // Two sentences: each translated on its own (the console translates a line only when it is one known text).
        return Leashed(gm) ? Loc.T(keys) + " " + Loc.T("In LAN and online games it stays within 10 m of you.") : keys;
    }

    /// <summary>Back to the normal view: in the player's head if they are alive, else the spectator camera.</summary>
    public static void TurnOff(GameManager gm)
    {
        if (!On) return;
        On = false;
        Debug.Log("[FreeCam] Off");
        if (gm != null && gm.Player != null) gm.Player.ResumeView();
    }

    /// <summary>Every frame of a match while it is on (GameManager.LateUpdate): flies the camera, or turns freecam off
    /// where it is not allowed (back in the menu, the tutorial).</summary>
    public static void Fly(GameManager gm)
    {
        if (Refusal(gm) != null)
        {
            TurnOff(gm);
            return;
        }
        var player = gm.Player;
        if (player != null) player.LeaveView();   // a new round puts the camera back in the head: out again
        // The leash follows a living player (a new round moves them to their spawn); once they are dead it stays put.
        if (player != null && player.Self.IsAlive) anchor = player.EyePosition;
        var cam = gm.MainCamera;
        cam.fieldOfView = Fov;

        // Keys and mouse only during a round, like the player's own (at the match's end the mouse is for its buttons).
        bool inRound = gm.State == MatchState.Freeze || gm.State == MatchState.Live || gm.State == MatchState.RoundEnd;
        if (inRound && !gm.IsPaused && !gm.ConsoleOpen && !gm.BuyMenuOpen)
        {
            Vector2 look = GameInput.Look(PlayerController.MouseSensitivity);
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -89f, 89f);
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector2 stick = Vector2.ClampMagnitude(GameInput.Move, 1f);
            // A phone's CROUCH is a toggle for walking (it stays on, after dying too): here it goes down only while held.
            bool down = GameInput.Fake == null && GameInput.Touch ? TouchControls.Held(TouchButton.Crouch) : GameInput.CrouchHeld;
            float climb = (GameInput.JumpHeld ? 1f : 0f) - (down ? 1f : 0f);
            float speed = GameInput.WalkHeld ? SlowSpeed : Speed;
            // Real time, so a slowed or sped up game (tests) does not change how it flies; a frame after a hitch (a
            // map or shader loading) moves it a tenth of a second at most, not metres in one jump.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            cam.transform.position += (rotation * new Vector3(stick.x, 0f, stick.y) * speed + Vector3.up * climb * ClimbSpeed) * dt;
            cam.transform.rotation = rotation;
        }
        if (Leashed(gm)) cam.transform.position = Leash(cam.transform.position, anchor);
    }

    /// <summary>A point kept within Reach metres sideways of the anchor, Reach above it and Below under it.</summary>
    public static Vector3 Leash(Vector3 point, Vector3 middle)
    {
        Vector3 offset = point - middle;
        var side = Vector2.ClampMagnitude(new Vector2(offset.x, offset.z), Reach);
        return middle + new Vector3(side.x, Mathf.Clamp(offset.y, -Below, Reach), side.y);
    }
}

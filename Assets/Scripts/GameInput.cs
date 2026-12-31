using UnityEngine;

/// <summary>
/// What the player asks for this frame: from the keyboard and mouse, or on a phone or tablet from the on-screen
/// controls (<see cref="TouchControls"/>). Everything that reads the player's input goes through here.
/// </summary>
public static class GameInput
{
    public static bool Touch => TouchControls.Active;

    /// <summary>Tests only (-ds-tutorial-test): pretend controls, read instead of the keyboard and mouse while set.</summary>
    public class Pretend { public Vector2 Move, Look; public bool Jump, Crouch, Fire, AltFire, Grenade, Use, Buy, Scores; }
    public static Pretend Fake;

    /// <summary>-1..1 sideways (x) and forward (y). A phone's stick pushed a little walks slowly and silently.</summary>
    public static Vector2 Move => Fake != null ? Fake.Move : Touch ? TouchControls.Move : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));

    /// <summary>How far to turn this frame (x right, y up), scaled by the sensitivity setting.</summary>
    public static Vector2 Look(float sensitivity) =>
        Fake != null ? Fake.Look : Touch ? TouchControls.LookPixels * (0.055f * sensitivity)
              : new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * sensitivity;

    public static bool FireHeld => Fake != null ? Fake.Fire : Touch ? TouchControls.Held(TouchButton.Fire) : Input.GetMouseButton(0);
    public static bool FireDown => Fake != null ? Fake.Fire : Touch ? TouchControls.Down(TouchButton.Fire) : Input.GetMouseButtonDown(0);

    /// <summary>Right click: scope (AWP) or semi/full-auto (TEC-DC9, M1911); with a grenade a near throw.</summary>
    public static bool AltFireDown => Fake != null ? Fake.AltFire : Touch ? TouchControls.Down(TouchButton.Scope) : Input.GetMouseButtonDown(1);
    public static bool AltFireHeld => Fake != null ? Fake.AltFire : Touch ? TouchControls.Held(TouchButton.Scope) : Input.GetMouseButton(1);

    /// <summary>4: a grenade into the hands, pressed again the next kind (the phone's grenade button, there with a grenade to
    /// take out).</summary>
    public static bool GrenadeDown => Fake != null ? Fake.Grenade : Touch ? TouchControls.Down(TouchButton.Grenade) : Input.GetKeyDown(KeyCode.Alpha4);

    public static bool JumpDown => Fake != null ? Fake.Jump : Touch ? TouchControls.Down(TouchButton.Jump) : Input.GetKeyDown(KeyCode.Space);
    /// <summary>Jump held (flying up, Cheats).</summary>
    public static bool JumpHeld => Fake != null ? Fake.Jump : Touch ? TouchControls.Held(TouchButton.Jump) : Input.GetKey(KeyCode.Space);
    /// <summary>` (the key left of 1): the console in a match (on a phone: CONSOLE in the pause menu).</summary>
    public static bool ConsoleDown => Input.GetKeyDown(KeyCode.BackQuote);
    /// <summary>Ctrl or C. In a browser C is the one to tell players: Ctrl + W closes the tab (browsers keep that for themselves).</summary>
    public static bool CrouchHeld => Fake != null ? Fake.Crouch : Touch ? TouchControls.Crouched : Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
    /// <summary>The crouch key the help texts name: C in the browser, Ctrl elsewhere.</summary>
    public static bool CrouchOnC => Application.platform == RuntimePlatform.WebGLPlayer;
    public static bool WalkHeld => !Touch && Input.GetKey(KeyCode.LeftShift);
    public static bool ReloadDown => Touch ? TouchControls.Down(TouchButton.Reload) : Input.GetKeyDown(KeyCode.R);
    /// <summary>F: look the gun in hand over (the inspect). On a phone an INSPECT button the player adds in Settings.</summary>
    public static bool InspectDown => Touch ? TouchControls.Down(TouchButton.Inspect) : Input.GetKeyDown(KeyCode.F);

    /// <summary>A weapon slot picked directly (keys 1 / 2 / 3), or null.</summary>
    public static WeaponSlot? SlotDown
    {
        get
        {
            if (Touch) return null;
            if (Input.GetKeyDown(KeyCode.Alpha1)) return WeaponSlot.Primary;
            if (Input.GetKeyDown(KeyCode.Alpha2)) return WeaponSlot.Secondary;
            if (Input.GetKeyDown(KeyCode.Alpha3)) return WeaponSlot.Knife;
            return null;
        }
    }

    public static bool LastWeaponDown => !Touch && Input.GetKeyDown(KeyCode.Q);

    /// <summary>+1 next weapon, -1 previous (mouse wheel, or the phone's weapon button), 0 none.</summary>
    public static int WeaponCycle
    {
        get
        {
            if (Touch) return TouchControls.Down(TouchButton.Switch) ? 1 : 0;
            float wheel = Input.GetAxis("Mouse ScrollWheel");
            return wheel > 0f ? -1 : wheel < 0f ? 1 : 0;
        }
    }

    /// <summary>E: plant or defuse the bomb (held).</summary>
    public static bool UseHeld => Fake != null ? Fake.Use : Touch ? TouchControls.Held(TouchButton.Use) : Input.GetKey(KeyCode.E);
    /// <summary>E pressed: takes a gun from the ground (swapping it for the one carried).</summary>
    public static bool UseDown => Touch ? TouchControls.Down(TouchButton.Use) : Input.GetKeyDown(KeyCode.E);
    /// <summary>G: drops the gun in hand; with the knife in hand, the bomb.</summary>
    public static bool DropDown => Touch ? TouchControls.Down(TouchButton.Drop) : Input.GetKeyDown(KeyCode.G);
    public static bool BuyDown => Fake != null ? Fake.Buy : Touch ? TouchControls.Down(TouchButton.Buy) : Input.GetKeyDown(KeyCode.B);
    public static bool ScoresHeld => Fake != null ? Fake.Scores : Touch ? TouchControls.Held(TouchButton.Scores) : Input.GetKey(KeyCode.Tab);

    /// <summary>Esc, a phone's pause button, or Android's back button (which Unity reports as Escape).</summary>
    public static bool PauseDown => Input.GetKeyDown(KeyCode.Escape) || (Touch && TouchControls.Down(TouchButton.Pause));

    public static bool TalkHeld => Touch ? TouchControls.Held(TouchButton.Talk) : Input.GetKey(VoiceChat.TalkKey);
    public static bool TalkDown => Touch ? TouchControls.Down(TouchButton.Talk) : Input.GetKeyDown(VoiceChat.TalkKey);

    /// <summary>Spectating: the next or the previous player (left / right click, or the arrows on a phone).</summary>
    public static bool SpectateNextDown => Touch ? TouchControls.Down(TouchButton.Next) : Input.GetMouseButtonDown(0);
    public static bool SpectatePreviousDown => Touch ? TouchControls.Down(TouchButton.Previous) : Input.GetMouseButtonDown(1);

    // Names of the controls for hints on screen.
    public static string UseName => Touch ? "USE" : "E";
    public static string BuyName => Touch ? "BUY" : "B";
    public static string DropName => Touch ? "DROP" : "G";
    public static string TalkName => Touch ? "MIC" : "V";
}

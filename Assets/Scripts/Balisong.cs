using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using Ease = ViewModelInspect.Ease;

/// <summary>
/// The Balisong knife skin (Skins/Knife/Balisong): a butterfly knife made in code. Its two handles swing round the
/// blade's tang on their own pins, the safe handle over the spine and the bite handle under the edge (the one the edge
/// closes on), so they never pass through the blade or each other. It is held open: both handles closed together behind
/// the blade and the latch shut. So it shows on bots, in the menus and in the hand at rest; in the first-person hand it
/// flips open as it comes out (two openings that take turns) and does tricks on F, a different one each press
/// (<see cref="IViewModelMoves"/>, asked by PlayerController), with the sounds of its handles, latch and spins.
/// Its meshes are made once and shared, so every bot can carry one for free, and it stays disabled while nothing plays.
/// </summary>
public class Balisong : MonoBehaviour, IViewModelMoves
{
    /// <summary>The skin's folder name.</summary>
    public const string SkinId = "Balisong";

    public static bool IsBalisong(WeaponData weapon, WeaponSkin skin) =>
        weapon != null && weapon.IsMelee && skin != null && skin.Id.EndsWith(SkinId, StringComparison.OrdinalIgnoreCase);   // and "Gold Balisong"

    // Sizes in the weapon root's space (metres; x right, y up, z forward), close to the box knife's: the tip at z 0.23
    // and the handles where the hand holds the box knife's grip.
    const float PinZ = 0.062f;            // the two pivot pins through the tang ...
    const float PinY = 0.011f;            // ... this far above (safe handle) and below (bite handle) the middle; each
                                          // handle is 2 * PinY tall with its pin in the middle
    const float HandleLength = 0.19f;     // pin to butt
    const float WallIn = 0.0045f, WallOut = 0.0095f;   // each handle's two side walls, either side of the blade
    const float Web = 0.0025f;            // the strip joining a handle's walls, on its side toward the other handle
    const float BladeLength = 0.168f;     // pin to tip
    const float Thick = 0.00275f;         // half the blade's thickness at the spine
    const float LatchOpen = -100f;        // degrees the latch swings out past the butt when it lets go

    static readonly Vector3 SafePin = new Vector3(0f, PinY, PinZ), BitePin = new Vector3(0f, -PinY, PinZ);
    static readonly Vector3 LatchPin = new Vector3(0f, -0.4f * PinY, -HandleLength + 0.008f);   // in the bite handle
    static readonly Vector3 GripCentre = new Vector3(0f, 0f, PinZ - 0.095f);   // the knife turns in the hand about this
    static readonly Vector3 Finger = new Vector3(0f, 0f, PinZ - 0.016f);       // and spins (a fan) about this
    static readonly Vector3 Middle = new Vector3(0f, 0f, PinZ - 0.02f);        // tossed open, it turns about this
    static readonly Vector3 OnHandle = new Vector3(0f, 0f, -0.065f);           // the hand on the safe handle (its space)
    static readonly Vector3 HeldGrip = SafePin + OnHandle;                     // the same as held

    // How it sits in the hand, like the default knife: tipped up and turned a little to show its side (degrees, about the
    // grip), then moved back and down (metres). Here, not in skin.json: a game without this code builds the skin from its
    // pack with the plain knife's model, which this turn does not suit.
    static readonly Vector3 HeldTurn = new Vector3(-15f, -15f, 0f), HeldShift = new Vector3(-0.01f, -0.03f, -0.05f);

    /// <summary>Where the hand holds the knife, in the view model's space (PlayerController puts the glove there): on the
    /// safe handle, or, while the knife is tossed, where the hand let go of it.</summary>
    internal Vector3 GripPosition(Transform viewModel)
    {
        Vector3 grip = safe.TransformPoint(OnHandle);
        if (free > 0f) grip = Vector3.Lerp(grip, blade.parent.TransformPoint(restGrip), free);
        return viewModel.InverseTransformPoint(grip);
    }

    static Mesh bladeMesh, pinsMesh, safeMesh, biteMesh, latchMesh;
    static readonly Material[] plain = new Material[3];   // per SkinPart, where the skin leaves the part alone

    /// <summary>
    /// Builds the balisong under <paramref name="root"/> (WeaponModels.Build's), painted with <paramref name="skin"/>:
    /// the blade with Main, the handles with Grip, the pins, latch and the handles' accents with Detail. Returns where
    /// the muzzle goes (the box knife's place).
    /// </summary>
    internal static Vector3 Build(Transform root, WeaponSkin skin)
    {
        if (bladeMesh == null || safeMesh == null || biteMesh == null || pinsMesh == null || latchMesh == null)
        {
            bladeMesh = MakeBlade();
            safeMesh = MakeHandle(true);
            biteMesh = MakeHandle(false);
            pinsMesh = MakePins();
            latchMesh = MakeLatch();
        }
        Material blade = Paint(skin, SkinPart.Main), grip = Paint(skin, SkinPart.Grip), detail = Paint(skin, SkinPart.Detail);

        // Its held pose, with skin.json's "rotation" and "offset" (or -ds-rotate / -ds-offset) on top, turned about the grip
        // like the other knives' models.
        var place = new GameObject("Balisong").transform;
        place.SetParent(root, false);
        Quaternion turn = Quaternion.Euler(skin != null ? skin.Rotation : Vector3.zero) * Quaternion.Euler(HeldTurn);
        place.localRotation = turn;
        place.localPosition = GripCentre - turn * GripCentre + HeldShift + (skin != null ? skin.Offset : Vector3.zero);

        var knife = root.gameObject.AddComponent<Balisong>();
        knife.blade = Part("Blade", place, Vector3.zero, bladeMesh, blade);
        Part("Pins", knife.blade, Vector3.zero, pinsMesh, detail);
        knife.safe = Part("SafeHandle", knife.blade, SafePin, safeMesh, grip, detail);
        knife.bite = Part("BiteHandle", knife.blade, BitePin, biteMesh, grip, detail);
        knife.latch = Part("Latch", knife.bite, LatchPin, latchMesh, detail);
        knife.enabled = false;   // nothing to do until the view model asks (bots' and the menus' never are)
        ReadTestArgs();
        if (testMove != null && root.parent != null && root.parent.name == "ViewModel") knife.HoldTestMoment();
        return new Vector3(0f, 0.02f, 0.23f);
    }

    static Transform Part(string name, Transform parent, Vector3 position, Mesh mesh, params Material[] materials)
    {
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        part.GetComponent<MeshRenderer>().sharedMaterials = materials;
        return part.transform;
    }

    // The skin's material for the part (its picture, colour, shine, glow), else a steel blade, dark anodised handles and
    // blue pins, latch and accents.
    static Material Paint(WeaponSkin skin, SkinPart part)
    {
        var material = WeaponSkins.MaterialFor(skin, part);
        if (material != null) return material;
        int i = (int)part;
        if (plain[i] == null)
            plain[i] = part == SkinPart.Main ? Effects.SurfaceMaterial(new Color(0.78f, 0.8f, 0.84f), null, 0.72f, 0.8f)
                     : part == SkinPart.Grip ? Effects.SurfaceMaterial(new Color(0.12f, 0.13f, 0.16f), null, 0.5f, 0.6f)
                     : Effects.SurfaceMaterial(new Color(0.16f, 0.6f, 1f), null, 0.55f, 0.6f);
        return plain[i];
    }

    // ----------------------------------------------------------------- moves in the hand

    // Each move is keys (seconds, value) per channel, eased from each key to the next. The hand holds the safe handle.
    // Safe and Bite: each handle's angle from the blade (0: open, together behind it; 180: closed along it). Latch: 0 shut,
    // 1 open (it only shuts with both handles open together: Pose keeps it open otherwise). X Y Z: the knife moved in the
    // hand (metres). Pitch Yaw Roll: turned about the grip (degrees, Unity's Euler angles): pitch turns it in the plane
    // the handles swing in, yaw turns that plane toward the camera so the flips show (on top of the held pose's own turn,
    // HeldTurn (-15, -15, 0): about 60 degrees side on in all), roll 90 lays that plane flat.
    // Spin: turned in that plane about the finger just behind the pins (a fan, a twirl), before the rest.
    // Tossed: Free is how far the hand has let go (0 to 1; it stays where it would hold the knife without the next ones),
    // AirSpin turns the knife in the handles' plane about its middle (end over end; laid flat, a helicopter) and AirX AirY
    // AirZ move it off the hand (metres, in the held pose's space: y up).
    const int Safe = 0, Bite = 1, Latch = 2, X = 3, Y = 4, Z = 5, Pitch = 6, Yaw = 7, Roll = 8, Spin = 9, Free = 10,
              AirSpin = 11, AirX = 12, AirY = 13, AirZ = 14, Channels = 15;

    // Turns: a move started over another one takes the short way round to them (whole turns look the same).
    static bool IsTurn(int channel) => channel >= Pitch && channel <= Spin || channel == AirSpin;

    struct Key
    {
        public float Time, Value;
        public Ease Ease;   // how it gets here from the key before
    }

    static Key K(float time, float value, Ease ease = Ease.InOut) => new Key { Time = time, Value = value, Ease = ease };

    sealed class Move
    {
        public readonly string Name;   // for -ds-balisong
        public readonly float Length;
        readonly Key[][] channels = new Key[Channels][];

        public Move(string name, float length, Key[] safe = null, Key[] bite = null, Key[] latch = null, Key[] x = null,
                    Key[] y = null, Key[] z = null, Key[] pitch = null, Key[] yaw = null, Key[] roll = null, Key[] spin = null,
                    Key[] free = null, Key[] airSpin = null, Key[] airX = null, Key[] airY = null, Key[] airZ = null)
        {
            Name = name;
            Length = length;
            channels[Safe] = safe;
            channels[Bite] = bite;
            channels[Latch] = latch;
            channels[X] = x;
            channels[Y] = y;
            channels[Z] = z;
            channels[Pitch] = pitch;
            channels[Yaw] = yaw;
            channels[Roll] = roll;
            channels[Spin] = spin;
            channels[Free] = free;
            channels[AirSpin] = airSpin;
            channels[AirX] = airX;
            channels[AirY] = airY;
            channels[AirZ] = airZ;
        }

        public float Sample(int channel, float time)
        {
            var keys = channels[channel];
            if (keys == null) return 0f;
            if (time <= keys[0].Time) return keys[0].Value;
            for (int i = 1; i < keys.Length; i++)
            {
                if (time >= keys[i].Time) continue;
                Key from = keys[i - 1], to = keys[i];
                float u = (time - from.Time) / Mathf.Max(0.0001f, to.Time - from.Time);
                return Mathf.LerpUnclamped(from.Value, to.Value, ViewModelInspect.Eased(to.Ease, u));
            }
            return keys[keys.Length - 1].Value;
        }
    }

    // The draw, a basic opening: it comes out closed, held by the safe handle with its side toward you, and a flick swings
    // the blade out over the top with the bite handle, which carries on round under the blade into the palm; the latch shuts.
    static readonly Move Opening = new Move("draw", 0.8f,
        safe: new[] { K(0f, 180f), K(0.12f, 180f), K(0.36f, 0f) },
        bite: new[] { K(0f, 180f), K(0.3f, 180f), K(0.6f, 0f) },
        latch: new[] { K(0f, 1f), K(0.6f, 1f), K(0.74f, 0f) },
        y: new[] { K(0f, 0f), K(0.12f, -0.006f), K(0.36f, 0.024f), K(0.6f, 0.014f), K(0.8f, 0f) },
        z: new[] { K(0f, -0.02f), K(0.36f, 0.01f), K(0.8f, 0f) },
        pitch: new[] { K(0f, 14f), K(0.12f, -16f), K(0.36f, 16f), K(0.6f, -6f), K(0.8f, 0f) },
        yaw: new[] { K(0f, -40f), K(0.5f, -33f), K(0.8f, 0f) },
        roll: new[] { K(0f, 14f), K(0.8f, 0f) });

    // The inspect: turned side on and unlatched; closed (the bite handle swings out under the blade, then the blade and it
    // over the top into the palm); tossed, turning end over end once, and caught; flicked open again; spun twice round
    // the finger by the pins like a fan (the bite handle flaring a little); latched and turned back.
    static readonly Move Tricks = new Move("inspect", 3.6f,
        safe: new[] { K(0f, 0f), K(0.48f, 0f), K(0.8f, 180f), K(1.72f, 180f), K(1.96f, 0f) },
        bite: new[] { K(0f, 0f), K(0.3f, 0f), K(0.54f, 180f), K(1.88f, 180f), K(2.12f, 0f), K(2.34f, 16f), K(2.62f, 10f),
                      K(2.82f, 4f), K(2.95f, 0f) },
        latch: new[] { K(0.05f, 0f), K(0.22f, 1f), K(2.92f, 1f), K(3.12f, 0f) },
        x: new[] { K(0f, 0f), K(0.3f, -0.01f), K(2.85f, -0.012f), K(3.4f, 0f) },
        y: new[] { K(0f, 0f), K(0.3f, -0.004f), K(0.8f, -0.011f), K(0.92f, -0.024f), K(1.27f, 0.065f, Ease.Out),
                   K(1.62f, -0.011f, Ease.In), K(1.72f, -0.02f), K(1.96f, 0.004f), K(2.12f, 0f) },
        z: new[] { K(0f, 0f), K(0.92f, -0.01f), K(1.27f, 0.015f), K(1.62f, -0.006f), K(2f, 0f) },
        pitch: new[] { K(0f, 0f), K(0.3f, -6f), K(0.8f, -4f), K(0.92f, 14f), K(1.62f, -346f, Ease.Linear), K(1.72f, -362f),
                       K(1.96f, -352f), K(2.1f, -360f) },
        spin: new[] { K(2.1f, 0f), K(2.85f, -720f), K(2.98f, -725f), K(3.2f, -720f) },
        yaw: new[] { K(0f, 0f), K(0.3f, -47f), K(2.85f, -43f), K(3.4f, 0f) },
        roll: new[] { K(0f, 0f), K(0.3f, 8f), K(0.92f, 4f), K(1.62f, -6f), K(2.85f, 6f), K(3.4f, 0f) });

    // The second draw, a reverse opening with a twirl: it comes out closed; the bite handle flips up over the top to point
    // ahead, then the blade swings out over the top as that handle carries on round under it into the palm; a turn round
    // the finger, and the latch shuts.
    static readonly Move Reverse = new Move("draw2", 1.05f,
        safe: new[] { K(0f, 180f), K(0.3f, 180f), K(0.54f, 0f, Ease.In) },
        bite: new[] { K(0f, 180f), K(0.1f, 180f), K(0.32f, 0f, Ease.In) },
        latch: new[] { K(0f, 1f), K(0.86f, 1f), K(0.98f, 0f) },
        y: new[] { K(0f, 0f), K(0.32f, 0.02f), K(0.54f, 0.012f), K(1.05f, 0f) },
        z: new[] { K(0f, -0.02f), K(0.4f, 0.01f), K(1.05f, 0f) },
        pitch: new[] { K(0f, 14f), K(0.1f, -10f), K(0.32f, 12f), K(0.54f, -8f), K(0.75f, 3f), K(1.05f, 0f) },
        yaw: new[] { K(0f, -40f), K(0.8f, -38f), K(1.05f, 0f) },
        roll: new[] { K(0f, 14f), K(1.05f, 0f) },
        spin: new[] { K(0.56f, 0f), K(0.9f, -360f) });

    // The aerial: laid flat and unlatched, tossed up spinning flat twice like a helicopter and caught by the safe handle
    // (the bite handle, flared in the air, slaps shut); stood up again, its bite handle swung round under onto the edge
    // and back, and latched.
    static readonly Move Aerial = new Move("aerial", 3.5f,
        bite: new[] { K(0.52f, 0f), K(0.8f, 24f), K(1.26f, 20f), K(1.34f, 0f, Ease.In), K(2.1f, 0f), K(2.32f, 180f, Ease.In),
                      K(2.5f, 180f), K(2.72f, 0f, Ease.In) },
        latch: new[] { K(0.05f, 0f), K(0.2f, 1f), K(2.85f, 1f), K(3f, 0f) },
        x: new[] { K(0f, 0f), K(0.4f, -0.01f), K(1.34f, -0.01f), K(1.9f, -0.02f), K(2.9f, -0.016f), K(3.5f, 0f) },
        y: new[] { K(0f, 0f), K(0.36f, 0.012f), K(0.48f, -0.012f), K(0.56f, 0.006f), K(1.34f, 0.006f), K(1.44f, -0.016f),
                   K(1.7f, 0.01f), K(2.9f, 0.008f), K(3.5f, 0f) },
        pitch: new[] { K(0f, 0f), K(0.4f, -2f), K(1.34f, -2f), K(1.9f, -6f), K(2.9f, -4f), K(3.5f, 0f) },
        yaw: new[] { K(0f, 0f), K(0.4f, -55f), K(1.34f, -55f), K(1.9f, -46f), K(2.9f, -44f), K(3.5f, 0f) },
        roll: new[] { K(0f, 0f), K(0.4f, 88f), K(1.4f, 88f), K(1.9f, 6f), K(2.9f, 6f), K(3.5f, 0f) },
        free: new[] { K(0.5f, 0f), K(0.58f, 1f), K(1.28f, 1f), K(1.36f, 0f) },
        airSpin: new[] { K(0.52f, 0f), K(1.34f, -720f, Ease.Linear) },
        airX: new[] { K(0.52f, 0f), K(0.93f, -0.03f), K(1.34f, 0f) },
        airY: new[] { K(0.52f, 0f), K(0.93f, 0.2f, Ease.Out), K(1.34f, 0f, Ease.In) });

    // The chaplin: unlatched and closed (the bite handle swings under onto the edge, then the blade and it over the top
    // into the palm), twirled once round the finger like a cane, and opened the other way round: the bite handle flips up
    // over the top to point ahead, then swings on round under into the palm as the blade comes out over the top; latched.
    static readonly Move Chaplin = new Move("chaplin", 3.1f,
        safe: new[] { K(0f, 0f), K(0.44f, 0f), K(0.68f, 180f, Ease.In), K(1.72f, 180f), K(1.96f, 0f, Ease.In) },
        bite: new[] { K(0f, 0f), K(0.28f, 0f), K(0.5f, 180f, Ease.In), K(1.5f, 180f), K(1.72f, 0f, Ease.In) },
        latch: new[] { K(0.05f, 0f), K(0.2f, 1f), K(2.06f, 1f), K(2.2f, 0f) },
        x: new[] { K(0f, 0f), K(0.3f, -0.01f), K(2.4f, -0.012f), K(2.9f, 0f) },
        y: new[] { K(0f, 0f), K(0.3f, -0.004f), K(0.7f, 0.004f), K(1.4f, 0.01f), K(1.72f, 0.016f), K(1.96f, 0.004f),
                   K(2.3f, 0f) },
        pitch: new[] { K(0f, 0f), K(0.3f, -6f), K(0.7f, 8f), K(1.5f, 4f), K(1.72f, -10f), K(1.96f, 6f), K(2.3f, 0f) },
        yaw: new[] { K(0f, 0f), K(0.3f, -47f), K(2.4f, -44f), K(2.9f, 0f) },
        roll: new[] { K(0f, 0f), K(0.3f, 8f), K(2.4f, 6f), K(2.9f, 0f) },
        spin: new[] { K(0.74f, 0f), K(1.4f, -360f) },
        free: new[] { K(0.7f, 0f), K(0.8f, 1f), K(1.34f, 1f), K(1.44f, 0f) });

    // The twirl into a fan: unlatched and spun three times round the finger, faster and faster, the bite handle flung open
    // by it and slapping shut as it stops; then fanned: closed (under, then over the top) and flicked open again in a
    // breath; latched.
    static readonly Move Twirl = new Move("twirl", 3.3f,
        safe: new[] { K(0f, 0f), K(1.8f, 0f), K(2f, 180f, Ease.In), K(2.04f, 180f), K(2.22f, 0f, Ease.In) },
        bite: new[] { K(0f, 0f), K(0.35f, 0f), K(0.75f, 36f), K(1.35f, 42f), K(1.55f, 0f, Ease.In), K(1.66f, 0f),
                      K(1.86f, 180f, Ease.In), K(2.16f, 180f), K(2.36f, 0f, Ease.In) },
        latch: new[] { K(0.05f, 0f), K(0.2f, 1f), K(2.46f, 1f), K(2.6f, 0f) },
        x: new[] { K(0f, 0f), K(0.3f, -0.01f), K(2.6f, -0.012f), K(3.1f, 0f) },
        y: new[] { K(0f, 0f), K(0.3f, 0.004f), K(1.55f, 0.01f), K(2.4f, 0.004f), K(3.1f, 0f) },
        pitch: new[] { K(0f, 0f), K(0.3f, -6f), K(1.55f, -4f), K(2f, 6f), K(2.36f, -4f), K(3.1f, 0f) },
        yaw: new[] { K(0f, 0f), K(0.3f, -50f), K(2.6f, -44f), K(3.1f, 0f) },
        roll: new[] { K(0f, 0f), K(0.3f, 8f), K(2.6f, 6f), K(3.1f, 0f) },
        spin: new[] { K(0.35f, 0f), K(0.75f, -240f, Ease.In), K(1.35f, -960f, Ease.Linear), K(1.55f, -1080f, Ease.Out) },
        free: new[] { K(0.35f, 0f), K(0.6f, 0.7f), K(1.35f, 0.7f), K(1.55f, 0f) });

    // The draws take turns as the knife comes out, and the inspects on F, each press the next one. (Counted for the
    // class: the knife is built again each time it comes out.)
    static readonly Move[] Draws = { Opening, Reverse };
    static readonly Move[] Inspects = { Tricks, Aerial, Chaplin, Twirl };
    static int drawsDone, inspectsDone;

    // F again mid-trick: the new move's first moments ease over from where the knife is, instead of jumping.
    const float BlendTime = 0.15f;

    Transform blade, safe, bite, latch;
    Move playing;                                  // or null: held open
    bool inspecting;                               // playing one of the Inspects (else a draw)
    float time;                                    // how far into it
    bool holding;                                  // -ds-balisong: stays at its moment
    readonly float[] now = new float[Channels];    // the pose shown
    readonly float[] from = new float[Channels];   // the pose a move started from
    float shownSafe, shownBite, shownLatch;        // what Pose made of `now` (angles in their range, the latch as shut
    Quaternion shownTurn = Quaternion.identity;    // as the handles let it; the knife's turn as a whole) ...
    float free;                                    // ... how far the hand has let go of it ...
    Vector3 restGrip;                              // ... and where the hand is then (in the held pose's space)

    public float Draw() => Play(Draws[drawsDone++ % Draws.Length], false);

    public float Inspect() => Play(Inspects[inspectsDone++ % Inspects.Length], true);

    public void Stop()
    {
        if (holding) return;
        playing = null;
        enabled = false;
        Array.Clear(now, 0, Channels);
        Pose();
    }

    float Play(Move move, bool inspect)
    {
        if (holding)
        {
            HoldTestMoment();
            return move.Length;
        }
        bool blend = playing != null;   // a fresh draw starts closed at once: the knife is only now coming out
        for (int c = 0; c < Channels; c++)
        {
            float start = move.Sample(c, 0f);
            from[c] = !blend ? start : IsTurn(c) ? start + Mathf.DeltaAngle(start, now[c]) : now[c];
        }
        playing = move;
        inspecting = inspect;
        time = 0f;
        enabled = true;
        Sample();
        Pose();
        HeardFrom();
        return move.Length;
    }

    void Update()
    {
        if (holding)
        {
            ShowTestMoment();
            return;
        }
        if (playing == null)
        {
            enabled = false;
            return;
        }
        // Paused (a network game runs on behind the pause menu): it waits, like the hand that holds it.
        if (GameManager.Instance != null && GameManager.Instance.IsPaused) return;
        time += Time.deltaTime;
        float hold = inspecting ? ViewModelInspect.HoldInspectAt : ViewModelInspect.HoldDrawAt;
        if (hold >= 0f) time = Mathf.Min(time, hold);   // -ds-inspect / -ds-draw: it stops there, like the hand
        if (time >= playing.Length)
        {
            Stop();   // over: exactly the held pose
            return;
        }
        Sample();
        Pose();
        Listen(Time.deltaTime);
    }

    void Sample()
    {
        float blend = time < BlendTime ? ViewModelInspect.Eased(Ease.InOut, time / BlendTime) : 1f;
        for (int c = 0; c < Channels; c++)
            now[c] = Mathf.LerpUnclamped(from[c], playing.Sample(c, time), blend);
    }

    // Places the parts for `now`. The hand holds the safe handle, turned about the grip and moved; the blade hangs off
    // the safe handle's pin at its angle, the bite handle off the blade's other pin, and the latch off the bite handle's butt.
    // Tossed, the knife also turns about its middle and is moved off the hand, which stays where it let go.
    void Pose()
    {
        if (blade == null) return;
        shownSafe = Mathf.Clamp(now[Safe], 0f, 180f);
        shownBite = Mathf.Clamp(now[Bite], 0f, 180f);
        // The latch reaches across into the safe handle's butt, so it is open whenever the handles are apart.
        shownLatch = Mathf.Max(Mathf.Clamp01(now[Latch]), Mathf.Clamp01(Mathf.Max(shownSafe, shownBite) / 12f));
        Quaternion hand = Quaternion.Euler(now[Pitch], now[Yaw], now[Roll]), spin = Quaternion.Euler(now[Spin], 0f, 0f);
        Quaternion air = Quaternion.Euler(now[AirSpin], 0f, 0f);
        var moved = new Vector3(now[X], now[Y], now[Z]);
        Vector3 spun = Finger + spin * (SafePin - Finger);
        Vector3 aloft = Middle + air * (spun - Middle);
        Vector3 pin = GripCentre + hand * (aloft - GripCentre) + moved + new Vector3(now[AirX], now[AirY], now[AirZ]);
        shownTurn = hand * air * spin;
        Quaternion turn = shownTurn * Quaternion.Euler(-shownSafe, 0f, 0f);
        blade.localRotation = turn;
        blade.localPosition = pin - turn * SafePin;
        safe.localRotation = Quaternion.Euler(shownSafe, 0f, 0f);    // over the spine
        bite.localRotation = Quaternion.Euler(-shownBite, 0f, 0f);   // under the edge
        latch.localRotation = Quaternion.Euler(LatchOpen * shownLatch, 0f, 0f);
        free = Mathf.Clamp01(now[Free]);
        restGrip = GripCentre + hand * (HeldGrip - GripCentre) + moved;   // the hand, as if the knife were neither tossed nor spun
    }

    // ----------------------------------------------------------------- sounds

    // Heard from the pose each frame, so every move sounds right: a handle that swung fast clicks as it reaches its stop
    // (open behind the blade, or closed along it) and clacks if the other handle is there already (the two slap
    // together); the latch snaps shut (and ticks open); a fast spin or toss whooshes. Only the first-person knife plays
    // moves, so only the player hears them, not spatial.
    const float AtStop = 0.75f;    // degrees from a stop that count as there
    const float Swung = 300f;      // degrees a second a handle must have reached on its way to be heard at its stop
    readonly float[] lastAngle = new float[2], topSpeed = new float[2];   // per handle (safe, bite): as last shown, and
                                                                          // its top speed since it left its stop
    bool latchShut;
    Quaternion lastTurn = Quaternion.identity;
    float quietClick, quietClack, quietLatch;   // Time.time: not again before (two frames of one hit)
    readonly SoundFX.Whooshes whooshes = new SoundFX.Whooshes();

    static bool Stopped(float angle) => angle <= AtStop || angle >= 180f - AtStop;

    // A move starts: what it starts from makes no sound.
    void HeardFrom()
    {
        lastAngle[0] = shownSafe;
        lastAngle[1] = shownBite;
        topSpeed[0] = topSpeed[1] = 0f;
        latchShut = shownLatch <= 0.02f;
        lastTurn = shownTurn;
    }

    void Listen(float step)
    {
        if (step <= 0f) return;
        for (int h = 0; h < 2; h++)
        {
            float angle = h == 0 ? shownSafe : shownBite, other = h == 0 ? shownBite : shownSafe;
            float moved = Mathf.Abs(angle - lastAngle[h]);
            topSpeed[h] = Mathf.Max(topSpeed[h], moved / step);
            if (Stopped(angle))
            {
                // Arrived (or went from one stop right to the other in one frame).
                if ((!Stopped(lastAngle[h]) || moved > 90f) && topSpeed[h] >= Swung)
                    Hit(Stopped(other) && Mathf.Abs(other - angle) < 90f, topSpeed[h]);
                topSpeed[h] = 0f;
            }
            lastAngle[h] = angle;
        }

        if (!latchShut && shownLatch <= 0.02f)
        {
            latchShut = true;
            if (Time.time >= quietLatch) SoundFX.Play(SoundFX.BalisongLatch, Vector3.zero, 0.38f, UnityEngine.Random.Range(0.96f, 1.04f), false);
            quietLatch = Time.time + 0.1f;
        }
        else if (latchShut && shownLatch >= 0.3f)
        {
            latchShut = false;   // let go: a small tick
            if (Time.time >= quietLatch) SoundFX.Play(SoundFX.BalisongClick, Vector3.zero, 0.18f, 1.3f, false);
            quietLatch = Time.time + 0.1f;
        }

        whooshes.Turn(Quaternion.Angle(lastTurn, shownTurn) / step, step);
        lastTurn = shownTurn;
    }

    // A handle hit its stop at `speed` (degrees a second): the clack of both handles together, else a click.
    void Hit(bool together, float speed)
    {
        if (Time.time < (together ? quietClack : quietClick)) return;
        if (together) quietClack = Time.time + 0.05f;
        else quietClick = Time.time + 0.05f;
        float hard = Mathf.InverseLerp(Swung, 1200f, speed);
        SoundFX.Play(together ? SoundFX.BalisongClack : SoundFX.BalisongClick, Vector3.zero, Mathf.Lerp(0.3f, 0.45f, hard),
                     UnityEngine.Random.Range(0.94f, 1.06f), false);
    }

    // -ds-balisong <move> [<seconds>[,<seconds>...]] (tests and screenshots). The moves: draw and draw2 (the draws),
    // inspect, aerial, chaplin and twirl (the inspects on F, in that order). With seconds the first-person balisong stops
    // that far into that move and stays there (screenshots of one moment); with several and -ds-capture <folder> it shows
    // the next one each time a screenshot lands there (shot_00.png shows the first), so one run shoots them all. Without
    // seconds that move just plays first (the knife's first draw, or the first F, which -ds-inspect presses at once), so
    // -ds-draw / -ds-inspect <seconds> stop the hand and the knife together in it.
    static bool testRead;
    static Move testMove;
    static float[] testTimes;
    static string testShots;   // the -ds-capture folder

    static void ReadTestArgs()
    {
        if (testRead) return;
        testRead = true;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-ds-balisong");
        if (i < 0 || i + 1 >= args.Length) return;
        Move move = Named(args[i + 1]);
        if (move == null)
        {
            Debug.LogWarning($"[Balisong] -ds-balisong: there is no move '{args[i + 1]}' (draw, draw2, inspect, aerial, chaplin, twirl)");
            return;
        }
        var times = new List<float>();
        if (i + 2 < args.Length)
            foreach (string part in args[i + 2].Split(','))
                if (float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float t)) times.Add(t);
        if (times.Count > 0)
        {
            testMove = move;
            testTimes = times.ToArray();
            Debug.Log($"[Balisong] -ds-balisong: holding {move.Name} at {string.Join(", ", testTimes)} s");
        }
        else
        {
            if (Array.IndexOf(Draws, move) >= 0) drawsDone = Array.IndexOf(Draws, move);
            else inspectsDone = Array.IndexOf(Inspects, move);
            Debug.Log($"[Balisong] -ds-balisong: {move.Name} plays first");
        }
        int capture = Array.IndexOf(args, "-ds-capture");
        if (capture >= 0 && capture + 1 < args.Length) testShots = args[capture + 1];
    }

    static Move Named(string name)
    {
        foreach (var moves in new[] { Draws, Inspects })
            foreach (var move in moves)
                if (string.Equals(move.Name, name, StringComparison.OrdinalIgnoreCase)) return move;
        return null;
    }

    int testShown = -1;

    void HoldTestMoment()
    {
        holding = true;
        playing = null;
        enabled = testTimes.Length > 1 && testShots != null;   // Update steps through the moments
        testShown = -1;
        ShowTestMoment();
    }

    void ShowTestMoment()
    {
        int k = 0;
        if (testShots != null && testTimes.Length > 1)
        {
            try { k = Mathf.Min(Directory.GetFiles(testShots, "shot_*.png").Length, testTimes.Length - 1); }
            catch (IOException) { }
        }
        if (k == testShown) return;
        testShown = k;
        float t = Mathf.Clamp(testTimes[k], 0f, testMove.Length);
        for (int c = 0; c < Channels; c++) now[c] = testMove.Sample(c, t);
        Pose();
    }

    // ----------------------------------------------------------------- meshes

    // One cross-section along the blade: the spine (Top), where the edge's bevel starts (Grind) and the edge, with the half
    // thickness at the spine and at the edge.
    struct Section
    {
        public float Z, Top, Grind, Edge, Half, EdgeHalf;
    }

    static Section S(float z, float top, float grind, float edge, float half, float edgeHalf) =>
        new Section { Z = z, Top = top, Grind = grind, Edge = edge, Half = half, EdgeHalf = edgeHalf };

    // The blade with its tang, in the root's space as held: lofted through cross-sections from the tang's back to the tip.
    static Mesh MakeBlade()
    {
        var sections = new List<Section>();
        // The tang: round behind each pin, full thickness, ...
        const float round = 0.0065f;
        for (int i = 0; i <= 4; i++)
        {
            float a = i * 22.5f * Mathf.Deg2Rad, top = PinY + round * Mathf.Sin(a);
            sections.Add(S(PinZ - round * Mathf.Cos(a), top, 0f, -top, Thick, Thick));
        }
        sections.Add(S(PinZ + 0.01f, PinY + round, 0f, -PinY - round, Thick, Thick));
        // ... stepping down to the unsharpened ricasso (the kicker under it keeps the edge off the bite handle), ...
        sections.Add(S(PinZ + 0.013f, 0.0167f, 0f, -0.0135f, Thick, Thick));
        sections.Add(S(PinZ + 0.021f, 0.0166f, 0f, -0.0135f, Thick, Thick));
        // ... then the edge, ground from half way up, sweeping up to a spear point the spine drops to; the spine thins
        // toward the tip too.
        const float tipY = 0.0025f, start = 0.026f / BladeLength;
        for (int i = 0; i <= 18; i++)
        {
            float u = Mathf.Lerp(start, 1f, i / 18f);
            float s = Mathf.Clamp01((u - 0.6f) / 0.4f), e = Mathf.Clamp01((u - 0.5f) / 0.5f);
            float spine = 0.0165f - (0.0165f - tipY) * s * (1.3f - 0.3f * s);
            float edge = -0.016f + (0.016f + tipY) * e * e;
            float half = Mathf.Lerp(Thick, 0.00035f, Mathf.Clamp01((u - 0.65f) / 0.35f));
            sections.Add(S(PinZ + u * BladeLength, spine, edge + 0.52f * (spine - edge), edge, half, Mathf.Min(0.0002f, half)));
        }

        var m = new MeshMaker();
        Vector3[] sides = { Vector3.up, Vector3.right, Vector3.right, Vector3.down, Vector3.left, Vector3.left };
        Vector3[] back = Corners(sections[0]);
        m.Fan(back, Vector3.back);
        for (int i = 1; i < sections.Count; i++)
        {
            Vector3[] front = Corners(sections[i]);
            for (int k = 0; k < 6; k++) m.Quad(back[k], back[(k + 1) % 6], front[(k + 1) % 6], front[k], sides[k]);
            back = front;
        }
        m.Fan(back, Vector3.forward);
        return m.ToMesh("Balisong blade");
    }

    // Spine left and right, down the right flat and bevel to the edge, back up the left.
    static Vector3[] Corners(Section s) => new[]
    {
        new Vector3(-s.Half, s.Top, s.Z), new Vector3(s.Half, s.Top, s.Z), new Vector3(s.Half, s.Grind, s.Z),
        new Vector3(s.EdgeHalf, s.Edge, s.Z), new Vector3(-s.EdgeHalf, s.Edge, s.Z), new Vector3(-s.Half, s.Grind, s.Z),
    };

    // A handle with its pin at the origin, running back along -z: two skeletonised side walls (round about the pin, rails
    // with windows between, a solid butt) joined by a web on the side toward the other handle. Open, the two webs lie back
    // to back in the middle of the grip; closed, they are the outside and the blade lies between the walls. The bite
    // handle is the safe handle upside down, without the catch the latch hooks on.
    static Mesh MakeHandle(bool safeHandle)
    {
        var m = new MeshMaker { Flip = safeHandle ? 1f : -1f };
        const float h = PinY, rail = 0.0042f, front = 0.022f, butt = 0.018f, length = HandleLength;
        for (int side = -1; side <= 1; side += 2)
        {
            float x0 = side < 0 ? -WallOut : WallIn, x1 = side < 0 ? -WallIn : WallOut;
            m.Prism(Arc(0f, 0f, h, -90f, 90f, 12), x0, x1);                                       // round about the pin
            m.Box(new Vector3(x0, -h, -front), new Vector3(x1, h, 0f));
            m.Box(new Vector3(x0, h - rail, -length + butt), new Vector3(x1, h, -front));       // the rails ...
            m.Box(new Vector3(x0, -h, -length + butt), new Vector3(x1, -h + rail, -front));
            for (int bar = 0; bar < 3; bar++)                                                       // ... and bars between windows
            {
                float z = -0.06f - 0.04f * bar;
                m.Box(new Vector3(x0, -h + rail, z - 0.003f), new Vector3(x1, h - rail, z + 0.003f));
            }
            m.Box(new Vector3(x0, -h, -length), new Vector3(x1, h, -length + butt));               // the butt
        }
        // The web stops short of the tang (so the blade turns between the walls) and of the butt (where the latch crosses).
        m.Box(new Vector3(-WallIn - 0.0005f, -h, -length + butt), new Vector3(WallIn + 0.0005f, -h + Web, -0.0095f));

        // Accents in the skin's detail colour: a strip along each wall's outer rail, and the safe handle's catch.
        m.Sub = 1;
        for (int side = -1; side <= 1; side += 2)
        {
            float x0 = side < 0 ? -WallOut - 0.0006f : WallOut, x1 = side < 0 ? -WallOut : WallOut + 0.0006f;
            m.Box(new Vector3(x0, h - 0.0034f, -length + butt + 0.002f), new Vector3(x1, h - 0.001f, -front - 0.002f));
        }
        if (safeHandle) m.Prism(Arc(0.45f * h, -length + 0.0035f, 0.0015f, 0f, 360f, 8), -WallOut, WallOut);
        return m.ToMesh(safeHandle ? "Balisong safe handle" : "Balisong bite handle");
    }

    // The two pivot pins (in the blade's space), through both handles' walls, with a hex head on each side.
    static Mesh MakePins()
    {
        var m = new MeshMaker();
        for (int pin = 0; pin < 2; pin++)
        {
            float y = pin == 0 ? PinY : -PinY;
            m.Prism(Arc(y, PinZ, 0.0026f, 0f, 360f, 10), -WallOut - 0.0004f, WallOut + 0.0004f);
            m.Prism(Arc(y, PinZ, 0.0042f, 0f, 360f, 6), WallOut, WallOut + 0.0012f);
            m.Prism(Arc(y, PinZ, 0.0042f, 0f, 360f, 6), -WallOut - 0.0012f, -WallOut);
        }
        return m.ToMesh("Balisong pins");
    }

    // The latch about its pin: shut it reaches across the butts into the safe handle's (+y), its thumb tab just out of the
    // butt; open it swings out past the butt.
    static Mesh MakeLatch()
    {
        var m = new MeshMaker();
        const float w = 0.0036f;
        m.Box(new Vector3(-w, -0.0035f, -0.002f), new Vector3(w, 0.025f, 0.002f));
        m.Box(new Vector3(-w, 0.019f, -0.0095f), new Vector3(w, 0.025f, -0.002f));
        m.Prism(Arc(0f, 0f, 0.0017f, 0f, 360f, 8), -WallOut - 0.0005f, WallOut + 0.0005f);
        return m.ToMesh("Balisong latch");
    }

    // Points (y, z) round (y, z) at `radius`, from one angle to another (degrees; 0 is +z, 90 is +y); a whole circle
    // leaves out the last point (the first again).
    static Vector2[] Arc(float y, float z, float radius, float fromDegrees, float toDegrees, int segments)
    {
        bool whole = Mathf.Abs(toDegrees - fromDegrees) >= 359.9f;
        var points = new Vector2[whole ? segments : segments + 1];
        for (int i = 0; i < points.Length; i++)
        {
            float a = Mathf.Lerp(fromDegrees, toDegrees, i / (float)segments) * Mathf.Deg2Rad;
            points[i] = new Vector2(y + radius * Mathf.Sin(a), z + radius * Mathf.Cos(a));
        }
        return points;
    }

    /// <summary>Flat-shaded faces (each face has its own corners, so edges stay crisp), in one or two submeshes.</summary>
    sealed class MeshMaker
    {
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] faces = { new List<int>(), new List<int>() };
        public int Sub;            // the submesh (material) new faces go in
        public float Flip = 1f;    // -1: everything upside down (y)

        /// <summary>A flat four-sided face, its corners in order round it either way; it faces toward
        /// <paramref name="outward"/>.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            a.y *= Flip;
            b.y *= Flip;
            c.y *= Flip;
            d.y *= Flip;
            outward.y *= Flip;
            Vector3 normal = Vector3.Cross(c - a, d - b);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                (b, d) = (d, b);   // Unity draws faces whose corners go clockwise as you look at them
                normal = -normal;
            }
            normal = normal.sqrMagnitude > 1e-16f ? normal.normalized : outward.normalized;
            int i = points.Count;
            Add(a, normal);
            Add(b, normal);
            Add(c, normal);
            Add(d, normal);
            var list = faces[Sub];
            list.Add(i);
            list.Add(i + 1);
            list.Add(i + 2);
            list.Add(i);
            list.Add(i + 2);
            list.Add(i + 3);
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            a.y *= Flip;
            b.y *= Flip;
            c.y *= Flip;
            outward.y *= Flip;
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                (b, c) = (c, b);
                normal = -normal;
            }
            normal = normal.sqrMagnitude > 1e-16f ? normal.normalized : outward.normalized;
            int i = points.Count;
            Add(a, normal);
            Add(b, normal);
            Add(c, normal);
            var list = faces[Sub];
            list.Add(i);
            list.Add(i + 1);
            list.Add(i + 2);
        }

        /// <summary>A flat face over a convex outline (corners in order), fanned from its middle.</summary>
        public void Fan(Vector3[] outline, Vector3 outward)
        {
            var middle = Vector3.zero;
            foreach (var p in outline) middle += p;
            middle /= outline.Length;
            for (int i = 0; i < outline.Length; i++) Triangle(middle, outline[i], outline[(i + 1) % outline.Length], outward);
        }

        /// <summary>A box between two corners.</summary>
        public void Box(Vector3 a, Vector3 b)
        {
            Quad(new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, a.y, b.z), Vector3.right);
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(a.x, b.y, a.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, a.y, b.z), Vector3.left);
            Quad(new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z), Vector3.up);
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z), Vector3.down);
            Quad(new Vector3(a.x, a.y, b.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z), Vector3.forward);
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(a.x, b.y, a.z), Vector3.back);
        }

        /// <summary>A convex outline of (y, z) points pushed out along x from <paramref name="x0"/> to <paramref name="x1"/>
        /// (round ends, pins).</summary>
        public void Prism(Vector2[] outline, float x0, float x1)
        {
            var middle = Vector2.zero;
            foreach (var p in outline) middle += p;
            middle /= outline.Length;
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length], away = (a + b) * 0.5f - middle;
                Quad(At(x0, a), At(x1, a), At(x1, b), At(x0, b), new Vector3(0f, away.x, away.y));
                Triangle(At(x0, middle), At(x0, a), At(x0, b), Vector3.left);
                Triangle(At(x1, middle), At(x1, a), At(x1, b), Vector3.right);
            }
        }

        static Vector3 At(float x, Vector2 yz) => new Vector3(x, yz.x, yz.y);

        void Add(Vector3 point, Vector3 normal)
        {
            points.Add(point);
            normals.Add(normal);
            // A skin's picture (main.png, grip.png) is laid on from the side each face looks at, about once along the knife.
            float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);
            var uv = ax >= ay && ax >= az ? new Vector2(point.z, point.y) : ay >= az ? new Vector2(point.z, point.x) : new Vector2(point.x, point.y);
            uvs.Add(uv * 4f + new Vector2(0.5f, 0.5f));
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = faces[1].Count > 0 ? 2 : 1;
            for (int s = 0; s < mesh.subMeshCount; s++) mesh.SetTriangles(faces[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

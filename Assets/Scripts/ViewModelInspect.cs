using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// The first-person weapon's own moves, on top of bob and kick (<see cref="PlayerController"/> applies them): a short
/// draw when a weapon comes out (it rises from below) and the inspect on F, like CS:GO's: the hand lifts the weapon,
/// turns it to show its sides and puts it back. Both are eased keyframes of the hand's place and turn, chosen by the kind
/// of weapon, and end exactly in the normal pose. The turn is about the grip (<see cref="HandPivot"/>), so the weapon
/// turns in the hand. Purely visual: nothing goes over the network, and bots and other players never inspect.
/// A model that animates itself (<see cref="IViewModelMoves"/>: the karambit's spin) plays its own inspect, and the hand
/// only lifts it into view meanwhile.
/// </summary>
public class ViewModelInspect
{
    public enum Ease { InOut, In, Out, Linear }

    /// <summary>
    /// A pose of the hand, reached at <see cref="Time"/>: moved (metres in the view: x right, y up, z forward) and turned
    /// about the grip (degrees, Unity's Euler angles: x tips the muzzle down, y swings it right, z rolls it to the left).
    /// </summary>
    struct Key
    {
        public float Time;
        public Vector3 Move, Turn;
        public Ease Ease;    // how it gets here from the key before
        public float Toss;   // the way here rises this far in the middle (a knife tossed and caught)
    }

    static Key K(float time, float x = 0f, float y = 0f, float z = 0f, float pitch = 0f, float yaw = 0f, float roll = 0f,
                 Ease ease = Ease.InOut, float toss = 0f) =>
        new Key { Time = time, Move = new Vector3(x, y, z), Turn = new Vector3(pitch, yaw, roll), Ease = ease, Toss = toss };

    // Pistols: lifted toward the middle and turned so the left side faces you, then the wrist turns the muzzle the other
    // way: the right side (upright: rolled over, a pistol read as upside down).
    static readonly Key[] Pistol =
    {
        K(0f),
        K(0.45f, -0.07f, 0.05f, -0.04f, -6f, -62f, 14f),
        K(1.25f, -0.075f, 0.055f, -0.04f, -10f, -68f, 18f),
        K(1.8f, -0.11f, 0.06f, -0.02f, -8f, 62f, -12f),
        K(2.4f, -0.105f, 0.055f, -0.02f, -10f, 58f, -14f),
        K(2.9f),
    };

    // SMGs, rifles and the shotgun: lifted and canted so the left side faces you, then tipped up and rolled the other
    // way: the right side and the top.
    static readonly Key[] Rifle =
    {
        K(0f),
        K(0.55f, -0.09f, 0.06f, -0.05f, -4f, -32f, -34f),
        K(1.4f, -0.1f, 0.065f, -0.05f, -6f, -36f, -38f),
        K(2f, -0.08f, 0.06f, -0.05f, -24f, -18f, 58f),
        K(2.6f, -0.08f, 0.06f, -0.05f, -26f, -16f, 62f),
        K(3.2f),
    };

    // The AWP and SVD: heavier, so slower and lifted less; the left side with the scope, then the right side and the
    // scope from above.
    static readonly Key[] Sniper =
    {
        K(0f),
        K(0.75f, -0.07f, 0.05f, -0.06f, -3f, -24f, -30f),
        K(1.85f, -0.075f, 0.055f, -0.06f, -5f, -27f, -34f),
        K(2.6f, -0.06f, 0.05f, -0.05f, -16f, -12f, 48f),
        K(3.2f, -0.06f, 0.05f, -0.05f, -18f, -10f, 52f),
        K(3.8f),
    };

    // The RPG: up onto the shoulder to look along it, then down and turned to show its side.
    static readonly Key[] Launcher =
    {
        K(0f),
        K(0.6f, -0.05f, 0.12f, -0.05f, -4f, -8f, -6f),
        K(1.5f, -0.055f, 0.125f, -0.05f, -5f, -10f, -8f),
        K(2.1f, -0.04f, 0.03f, -0.03f, 3f, -26f, -28f),
        K(2.8f, -0.04f, 0.03f, -0.03f, 4f, -28f, -31f),
        K(3.4f),
    };

    // Knives: turned to show the blade, tossed end over end and caught, and shown again (a whole turn: the same pose).
    static readonly Key[] Knife =
    {
        K(0f),
        K(0.4f, -0.06f, 0.05f, -0.03f, -10f, -58f, -12f),
        K(0.95f, -0.065f, 0.055f, -0.03f, -12f, -62f, -14f),
        K(1.15f, -0.055f, 0.045f, -0.02f, 8f, -42f, 0f),
        K(1.65f, -0.055f, 0.045f, -0.02f, 8f - 360f, -42f, 0f, Ease.InOut, 0.09f),
        K(2.1f, -0.06f, 0.05f, -0.03f, -10f - 360f, -56f, -12f),
        K(2.6f, 0f, 0f, 0f, -360f, 0f, 0f),
    };

    /// <summary>How long the draw takes (seconds).</summary>
    public const float DrawLength = 0.28f;

    // The draw: the weapon comes up from below, tipped and rolled a little, and settles into the hand.
    static readonly Key[] Draw =
    {
        K(0f, 0.03f, -0.24f, -0.03f, 22f, 8f, 16f),
        K(DrawLength, ease: Ease.Out),
    };

    // A model that plays its own inspect (the karambit's spin): the hand lifts it into view and holds it there while it
    // plays, and puts it back as it ends.
    static Key[] Present(float length)
    {
        float up = Mathf.Min(0.35f, length * 0.2f), down = Mathf.Min(0.45f, length * 0.25f);
        return new[]
        {
            K(0f),
            K(up, -0.05f, 0.05f, -0.02f, -6f, -18f, 6f),
            K(length - down, -0.055f, 0.058f, -0.02f, -8f, -22f, 9f),
            K(length),
        };
    }

    static Key[] ClipFor(WeaponData weapon)
    {
        if (weapon.IsMelee) return Knife;
        if (weapon.Id == "rpg") return Launcher;
        if (weapon.ZoomFov > 0f) return Sniper;
        return weapon.Slot == WeaponSlot.Secondary || weapon.IsGrenade ? Pistol : Rifle;
    }

    /// <summary>
    /// Where the hand holds <paramref name="weapon"/> (built at <paramref name="root"/>), in the view model's space: the
    /// inspect turns it about this point. A pistol's or knife's handle when its model names one (a Blender model's Grip
    /// part: the karambit's is where its skin.json pose puts it), else where the box models have the hand.
    /// </summary>
    public static Vector3 HandPivot(WeaponData weapon, Transform root)
    {
        Transform space = root.parent != null ? root.parent : root;
        if (weapon.Slot != WeaponSlot.Primary)
        {
            var sum = Vector3.zero;
            int count = 0;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.name.StartsWith("Grip")) continue;
                sum += space.InverseTransformPoint(filter.transform.TransformPoint(filter.sharedMesh.bounds.center));
                count++;
            }
            if (count > 0) return sum / count;
        }
        if (weapon.IsMelee) return new Vector3(0f, -0.005f, -0.02f);
        if (weapon.IsGrenade) return new Vector3(0f, -0.012f, -0.01f);
        if (weapon.Slot == WeaponSlot.Secondary) return new Vector3(0f, -0.045f, 0f);
        if (weapon.Id == "rpg") return new Vector3(0f, -0.09f, -0.03f);
        return new Vector3(0f, -0.07f, 0f);
    }

    // -ds-inspect <seconds> / -ds-draw <seconds>: the inspect (started as soon as a weapon is in hand) or the draw stops
    // that far in and stays there, for screenshots of one pose; a model's own moves (KarambitSpin, Balisong) stop there
    // too. -1: off.
    public static readonly float HoldInspectAt = SecondsArg("-ds-inspect"), HoldDrawAt = SecondsArg("-ds-draw");

    static float SecondsArg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds)
            ? Mathf.Max(0f, seconds) : -1f;
    }

    Key[] keys;                    // the inspect playing, or null
    float time, length;            // how far into it, and how long it is
    float drawTime = DrawLength;   // how far into the draw (DrawLength: none playing)
    Vector3 move, turn;            // the inspect's pose last shown (one started again carries on from there)

    public bool Inspecting => keys != null;

    public bool Drawing => drawTime < DrawLength;
    public float ReleasedGrip { get; private set; }
    public Vector3 TossOffset { get; private set; }
    public Quaternion TossRotation { get; private set; } = Quaternion.identity;

    /// <summary>The draw from its start: a weapon came out.</summary>
    public void StartDraw() => drawTime = 0f;

    /// <summary>Ends the draw at once (the weapon fires before it is over).</summary>
    public void EndDraw() => drawTime = DrawLength;

    /// <summary>
    /// The inspect of <paramref name="weapon"/> from its start (F again: from where the hand is, so it does not jump).
    /// <paramref name="ownLength"/> &gt; 0: the model plays its own inspect that long, and the hand holds it up meanwhile.
    /// </summary>
    public void StartInspect(WeaponData weapon, float ownLength)
    {
        var clip = ownLength > 0f ? Present(ownLength) : (Key[])ClipFor(weapon).Clone();
        if (keys != null)
        {
            clip[0].Move = move;
            clip[0].Turn = new Vector3(Mathf.DeltaAngle(0f, turn.x), Mathf.DeltaAngle(0f, turn.y), Mathf.DeltaAngle(0f, turn.z));
        }
        keys = clip;
        time = 0f;
        length = clip[clip.Length - 1].Time;
    }

    /// <summary>Ends the inspect at once: back to the normal pose (a draw plays on).</summary>
    public void Stop() => keys = null;

    /// <summary>
    /// Moves the draw and the inspect on by <paramref name="deltaTime"/> and gives the hand's pose: how far it moves in
    /// the view, and its turn about <see cref="HandPivot"/>. False: the normal pose.
    /// </summary>
    public bool Pose(float deltaTime, out Vector3 offset, out Quaternion rotation)
    {
        offset = Vector3.zero;
        rotation = Quaternion.identity;
        ReleasedGrip = 0f;
        TossOffset = Vector3.zero;
        TossRotation = Quaternion.identity;
        bool posed = false;
        if (keys != null)
        {
            time = HoldAt(time + deltaTime, HoldInspectAt);
            if (time >= length) keys = null;   // over: exactly the normal pose
            else
            {
                Sample(keys, time, out move, out turn, out float tossHeight, out float spin);
                offset = move;
                rotation = Quaternion.Euler(turn);
                if (tossHeight > 0f)
                {
                    // The knife spins and arcs independently while the wrist stays in its throwing pose.
                    TossOffset = Vector3.up * tossHeight;
                    TossRotation = Quaternion.Inverse(rotation) * Quaternion.Euler(turn + Vector3.right * spin);
                    ReleasedGrip = Mathf.Clamp01(tossHeight / 0.055f);
                }
                posed = true;
            }
        }
        if (drawTime < DrawLength)
        {
            drawTime = HoldAt(drawTime + deltaTime, HoldDrawAt);
            if (drawTime < DrawLength)
            {
                Sample(Draw, drawTime, out Vector3 drawMove, out Vector3 drawTurn, out _, out _);
                offset += drawMove;
                rotation = Quaternion.Euler(drawTurn) * rotation;
                posed = true;
            }
        }
        return posed;
    }

    static float HoldAt(float time, float hold) => hold >= 0f ? Mathf.Min(time, hold) : time;

    // The pose `at` seconds into `clip`: eased from the key before to the next one.
    static void Sample(Key[] clip, float at, out Vector3 moved, out Vector3 turned, out float tossHeight, out float spin)
    {
        int i = 1;
        while (i < clip.Length - 1 && at >= clip[i].Time) i++;
        Key from = clip[i - 1], to = clip[i];
        float u = Mathf.Clamp01((at - from.Time) / Mathf.Max(to.Time - from.Time, 0.0001f));
        float eased = Eased(to.Ease, u);
        moved = Vector3.LerpUnclamped(from.Move, to.Move, eased);
        turned = Vector3.LerpUnclamped(from.Turn, to.Turn, eased);
        tossHeight = to.Toss * 4f * u * (1f - u);
        spin = to.Toss > 0f ? -360f * eased : 0f;
        turned.x -= spin;
    }

    /// <summary>How far along (0 to 1) a move is when <paramref name="u"/> of its time has gone.</summary>
    public static float Eased(Ease ease, float u)
    {
        switch (ease)
        {
            case Ease.In: return u * u;                    // speeding up
            case Ease.Out: return u * (2f - u);            // slowing down
            case Ease.Linear: return u;
            default: return u * u * (3f - 2f * u);         // both
        }
    }
}

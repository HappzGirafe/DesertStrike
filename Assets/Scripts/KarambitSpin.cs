using System;
using UnityEngine;

/// <summary>
/// The karambit in the player's hands spins around the finger in its ring, like CS2's (see <see cref="IViewModelMoves"/>):
/// one turn as it comes out, and on F it is lifted into view, spun twice and caught. It turns the model about the ring's
/// middle and its hole (measured from the model's ring part), turned to face the camera while it is lifted so the spin
/// is seen flat on whatever the held pose, and every spin starts and ends in the held pose skin.json gives it. Only the first-person view model gets one (PlayerController.BuildViewModel): the body and the menus keep it
/// still. Its fast spins whoosh (<see cref="SoundFX.Whooshes"/>), not spatial: a first-person sound.
/// </summary>
public class KarambitSpin : MonoBehaviour, IViewModelMoves
{
    /// <summary>The karambit's skin (Skins/Knife/karambit).</summary>
    public const string SkinId = "karambit";

    // Where the finger goes through the ring, and the way the hole faces, in the weapon root's space for skin.json's held
    // pose ("rotation" [45, 90, 0] about the grip, then "offset" [-0.03, 0.07, 0.03]: side on, the ring toward the middle
    // of the screen and the blade out to the right, tilted 45 degrees from upright, its tip hooking down), worked out from
    // model.fbx. Only used when the model has no ring part to measure: Setup measures it, so a new pose needs no new
    // numbers here. The hole points at the camera, so a positive turn is clockwise on screen: the blade swings down
    // first, its hooked tip leading.
    public static readonly Vector3 RingCentre = new Vector3(-0.121f, -0.08f, 0.036f);
    public static readonly Vector3 RingAxis = new Vector3(0.022f, 0.022f, -1f);

    // How far a spin lifts the knife at most (the weapon root's space, metres): held, the ring sits low on the screen
    // (about (706, 597) on 1280x720) and the blade would sweep off its bottom, so it goes up and a little away until the
    // whole turn shows (with the hand's lift the ring is at about (662, 390)).
    static readonly Vector3 Raise = new Vector3(0.05f, 0.18f, 0.1f);

    public static bool IsKarambit(WeaponData weapon, WeaponSkin skin) =>
        weapon != null && weapon.IsMelee && skin != null && skin.Id.EndsWith(SkinId, StringComparison.OrdinalIgnoreCase);   // and "Gold Karambit"

    // Each key: the turn about the ring (degrees) and how much of Raise (0 to 1), reached at its time (seconds) with an
    // ease from the key before.
    struct Key
    {
        public float Time, Angle, Lift;
        public ViewModelInspect.Ease Ease;
        public Key(float time, float angle, float lift, ViewModelInspect.Ease ease)
        {
            Time = time;
            Angle = angle;
            Lift = lift;
            Ease = ease;
        }
    }

    // The draw: one turn as the hand brings it up (lifted a little so the turn shows), slowing as it is caught.
    static readonly Key[] DrawSpin =
    {
        new Key(0f, -360f, 0f, ViewModelInspect.Ease.Linear),
        new Key(0.3f, -100f, 0.35f, ViewModelInspect.Ease.Linear),
        new Key(0.55f, 0f, 0f, ViewModelInspect.Ease.Out),
    };

    // The inspect: lifted into view with a little swing back, then two turns speeding up into a whirl (the speed carries
    // on smoothly from the speeding up), caught with a small swing past, shown a moment and put back.
    static readonly Key[] InspectSpin =
    {
        new Key(0f, 0f, 0f, ViewModelInspect.Ease.Linear),
        new Key(0.35f, -35f, 1f, ViewModelInspect.Ease.InOut),
        new Key(0.75f, 180f, 1f, ViewModelInspect.Ease.In),
        new Key(1.25f, 720f, 1f, ViewModelInspect.Ease.Linear),
        new Key(1.4f, 745f, 1f, ViewModelInspect.Ease.Out),
        new Key(1.65f, 720f, 1f, ViewModelInspect.Ease.InOut),
        new Key(2.05f, 720f, 1f, ViewModelInspect.Ease.Linear),
        new Key(2.5f, 720f, 0f, ViewModelInspect.Ease.InOut),
    };

    Transform model;                  // the karambit's model, a child of the weapon root
    Vector3 restPosition, centre, axis;
    Quaternion restRotation;
    Quaternion faceCamera = Quaternion.identity;   // turns the ring's hole from the held pose's way to point at the camera
    Key[] spin;                       // playing, or null
    float time, angle, lift, startAngle, startLift;
    readonly SoundFX.Whooshes whooshes = new SoundFX.Whooshes();   // the spins whoosh (only this view model has one)

    internal Vector3 RingAtRest => centre;
    internal Vector3 FingerPosition => RingAtRest + Raise * lift;
    internal float FingerLift => lift;

    /// <summary>Finds the model under <paramref name="root"/> (WeaponModels.Build's) and measures its ring.</summary>
    public void Setup(Transform root)
    {
        foreach (Transform child in root)
            if (child.GetComponentInChildren<MeshFilter>(true) != null)
            {
                model = child;
                break;
            }
        if (model == null) return;
        restPosition = model.localPosition;
        restRotation = model.localRotation;
        centre = RingCentre;
        axis = RingAxis.normalized;
        MeasureRing(root);
        faceCamera = Quaternion.FromToRotation(axis, Vector3.back);   // the weapon root looks along +Z, like the camera
    }

    // The ring is the model's Detail part (Tools/export_gun_fbx.py names the blade Blade and the handle Grip): its middle
    // is where the finger goes, and its thinnest side is the way the hole faces.
    void MeasureRing(Transform root)
    {
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            string part = filter.name;
            if (filter.sharedMesh == null || part.StartsWith("Blade") || part.StartsWith("Main") || part.StartsWith("Slide")
                || part.StartsWith("Grip")) continue;
            Bounds ring = filter.sharedMesh.bounds;
            Matrix4x4 toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Vector3 hole = Vector3.zero;
            float thinnest = float.MaxValue;
            for (int a = 0; a < 3; a++)
            {
                var side = Vector3.zero;
                side[a] = ring.extents[a];
                side = toRoot.MultiplyVector(side);
                if (side.sqrMagnitude >= thinnest) continue;
                thinnest = side.sqrMagnitude;
                hole = side;
            }
            if (hole.sqrMagnitude < 1e-12f) return;
            centre = toRoot.MultiplyPoint3x4(ring.center);
            axis = (hole.z > 0f ? -hole : hole).normalized;   // toward the camera, like RingAxis
            return;
        }
    }

    public float Draw() => Play(DrawSpin);

    public float Inspect() => Play(InspectSpin);

    public void Stop()
    {
        spin = null;
        Turn(0f, 0f);
    }

    // From the start of `clip`, but from where the knife is now (F again mid-spin), so it does not jump.
    float Play(Key[] clip)
    {
        if (model == null) return 0f;
        spin = clip;
        time = 0f;
        startAngle = clip[0].Angle + Mathf.DeltaAngle(0f, angle);   // whole turns look the same
        startLift = lift;
        return clip[clip.Length - 1].Time;
    }

    void Update()
    {
        // Paused (a network game runs on behind the pause menu): it waits, like the hand that holds it.
        if (spin == null || (GameManager.Instance != null && GameManager.Instance.IsPaused)) return;
        time += Time.deltaTime;
        float hold = spin == InspectSpin ? ViewModelInspect.HoldInspectAt : ViewModelInspect.HoldDrawAt;
        if (hold >= 0f) time = Mathf.Min(time, hold);   // -ds-inspect / -ds-draw: it stops there, like the hand
        if (time >= spin[spin.Length - 1].Time)
        {
            Stop();   // over: exactly the held pose (whole turns)
            return;
        }
        int i = 1;
        while (i < spin.Length - 1 && time >= spin[i].Time) i++;
        var from = spin[i - 1];
        var to = spin[i];
        float u = Mathf.Clamp01((time - from.Time) / Mathf.Max(to.Time - from.Time, 0.0001f));
        float eased = ViewModelInspect.Eased(to.Ease, u);
        float before = angle;
        Turn(Mathf.LerpUnclamped(i == 1 ? startAngle : from.Angle, to.Angle, eased),
             Mathf.LerpUnclamped(i == 1 ? startLift : from.Lift, to.Lift, eased));
        // The spins whoosh. DeltaAngle: a spin started again mid-way (F) drops whole turns, which is no turn at all.
        if (Time.deltaTime > 0f) whooshes.Turn(Mathf.DeltaAngle(before, angle) / Time.deltaTime, Time.deltaTime);
    }

    // Turns the model `degrees` about the finger in the ring from its held pose, lifted `raised` of the way up. As it is
    // lifted it also turns to face the camera (its hole pointing at it), however the held pose lies, so the spin is seen
    // flat on, as a clock hand round the ring (as with the first, upright pose); put down, it turns back to the held pose.
    void Turn(float degrees, float raised)
    {
        angle = degrees;
        lift = raised;
        if (model == null) return;
        Quaternion facing = Quaternion.Slerp(Quaternion.identity, faceCamera, raised);
        Quaternion around = facing * Quaternion.AngleAxis(degrees, axis);   // = the spin about the turned hole, after facing
        model.localPosition = centre + Raise * raised + around * (restPosition - centre);
        model.localRotation = around * restRotation;
    }
}

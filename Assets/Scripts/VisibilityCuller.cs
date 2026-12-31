using UnityEngine;

/// <summary>
/// Stops drawing characters that are hidden behind walls. Right before the main camera draws each frame
/// (<see cref="Camera.onPreCull"/>), every body inside the view is tested with a few line casts from the
/// camera to its head, chest, shoulders, hips, feet and gun. Bodies that no line reaches are switched off
/// for that frame (renderers and shadows); the moment any line gets through they are drawn again — in the
/// same frame, because the test runs before anything is drawn. Bodies outside the view are left to Unity's
/// own frustum culling. In a crowd (<see cref="GameManager.Crowded"/>) a body that was hidden is looked for with three of the
/// eight lines in every frame, all of them in turn: a hidden one costs the most, since no line gets through.
/// </summary>
public class VisibilityCuller : MonoBehaviour
{
    static readonly Vector3[] StandingPoints =
    {
        new Vector3(0f, 0.95f, 0f),       // head (fractions of the body height for y)
        new Vector3(0f, 0.7f, 0f),        // chest
        new Vector3(-0.42f, 0.72f, 0f),   // shoulders and arms
        new Vector3(0.42f, 0.72f, 0f),
        new Vector3(-0.3f, 0.35f, 0f),    // hips
        new Vector3(0.3f, 0.35f, 0f),
        new Vector3(0f, 0.08f, 0f),       // feet
    };

    // A dead body lies on its back, along its local -Z.
    static readonly Vector3[] LyingPoints =
    {
        new Vector3(0f, 0.25f, 0f),
        new Vector3(0f, 0.25f, -0.85f),
        new Vector3(0f, 0.25f, -1.65f),
        new Vector3(-0.35f, 0.25f, -1.1f),
        new Vector3(0.35f, 0.25f, -1.1f),
    };

    /// <summary>Lets everything draw (for comparing; set by the -ds-nocull command-line option).</summary>
    public static bool Disabled;

    /// <summary>Bodies inside the view in the last frame, and how many of them were drawn (for -ds-perf).</summary>
    public static int InView, Drawn;

    readonly Plane[] frustum = new Plane[6];

    void OnEnable() => Camera.onPreCull += Cull;

    void OnDisable()
    {
        Camera.onPreCull -= Cull;
        foreach (var body in CharacterBody.All) body.SetCulled(false);
    }

    void Cull(Camera cam)
    {
        var gm = GameManager.Instance;
        if (gm == null || cam != gm.MainCamera) return;

        GeometryUtility.CalculateFrustumPlanes(cam, frustum);
        Vector3 eye = cam.transform.position;
        InView = Drawn = 0;
        foreach (var body in CharacterBody.All)
        {
            // Outside the view nothing is drawn anyway; skipping the lines here is free.
            if (!GeometryUtility.TestPlanesAABB(frustum, body.ViewBounds)) { body.SetCulled(!Disabled); continue; }
            InView++;
            bool wasInView = body.InViewAt == Time.frameCount - 1, wasHidden = wasInView && body.Culled;
            body.InViewAt = Time.frameCount;
            // In a crowd those in sight are looked for again in every other frame.
            if (gm.Crowded && !body.Culled && wasInView && (Time.frameCount + body.Self.NetId) % 2 != 0)
            {
                Drawn++;
                continue;
            }
            bool visible = Disabled || (gm.Crowded && wasHidden && !body.IsLying ? SeenInTurn(eye, body) : CanSee(eye, body));
            body.SetCulled(!visible);
            if (visible) Drawn++;
        }
    }

    static bool SeenInTurn(Vector3 eye, CharacterBody body)
    {
        var t = body.transform;
        float size = body.Self.Size, height = body.Self.Height;
        for (int i = 0; i < 3; i++)
        {
            int n = (3 * Time.frameCount + body.Self.NetId + i) % (StandingPoints.Length + 1);
            Vector3 there = n == StandingPoints.Length ? body.GunTip
                : t.TransformPoint(new Vector3(StandingPoints[n].x * size, StandingPoints[n].y * height, StandingPoints[n].z * size));
            if (Ballistics.HasLineOfSight(eye, there)) return true;
        }
        return false;
    }

    static bool CanSee(Vector3 eye, CharacterBody body)
    {
        var t = body.transform;
        float size = body.Self.Size;
        if (body.IsLying)
        {
            foreach (var point in LyingPoints)
                if (Ballistics.HasLineOfSight(eye, t.TransformPoint(point * size))) return true;
            return false;
        }

        float height = body.Self.Height;
        foreach (var point in StandingPoints)
            if (Ballistics.HasLineOfSight(eye, t.TransformPoint(new Vector3(point.x * size, point.y * height, point.z * size)))) return true;
        return Ballistics.HasLineOfSight(eye, body.GunTip);
    }
}

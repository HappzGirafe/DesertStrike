using System;
using UnityEngine;

/// <summary>
/// Renders a slowly turning weapon, glove or character into a texture for the inventory screens and for what a case
/// gave (<see cref="Show"/>, <see cref="ShowGlove"/>, <see cref="ShowCharacter"/>). While stickers are being chosen
/// (<see cref="ShowStickerSide"/>) it turns their side to the camera and moves in on their places, so a letter is big
/// enough to judge.
/// </summary>
public class SkinPreview : MonoBehaviour
{
    // Far above the map so the preview camera sees nothing but the gun.
    static readonly Vector3 StagePosition = new Vector3(0f, 500f, 0f);
    const float StickerYaw = 270f;   // the gun's left side (the stickers' side) to the camera, its muzzle to the left
    const float TurnSpeed = 720f;    // degrees a second, turning to that side
    const float ZoomTime = 0.3f;     // seconds to move in on the stickers, or back out

    public RenderTexture Texture { get; private set; }

    Camera previewCamera;
    Light fill;
    Transform turntable;
    Transform gun;
    WeaponData shownWeapon;
    WeaponSkin shownSkin;
    GloveSkin shownGlove;
    Team shownTeam;
    string shownCharacter;
    string shownStickers = "";
    Vector3 farPosition;             // the camera framing the whole gun (it looks at the stage's middle)
    Vector3 closePosition, closeTarget;   // framing the stickers' places, with the gun turned to StickerYaw
    bool hasPlaces;
    bool placesKnown;                // hasPlaces and the close-up are worked out for this gun (only once needed)
    float holdUntil = -1f;           // the sticker side is held until then (unscaled time)
    int heldFrame = -10;             // the last frame the sticker picker held the sticker side (HoldStickerSide)
    int stickerEditFrame = -10;      // the last frame the sticker editor posed the gun (PoseStickerEditor)
    Vector3 halfSize;                // half the gun's box, along the turntable's axes
    Vector3 editTarget;              // what the camera looks at there, and from how far
    float editDistance;
    float zoom;                      // 0: the whole gun, 1: the stickers
    float fixedYaw = -1f;            // -ds-preview-yaw <degrees>: the gun stays turned this way, no spin, no zoom (tests)
    bool holdForRun;                 // -ds-sticker-zoom: the sticker side, moved in, for the whole run (tests)

    void Awake()
    {
        Texture = new RenderTexture(768, 480, 24) { antiAliasing = 4 };

        var stage = new GameObject("Skin Preview").transform;
        stage.position = StagePosition;
        turntable = new GameObject("Turntable").transform;
        turntable.SetParent(stage, false);

        var cameraObject = new GameObject("Preview Camera");
        cameraObject.transform.SetParent(stage, false);
        cameraObject.transform.localPosition = new Vector3(0f, 0.09f, -0.6f);
        cameraObject.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
        previewCamera = cameraObject.AddComponent<Camera>();
        previewCamera.targetTexture = Texture;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0.13f, 0.13f, 0.15f);
        previewCamera.fieldOfView = 30f;
        previewCamera.nearClipPlane = 0.05f;
        previewCamera.farClipPlane = 5f;
        previewCamera.enabled = false;
        farPosition = cameraObject.transform.localPosition;

        fill = new GameObject("Preview Light").AddComponent<Light>();
        fill.transform.SetParent(stage, false);
        fill.transform.localPosition = new Vector3(-0.4f, 0.5f, -0.6f);
        fill.type = LightType.Point;
        fill.range = 3f;
        fill.intensity = 1.5f;

        var args = Environment.GetCommandLineArgs();
        int yawArg = Array.IndexOf(args, "-ds-preview-yaw");
        if (yawArg >= 0 && yawArg + 1 < args.Length
            && float.TryParse(args[yawArg + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float yaw))
            fixedYaw = Mathf.Repeat(yaw, 360f);
        holdForRun = Array.IndexOf(args, "-ds-sticker-zoom") >= 0;
    }

    /// <summary>Shows a gun with a skin, and with stickers (<see cref="WeaponStickers"/> letters) or none.</summary>
    public void Show(WeaponData weapon, WeaponSkin skin, string stickers = null)
    {
        stickers ??= "";
        previewCamera.enabled = true;
        if (weapon == shownWeapon && skin == shownSkin && stickers == shownStickers) return;
        if (weapon == shownWeapon && skin == shownSkin && gun != null)
        {
            for (int i = gun.childCount - 1; i >= 0; i--)
            {
                var child = gun.GetChild(i).gameObject;
                if (!child.name.StartsWith("Sticker ", StringComparison.Ordinal)) continue;
                child.SetActive(false);
                Destroy(child);
            }
            shownStickers = stickers;
            StickerSpots.Add(gun, weapon, skin, stickers);
            return;
        }
        shownWeapon = weapon;
        shownSkin = skin;
        shownGlove = null;
        shownCharacter = null;
        shownStickers = stickers;
        if (gun != null) Destroy(gun.gameObject);
        hasPlaces = false;

        gun = WeaponModels.Build(weapon, turntable, false, out _, skin, stickers);
        if (!FrameModel()) return;

        // The stickers' places (all of them, with a letter or not, so the frame stays put while letters change),
        // framed with the gun turned to StickerYaw, but only once they are needed: a gun with stickers has them already,
        // and a gun shown without any (the Cases, or the buy dialog for a player with none on that weapon) never needs
        // them. A rebuild during a hold (a letter was just picked) keeps the hold.
        placesKnown = false;
        if (stickers.Length > 0 || Held) FindPlaces();
        PlaceCamera();
    }

    public void ShowGlove(GloveSkin skin)
    {
        if (shownGlove == skin && gun != null) return;
        Hide();
        shownGlove = skin;
        previewCamera.enabled = true;
        gun = GloveSkins.CreateGlove(turntable, "Glove", false, skin);
        gun.localRotation = Quaternion.Euler(-18f, -32f, -12f);
        if (FrameModel()) PlaceCamera();
    }

    public void ShowCharacter(Team team, string id)
    {
        if (shownCharacter == id && shownTeam == team && gun != null) return;
        Hide();
        shownCharacter = id;
        shownTeam = team;
        gun = new GameObject(id, typeof(MeshFilter), typeof(MeshRenderer)).transform;
        gun.SetParent(turntable, false);
        gun.GetComponent<MeshFilter>().sharedMesh = CharacterBody.PreviewMesh(team, id);
        gun.GetComponent<MeshRenderer>().sharedMaterial = CharacterBody.PreviewMaterial(id);
        turntable.localRotation = Quaternion.Euler(0f, 162f, 0f);
        if (FrameModel()) PlaceCamera();
        previewCamera.enabled = true;
    }

    // Center the model on the turntable so it spins in place, and back the camera off enough to fit it.
    bool FrameModel()
    {
        var renderers = gun.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return false;
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        gun.position -= bounds.center - turntable.position;
        halfSize = Vector3.zero;
        foreach (var renderer in renderers)
        {
            Bounds box = renderer.localBounds;
            Matrix4x4 toTable = turntable.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = toTable.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
                halfSize = Vector3.Max(halfSize, new Vector3(Mathf.Abs(corner.x), Mathf.Abs(corner.y), Mathf.Abs(corner.z)));
            }
        }

        float radius = Mathf.Max(0.12f, bounds.extents.magnitude);
        float distance = radius / Mathf.Tan(previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.95f;
        farPosition = new Vector3(0f, distance * 0.15f, -distance);
        previewCamera.farClipPlane = distance * 3f;
        fill.transform.localPosition = new Vector3(-0.6f, 0.8f, -1f) * distance;
        fill.range = distance * 4f;
        return true;
    }

    void FindPlaces()
    {
        placesKnown = true;
        hasPlaces = StickerSpots.PlaceBounds(gun, shownWeapon, shownSkin, out Bounds places);
        if (hasPlaces) FramePlaces(places);
    }

    // The stickers' side is held toward the camera (see ShowStickerSide and HoldStickerSide).
    bool Held => shownWeapon != null && fixedYaw < 0f && (holdForRun || Time.unscaledTime < holdUntil || Time.frameCount - heldFrame <= 1);

    // Where the camera frames the places: their box, in the stage's space with the turntable at StickerYaw.
    void FramePlaces(Bounds places)
    {
        var turn = Quaternion.Euler(0f, StickerYaw, 0f);
        var box = new Bounds();
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = places.center + Vector3.Scale(places.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            Vector3 onStage = turn * turntable.InverseTransformPoint(gun.TransformPoint(corner));
            if (i == 0) box = new Bounds(onStage, Vector3.zero);
            else box.Encapsulate(onStage);
        }
        // 40% round the places (the texture is 1.6 times as wide as it is high), seen from in front, a little above.
        float half = 0.7f * Mathf.Max(box.size.y, box.size.x / 1.6f);
        float distance = Mathf.Max(0.15f, half / Mathf.Tan(previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad)) + box.size.z / 2f;
        closeTarget = box.center;
        closePosition = box.center + new Vector3(0f, 0.15f, -1f) * distance;
    }

    /// <summary>Holds the stickers' side toward the camera, moved in on their places, for this long (again and again
    /// while the pointer is on the stickers).</summary>
    public void ShowStickerSide(float seconds) => holdUntil = Mathf.Max(holdUntil, Time.unscaledTime + seconds);

    /// <summary>Holds the stickers' side toward the camera, moved in on their places, through the next frame. The
    /// sticker picker calls it every frame while it is open, so the gun stays turned however slow the frames are (a
    /// hold for a time ran out between slow frames, while the game was starting).</summary>
    public void HoldStickerSide() => heldFrame = Time.frameCount;

    /// <summary>The sticker editor, every frame: the gun stands still, turned to one of its sides (<paramref name="roll"/>:
    /// round its barrel) and as big as fits. When the side changes it turns there. With <paramref name="closeTo"/> the
    /// camera moves in on the sticker in that place (0 to 3).</summary>
    public void PoseStickerEditor(float yaw, float roll, int closeTo = -1)
    {
        if (stickerEditFrame == Time.frameCount) return;
        var side = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, roll);
        bool opened = Time.frameCount - stickerEditFrame > 1;
        turntable.localRotation = opened ? side : Quaternion.RotateTowards(turntable.localRotation, side, TurnSpeed * Time.unscaledDeltaTime);
        stickerEditFrame = Time.frameCount;
        zoom = 0f;

        // As near as the whole side still fits in the picture (its length is across it), seen from a little above.
        float wide = halfSize.z, high = Mathf.Abs(roll) > 45f ? halfSize.x : halfSize.y, deep = Mathf.Abs(roll) > 45f ? halfSize.y : halfSize.x;
        float tan = Mathf.Tan(previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.93f;
        float distance = Mathf.Max(wide / previewCamera.aspect, high + deep * 0.15f) / tan + deep;
        Vector3 target = Vector3.zero;
        if (closeTo >= 0 && PlaceOfSticker(closeTo) is Vector3 sticker)
        {
            target = sticker;
            distance *= 0.42f;
        }
        float t = opened ? 1f : 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime);
        editTarget = Vector3.Lerp(editTarget, target, t);
        editDistance = Mathf.Lerp(editDistance, distance, t);
        var from = new Vector3(0f, 0.15f, -1f).normalized;
        previewCamera.transform.localPosition = editTarget + from * editDistance;
        previewCamera.transform.localRotation = Quaternion.LookRotation(-from);
    }

    // Where a sticker on the gun shown is, in the stage's space; null without one.
    Vector3? PlaceOfSticker(int slot)
    {
        if (gun == null) return null;
        for (int i = gun.childCount - 1; i >= 0; i--)
        {
            var child = gun.GetChild(i);
            if (child.name != "Sticker " + (slot + 1) || !child.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
            return turntable.parent.InverseTransformPoint(child.TransformPoint(filter.sharedMesh.bounds.center));
        }
        return null;
    }

    /// <summary>Which way a direction on the gun points in the picture: x to the right, y up, z away from the viewer.</summary>
    public Vector3 InPicture(Vector3 onGun) =>
        gun == null ? onGun : previewCamera.transform.InverseTransformDirection(gun.TransformDirection(onGun));

    public bool PickStickerSurface(Vector2 viewportPoint, out WeaponStickers.Placement placement)
    {
        placement = default;
        return gun != null && shownWeapon != null && StickerSpots.Pick(gun, shownWeapon, shownSkin,
            previewCamera.ViewportPointToRay(new Vector3(viewportPoint.x, viewportPoint.y, 0f)), out placement);
    }

    public void Hide()
    {
        previewCamera.enabled = false;
        if (gun != null) Destroy(gun.gameObject);
        gun = null;
        shownWeapon = null;
        shownSkin = null;
        shownGlove = null;
        shownCharacter = null;
        shownStickers = "";
        holdUntil = -1f;
        heldFrame = -10;
        stickerEditFrame = -10;
        zoom = 0f;
        placesKnown = false;
    }

    void Update()
    {
        if (!previewCamera.enabled) return;
        if (Time.frameCount - stickerEditFrame <= 1) return;
        float dt = Time.unscaledDeltaTime;
        bool held = Held;
        if (held && !placesKnown && gun != null) FindPlaces();
        if (fixedYaw >= 0f) turntable.localRotation = Quaternion.Euler(0f, fixedYaw, 0f);
        else if (held) turntable.localRotation = Quaternion.Euler(0f, Mathf.MoveTowardsAngle(turntable.localEulerAngles.y, StickerYaw, TurnSpeed * dt), 0f);
        else if (zoom <= 0f) turntable.Rotate(0f, 40f * dt, 0f, Space.Self);   // spins again once the camera is back out
        zoom = Mathf.MoveTowards(zoom, held && hasPlaces ? 1f : 0f, dt / ZoomTime);
        PlaceCamera();
    }

    // Between the whole gun and the stickers' close-up, eased.
    void PlaceCamera()
    {
        float t = Mathf.SmoothStep(0f, 1f, zoom);
        var cameraTransform = previewCamera.transform;
        cameraTransform.localPosition = Vector3.Lerp(farPosition, closePosition, t);
        Vector3 look = Vector3.Lerp(Vector3.zero, closeTarget, t) - cameraTransform.localPosition;
        if (look.sqrMagnitude > 1e-8f) cameraTransform.localRotation = Quaternion.LookRotation(look);
    }
}

using UnityEngine;
using UnityEngine.Rendering;

/// <summary>First-person gloves and sleeves, posed with the weapon.</summary>
public sealed class FirstPersonHands
{
    static readonly Color SwatSleeve = new Color(0.30f, 0.37f, 0.42f);
    static readonly Color TerroristSleeve = new Color(0.46f, 0.37f, 0.27f);

    readonly Arm right;
    readonly Arm left;

    public static FirstPersonHands Create(Transform parent, Team team) => new FirstPersonHands(parent, team);

    FirstPersonHands(Transform parent, Team team)
    {
        var root = new GameObject("First Person Hands").transform;
        root.SetParent(parent, false);
        Color fabric = team == Team.Swat ? SwatSleeve : TerroristSleeve;
        // The default gloves until the online account's Ice gloves are known; then GloveSkins.Version goes up and the
        // player's view model (and these hands) is built again.
        GloveSkin skin = GloveSkins.Equipped;
        right = new Arm(root, "Right", fabric, 1f, skin);
        left = new Arm(root, "Left", fabric, -1f, skin);
    }

    public void SetRight(Vector3 grip, Quaternion rotation, Vector3 sleeveEnd, float release) =>
        right.Pose(grip, rotation, sleeveEnd, release);

    public void SetLeft(Vector3 grip, Quaternion rotation, Vector3 sleeveEnd, float release) =>
        left.Pose(grip, rotation, sleeveEnd, release);

    sealed class Arm
    {
        readonly Transform glove;
        readonly Transform sleeve;
        readonly Vector3 gloveCenter;
        readonly Vector3 wrist;
        readonly float side;

        public Arm(Transform parent, string name, Color fabric, float side, GloveSkin skin)
        {
            this.side = side;
            gloveCenter = new Vector3(side * 0.025f, -0.004f, -0.033f);
            glove = GloveSkins.CreateGlove(parent, name + " Glove", side < 0f, skin);
            glove.localScale = Vector3.one * skin.InGameSize;
            float back = glove.GetComponent<MeshFilter>().sharedMesh.bounds.min.z * skin.InGameSize;
            wrist = gloveCenter + new Vector3(side * 0.005f, -0.006f, back + 0.008f);
            sleeve = CreateSleeve(parent, name + " Sleeve", fabric);
        }

        public void Pose(Vector3 grip, Quaternion rotation, Vector3 sleeveEnd, float release)
        {
            // A released grip tips away at the wrist while the glove stays rigid.
            Vector3 joint = grip + rotation * wrist;
            Quaternion tilt = rotation * Quaternion.Euler(-22f * release, 0f, side * 14f * release);
            glove.SetLocalPositionAndRotation(joint + tilt * (gloveCenter - wrist), tilt);

            Vector3 towardElbow = sleeveEnd - joint;
            float length = towardElbow.magnitude;
            Quaternion sleeveTurn = length > 0.001f ? Quaternion.LookRotation(towardElbow, rotation * Vector3.up) : rotation;
            sleeve.SetLocalPositionAndRotation(joint + towardElbow * 0.5f, sleeveTurn);
            sleeve.localScale = new Vector3(0.068f, 0.068f, length + 0.028f);
        }
    }

    static Transform CreateSleeve(Transform parent, string name, Color color)
    {
        var block = Effects.Shape(PrimitiveType.Cube, parent, Vector3.zero, Vector3.one, color);
        block.name = name;
        var renderer = block.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return block.transform;
    }
}

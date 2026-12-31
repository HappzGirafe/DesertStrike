using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// First-person gloves and sleeves, posed with the weapon. A character other than the default (CharacterSkins) has its
/// own hands and sleeves (CharacterHands): a cube hand where the default glove would be, and a sleeve like the team's,
/// with its cuff band; gloves other than the default ones are worn over its hand.
/// </summary>
public sealed class FirstPersonHands
{
    static readonly Color SwatSleeve = new Color(0.30f, 0.37f, 0.42f);
    static readonly Color TerroristSleeve = new Color(0.46f, 0.37f, 0.27f);
    const float SleeveThickness = 0.068f;
    // How far inside the hand the cuff starts (the wrist is inside the hand), so no gap shows between them.
    const float CuffInside = 0.008f;

    readonly Arm right;
    readonly Arm left;

    public static FirstPersonHands Create(Transform parent, Team team, string character) =>
        new FirstPersonHands(parent, team, character);

    FirstPersonHands(Transform parent, Team team, string character)
    {
        var root = new GameObject("First Person Hands").transform;
        root.SetParent(parent, false);
        Color fabric = team == Team.Swat ? SwatSleeve : TerroristSleeve;
        // The default gloves until the online account's gloves are known; then GloveSkins.Version goes up and the
        // player's view model (and these hands) is built again.
        GloveSkin skin = GloveSkins.Equipped;
        var own = CharacterHands.For(character);
        right = new Arm(root, "Right", fabric, 1f, skin, own);
        left = new Arm(root, "Left", fabric, -1f, skin, own);
    }

    public void SetRight(Vector3 grip, Quaternion rotation, Vector3 sleeveEnd, float release) =>
        right.Pose(grip, rotation, sleeveEnd, release);

    public void SetLeft(Vector3 grip, Quaternion rotation, Vector3 sleeveEnd, float release) =>
        left.Pose(grip, rotation, sleeveEnd, release);

    sealed class Arm
    {
        readonly Transform glove;
        readonly Transform sleeve;
        readonly Transform cuff, trim;   // a character's cuff band and its trim, or null
        readonly Vector3 gloveCenter;
        readonly Vector3 wrist;
        readonly float side;

        public Arm(Transform parent, string name, Color fabric, float side, GloveSkin skin, CharacterHands own)
        {
            this.side = side;
            bool left = side < 0f;
            gloveCenter = new Vector3(side * 0.025f, -0.004f, -0.033f);
            float size;
            if (own != null && GloveSkins.IsDefault(skin))
            {
                // The character's bare hand: a cube in its look, where the default glove would be and as big.
                glove = own.CreateHand(parent, name + " Hand");
                size = CharacterHands.HandSize;
            }
            else
            {
                glove = GloveSkins.CreateGlove(parent, name + " Glove", left, skin);
                size = skin.InGameSize;
            }
            glove.localScale = Vector3.one * size;
            float back = glove.GetComponent<MeshFilter>().sharedMesh.bounds.min.z * size;
            wrist = gloveCenter + new Vector3(side * 0.005f, -0.006f, back + 0.008f);

            if (own != null)
            {
                sleeve = own.CreateSleeve(parent, name + " Sleeve");
                cuff = own.CreateCuff(parent, name + " Cuff");
                trim = own.CreateTrim(parent, name + " Trim");
            }
            else sleeve = CreateSleeve(parent, name + " Sleeve", fabric);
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
            sleeve.localScale = new Vector3(SleeveThickness, SleeveThickness, length + 0.028f);
            if (cuff == null) return;

            // The cuff from inside the hand a little way up the arm, over the sleeve; the trim at its far end.
            Vector3 along = sleeveTurn * Vector3.forward;
            float reach = CuffInside + CharacterHands.CuffLength;
            Place(cuff, joint + along * (reach * 0.5f), sleeveTurn, CharacterHands.CuffThickness, reach);
            if (trim != null)
                Place(trim, joint + along * (reach - CharacterHands.TrimLength * 0.5f), sleeveTurn,
                      CharacterHands.TrimThickness, CharacterHands.TrimLength);
        }

        // A band round the sleeve: `thickness` times the sleeve's, `length` along it.
        static void Place(Transform band, Vector3 middle, Quaternion turn, float thickness, float length)
        {
            band.SetLocalPositionAndRotation(middle, turn);
            band.localScale = new Vector3(SleeveThickness * thickness, SleeveThickness * thickness, length);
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

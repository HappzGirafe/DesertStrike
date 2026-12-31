using System;
using UnityEngine;
using Ease = ViewModelInspect.Ease;

/// <summary>
/// The Knife box's Bayonet and Kukri in your own hands (since 1.22.16): each has its own way to come out (two that take turns),
/// three tricks on F, a different one each press, and two strokes that take turns as you hit. The Bayonet is quick and exact:
/// flipped out of a reverse grip, spun round the finger in its ring, stood on the palm, thrown from hand to hand. The Kukri is
/// heavy: it comes out in a whole circle or over the shoulder, draws eights, flies flat like a helicopter and rolls over the
/// back of the hand. Only the first-person view model gets one (<see cref="PlayerController"/> adds it to the model it has
/// built); bots, other players and the menus hold these knives still. Only what you see: a hit does what every knife's does.
/// </summary>
public class KnifeTricks : MonoBehaviour, IViewModelMoves
{
    // A move is keys (seconds, value) per channel, eased from each key to the next.
    // X Y Z: the hand moved, with the knife in it (metres in the view: right, up, ahead). Pitch Yaw Roll: turned about the grip
    // (degrees: pitch tips the point down, yaw swings it right, roll turns it to the left), on top of how it is held.
    // Hold: what the hand holds it by: 0 the grip, 1 the finger just behind the blade (in the Bayonet's ring), -1 the butt, on
    // the palm. Spin: turned about that place in the blade's own plane (-90: the point up; -180: a reverse grip). Twist: about
    // its length.
    // Free: how far the hand has let go (0 to 1). In the air AirSpin turns it end over end about its middle (rolled over, flat
    // like a helicopter), AirYaw swings it round, and AirX AirY AirZ move it off the hand, which stays where it is.
    // Palm: the hand alone rolled (-90: the palm up, 90: down). Left: how far the left hand has come from its guard to LeftX
    // LeftY LeftZ (from where the right one holds the knife at rest).
    const int X = 0, Y = 1, Z = 2, Pitch = 3, Yaw = 4, Roll = 5, Hold = 6, Spin = 7, Twist = 8, Free = 9, AirSpin = 10, AirYaw = 11,
              AirX = 12, AirY = 13, AirZ = 14, Palm = 15, Left = 16, LeftX = 17, LeftY = 18, LeftZ = 19, Channels = 20;

    // Turns: a move started over another one takes the short way round to them (whole turns look the same).
    static bool IsTurn(int channel) => channel >= Pitch && channel <= Roll || channel == Spin || channel == Twist || channel == AirSpin || channel == AirYaw;

    struct Key
    {
        public float Time, Value;
        public Ease Ease;   // how it gets here from the key before
    }

    static Key K(float time, float value, Ease ease = Ease.InOut) => new Key { Time = time, Value = value, Ease = ease };

    static (int Channel, Key[] Keys) On(int channel, params Key[] keys) => (channel, keys);

    sealed class Move
    {
        public readonly string Name;       // for the test
        public readonly float Length;
        public readonly float[] Catches;   // when it lands in a hand (heard)
        readonly Key[][] channels = new Key[Channels][];

        public Move(string name, float length, float[] catches, params (int Channel, Key[] Keys)[] on)
        {
            Name = name;
            Length = length;
            Catches = catches ?? Array.Empty<float>();
            foreach (var (channel, keys) in on) channels[channel] = keys;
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

    // ----------------------------------------------------------------- the Bayonet

    // Out of the sheath in a reverse grip, the blade along the forearm; flipped over the top one and a half turns and caught.
    static readonly Move Flip = new Move("draw flip", 0.86f, new[] { 0.6f },
        On(X, K(0f, -0.02f), K(0.6f, -0.05f), K(0.86f, 0f)),
        On(Y, K(0f, 0.02f), K(0.2f, 0.01f), K(0.3f, 0.04f), K(0.58f, 0.045f), K(0.66f, 0.015f), K(0.86f, 0f)),
        On(Pitch, K(0f, -8f), K(0.2f, -14f), K(0.3f, -4f), K(0.6f, -6f), K(0.68f, 6f), K(0.86f, 0f)),
        On(Yaw, K(0f, -54f), K(0.6f, -48f), K(0.86f, 0f)),
        On(Spin, K(0f, -492f), K(0.2f, -500f), K(0.26f, -520f), K(0.6f, 0f, Ease.Linear)),
        On(AirY, K(0.24f, 0f), K(0.42f, 0.1f, Ease.Out), K(0.6f, 0f, Ease.In)),
        On(Free, K(0.22f, 0f), K(0.3f, 1f), K(0.52f, 1f), K(0.6f, 0f)));

    // Thrown up ahead of the hand, two turns end over end, and snatched out of the air.
    static readonly Move Snatch = new Move("draw snatch", 0.95f, new[] { 0.64f },
        On(X, K(0f, 0.03f), K(0.44f, 0.03f), K(0.64f, -0.05f), K(0.95f, 0f)),
        On(Y, K(0f, -0.1f), K(0.44f, -0.11f), K(0.62f, 0.05f), K(0.72f, 0.02f), K(0.95f, 0f)),
        On(Z, K(0.44f, 0f), K(0.62f, 0.03f), K(0.74f, -0.03f), K(0.95f, 0f)),
        On(Yaw, K(0f, -52f), K(0.64f, -50f), K(0.95f, 0f)),
        On(Pitch, K(0.6f, 0f), K(0.7f, -12f), K(0.95f, 0f)),
        On(AirSpin, K(0f, 810f), K(0.62f, 0f, Ease.Linear)),
        On(AirX, K(0f, -0.08f), K(0.44f, -0.08f), K(0.62f, 0f)),
        On(AirY, K(0f, 0f), K(0.34f, 0.34f, Ease.Out), K(0.62f, 0f, Ease.In)),
        On(Free, K(0f, 1f), K(0.56f, 1f), K(0.64f, 0f)));

    // The finger in its ring: swung back a little, three turns faster and faster, stopped; then rolled once in the fingers.
    static readonly Move RingSpin = new Move("ring spin", 3f, new[] { 1.72f },
        On(X, K(0f, 0f), K(0.35f, -0.05f), K(2.5f, -0.05f), K(3f, 0f)),
        On(Y, K(0f, 0f), K(0.35f, 0.02f), K(1.66f, 0.025f), K(1.76f, 0.005f), K(2f, 0.02f), K(3f, 0f)),
        On(Pitch, K(0f, 0f), K(0.35f, -6f), K(1.72f, -4f), K(1.8f, -12f), K(2.4f, -12f), K(3f, 0f)),
        On(Yaw, K(0f, 0f), K(0.35f, -58f), K(2.45f, -52f), K(3f, 0f)),
        On(Hold, K(0.12f, 0f), K(0.42f, 1f), K(1.62f, 1f), K(1.82f, 0f)),
        On(Spin, K(0.3f, 0f), K(0.56f, 38f), K(0.92f, -200f, Ease.In), K(1.5f, -960f, Ease.Linear), K(1.72f, -1092f, Ease.Out), K(1.86f, -1080f)),
        On(Free, K(0.2f, 0f), K(0.45f, 0.45f), K(1.6f, 0.45f), K(1.78f, 0f)),
        On(Twist, K(1.95f, 0f), K(2.45f, 360f)));

    // Stood on its butt on the open palm, where it sways and the hand keeps under it; then thrown off, two turns, and caught.
    static readonly Move Balance = new Move("balance", 3.6f, new[] { 0.62f, 2.76f },
        On(X, K(0f, 0f), K(0.45f, -0.09f), K(0.95f, -0.105f), K(1.3f, -0.075f), K(1.65f, -0.1f), K(1.95f, -0.088f), K(2.76f, -0.07f), K(3.6f, 0f)),
        On(Y, K(0f, 0f), K(0.45f, -0.02f), K(1.95f, -0.02f), K(2.12f, -0.06f), K(2.28f, 0.02f), K(2.7f, 0.03f), K(2.84f, -0.01f), K(3.6f, 0f)),
        On(Z, K(0f, 0f), K(0.45f, 0.03f), K(2.3f, 0.03f), K(2.8f, 0f)),
        On(Yaw, K(0f, 0f), K(0.45f, -30f), K(2.2f, -34f), K(2.76f, -52f), K(3.6f, 0f)),
        On(Roll, K(0.6f, 0f), K(0.95f, 9f), K(1.3f, -8f), K(1.65f, 5f), K(1.95f, 0f)),
        On(Palm, K(0.05f, 0f), K(0.4f, -84f), K(2.2f, -84f), K(2.55f, 0f)),
        On(Hold, K(0.2f, 0f), K(0.5f, -1f), K(2.2f, -1f), K(2.6f, 0f)),
        On(Spin, K(0.1f, 0f), K(0.55f, -90f), K(0.85f, -83f), K(1.2f, -96f), K(1.6f, -86f), K(1.95f, -90f), K(2.2f, -90f), K(2.72f, -720f, Ease.Linear)),
        On(AirY, K(0.2f, 0f), K(0.4f, 0.06f, Ease.Out), K(0.6f, 0f, Ease.In), K(2.2f, 0f), K(2.45f, 0.22f, Ease.Out), K(2.74f, 0f, Ease.In)),
        On(Free, K(0.15f, 0f), K(0.35f, 0.8f), K(0.62f, 0.3f), K(2.15f, 0.3f), K(2.3f, 1f), K(2.66f, 1f), K(2.76f, 0f)));

    // Tossed across to the left hand, turned round once in it, and thrown back with two turns.
    static readonly Move HandToHand = new Move("hand to hand", 3.2f, new[] { 0.92f, 2.28f },
        On(X, K(0f, 0f), K(0.35f, 0.02f), K(2.28f, 0.01f), K(3.2f, 0f)),
        On(Y, K(0f, 0f), K(0.35f, -0.01f), K(0.46f, -0.035f), K(0.56f, 0.02f), K(0.9f, -0.03f), K(2f, -0.03f), K(2.24f, 0.02f), K(2.36f, -0.02f), K(3.2f, 0f)),
        On(Yaw, K(0f, 0f), K(0.35f, -34f), K(2.3f, -40f), K(3.2f, 0f)),
        On(Palm, K(0.2f, 0f), K(0.5f, -30f), K(2f, -30f), K(2.3f, 0f)),
        On(Free, K(0.46f, 0f), K(0.56f, 1f), K(2.2f, 1f), K(2.28f, 0f)),
        On(AirX, K(0.5f, 0f), K(0.92f, -0.32f, Ease.Linear), K(1.4f, -0.29f), K(1.78f, -0.33f), K(2.28f, 0f, Ease.Linear)),
        On(AirY, K(0.5f, 0f), K(0.7f, 0.17f, Ease.Out), K(0.92f, 0.07f, Ease.In), K(1f, 0.04f), K(1.35f, 0.1f), K(1.7f, 0.04f), K(1.78f, 0.07f), K(2f, 0.25f, Ease.Out), K(2.28f, 0f, Ease.In)),
        On(AirYaw, K(0.5f, 0f), K(0.92f, 66f), K(1.8f, 70f), K(2.28f, 0f)),
        On(AirSpin, K(0.5f, 0f), K(0.92f, -360f, Ease.Linear), K(1.05f, -350f), K(1.6f, -720f), K(1.78f, -712f), K(2.28f, -1440f, Ease.Linear)),
        On(Left, K(0.1f, 0f), K(0.6f, 1f), K(2f, 1f), K(2.6f, 0f)),
        On(LeftX, K(0f, -0.31f), K(0.92f, -0.31f), K(1.4f, -0.28f), K(1.78f, -0.32f), K(2.2f, -0.3f)),
        On(LeftY, K(0f, -0.04f), K(0.6f, 0.01f), K(0.92f, 0.04f), K(1f, 0.01f), K(1.35f, 0.07f), K(1.7f, 0.01f), K(1.82f, 0.06f), K(2.2f, -0.02f)));

    // A stab straight ahead, and a cut back across to the right with the blade flat.
    static readonly Move Stab = new Move("hit stab", 0.4f, null,
        On(X, K(0f, 0f), K(0.09f, -0.15f, Ease.Out), K(0.17f, -0.145f), K(0.4f, 0f)),
        On(Y, K(0f, 0f), K(0.09f, 0.085f, Ease.Out), K(0.17f, 0.08f), K(0.4f, 0f)),
        On(Z, K(0f, 0f), K(0.09f, 0.2f, Ease.Out), K(0.17f, 0.17f), K(0.4f, 0f)),
        On(Pitch, K(0f, 0f), K(0.09f, 6f), K(0.17f, 4f), K(0.4f, 0f)),
        On(Yaw, K(0f, 0f), K(0.09f, 8f), K(0.17f, 6f), K(0.4f, 0f)),
        On(Roll, K(0f, 0f), K(0.1f, -88f), K(0.18f, -80f), K(0.4f, 0f)));
    static readonly Move Backhand = new Move("hit backhand", 0.44f, null,
        On(X, K(0f, 0f), K(0.05f, -0.2f, Ease.Out), K(0.12f, -0.16f), K(0.2f, -0.03f), K(0.44f, 0f)),
        On(Y, K(0f, 0f), K(0.05f, 0.05f), K(0.2f, 0.06f), K(0.44f, 0f)),
        On(Z, K(0f, 0f), K(0.05f, 0.03f), K(0.12f, 0.12f), K(0.44f, 0f)),
        On(Yaw, K(0f, 0f), K(0.05f, -56f, Ease.Out), K(0.2f, 112f), K(0.25f, 114f), K(0.44f, 0f)),
        On(Roll, K(0f, 0f), K(0.05f, 68f, Ease.Out), K(0.25f, 76f), K(0.44f, 0f)));

    // ----------------------------------------------------------------- the Kukri

    // Swung round in a whole circle as it comes out: its weight pulls the hand down before it settles.
    static readonly Move Wheel = new Move("draw wheel", 1f, null,
        On(X, K(0f, -0.02f), K(0.3f, -0.03f), K(0.62f, -0.09f), K(1f, 0f)),
        On(Y, K(0f, 0.02f), K(0.26f, 0.09f), K(0.62f, -0.03f), K(0.72f, -0.05f), K(1f, 0f)),
        On(Z, K(0f, -0.02f), K(0.45f, 0.05f), K(1f, 0f)),
        On(Pitch, K(0f, -70f), K(0.2f, -98f), K(0.62f, 372f), K(0.74f, 382f, Ease.Out), K(1f, 360f)),
        On(Yaw, K(0f, -44f), K(0.62f, -46f), K(1f, 0f)));

    // Drawn from the back, over the shoulder: down in front, and the wrist brings the point up again.
    static readonly Move Shoulder = new Move("draw shoulder", 1f, null,
        On(X, K(0f, 0.26f), K(0.14f, 0.22f), K(0.42f, -0.12f), K(0.56f, -0.12f), K(1f, 0f)),
        On(Y, K(0f, 0.62f), K(0.14f, 0.42f, Ease.Linear), K(0.42f, -0.01f), K(0.54f, -0.05f), K(1f, 0f)),
        On(Z, K(0f, -0.26f), K(0.14f, -0.18f), K(0.42f, 0.06f), K(1f, 0f)),
        On(Pitch, K(0f, -120f), K(0.12f, -112f), K(0.42f, 36f), K(0.56f, 44f, Ease.Out), K(1f, 0f)),
        On(Yaw, K(0f, 0f), K(0.42f, -36f), K(1f, 0f)),
        On(Roll, K(0f, 0f), K(0.42f, -20f), K(1f, 0f)));

    // Eights: whole circles of the blade, in turns to the left and the right of the hand, stopped dead; then its side shown.
    static readonly Move Eights = new Move("eights", 3.4f, null,
        On(X, K(0f, 0f), K(0.32f, 0.02f), K(0.66f, -0.17f), K(1.06f, 0.05f), K(1.46f, -0.17f), K(1.86f, -0.02f), K(2.3f, -0.05f), K(2.8f, -0.05f), K(3.4f, 0f)),
        On(Y, K(0f, 0f), K(0.32f, 0.05f), K(0.56f, 0f), K(0.86f, 0.06f), K(1.1f, 0f), K(1.4f, 0.06f), K(1.8f, -0.03f), K(2f, 0.01f), K(3.4f, 0f)),
        On(Pitch, K(0f, 0f), K(0.32f, -58f), K(1.72f, 1080f, Ease.Linear), K(1.84f, 1112f, Ease.Out), K(2.2f, 1068f), K(2.8f, 1066f), K(3.4f, 1080f)),
        On(Yaw, K(0f, 0f), K(0.32f, -14f), K(0.66f, -50f), K(1.06f, 14f), K(1.46f, -50f), K(1.86f, -26f), K(2.25f, -60f), K(2.75f, -56f), K(3.4f, 0f)),
        On(Roll, K(0f, 0f), K(0.32f, 8f), K(0.66f, 26f), K(1.06f, -26f), K(1.46f, 26f), K(1.86f, 0f), K(2.25f, 8f), K(3.4f, 0f)));

    // Laid flat and thrown up spinning like a helicopter, three turns, and caught.
    static readonly Move Helicopter = new Move("helicopter", 3.1f, new[] { 1.52f },
        On(X, K(0f, 0f), K(0.42f, -0.06f), K(1.6f, -0.06f), K(2.4f, -0.05f), K(3.1f, 0f)),
        On(Y, K(0f, 0f), K(0.38f, 0.01f), K(0.52f, -0.045f), K(0.62f, 0.02f), K(1.5f, 0.02f), K(1.62f, -0.045f), K(1.95f, 0.01f), K(3.1f, 0f)),
        On(Yaw, K(0f, 0f), K(0.42f, -40f), K(1.55f, -40f), K(2.05f, -60f), K(2.55f, -56f), K(3.1f, 0f)),
        On(Roll, K(0f, 0f), K(0.42f, 80f), K(1.6f, 80f), K(2.05f, 6f), K(3.1f, 0f)),
        On(Pitch, K(0f, 0f), K(0.42f, -26f), K(1.6f, -26f), K(2.05f, -12f), K(2.55f, -12f), K(3.1f, 0f)),
        On(Free, K(0.56f, 0f), K(0.64f, 1f), K(1.44f, 1f), K(1.52f, 0f)),
        On(AirSpin, K(0.56f, 0f), K(1.52f, -1080f, Ease.Linear)),
        On(AirX, K(0.56f, 0f), K(1.04f, -0.07f), K(1.52f, 0f)),
        On(AirY, K(0.56f, 0f), K(1.04f, 0.2f, Ease.Out), K(1.52f, 0f, Ease.In)));

    // Rolled over the back of the hand into the palm again, then high and slow, end over end, and caught with its whole weight.
    static readonly Move OverTheHand = new Move("over the hand", 3.5f, new[] { 1.1f, 2.5f },
        On(X, K(0f, 0f), K(0.35f, -0.08f), K(2.5f, -0.07f), K(3.5f, 0f)),
        On(Y, K(0f, 0f), K(0.35f, 0f), K(0.7f, -0.02f), K(1.1f, 0.01f), K(1.36f, 0f), K(1.5f, -0.07f), K(1.62f, 0.03f), K(2.46f, 0.04f), K(2.62f, -0.07f), K(2.95f, 0.01f), K(3.5f, 0f)),
        On(Yaw, K(0f, 0f), K(0.35f, -46f), K(2.6f, -52f), K(3.5f, 0f)),
        On(Palm, K(0.15f, 0f), K(0.45f, 80f), K(0.85f, 80f), K(1.12f, 0f)),
        On(Spin, K(0.3f, 0f), K(1.1f, -360f)),
        On(Free, K(0.3f, 0f), K(0.45f, 0.7f), K(0.98f, 0.7f), K(1.1f, 0f), K(1.54f, 0f), K(1.62f, 1f), K(2.4f, 1f), K(2.5f, 0f)),
        On(AirX, K(0.3f, 0f), K(0.5f, -0.06f), K(0.74f, 0.02f), K(0.94f, 0.07f), K(1.1f, 0f), K(1.56f, 0f), K(2.03f, -0.06f), K(2.5f, 0f)),
        On(AirY, K(0.3f, 0f), K(0.5f, 0.06f), K(0.74f, 0.1f), K(0.94f, 0.05f), K(1.1f, 0f), K(1.56f, 0f), K(2.03f, 0.26f, Ease.Out), K(2.5f, 0f, Ease.In)),
        On(AirSpin, K(1.56f, 0f), K(2.5f, -720f, Ease.Linear)));

    // A chop from the upper right down to the left, and a cut back up to the right.
    static readonly Move Chop = new Move("hit chop", 0.45f, null,
        On(X, K(0f, 0f), K(0.05f, 0.05f, Ease.Out), K(0.17f, -0.2f), K(0.23f, -0.2f), K(0.45f, 0f)),
        On(Y, K(0f, 0f), K(0.05f, 0.15f, Ease.Out), K(0.17f, -0.05f), K(0.23f, -0.07f), K(0.45f, 0f)),
        On(Z, K(0f, 0f), K(0.05f, 0f), K(0.15f, 0.13f), K(0.45f, 0f)),
        On(Pitch, K(0f, 0f), K(0.05f, -58f, Ease.Out), K(0.17f, 42f), K(0.23f, 46f), K(0.45f, 0f)),
        On(Yaw, K(0f, 0f), K(0.17f, -26f), K(0.45f, 0f)),
        On(Roll, K(0f, 0f), K(0.05f, -28f), K(0.23f, -34f), K(0.45f, 0f)));
    static readonly Move Rise = new Move("hit rise", 0.46f, null,
        On(X, K(0f, 0f), K(0.05f, -0.18f, Ease.Out), K(0.19f, 0f), K(0.46f, 0f)),
        On(Y, K(0f, 0f), K(0.05f, -0.03f, Ease.Out), K(0.19f, 0.12f), K(0.25f, 0.13f), K(0.46f, 0f)),
        On(Z, K(0f, 0f), K(0.05f, 0.03f), K(0.13f, 0.13f), K(0.46f, 0f)),
        On(Pitch, K(0f, 0f), K(0.05f, 34f, Ease.Out), K(0.19f, -44f), K(0.25f, -48f), K(0.46f, 0f)),
        On(Yaw, K(0f, 0f), K(0.05f, -44f, Ease.Out), K(0.19f, 84f), K(0.25f, 88f), K(0.46f, 0f)),
        On(Roll, K(0f, 0f), K(0.05f, 40f, Ease.Out), K(0.25f, 58f), K(0.46f, 0f)));

    // ----------------------------------------------------------------- the two knives

    sealed class Knife
    {
        public string Skin;
        public Vector3 Turn, Shift;         // how it is held: turned about its grip and moved, so that its blade shows
        public Vector3 Finger;              // where the finger goes just behind the blade, from the grip's middle ...
        public float Middle;                // ... and how far ahead of it the knife's weight is
        public Move[] Draws, Inspects, Hits;
        public int DrawsDone, InspectsDone; // each time the next one (the knife is built again each time it comes out)
    }

    static readonly Knife[] Knives =
    {
        new Knife
        {
            Skin = "Bayonet", Turn = new Vector3(-14f, -20f, 4f), Shift = new Vector3(-0.012f, -0.012f, -0.03f),
            Finger = new Vector3(0f, 0.034f, 0.066f), Middle = 0.07f,
            Draws = new[] { Flip, Snatch }, Inspects = new[] { RingSpin, Balance, HandToHand }, Hits = new[] { Stab, Backhand },
        },
        new Knife
        {
            Skin = "Kukri", Turn = new Vector3(-20f, -20f, 6f), Shift = new Vector3(-0.012f, -0.008f, -0.03f),
            Finger = new Vector3(0f, 0.004f, 0.05f), Middle = 0.1f,
            Draws = new[] { Wheel, Shoulder }, Inspects = new[] { Eights, Helicopter, OverTheHand }, Hits = new[] { Chop, Rise },
        },
    };

    /// <summary>Adds the moves of the knife <paramref name="skin"/> to its first-person model, if it has any.</summary>
    public static void AddTo(Transform root, WeaponData weapon, WeaponSkin skin)
    {
        if (weapon == null || !weapon.IsMelee || skin == null) return;
        foreach (var knife in Knives)
            if (skin.Id.EndsWith(knife.Skin, StringComparison.OrdinalIgnoreCase)) root.gameObject.AddComponent<KnifeTricks>().Setup(root, knife);
    }

    static readonly Vector3 Fingertips = new Vector3(-0.004f, 0.03f, 0.036f);    // where a knife held by the finger is, from the grip in the hand
    static readonly Vector3 OnPalm = new Vector3(0.004f, 0.034f, -0.016f);       // where its butt stands on the open palm
    const float GloveRoll = 14f;                                                 // how the glove holds a knife (PlayerController)
    const float BlendTime = 0.15f;     // F again mid-trick: the first moments ease over from where the knife is
    const float HitAgain = 1f;         // the strokes begin with the first one again after this long

    Knife knife;
    Transform model;
    Vector3 restPosition, grip, finger, middle, butt;
    Quaternion restRotation;
    Move playing;                                  // or null: held still
    bool inspecting;
    float time;
    int hit = -1;
    float hitAt = -99f;
    readonly float[] now = new float[Channels];    // the pose shown
    readonly float[] from = new float[Channels];   // the pose a move started from
    Vector3 handAt, leftAt;                        // what Pose made of it, in the model's space
    Quaternion handTurn = Quaternion.identity, shownTurn = Quaternion.identity;

    void Setup(Transform root, Knife which)
    {
        knife = which;
        foreach (Transform child in root)
            if (child.GetComponentInChildren<MeshFilter>(true) != null)
            {
                model = child;
                break;
            }
        if (model == null) return;
        restPosition = model.localPosition;
        restRotation = model.localRotation;
        grip = root.InverseTransformPoint((root.parent != null ? root.parent : root).TransformPoint(ViewModelInspect.HandPivot(WeaponData.Knife, root)));
        finger = grip + which.Finger;
        middle = grip + Vector3.forward * which.Middle;
        float back = grip.z;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            Bounds bounds = filter.sharedMesh.bounds;
            Matrix4x4 toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
                back = Mathf.Min(back, toRoot.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1))).z);
        }
        butt = new Vector3(grip.x, grip.y, back);
        Pose();
        enabled = false;
    }

    public float Draw() => knife == null ? 0f : Play(knife.Draws[knife.DrawsDone++ % knife.Draws.Length], false);

    public float Inspect() => knife == null ? 0f : Play(knife.Inspects[knife.InspectsDone++ % knife.Inspects.Length], true);

    public void Stop()
    {
        playing = null;
        enabled = false;
        Array.Clear(now, 0, Channels);
        Pose();
    }

    float Play(Move move, bool inspect)
    {
        bool blend = playing != null;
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
        lastTurn = shownTurn;
        if (!inspect) SoundFX.Play(SoundFX.KnifeOut, Vector3.zero, 0.34f, knife.Skin == "Kukri" ? 0.86f : 1.06f, false);
        return move.Length;
    }

    void Update()
    {
        if (playing == null)
        {
            enabled = false;
            return;
        }
        // Paused (a network game runs on behind the pause menu): it waits, like the hand that holds it.
        if (GameManager.Instance != null && GameManager.Instance.IsPaused) return;
        float before = time;
        time += Time.deltaTime;
        float hold = inspecting ? ViewModelInspect.HoldInspectAt : ViewModelInspect.HoldDrawAt;
        if (hold >= 0f) time = Mathf.Min(time, hold);   // -ds-inspect / -ds-draw: it stops there, like the hand
        foreach (float at in playing.Catches)
            if (before < at && time >= at) SoundFX.Play(SoundFX.KnifeCatch, Vector3.zero, 0.5f, (knife.Skin == "Kukri" ? 0.85f : 1.05f) * UnityEngine.Random.Range(0.96f, 1.04f), false);
        if (time >= playing.Length)
        {
            Stop();   // over: exactly as it is held
            return;
        }
        Sample();
        Pose();
        // Its spins whoosh.
        if (Time.deltaTime > 0f) whooshes.Turn(Quaternion.Angle(lastTurn, shownTurn) / Time.deltaTime, Time.deltaTime);
        lastTurn = shownTurn;
    }

    Quaternion lastTurn = Quaternion.identity;
    readonly SoundFX.Whooshes whooshes = new SoundFX.Whooshes();

    void Sample()
    {
        float blend = time < BlendTime ? ViewModelInspect.Eased(Ease.InOut, time / BlendTime) : 1f;
        for (int c = 0; c < Channels; c++) now[c] = Mathf.LerpUnclamped(from[c], playing.Sample(c, time), blend);
    }

    // Places the knife and the hands for `now`. The hand is where the grip is held, turned about it; the knife hangs in it by
    // the place it is held by, turned about that one. In the air it also turns about its middle, away from the hand.
    void Pose()
    {
        if (model == null) return;
        Quaternion hand = Quaternion.Euler(knife.Turn) * Quaternion.Euler(now[Pitch], now[Yaw], now[Roll]);
        Vector3 at = grip + knife.Shift + new Vector3(now[X], now[Y], now[Z]);
        float hold = Mathf.Clamp(now[Hold], -1f, 1f);
        Vector3 place = hold >= 0f ? Vector3.Lerp(grip, finger, hold) : Vector3.Lerp(grip, butt, -hold);
        Vector3 inHand = hold >= 0f ? Fingertips * hold : OnPalm * -hold;
        Quaternion spin = Quaternion.Euler(now[Spin], 0f, 0f) * Quaternion.Euler(0f, 0f, now[Twist]);
        Vector3 centre = at + hand * (inHand + spin * (middle - place)) + new Vector3(now[AirX], now[AirY], now[AirZ]);
        shownTurn = Quaternion.Euler(0f, now[AirYaw], 0f) * hand * Quaternion.Euler(now[AirSpin], 0f, 0f) * spin;
        model.localRotation = shownTurn * restRotation;
        model.localPosition = centre + shownTurn * (restPosition - middle);
        handAt = at;
        handTurn = hand * Quaternion.Euler(0f, 0f, GloveRoll + now[Palm]);
        leftAt = grip + knife.Shift + new Vector3(now[LeftX], now[LeftY], now[LeftZ]);
    }

    // ----------------------------------------------------------------- the hands (PlayerController.PoseHands)

    /// <summary>The right hand's place and turn in <paramref name="space"/>, and how far it has let go.</summary>
    public void RightHand(Transform space, out Vector3 at, out Quaternion turn, out float release)
    {
        at = space.InverseTransformPoint(transform.TransformPoint(handAt));
        turn = Quaternion.Inverse(space.rotation) * transform.rotation * handTurn;
        release = Mathf.Clamp01(now[Free]);
    }

    /// <summary>Brings the left hand from its guard to the knife, as far as the trick has it.</summary>
    public void LeftHand(Transform space, ref Vector3 at, ref Quaternion turn)
    {
        float reach = Mathf.Clamp01(now[Left]);
        if (reach <= 0f) return;
        at = Vector3.Lerp(at, space.InverseTransformPoint(transform.TransformPoint(leftAt)), reach);
        turn = Quaternion.Slerp(turn, Quaternion.Euler(-14f, 34f, -GloveRoll), reach);
    }

    // ----------------------------------------------------------------- hits

    /// <summary>A hit: the next stroke (the first one again after a while without any).</summary>
    public void NextHit()
    {
        hit = Time.time - hitAt < HitAgain ? hit + 1 : 0;
        hitAt = Time.time;
    }

    /// <summary>How the stroke moves and turns the hand, <paramref name="seconds"/> after the hit.</summary>
    public void Hit(float seconds, out Vector3 moved, out Quaternion turned)
    {
        moved = Vector3.zero;
        turned = Quaternion.identity;
        if (knife == null || hit < 0) return;
        var stroke = knife.Hits[hit % knife.Hits.Length];
        if (seconds >= stroke.Length) return;
        moved = new Vector3(stroke.Sample(X, seconds), stroke.Sample(Y, seconds), stroke.Sample(Z, seconds));
        turned = Quaternion.Euler(stroke.Sample(Pitch, seconds), stroke.Sample(Yaw, seconds), stroke.Sample(Roll, seconds));
    }

    // ----------------------------------------------------------------- the test (SelfTests: -ds-test knives)

    internal int Count(string what) => what == "draw" ? knife.Draws.Length : what == "inspect" ? knife.Inspects.Length : knife.Hits.Length;

    /// <summary>Tests: the draw, inspect or hit number <paramref name="i"/> comes next; its name and length.</summary>
    internal (string Name, float Length) Next(string what, int i)
    {
        if (what == "draw") knife.DrawsDone = i;
        else if (what == "inspect") knife.InspectsDone = i;
        else
        {
            hit = i - 1;
            hitAt = Time.time;
        }
        var move = (what == "draw" ? knife.Draws : what == "inspect" ? knife.Inspects : knife.Hits)[i];
        return (move.Name, move.Length);
    }
}

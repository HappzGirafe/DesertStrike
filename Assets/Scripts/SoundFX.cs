using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

/// <summary>Procedurally generated sound effects, so the project needs no audio files.</summary>
public static class SoundFX
{
    const int SampleRate = 44100;
    const float TwoPi = Mathf.PI * 2f;

    public static AudioClip Shot, MuffledShot, KnifeSwing, Reload, Step, HitMarker, Headshot, Hurt, Buy, RoundStart, DryFire,
                            RocketLaunch, Explosion, Beep, PlantStart, PlantDone, DefuseStart, DefuseDone;

    // The knives in the player's own hand: the balisong's handles and latch (Balisong), and the whoosh of a knife spun or
    // tossed fast (Balisong, KarambitSpin; see Whooshes).
    public static AudioClip BalisongClick, BalisongClack, BalisongLatch, Whoosh;
    // The Bayonet's and the Kukri's (KnifeTricks): the handle slapping into the palm, and the blade ringing as it comes out.
    public static AudioClip KnifeCatch, KnifeOut;

    // The party skins' (PartyRocket): the popper with its horn as the launcher fires, coins falling where it explodes.
    public static AudioClip PartyPop, CoinJingle;

    // The grenades': the throw, a can hitting the ground, smoke pouring out, the bang and the ringing in the ears after it, a
    // bottle breaking, the fire's first burst, the fire itself (a loop), and the plain grenade blowing up.
    public static AudioClip Throw, GrenadeBounce, SmokeHiss, FlashBang, EarRing, GlassBreak, FireBurst, FireLoop, GrenadeBlast;

    static readonly System.Random noise = new System.Random(7);

    public static void Init()
    {
        if (Shot != null) return;
        Shot = Make("Shot", 0.45f, 0.35f, t => Noise() * Mathf.Exp(-t * 22f) * 0.8f
                                              + Mathf.Sin(t * TwoPi * 70f) * Mathf.Exp(-t * 14f) * 0.7f);
        // Through a muffler (the USP): a short puff of air over a soft thump, then the slide's click.
        MuffledShot = Make("Muffled Shot", 0.26f, 0.3f, t => Noise() * Mathf.Exp(-t * 48f) * 0.75f
                                                            + Mathf.Sin(t * TwoPi * 150f) * Mathf.Exp(-t * 34f) * 0.42f
                                                            + Noise() * Click(t, 0.055f) * 0.4f);
        KnifeSwing = Make("Knife", 0.18f, 0.2f, t => Noise() * Mathf.Exp(-Mathf.Pow((t - 0.07f) / 0.03f, 2f)) * 0.5f);
        Reload = Make("Reload", 0.7f, 0.6f, t => Noise() * (Click(t, 0f) + Click(t, 0.2f) + Click(t, 0.55f)) * 0.6f);
        Step = Make("Step", 0.15f, 0.08f, t => Noise() * Mathf.Exp(-t * 35f) * 0.6f);
        HitMarker = Make("Hit", 0.1f, 1f, t => Mathf.Sin(t * TwoPi * 1800f) * Mathf.Exp(-t * 50f) * 0.35f);
        Headshot = Make("Headshot", 0.25f, 1f, t => Mathf.Sin(t * TwoPi * 2600f) * Mathf.Exp(-t * 22f) * 0.4f
                                                     + Mathf.Sin(t * TwoPi * 1300f) * Mathf.Exp(-t * 30f) * 0.3f);
        Hurt = Make("Hurt", 0.3f, 0.3f, t => Mathf.Sin(t * TwoPi * 110f) * Mathf.Exp(-t * 12f) * 0.6f
                                             + Noise() * Mathf.Exp(-t * 30f) * 0.3f);
        Buy = Make("Buy", 0.2f, 1f, t => t < 0.08f
            ? Mathf.Sin(t * TwoPi * 880f) * Mathf.Exp(-t * 20f) * 0.3f
            : Mathf.Sin(t * TwoPi * 1320f) * Mathf.Exp(-(t - 0.08f) * 20f) * 0.3f);
        RoundStart = Make("RoundStart", 0.3f, 1f, t => (t < 0.1f || (t > 0.15f && t < 0.25f) ? 1f : 0f)
                                                         * Mathf.Sin(t * TwoPi * 1000f) * 0.2f);
        DryFire = Make("DryFire", 0.08f, 0.7f, t => Noise() * Click(t, 0f) * 0.5f);
        RocketLaunch = Make("RocketLaunch", 0.6f, 0.15f, t => Noise() * Mathf.Exp(-t * 6f) * Mathf.Min(1f, t * 40f) * 0.9f);
        Explosion = Make("Explosion", 1.4f, 0.08f, t => Noise() * Mathf.Exp(-t * 3.5f) * 1.6f
                                                        + Mathf.Sin(t * TwoPi * 40f) * Mathf.Exp(-t * 4f) * 0.8f);
        Beep = Make("Beep", 0.09f, 1f, t => Mathf.Sin(t * TwoPi * 2100f) * Mathf.Min(1f, (0.09f - t) * 60f) * 0.35f);
        PlantStart = Make("Plant Start", 0.46f, 0.8f, t => Pulse(t, 0f, 650f) + Pulse(t, 0.16f, 860f) + Pulse(t, 0.32f, 1120f));
        PlantDone = Make("Plant Done", 0.47f, 0.8f, t => Pulse(t, 0f, 900f) + Pulse(t, 0.18f, 1450f));
        DefuseStart = Make("Defuse Start", 0.54f, 0.55f, t => Pulse(t, 0f, 430f) + Pulse(t, 0.27f, 380f) + Noise() * Click(t, 0.12f) * 0.32f);
        DefuseDone = Make("Defuse Done", 0.51f, 0.8f, t => Pulse(t, 0f, 1100f) + Pulse(t, 0.15f, 810f) + Pulse(t, 0.3f, 540f));
        // A balisong handle reaching its stop: a light, bright metal tick.
        BalisongClick = Make("Balisong Click", 0.07f, 0.85f, t => Noise() * Mathf.Exp(-t * 900f) * 0.45f
            + Ring(t, 3200f, 110f, 0.26f) + Ring(t, 5150f, 150f, 0.17f) + Ring(t, 7400f, 210f, 0.1f));
        // Its two handles slapping together (opened or closed): a louder, fuller clack.
        BalisongClack = Make("Balisong Clack", 0.14f, 0.6f, t => Noise() * Mathf.Exp(-t * 480f) * 0.7f
            + Ring(t, 1250f, 45f, 0.3f) + Ring(t, 1930f, 60f, 0.22f) + Ring(t, 2870f, 80f, 0.15f) + Ring(t, 420f, 70f, 0.2f));
        // Its latch snapping in: a click, and the spring's smaller one just after.
        BalisongLatch = Make("Balisong Latch", 0.1f, 0.75f, t => Noise() * (Click(t, 0f) + 0.6f * Click(t, 0.022f)) * 0.6f
            + Ring(t, 2450f, 70f, 0.2f) + Ring(t - 0.022f, 4100f, 130f, 0.14f));
        // A knife spun or tossed past: air rushing by, rising and falling in pitch.
        Whoosh = Make("Whoosh", 0.3f, 0.5f, Swish(0.3f));
        KnifeCatch = Make("Knife Catch", 0.22f, 0.42f, t => Noise() * Mathf.Exp(-t * 95f) * 0.9f
            + Mathf.Sin(t * TwoPi * 165f) * Mathf.Exp(-t * 42f) * 0.6f + Ring(t - 0.004f, 2650f, 24f, 0.07f));
        KnifeOut = Make("Knife Out", 0.75f, 0.9f, t => Noise() * Mathf.Pow(Mathf.Clamp01(t / 0.13f), 2f) * Mathf.Exp(-Mathf.Max(0f, t - 0.13f) * 60f) * 0.24f
            + Ring(t - 0.11f, 3180f, 7.5f, 0.12f) + Ring(t - 0.11f, 4790f, 10f, 0.08f) + Ring(t - 0.11f, 7230f, 16f, 0.04f));
        PartyPop = Make("Party Pop", 0.5f, 0.5f, t => Noise() * Mathf.Exp(-t * 75f) * 0.9f
            + Mathf.Sin(t * TwoPi * 170f) * Mathf.Exp(-t * 38f) * 0.55f + Toot(t - 0.05f, 0.4f) * 0.34f);
        CoinJingle = Make("Coin Jingle", 1.2f, 0.9f, Jingle);
        Throw = Make("Throw", 0.24f, 0.5f, Swish(0.24f));
        GrenadeBounce = Make("Grenade Bounce", 0.18f, 0.7f, t => Noise() * Mathf.Exp(-t * 420f) * 0.5f
            + Ring(t, 960f, 36f, 0.3f) + Ring(t, 2180f, 60f, 0.2f) + Ring(t, 3620f, 90f, 0.1f));
        SmokeHiss = Make("Smoke Hiss", 2.6f, 0.85f, t => Noise() * Mathf.Min(1f, t * 14f) * Mathf.Exp(-t * 1.25f) * (0.4f + 0.08f * Mathf.Sin(t * 31f)));
        FlashBang = Make("Flashbang", 0.9f, 0.6f, t => Noise() * Mathf.Exp(-t * 13f) * 1.6f + Mathf.Sin(t * TwoPi * 88f) * Mathf.Exp(-t * 15f) * 0.9f
            + Ring(t, 2900f, 9f, 0.12f));
        EarRing = Make("Ear Ring", 3.6f, 1f, t => (Mathf.Sin(t * TwoPi * 3140f) + 0.6f * Mathf.Sin(t * TwoPi * 3163f)) * Mathf.Min(1f, t * 9f)
            * Mathf.Exp(-t * 0.8f) * Mathf.Min(1f, (3.6f - t) * 2f) * 0.2f);
        GlassBreak = Make("Glass Break", 0.7f, 0.95f, t => Noise() * Mathf.Exp(-t * 60f) * 0.8f + Shards(t));
        FireBurst = Make("Fire Burst", 1f, 0.12f, t => Noise() * Mathf.Min(1f, t * 14f) * Mathf.Exp(-t * 4.4f) * 1.7f
            + Mathf.Sin(t * TwoPi * 54f) * Mathf.Exp(-t * 7f) * 0.45f);
        FireLoop = Make("Fire", 2.4f, 0.2f, Crackle(2.4f));
        // Sharper and shorter than a rocket's: a crack, the boom under it, and what it threw up raining down.
        GrenadeBlast = Make("Grenade Blast", 1.1f, 0.22f, t => Noise() * Mathf.Exp(-t * 55f) * 1.3f + Noise() * Mathf.Exp(-t * 7.5f) * 1.25f
            + Mathf.Sin(t * TwoPi * (62f - 22f * t)) * Mathf.Exp(-t * 6.5f) * 0.95f + Noise() * Mathf.Clamp01((t - 0.18f) * 6f) * Mathf.Exp(-t * 4.2f) * 0.35f);
    }

    public static void PlayShot(WeaponData weapon, Vector3 position, bool own)
    {
        if (weapon.Explosive)
            Play(RocketLaunch, position, own ? 0.7f : 1f, Random.Range(0.95f, 1.05f), !own, 120f);
        else if (weapon.IsMelee)
            Play(KnifeSwing, position, 0.5f, Random.Range(0.9f, 1.1f), !own, 15f);
        else if (weapon.Muffled)
            Play(MuffledShot, position, own ? 0.45f : 0.7f, Random.Range(0.95f, 1.05f), !own, 45f);
        else
            Play(Shot, position, own ? 0.5f : 0.9f, weapon.ShotPitch * Random.Range(0.95f, 1.05f), !own, 110f);
    }

    static AudioSource sample;

    /// <summary>One shot as loud as the player's own, to hear the game's volume by while setting it (in a paused match too).</summary>
    public static void PlaySample()
    {
        if (sample == null)
        {
            sample = new GameObject("Volume Sample").AddComponent<AudioSource>();
            Object.DontDestroyOnLoad(sample.gameObject);
            sample.playOnAwake = false;
            sample.spatialBlend = 0f;
            sample.ignoreListenerPause = true;
        }
        sample.PlayOneShot(Shot, 0.5f);
    }

    public static void Play(AudioClip clip, Vector3 position, float volume, float pitch = 1f, bool spatial = true, float maxDistance = 60f)
    {
        if (clip == null) return;
        // Too far away to be heard at all (linear roll-off reaches zero at maxDistance): nothing to play.
        var listener = Camera.main;
        if (spatial && listener != null && (listener.transform.position - position).sqrMagnitude > maxDistance * maxDistance) return;

        var go = EffectPool.Take("sfx", () =>
        {
            var sfx = new GameObject("Sfx");
            var created = sfx.AddComponent<AudioSource>();
            created.rolloffMode = AudioRolloffMode.Linear;
            created.minDistance = 2f;
            created.dopplerLevel = 0f;
            created.playOnAwake = false;
            return sfx;
        });
        go.transform.position = position;
        var source = go.GetComponent<AudioSource>();
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.spatialBlend = spatial ? 1f : 0f;
        source.maxDistance = maxDistance;
        source.Play();
        EffectPool.ReturnAfter(go, "sfx", clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
    }

    static float Noise() => (float)(noise.NextDouble() * 2.0 - 1.0);

    static float Click(float t, float at) => t >= at ? Mathf.Exp(-(t - at) * 350f) : 0f;

    static float Pulse(float t, float at, float frequency)
    {
        float elapsed = t - at;
        return elapsed < 0f ? 0f : 0.32f * Mathf.Sin(elapsed * TwoPi * frequency) * Mathf.Exp(-elapsed * 25f);
    }

    // A struck metal part ringing at `frequency`, dying away `decay` per second (silent before t = 0).
    static float Ring(float t, float frequency, float decay, float amount) =>
        t < 0f ? 0f : Mathf.Sin(t * TwoPi * frequency) * Mathf.Exp(-t * decay) * amount;

    // A paper party horn: a buzzing reed whose note slides up as it unrolls.
    static float Toot(float t, float seconds)
    {
        if (t < 0f || t > seconds) return 0f;
        // The note's phase: 330 Hz sliding to 470 Hz over its first 0.14 s.
        const float Slide = 0.14f, From = 330f, To = 470f;
        float s = Mathf.Min(t, Slide);
        float phase = TwoPi * (From * s + (To - From) * s * s / (2f * Slide) + To * (t - s));
        float reed = 0f;
        for (int k = 1; k <= 7; k++) reed += Mathf.Sin(phase * k) / k;
        float rasp = 0.75f + 0.25f * Mathf.Sin(t * TwoPi * 41f);
        return reed * rasp * Mathf.Min(1f, t * 45f) * Mathf.Min(1f, (seconds - t) * 16f);
    }

    // Coins hitting the floor one after another: each a few of a small bell's notes, the later ones softer.
    static readonly float[] CoinAt = { 0f, 0.07f, 0.12f, 0.21f, 0.28f, 0.4f, 0.49f, 0.62f, 0.78f };
    static readonly float[] CoinNote = { 2093f, 2637f, 3136f, 2349f, 2794f, 3520f, 2489f, 3136f, 3729f };

    static float Jingle(float t)
    {
        float sum = 0f;
        for (int i = 0; i < CoinAt.Length; i++)
        {
            float since = t - CoinAt[i];
            if (since < 0f || since > 0.42f) continue;
            float loud = 1f - 0.07f * i;
            sum += loud * (Ring(since, CoinNote[i], 12f, 0.17f) + Ring(since, CoinNote[i] * 2.76f, 24f, 0.08f)
                           + Ring(since, CoinNote[i] * 4.1f, 40f, 0.05f));
        }
        return sum;
    }

    // Bits of a broken bottle: small glass notes, thick at first and then a few late ones.
    static readonly float[] ShardAt = { 0f, 0.012f, 0.03f, 0.05f, 0.085f, 0.13f, 0.18f, 0.26f, 0.35f, 0.47f };
    static readonly float[] ShardNote = { 3400f, 5150f, 4300f, 6200f, 3850f, 5600f, 4700f, 6550f, 5250f, 4050f };

    static float Shards(float t)
    {
        float sum = 0f;
        for (int i = 0; i < ShardAt.Length; i++) sum += (1f - 0.075f * i) * (Ring(t - ShardAt[i], ShardNote[i], 34f, 0.2f) + Ring(t - ShardAt[i], ShardNote[i] * 1.53f, 55f, 0.1f));
        return sum;
    }

    // A fire: a low rush that swells and falls (whole swings in `seconds`, so the loop's ends meet), with crackles.
    static Func<float, float> Crackle(float seconds)
    {
        float snap = 0f;
        return t =>
        {
            if (noise.NextDouble() < 0.00045) snap = 0.5f + 0.9f * (float)noise.NextDouble();
            snap *= 0.9965f;
            float swell = 0.72f + 0.16f * Mathf.Sin(t / seconds * TwoPi * 3f) + 0.12f * Mathf.Sin(t / seconds * TwoPi * 7f + 1f);
            return Noise() * (0.55f * swell + snap);
        };
    }

    // Noise through a band-pass (a state-variable filter) whose middle rises and falls with the loudness, which swells
    // quickly and dies away more slowly: the whoosh of something swung past. Make asks for the samples in order, so the
    // filter keeps its state between them.
    static Func<float, float> Swish(float seconds)
    {
        float low = 0f, band = 0f;
        return t =>
        {
            float swell = Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01(t / seconds), 0.7f));
            swell *= swell;
            float tune = 2f * Mathf.Sin(Mathf.PI * (450f + 1500f * swell) / SampleRate);
            low += tune * band;
            float high = Noise() - low - 0.9f * band;
            band += tune * high;
            return band * swell * 0.6f;
        };
    }

    /// <summary>
    /// The whoosh of a knife spun or tossed fast in the player's own hand (the balisong's tricks, the karambit's spins).
    /// Told each frame how fast the knife turns, it plays one whoosh a turn while that is fast, the first soon after the
    /// knife speeds up; faster is louder and higher. Not spatial: only the first-person knife has one.
    /// </summary>
    public sealed class Whooshes
    {
        const float Fast = 420f;     // degrees a second from which a turn is heard
        const float Lead = 250f;     // a fast spin's first whoosh comes after 360 - Lead degrees of it
        float turned = Lead;         // degrees turned fast since the last whoosh
        float quietUntil;            // Time.time before which no other whoosh plays

        public void Turn(float degreesPerSecond, float deltaTime)
        {
            float speed = Mathf.Abs(degreesPerSecond);
            if (speed < Fast)
            {
                turned = Lead;
                return;
            }
            turned += speed * deltaTime;
            if (turned < 360f || Time.time < quietUntil) return;
            turned = 0f;
            quietUntil = Time.time + 0.16f;
            float fast = Mathf.InverseLerp(Fast, 1500f, speed);
            Play(Whoosh, Vector3.zero, Mathf.Lerp(0.26f, 0.46f, fast), Mathf.Lerp(0.88f, 1.22f, fast) * Random.Range(0.95f, 1.05f), false);
        }
    }

    static AudioClip Make(string name, float seconds, float lowpass, Func<float, float> wave)
    {
        int length = Mathf.CeilToInt(seconds * SampleRate);
        var data = new float[length];
        float filtered = 0f;
        for (int i = 0; i < length; i++)
        {
            filtered += (wave(i / (float)SampleRate) - filtered) * lowpass;
            data[i] = Mathf.Clamp(filtered, -1f, 1f);
        }
        var clip = AudioClip.Create(name, length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

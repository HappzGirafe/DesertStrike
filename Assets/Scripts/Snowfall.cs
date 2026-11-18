using UnityEngine;

/// <summary>
/// Falling snow on a map whose lighting asks for it (<see cref="MapLighting.Snow"/>; the Christmas map): one particle
/// system whose flakes fill a box round the main camera. Every frame a flake that has left the box (fallen out of its
/// bottom, drifted out of a side, or left behind because the camera moved or jumped: a respawn, the spectator going
/// to another player) comes back in on the far side, so whoever is looking always has the same snow round him, even
/// running. Round white flakes from a small picture made here, drawn with a copy of the saved CutoutGlow material
/// (Resources/DesertStrike/CutoutGlow: builds keep only the shaders and variants saved materials use, so no particle
/// shader is looked up by name); a faint glow keeps them white under the dim night light, where lit-only flakes look
/// grey. A flake close to the eye is drawn no bigger than a small dot (less through a scope), so it never hides a
/// head. Cheap enough for phones: up to 1600 flakes (640 on Low and phones), no collisions, no lights.
/// </summary>
public class Snowfall : MonoBehaviour
{
    const float Area = 26f;            // the box round the camera is this wide and deep,
    const float Above = 8f;            // reaches this high above the camera
    const float Below = 3f;            // and this far below it (a player's eyes are about 1.6 m above the ground)
    const int MostFlakes = 1600;       // at Snow 1 on High (Medium 70%, Low and phones 40%)
    const float FlakeLife = 1000f;     // seconds; set again every frame: flakes never die, the box takes them round
    const float BiggestFlake = 0.012f; // the most a flake is drawn across, as a share of the screen at a 75 degree view

    static Snowfall current;
    static Texture2D flake;

    ParticleSystem particles;
    ParticleSystemRenderer look;
    ParticleSystem.Particle[] flakes;
    Camera followed;
    float amount;

    /// <summary>Starts, changes or stops the snow for the map just loaded: <paramref name="snow"/> 0 none, 1 normal.</summary>
    public static void Apply(float snow, Camera camera)
    {
        bool wanted = snow > 0f && camera != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        if (!wanted)
        {
            // Hidden at once (Destroy waits for the end of the frame): the next map's radar picture is taken right after this.
            if (current != null)
            {
                current.gameObject.SetActive(false);
                Destroy(current.gameObject);
            }
            current = null;
            return;
        }
        if (current == null) current = new GameObject("Snowfall").AddComponent<Snowfall>();
        current.followed = camera;
        current.amount = snow;
        current.Follow();
        // The box filled at once, flakes already falling at every height (not starting at the top).
        current.particles.Clear();
        current.Refill();
        current.particles.Play();
        // Not drawn until the next LateUpdate: the map's radar picture is taken from above while it loads (ModelMap's
        // BuildRadar, right after this), and the flakes round the camera would show on it as white specks.
        current.look.enabled = false;
    }

    void Awake()
    {
        particles = gameObject.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        flakes = new ParticleSystem.Particle[MostFlakes];

        var main = particles.main;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = FlakeLife;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
        main.startColor = new Color(1f, 1f, 1f, 0.9f);
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // flakes stay where they are when the camera moves
        main.maxParticles = MostFlakes;
        main.playOnAwake = false;

        // No flakes are made over time: Refill makes them all at once, anywhere in the box (shape), and LateUpdate
        // keeps them in it.
        var emission = particles.emission;
        emission.enabled = false;
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.position = new Vector3(0f, (Above - Below) / 2f, 0f);
        shape.scale = new Vector3(Area, Above + Below, Area);

        // Slow falling with a little drift (all three axes must use the same kind of range).
        var fall = particles.velocityOverLifetime;
        fall.enabled = true;
        fall.space = ParticleSystemSimulationSpace.World;
        fall.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.45f);
        fall.y = new ParticleSystem.MinMaxCurve(-1.35f, -0.85f);
        fall.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);

        look = GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Billboard;
        look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        look.receiveShadows = false;
        look.minParticleSize = 0.0015f;   // far flakes stay a dot instead of vanishing
        look.maxParticleSize = BiggestFlake;
        var template = Resources.Load<Material>("DesertStrike/CutoutGlow");
        if (template != null)
        {
            var material = new Material(template) { name = "Snowflakes", mainTexture = Flake(), color = new Color(0.95f, 0.97f, 1f) };
            material.SetFloat("_Cutoff", 0.35f);
            material.SetColor("_EmissionColor", new Color(0.36f, 0.4f, 0.48f));
            look.sharedMaterial = material;
        }
    }

    /// <summary>A round white flake (the material cuts it out where it fades below its cutoff). No smaller copies:
    /// with them a far flake's averaged edge would drop under the cutoff and the flake would vanish.</summary>
    static Texture2D Flake()
    {
        if (flake != null) return flake;
        const int size = 32;
        flake = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Snowflake", wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude / (size / 2f);
                float alpha = Mathf.Clamp01((1f - r) / 0.55f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha * alpha * (3f - 2f * alpha)));
            }
        flake.SetPixels32(pixels);
        flake.Apply(false, true);
        return flake;
    }

    void LateUpdate()
    {
        if (followed == null) return;
        Follow();
        Refill();
        KeepInBox();
        look.enabled = true;
    }

    // The box stays round the camera (only its position: the flakes fall straight down whichever way it looks). Near
    // flakes are drawn at most BiggestFlake of the screen across, scaled with the view's angle: through a scope (an
    // AWP's 20 degrees) the cap shrinks with everything else's growth, so the scope does not fill with white dots.
    void Follow()
    {
        transform.SetPositionAndRotation(followed.transform.position, Quaternion.identity);
        look.maxParticleSize = BiggestFlake * Mathf.Clamp(followed.fieldOfView, 10f, 120f) / 75f;
    }

    /// <summary>How many flakes the snow amount and the graphics quality ask for now.</summary>
    int Wanted()
    {
        float share = GameSettings.Quality == GraphicsQuality.High ? 1f : GameSettings.Quality == GraphicsQuality.Medium ? 0.7f : 0.4f;
        return Mathf.RoundToInt(MostFlakes * share * Mathf.Clamp01(amount));
    }

    // Makes the flakes that are missing (all of them after Apply, the difference when the quality goes up), anywhere in
    // the box; KeepInBox drops the extra ones when it goes down.
    void Refill()
    {
        int missing = Wanted() - particles.particleCount;
        if (missing > 0) particles.Emit(missing);
    }

    // Every flake that has left the box comes back in on the far side: one that fell out of the bottom starts again at
    // the top, one the camera left behind turns up ahead of it. So the number of flakes round the camera never changes.
    void KeepInBox()
    {
        int count = particles.GetParticles(flakes);
        Vector3 c = transform.position;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = flakes[i].position;
            p.x = c.x - Area / 2f + Mathf.Repeat(p.x - c.x + Area / 2f, Area);
            p.z = c.z - Area / 2f + Mathf.Repeat(p.z - c.z + Area / 2f, Area);
            p.y = c.y - Below + Mathf.Repeat(p.y - c.y + Below, Above + Below);
            flakes[i].position = p;
            flakes[i].remainingLifetime = FlakeLife;
        }
        particles.SetParticles(flakes, Mathf.Min(count, Wanted()));
    }

    void OnDestroy()
    {
        if (look != null && look.sharedMaterial != null) Destroy(look.sharedMaterial);
        if (current == this) current = null;
    }
}

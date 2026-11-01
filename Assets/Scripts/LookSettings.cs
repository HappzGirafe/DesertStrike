using UnityEngine;

/// <summary>
/// How fast the view turns while scoped: a share of the look sensitivity (<see cref="PlayerController.MouseSensitivity"/>,
/// which GameSettings keeps), for the mouse and for fingers alike. 35% to start with, as it always was before it
/// could be set. And gyro aim on phones and tablets (<see cref="GyroAim"/>): on or off (off to start with), and how
/// far the view turns for a turn of the phone (1: as far as the phone). Saved on the device.
/// </summary>
public static class LookSettings
{
    public const float MinScopeShare = 0.1f, MaxScopeShare = 1f;
    public const float MinGyroSensitivity = 0.2f, MaxGyroSensitivity = 4f;
    const float DefaultScopeShare = 0.35f, DefaultGyroSensitivity = 1f;
    const string ScopeShareKey = "DesertStrike.scopeSensitivity";
    const string GyroOnKey = "DesertStrike.gyroAim", GyroSensitivityKey = "DesertStrike.gyroSensitivity";

    static float? scopeShare, gyroSensitivity;
    static bool? gyroOn;

    /// <summary>The share of the look sensitivity used while scoped (0.1 to 1).</summary>
    public static float ScopeShare => scopeShare ??= Read();

    /// <summary>Gyro aim: turning the phone turns the view, on top of the finger look (off to start with).</summary>
    public static bool GyroOn => gyroOn ??= ReadGyroOn();

    /// <summary>Degrees the view turns for a degree the phone turns (0.2 to 4); scoped, times <see cref="ScopeShare"/>.</summary>
    public static float GyroSensitivity => gyroSensitivity ??= ReadGyroSensitivity();

    /// <summary>Reads the saved settings (at start; each is also read the first time it is needed).</summary>
    public static void Load()
    {
        scopeShare = Read();
        gyroOn = ReadGyroOn();
        gyroSensitivity = ReadGyroSensitivity();
        GyroAim.Sync();   // gyro aim left on: the gyroscope comes on with the game
    }

    public static void SetScopeShare(float share)
    {
        scopeShare = Sensible(share, MinScopeShare, MaxScopeShare, DefaultScopeShare);
        PlayerPrefs.SetFloat(ScopeShareKey, scopeShare.Value);
    }

    public static void SetGyroOn(bool on)
    {
        gyroOn = on;
        PlayerPrefs.SetInt(GyroOnKey, on ? 1 : 0);
        GyroAim.Sync();   // the gyroscope on only while gyro aim is (it costs battery)
    }

    public static void SetGyroSensitivity(float sensitivity)
    {
        gyroSensitivity = Sensible(sensitivity, MinGyroSensitivity, MaxGyroSensitivity, DefaultGyroSensitivity);
        PlayerPrefs.SetFloat(GyroSensitivityKey, gyroSensitivity.Value);
    }

    static float Read() => Sensible(PlayerPrefs.GetFloat(ScopeShareKey, DefaultScopeShare), MinScopeShare, MaxScopeShare, DefaultScopeShare);

    static bool ReadGyroOn() => PlayerPrefs.GetInt(GyroOnKey, 0) == 1;

    static float ReadGyroSensitivity() =>
        Sensible(PlayerPrefs.GetFloat(GyroSensitivityKey, DefaultGyroSensitivity), MinGyroSensitivity, MaxGyroSensitivity, DefaultGyroSensitivity);

    // Clamping lets a NaN through, and it would turn the view into NaN.
    static float Sensible(float value, float min, float max, float fallback) => float.IsFinite(value) ? Mathf.Clamp(value, min, max) : fallback;
}

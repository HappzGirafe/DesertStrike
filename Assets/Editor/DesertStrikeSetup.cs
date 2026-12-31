using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Editor helpers: creates the game scene and builds the Windows, macOS, Android and iOS versions of the game.</summary>
[InitializeOnLoad]
public static class DesertStrikeSetup
{
    public const string ScenePath = "Assets/Scenes/DesertStrike.unity";

    /// <summary>The game's name: window title, Mac app name, where its settings are saved.</summary>
    public const string GameName = "Low Strike";

    /// <summary>The demo's name (see Edition): its window, phone app and settings are its own, apart from the game's.</summary>
    public const string DemoName = "Low Strike Demo";

    static DesertStrikeSetup()
    {
        // Open the game scene instead of an empty untitled scene when the project is opened.
        EditorApplication.delayCall += () =>
        {
            // A build stopped half way (Unity was closed, or crashed): put back what it left out, and the game's own
            // name and phone app id in case it was the demo's build.
            if (Directory.Exists(LeftOutFolder))
            {
                PutBack();
                AssetDatabase.Refresh();
                KeepGameSettings();
            }
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty && File.Exists(ScenePath))
                EditorSceneManager.OpenScene(ScenePath);
        };
    }

    [MenuItem("Low Strike/Recreate Game Scene")]
    public static void CreateScene()
    {
        EnsureMaterials();
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var camera = GameObject.Find("Main Camera");
        if (camera != null) Object.DestroyImmediate(camera);
        new GameObject("Game").AddComponent<GameManager>();

        // Fog is set at runtime too, but it must be on in the saved scene or builds strip the fog shaders.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.84f, 0.77f, 0.64f);
        RenderSettings.fogStartDistance = 60f;
        RenderSettings.fogEndDistance = 260f;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        PlayerSettings.productName = GameName;
        AssetDatabase.SaveAssets();
        Debug.Log("[DesertStrike] Scene created at " + ScenePath);
    }

    [MenuItem("Low Strike/Build Windows Game")]
    public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/LowStrike.exe");

    const string HandsBetaFolder = "Builds/Beta 1.22.6 With Hands";

    [MenuItem("Low Strike/Build Windows Hands Beta")]
    public static void BuildWindowsWithHands() => Build(BuildTarget.StandaloneWindows64, "Logs/WindowsWithHands/LowStrike.exe");

    [MenuItem("Low Strike/Build Windows Advent Beta")]
    public static void BuildWindowsAdvent() => Build(BuildTarget.StandaloneWindows64, "Logs/WindowsAdvent/LowStrike.exe");

    /// <summary>The 1.22.7 character hands beta (each character's own first-person hands, and the Candy Cane Shotgun
    /// fixed): Logs/WindowsCharacterHands, made into one file in "Builds/Beta 1.22.7 Character Hands" by
    /// Tools/build_launcher.ps1 -CharacterHands.</summary>
    [MenuItem("Low Strike/Build Windows Character Hands Beta")]
    public static void BuildWindowsCharacterHands() =>
        Build(BuildTarget.StandaloneWindows64, "Logs/WindowsCharacterHands/LowStrike.exe");

    /// <summary>The demo for Windows (see <see cref="Edition"/>): Builds/WindowsDemo, made into one file by
    /// Tools/build_launcher.ps1 -Demo.</summary>
    [MenuItem("Low Strike/Build Windows Demo")]
    public static void BuildWindowsDemo() => Build(BuildTarget.StandaloneWindows64, "Builds/WindowsDemo/LowStrike.exe", demo: true);

    /// <summary>A Windows test build that has the hidden maps too (MapCatalog.Entry.Hidden, made but not in the game
    /// yet): Builds/WindowsHidden, where -ds-map &lt;id&gt; plays one. Never one for players.</summary>
    public static void BuildWindowsWithHiddenMaps() =>
        Build(BuildTarget.StandaloneWindows64, "Builds/WindowsHidden/LowStrike.exe", hiddenMaps: true);

    /// <summary>Linux (x86-64) for players: Builds/Linux/LowStrike.x86_64 next to LowStrike_Data (needs Unity's
    /// "Linux Build Support (Mono)" module). Players make it runnable once: chmod +x LowStrike.x86_64.</summary>
    [MenuItem("Low Strike/Build Linux Game")]
    public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Builds/Linux/LowStrike.x86_64");

    /// <summary>
    /// The browser version (WebGL): Builds/WebGL, put on the website as play/ (docs/play). Gzip, unpacked by the page
    /// itself, so GitHub Pages can serve it without special headers; the page is Assets/WebGLTemplates/LowStrike. A
    /// browser has no LAN games or voice chat; its online rooms go through the online server (WebLink).
    /// </summary>
    [MenuItem("Low Strike/Build Browser Version")]
    public static void BuildWebGL()
    {
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.template = "PROJECT:LowStrike";
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        Build(BuildTarget.WebGL, "Builds/WebGL");
    }

    /// <summary>The online rooms' game host for a Linux server: a dedicated-server build (no window, graphics or sound;
    /// needs "Linux Dedicated Server Build Support"). It hosts rooms like the Windows game started with -ds-server.</summary>
    [MenuItem("Low Strike/Build Linux Server")]
    public static void BuildLinuxServer() =>
        Build(BuildTarget.StandaloneLinux64, "Builds/LinuxServer/LowStrikeServer.x86_64", BuildOptions.None, StandaloneBuildSubtarget.Server);

    /// <summary>A development build for measuring where frame time goes (see ProfileReport).</summary>
    public static void BuildWindowsProfiling() =>
        Build(BuildTarget.StandaloneWindows64, "Builds/WindowsProfiling/LowStrike.exe", BuildOptions.Development);

    /// <summary>
    /// Builds a macOS app (Intel and Apple Silicon) — needs Unity's "Mac Build Support" module. A Mac build made
    /// on Windows is not code-signed; see README for the one Terminal command Mac players run once.
    /// </summary>
    [MenuItem("Low Strike/Build macOS Game")]
    public static void BuildMac()
    {
        SetMacArchitecture("x64ARM64");
        // Retina would draw 4 times the pixels (2560x1600 on a MacBook Air), which is what heats it up most.
        PlayerSettings.macRetinaSupport = false;
        // Voice chat: macOS asks the player once, the first time they hold V in a LAN game, and shows this text.
        // (Unity keeps one setting for this on Apple platforms; it becomes NSMicrophoneUsageDescription.)
        PlayerSettings.iOS.microphoneUsageDescription = "Low Strike uses the microphone for voice chat in LAN and online games while you hold V.";
        Build(BuildTarget.StandaloneOSX, "Builds/macOS/Low Strike.app");
    }

    /// <summary>
    /// Android phones and tablets: an .apk to copy to the phone and install (needs Unity's "Android Build Support"
    /// module). 64-bit and 32-bit ARM; signed with Unity's debug key, which is fine for installing it yourself.
    /// </summary>
    [MenuItem("Low Strike/Build Android Game")]
    public static void BuildAndroid() => AndroidBuild(demo: false);

    [MenuItem("Low Strike/Build Android Hands Beta")]
    public static void BuildAndroidWithHands()
    {
        Directory.CreateDirectory(HandsBetaFolder);
        AndroidBuild(demo: false, outputPath: HandsBetaFolder + "/LowStrike-1.22.6-beta-With-Hands-Android.apk");
    }

    /// <summary>The demo for Android (see <see cref="Edition"/>): its own app ("Low Strike Demo", <see cref="DemoBundleId"/>),
    /// so it installs next to the game.</summary>
    [MenuItem("Low Strike/Build Android Demo")]
    public static void BuildAndroidDemo() => AndroidBuild(demo: true);

    static void AndroidBuild(bool demo, string outputPath = null)
    {
        SetMobileSettings();
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);   // the demo's is set by Build, for its build only
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        // -ds-arm64-only: a smaller test build for 64-bit phones (nearly all of them); releases carry both.
        bool arm64Only = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ds-arm64-only") >= 0;
        PlayerSettings.Android.targetArchitectures = arm64Only ? AndroidArchitecture.ARM64 : AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
        PlayerSettings.Android.bundleVersionCode = MobileVersionCode;
        PlayerSettings.Android.forceInternetPermission = true;   // LAN games and friends
        EditorUserBuildSettings.buildAppBundle = false;           // an .apk, not a Play Store bundle
        // Pictures compressed as ASTC (every phone since about 2015). Set every time: after building for other
        // platforms this saved choice was once found on PVRTC, which Unity 6 no longer supports, so every picture
        // went into the .apk uncompressed (134 MB instead of 48).
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        PlayerSettings.Android.textureCompressionFormats = new[] { TextureCompressionFormat.ASTC };
        var probe = AssetImporter.GetAtPath("Assets/Resources/Skins/AK-47/Pink Scribble/grip.png") as TextureImporter;
        Debug.Log($"[DesertStrike] Android pictures: {string.Join(", ", PlayerSettings.Android.textureCompressionFormats)}, " +
                  $"subtarget {EditorUserBuildSettings.androidBuildSubtarget}, a skin picture as {probe?.GetAutomaticFormat("Android")}");
        outputPath ??= demo ? "Builds/AndroidDemo/LowStrike-Demo-Android.apk" : "Builds/Android/LowStrike-Android.apk";
        Build(BuildTarget.Android, outputPath, demo: demo);
    }

    /// <summary>
    /// iPhone and iPad: an Xcode project (needs Unity's "iOS Build Support" module). Apple only lets Xcode on a Mac
    /// build, sign and install the app itself (see README).
    /// </summary>
    [MenuItem("Low Strike/Build iOS Xcode Project")]
    public static void BuildIOS()
    {
        SetMobileSettings();
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);
        PlayerSettings.iOS.buildNumber = MobileVersionCode.ToString();
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.microphoneUsageDescription = "Low Strike uses the microphone for voice chat in LAN and online games while you hold MIC.";
        Build(BuildTarget.iOS, "Builds/iOS");
    }

    const string BundleId = "com.happzgirafe.lowstrike";
    const string DemoBundleId = "com.happzgirafe.lowstrike.demo";
    // The game's version (Application.version): shown by the systems, and online rooms need the server's release
    // (a fix like 1.21.1 plays with a 1.21 server). Phones only install a higher code over an older one: major * 10000
    // + minor * 100 + fix since the 1.20.1 beta (1.20 was 120, the beta 12001, 1.21 is 12100).
    // It is the name players see; the number the online server goes by is Edition.Build.
    const string GameVersion = "1.22.10";
    const int MobileVersionCode = 12219;

    // Phones: always landscape (either way round).
    static void SetMobileSettings()
    {
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
    }

    /// <param name="demo">The demo (see <see cref="Edition"/>): compiled with LOWSTRIKE_DEMO, named <see cref="DemoName"/>
    /// (on Android also <see cref="DemoBundleId"/>), with no map but Dune. The name and id are the demo's for this build
    /// only: the project, on disk too, keeps the game's, also when the build fails (batch mode then quits at once).</param>
    /// <param name="hiddenMaps">A test build that keeps the hidden maps' files (MapCatalog.Entry.Hidden).</param>
    static void Build(BuildTarget target, string path, BuildOptions options = BuildOptions.None,
                      StandaloneBuildSubtarget subtarget = StandaloneBuildSubtarget.Player, bool demo = false, bool hiddenMaps = false)
    {
        PutBack();   // a build that stopped half way left these out
        var leftOut = new List<string>();
        BuildReport report;
        try
        {
            PlayerSettings.productName = GameName;
            report = BuildWithSettings(target, path, options, subtarget, demo, hiddenMaps, leftOut);
        }
        finally
        {
            if (leftOut.Count > 0)
            {
                PutBack();
                AssetDatabase.Refresh();
            }
            KeepGameSettings();
        }
        Debug.Log("[DesertStrike] Build " + report.summary.result + ": " + report.summary.outputPath + (demo ? " (the demo)" : ""));
        if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    // The settings every build has, the files it leaves out (listed in leftOut as they go), and the build itself.
    static BuildReport BuildWithSettings(BuildTarget target, string path, BuildOptions options, StandaloneBuildSubtarget subtarget,
                                         bool demo, bool hiddenMaps, List<string> leftOut)
    {
        PlayerSettings.bundleVersion = GameVersion;
        // Online game hosts (-ds-server) report to the online API on the same PC over plain HTTP (127.0.0.1). Players'
        // games use HTTPS only: OnlineClient refuses other addresses except this computer's (tests).
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        // CPU and GPU frame times for the FPS counter (FrameTimingManager).
        PlayerSettings.enableFrameTimingStats = true;
        // Settings > Display > Window: the window can be resized by dragging its edges.
        PlayerSettings.resizableWindow = true;
        // Build Settings' "Asset Import Overrides" are for quick test builds: a release never forces pictures
        // uncompressed or smaller. (Found forced uncompressed once after building for Linux: a 128 MB .apk.)
        if (EditorUserBuildSettings.overrideTextureCompression != OverrideTextureCompression.NoOverride || EditorUserBuildSettings.overrideMaxTextureSize != 0)
            Debug.Log($"[DesertStrike] Import overrides were {EditorUserBuildSettings.overrideTextureCompression}, max size {EditorUserBuildSettings.overrideMaxTextureSize}: cleared");
        EditorUserBuildSettings.overrideTextureCompression = OverrideTextureCompression.NoOverride;
        EditorUserBuildSettings.overrideMaxTextureSize = 0;
        if (!File.Exists(ScenePath)) CreateScene();
        EnsureMaterials();
        SkinIndexBuilder.Build();
        StickerPlacesBuilder.Build();   // where the stickers go on the game's own gun models (Resources/StickerPlaces.txt)
        var paths = LeftOut(demo, hiddenMaps);
        if (paths.Count > 0)
        {
            leftOut.AddRange(paths);   // first, so the caller puts them back even if taking them out fails half way
            TakeOut(paths);
            Debug.Log("[DesertStrike] Left out of this build: " + string.Join(", ", paths));
        }
        // The demo's name and app id only now, after the last save of the project's settings (EnsureMaterials): a build
        // that is killed leaves them only in memory (and the editor's next start puts the game's back, KeepGameSettings).
        if (demo)
        {
            PlayerSettings.productName = DemoName;
            if (target == BuildTarget.Android) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, DemoBundleId);
        }
        return BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = path,
            target = target,
            subtarget = (int)subtarget,
            options = options,
            extraScriptingDefines = demo ? new[] { "LOWSTRIKE_DEMO" } : null,
        });
    }

    /// <summary>The project keeps the game's own name and phone app id, on disk as well: a demo build changes them
    /// for itself only.</summary>
    static void KeepGameSettings()
    {
        PlayerSettings.productName = GameName;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);
        AssetDatabase.SaveAssets();
    }

    // ----------------------------------------------------------------- what a build leaves out

    // While a build runs, what it leaves out of Assets waits here, outside Assets so Unity does not see it (and not in
    // Temp, which Unity empties); it is put back right after the build, or when the editor next starts.
    const string LeftOutFolder = "BuildLeftOut";

    /// <summary>The files a build leaves out: a hidden map's (unless <paramref name="hiddenMaps"/>), and in the demo
    /// every map's but Dune's; each with its picture in MapCards.</summary>
    static List<string> LeftOut(bool demo, bool hiddenMaps)
    {
        var paths = new List<string>();
        foreach (var map in MapCatalog.All)
        {
            if (demo ? map.Id == MapCatalog.DefaultId : !map.Hidden || hiddenMaps) continue;
            paths.Add("Assets/Resources/Maps/" + map.Id);
            paths.Add("Assets/Resources/MapCards/" + map.Id + ".png");
        }
        return paths.FindAll(p => Directory.Exists(p) || File.Exists(p));
    }

    static void TakeOut(List<string> paths)
    {
        foreach (string path in paths)
            foreach (string item in new[] { path, path + ".meta" })   // with its .meta, so it comes back the same asset
            {
                string to = Path.Combine(LeftOutFolder, item);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                if (Directory.Exists(to) || File.Exists(to)) MoveAside(to, Stamp());   // an old copy PutBack could not place
                if (Directory.Exists(item)) Directory.Move(item, to);
                else if (File.Exists(item)) File.Move(item, to);
            }
        AssetDatabase.Refresh();
    }

    /// <summary>Puts back everything a build left out. Where the project has the file again meanwhile (restored with
    /// git, exported again), the project's copy stays: a left-out copy that is the same is dropped, a different one is
    /// moved to Logs/BuildLeftOut-&lt;time&gt; with a warning, so nothing is lost and the next build starts clean.</summary>
    static void PutBack()
    {
        if (!Directory.Exists(LeftOutFolder)) return;
        int moved = MoveBack(LeftOutFolder, ".", Stamp());
        if (Directory.GetFiles(LeftOutFolder, "*", SearchOption.AllDirectories).Length == 0) Directory.Delete(LeftOutFolder, true);
        else Debug.LogError($"[DesertStrike] {LeftOutFolder} still holds files that could not be put back");
        Debug.Log($"[DesertStrike] Put back {moved} things a build left out");
    }

    static string Stamp() => System.DateTime.Now.ToString("yyyyMMdd-HHmmss");

    // Moves everything in `from` to the same place under `to`; a folder that is there already is gone through.
    static int MoveBack(string from, string to, string stamp)
    {
        int moved = 0;
        foreach (string dir in Directory.GetDirectories(from))
        {
            string target = Path.Combine(to, Path.GetFileName(dir));
            if (Directory.Exists(target)) moved += MoveBack(dir, target, stamp);
            else
            {
                Directory.Move(dir, target);
                moved++;
            }
        }
        foreach (string file in Directory.GetFiles(from))
        {
            string target = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(target))
            {
                File.Move(file, target);
                moved++;
            }
            else if (SameBytes(file, target)) File.Delete(file);   // the same file is back already: a spare copy
            else
            {
                MoveAside(file, stamp);
                Debug.LogWarning($"[DesertStrike] {target} changed while a build had it out: kept the new one; the old one is in Logs/BuildLeftOut-{stamp}");
            }
        }
        return moved;
    }

    // An old left-out copy (a file or folder in BuildLeftOut) goes to Logs/BuildLeftOut-<stamp>, at the same place.
    static void MoveAside(string leftOver, string stamp)
    {
        string inside = leftOver.Substring(LeftOutFolder.Length).TrimStart('/', '\\');
        string to = Path.Combine("Logs", "BuildLeftOut-" + stamp, inside);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        if (Directory.Exists(leftOver)) Directory.Move(leftOver, to);
        else File.Move(leftOver, to);
    }

    static bool SameBytes(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;
        byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
        for (int i = 0; i < x.Length; i++)
            if (x[i] != y[i]) return false;
        return true;
    }

    // The setting lives in the Mac Build Support module's assembly, so it is set by name.
    static void SetMacArchitecture(string architecture)
    {
        foreach (var assembly in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            var property = assembly.GetType("UnityEditor.OSXStandalone.UserBuildSettings")
                ?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
            if (property == null) continue;
            property.SetValue(null, System.Enum.Parse(property.PropertyType, architecture));
            Debug.Log("[DesertStrike] macOS architecture: " + architecture);
            return;
        }
        Debug.LogWarning("[DesertStrike] Could not set the macOS architecture; Unity's default is used.");
    }

    /// <summary>
    /// Saves the Standard-shader materials that Effects copies at runtime. Without saved materials
    /// a build strips the shader and everything renders magenta.
    /// </summary>
    static void EnsureMaterials()
    {
        const string folder = "Assets/Resources/DesertStrike";
        Directory.CreateDirectory(folder);
        var shader = Shader.Find("Standard");

        if (AssetDatabase.LoadAssetAtPath<Material>(folder + "/Base.mat") == null)
            AssetDatabase.CreateAsset(new Material(shader), folder + "/Base.mat");

        if (AssetDatabase.LoadAssetAtPath<Material>(folder + "/Glow.mat") == null)
        {
            var glow = new Material(shader);
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor", Color.white);
            glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(glow, folder + "/Glow.mat");
        }

        // Cut-out (webs, the crane's lattice), cut-out that glows (pumpkin faces) and see-through (painted letters):
        // the Standard shader's own settings for those rendering modes.
        EnsureTransparentMaterial(shader, folder + "/Cutout.mat", fade: false, glow: false);
        EnsureTransparentMaterial(shader, folder + "/CutoutGlow.mat", fade: false, glow: true);
        EnsureTransparentMaterial(shader, folder + "/Fade.mat", fade: true, glow: false);
        AssetDatabase.SaveAssets();
    }

    static void EnsureTransparentMaterial(Shader shader, string path, bool fade, bool glow)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var material = new Material(shader);
        material.SetFloat("_Mode", fade ? 2f : 1f);
        material.SetOverrideTag("RenderType", fade ? "Transparent" : "TransparentCutout");
        material.SetInt("_SrcBlend", (int)(fade ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.One));
        material.SetInt("_DstBlend", (int)(fade ? UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : UnityEngine.Rendering.BlendMode.Zero));
        material.SetInt("_ZWrite", fade ? 0 : 1);
        if (fade) material.EnableKeyword("_ALPHABLEND_ON");
        else material.EnableKeyword("_ALPHATEST_ON");
        material.renderQueue = (int)(fade ? UnityEngine.Rendering.RenderQueue.Transparent : UnityEngine.Rendering.RenderQueue.AlphaTest);
        if (glow)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.white);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        AssetDatabase.CreateAsset(material, path);
    }
}

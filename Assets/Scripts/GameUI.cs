using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Menus and HUD, drawn with IMGUI so the project needs no UI assets.</summary>
public partial class GameUI : MonoBehaviour
{
    const float BaseHeight = 1080f;   // everything is laid out for 1080p and scaled to the screen
    // The height the screen counts as: 1080, or less in a match on a phone with a bigger interface (Settings), so the
    // match's screen text grows and its corners stay in the corners.
    float RefHeight = BaseHeight;

    public static readonly Color TerroristColor = new Color(0.98f, 0.66f, 0.25f);
    public static readonly Color SwatColor = new Color(0.45f, 0.72f, 1f);
    static readonly Color Gold = new Color(1f, 0.78f, 0.35f);
    static readonly Color MoneyGreen = new Color(0.45f, 0.95f, 0.45f);
    static readonly Color Danger = new Color(1f, 0.35f, 0.3f);
    static readonly Color Dim = new Color(1f, 1f, 1f, 0.6f);

    const string TouchHelp =
        "Left thumb: move (a small push walks quietly)  ·  Right side: drag to look around\n" +
        "FIRE (drag it to aim while shooting)  ·  JUMP  ·  CROUCH on / off  ·  R reload  ·  GUN next weapon\n" +
        "SCOPE (AWP) or AUTO (TEC-DC9, M1911)  ·  PLANT / DEFUSE (hold)  ·  BUY in your spawn  ·  TAB scores  ·  II pause\n" +
        "Grenades: take one out with its button, hold FIRE and let go to throw it (the other button: near)\n" +
        "The eye: look at your weapon  ·  Move, resize or add buttons (a second FIRE...): Settings > TOUCH CONTROLS";

    GameManager gm;
    Texture2D scopeMask, svdScopeMask;
    readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
    float width;
    float scale;

    // Inventory screen
    SkinPreview preview;
    bool inventoryOpen;
    WeaponData inventoryWeapon = WeaponData.Glock;
    WeaponSkin previewSkin;   // shown instead of the equipped skin (set by -ds-inventory for screenshots)

    // LAN screen
    bool lanOpen;
    string joinAddress = "";

    // Settings screen, and its crosshair page
    bool settingsOpen;
    bool crosshairOpen;
    bool touchLayoutOpen;   // Settings > TOUCH CONTROLS: moving the phone's buttons
    bool languagesOpen;     // Settings > LANGUAGES
    TouchControls touch;

    // Friends screen
    bool friendsOpen;
    string friendName = "";
    string friendMessage;
    bool friendMessageBad;
    string removeConfirm;        // the friend whose REMOVE was clicked once (a second click removes)
    Vector2 friendsScroll;

    // Log-in / sign-up screen: asked at every start (tests skip it unless -ds-account-screen), and opened by
    // clicking something that needs an account.
    bool askAccount;
    bool accountOpen;
    bool accountSignUp;
    string accountName;
    string accountPassword = "", accountRepeat = "";
    string accountMessage;
    bool accountFocus = true;

    const string NameKey = "DesertStrike.name";

    public static Color TeamColor(Team team) => team == Team.Terrorists ? TerroristColor : SwatColor;

    void Awake()
    {
        gm = GetComponent<GameManager>();
        useGUILayout = false;   // everything is placed by hand; skips IMGUI's layout pass every frame
        scopeMask = BuildScopeMask(512);
        svdScopeMask = BuildScopeMask(512, 0.86f);
        preview = gameObject.AddComponent<SkinPreview>();
        gm.Net.PlayerName = PlayerPrefs.GetString(NameKey, Environment.UserName);
        Accounts.Changed += () => gm.Net.PlayerName = Accounts.LoggedIn ? Accounts.Current : PlayerPrefs.GetString(NameKey, Environment.UserName);
        var commandLine = Environment.GetCommandLineArgs();
        int accountArg = Array.IndexOf(commandLine, "-ds-account-screen");   // [signup]: screenshots of it
        askAccount = !Edition.Demo && (accountArg >= 0 || !Array.Exists(commandLine, a => a.StartsWith("-ds-")));
        accountSignUp = accountArg >= 0 && accountArg + 1 < commandLine.Length && commandLine[accountArg + 1] == "signup";
        lanOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-find") >= 0;   // smoke test: search the network
        settingsOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-settings") >= 0;   // smoke-test screenshots
        friendsOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-friends") >= 0;
        crosshairOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-crosshair") >= 0;   // screenshots
        if (crosshairOpen) settingsOpen = true;
        touchLayoutOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-touch-layout") >= 0;   // screenshots
        languagesOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-languages") >= 0;   // screenshots
        controlsOpen = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-controls") >= 0;   // screenshots
        // -ds-cases [case id]: the cases screen, and open that one; [@case id]: the page it is on (tests)
        int casesArg = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-cases");
        if (casesArg >= 0)
        {
            inventoryOpen = casesOpen = true;
            if (casesArg + 1 < Environment.GetCommandLineArgs().Length) testCase = Environment.GetCommandLineArgs()[casesArg + 1];
            if (testCase != null && testCase.StartsWith("@")) (caseFocus, testCase) = (testCase.Substring(1), null);
        }
        if (languagesOpen) settingsOpen = true;
        int demo = Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-keyboard-demo");
        if (demo >= 0 && demo + 2 < Environment.GetCommandLineArgs().Length)
        {
            string[] demoArgs = Environment.GetCommandLineArgs();
            keyboardDemo.Enqueue("@account-name");
            foreach (char c in demoArgs[demo + 1])
            {
                if (char.IsUpper(c)) keyboardDemo.Enqueue("SHIFT");
                keyboardDemo.Enqueue(char.ToLowerInvariant(c).ToString());
            }
            keyboardDemo.Enqueue("DONE");
            foreach (char c in demoArgs[demo + 2]) keyboardDemo.Enqueue(c.ToString());
            keyboardDemo.Enqueue("DONE");
            keyboardDemoFrame = 60;
        }
        if (touchLayoutOpen) settingsOpen = true;
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-crosshair-demo") >= 0) GameSettings.CrosshairDemoThisRun();
        touch = GetComponent<TouchControls>();
        gm.Friends.Noticed += text =>
        {
            friendMessage = text;
            friendMessageBad = false;
        };
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-showfps") >= 0) GameSettings.ShowFpsThisRun();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-ds-hidefps") >= 0) GameSettings.HideFpsThisRun();   // clean screenshots

        // -ds-inventory [weapon id] [skin id] opens the inventory at startup (used for smoke-test screenshots).
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-ds-inventory");
        if (index >= 0)
        {
            inventoryOpen = true;
            if (index + 1 < args.Length)
                inventoryWeapon = WeaponData.Find(args[index + 1]) ?? WeaponData.Glock;
            if (index + 2 < args.Length) previewSkin = WeaponSkins.For(inventoryWeapon).Find(s => s.Id == args[index + 2]);
        }
        OpenTestGloveInventory(args);
        OpenTestPeople(args);
        OpenTestMarket(args);
        // -ds-sticker-picker <1-4> [letter]: with -ds-inventory, the sticker picker open on that place, and that letter
        // tried on as if pointed at (screenshots). -ds-sticker-side <0-3>: showing another side of the gun than the left one;
        // -ds-sticker-close: from near, as while it is turned.
        int picker = Array.IndexOf(args, "-ds-sticker-picker");
        if (picker >= 0 && picker + 1 < args.Length && int.TryParse(args[picker + 1], out int place) && place >= 1 && place <= WeaponStickers.Slots)
        {
            stickerSlot = place - 1;
            if (picker + 2 < args.Length && args[picker + 2].Length == 1) stickerTryOn = WeaponStickers.At(WeaponStickers.Clean(args[picker + 2]), 0);
            stickerHeldClose = Array.IndexOf(args, "-ds-sticker-close") >= 0;
            int shownSide = Array.IndexOf(args, "-ds-sticker-side");
            if (shownSide >= 0 && shownSide + 1 < args.Length && int.TryParse(args[shownSide + 1], out int side)) stickerSide = Mathf.Clamp(side, 0, StickerSides.Length - 1);
        }
    }

    void OnGUI()
    {
        // IMGUI runs OnGUI once for every input event as well as for drawing, and a Mac sends many mouse-move
        // events per frame. The HUD has nothing to click, so during play only the drawing pass does any work.
        bool interactive = gm.State == MatchState.Menu || gm.State == MatchState.MatchOver || gm.BuyMenuOpen || gm.IsPaused
                           || gm.Tutorial?.Current == Tutorial.Step.Done || gm.ConsoleOpen;
        if (Event.current.type != EventType.Repaint && !interactive) return;
        UseWebFont();
        if (Event.current.type == EventType.Repaint) RenderScaler.Present();
        if (gm.ShowingViews) return;
        if (!settingsOpen && VoiceChat.Instance != null && VoiceChat.Instance.Testing) VoiceChat.Instance.Testing = false;
        if (volumeSampleAt > 0f && Time.unscaledTime >= volumeSampleAt)
        {
            volumeSampleAt = 0f;
            SoundFX.PlaySample();
        }

        UseHeight(BaseHeight);

        if (gm.State == MatchState.Menu)
        {
            if (askAccount && !Online.Restoring)
            {
                askAccount = false;
                accountOpen = !Accounts.LoggedIn;   // -ds-login (or the saved online session) has logged in already
                accountTabAuto = true;
            }
            Online.WantRooms = Online.WantFriends = false;   // the screens drawn below ask for what they show
            OpenTestScreen();
            TellOfTrades();
            HandleGameKeyboard();
            bool searching = lanOpen && !inventoryOpen && !accountOpen && gm.Net.Role == NetSession.Mode.Off;
            if (searching) gm.Net.StartDiscovery();
            else gm.Net.StopDiscovery();

            bool updateQuestion = Online.NewVersion != null && updateStep < 2;
            if (updateQuestion) DrawUpdateQuestion();
            else if (forgotOpen) DrawForgotPassword();
            else if (accountOpen) DrawAccount();
            else if (onlineAccountOpen) DrawOnlineAccount();
            else if (adminOpen) DrawAdmin();
            else if (promoOpen) DrawPromo();
            else if (inventoryOpen) DrawInventory();
            else if (gm.Net.IsHost) DrawHostLobby();
            else if (Online.Room != null || (gm.Net.IsClient && gm.Net.OnlineClient)) DrawOnlineRoom();
            else if (gm.Net.IsClient) DrawClientLobby();
            else if (onlineOpen) DrawOnline();
            else if (lanOpen) DrawLanMenu();
            else if (friendsOpen && Accounts.IsOnline && !friendsLan) DrawOnlineFriends();
            else if (friendsOpen) DrawFriends();
            else if (settingsOpen && languagesOpen) DrawLanguages();
            else if (settingsOpen && crosshairOpen) DrawCrosshairSettings();
            else if (settingsOpen && touchLayoutOpen) DrawTouchLayout();
            else if (settingsOpen) DrawSettings();
            else if (controlsOpen) DrawControls();
            else if (GameSettings.ClassicMenu) DrawClassicMenu();
            else DrawMainMenu();
            if (Online.AskLink && !accountOpen && !updateQuestion) DrawLinkQuestion();
            else if (tutorialOffer && !accountOpen && !updateQuestion) DrawTutorialOffer();
            DrawTokenToast();
            DrawToast();
            DrawGameKeyboard();
            DrawFps(20f, 20f);
            return;
        }

        if (GameInput.Touch) UseHeight(BaseHeight / GameSettings.HudScale);
        DrawNameTags();
        DrawHud();
        DrawFps(20f, 268f);
        UseHeight(BaseHeight);   // menus and the phone's buttons keep their own size
        StartConsoleDemo();
        if (gm.ConsoleOpen) HandleGameKeyboard();   // a phone types in the console on the game's keyboard
        if (gm.BuyMenuOpen) DrawBuyMenu();
        if (gm.State == MatchState.MatchOver && gm.Tutorial == null) DrawMatchOver();
        else if (GameInput.ScoresHeld) DrawScoreboard(170f);
        if (gm.Tutorial != null && !gm.IsPaused) DrawTutorial();
        DrawCheatsHud();
        DrawFreeSkinNote();
        if (gm.ConsoleOpen && !gm.IsPaused)
        {
            DrawConsole();
            DrawGameKeyboard();
        }
        else consoleOpenedFrame = -1;   // focus the line again next time
        DrawTokenToast();
        // The phone's buttons wait while the console is open (its keyboard takes the bottom of the screen).
        if (!gm.IsPaused && !gm.ConsoleOpen && gm.State != MatchState.MatchOver && touch != null) touch.Draw();
        if (!gm.IsPaused) settingsOpen = crosshairOpen = touchLayoutOpen = languagesOpen = false;
        else if (settingsOpen && languagesOpen) DrawLanguages();
        else if (settingsOpen && crosshairOpen) DrawCrosshairSettings();
        else if (settingsOpen && touchLayoutOpen) DrawTouchLayout();
        else if (settingsOpen) DrawSettings();
        else DrawPauseMenu();
    }

    // ----------------------------------------------------------------- menus

    // A newer Low Strike is on the website: asked at every start. YES, NOW opens the download page; LATER warns that
    // online play may not work, and only I AGREE closes it (NO goes back to the question).
    int updateStep;   // 0 the question, 1 the warning, 2 answered (this run)

    void DrawUpdateQuestion()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.6f));
        float w = Mathf.Min(900f, width - 40f), h = 400f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Fill(new Rect(x, y, w, h), new Color(0.05f, 0.05f, 0.06f, 0.96f));
        float half = (w - 120f) / 2f, by = y + h - 110f;
        if (updateStep == 0)
        {
            Label(new Rect(x, y + 24f, w, 50f), "NEW UPDATE", 38, Gold, TextAnchor.MiddleCenter);
            Label(new Rect(x + 40f, y + 110f, w - 80f, 40f), $"Low Strike {Online.NewVersion}", 26, Color.white, TextAnchor.MiddleCenter);
            Label(new Rect(x + 40f, y + 160f, w - 80f, 60f), "A new update is out. Do you want to update now?", 24, Color.white, TextAnchor.MiddleCenter);
            if (Button(new Rect(x + 50f, by, half, 64f), "YES, NOW", true, true, 24))
            {
                Debug.Log("[DesertStrike] Update: opening " + Online.DownloadUrl);
                Application.OpenURL(Online.DownloadUrl);
                updateStep = 2;
            }
            if (Button(new Rect(x + 70f + half, by, half, 64f), "LATER", false, true, 24)) updateStep = 1;
        }
        else
        {
            Label(new Rect(x, y + 24f, w, 50f), "OUTDATED VERSION", 38, Danger, TextAnchor.MiddleCenter);
            Label(new Rect(x + 40f, y + 120f, w - 80f, 90f), "You will not be able to play online properly on an outdated version.", 24, Color.white,
                  TextAnchor.MiddleCenter);
            if (Button(new Rect(x + 50f, by, half, 64f), "I AGREE", false, true, 24))
            {
                Debug.Log("[DesertStrike] Update: later (the player agreed)");
                updateStep = 2;
            }
            if (Button(new Rect(x + 70f + half, by, half, 64f), "NO, I DON'T AGREE", true, true, 22)) updateStep = 0;
        }
    }

    /// <summary>"37 h", or "25 min" under an hour.</summary>
    static string PlayedText(int seconds) =>
        seconds >= 3600 ? $"{seconds / 3600} {Loc.T("h")}" : $"{seconds / 60} {Loc.T("min")}";

    void UseHeight(float height)
    {
        RefHeight = height;
        scale = Screen.height / RefHeight;
        width = Screen.width / scale;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
    }

    float TeamRow(float x, float y, bool allowSpectate, float rowWidth = 700f)
    {
        if (HideAndSeek && allowSpectate)   // no side to choose: the game picks who seeks
            return OptionRow(x, y, "You", new[] { "Play", "Watch bots" }, gm.Side == PlayerSide.Spectate ? 1 : 0,
                             i => gm.Side = i == 1 ? PlayerSide.Spectate : gm.Net.PreferredTeam == Team.Swat ? PlayerSide.Swat : PlayerSide.Terrorists, rowWidth);
        string[] options = allowSpectate ? new[] { "Terrorists", "SWAT", "Watch bots" } : new[] { "Terrorists", "SWAT" };
        int selected = (int)gm.Side;
        if (!allowSpectate && gm.Side == PlayerSide.Spectate) selected = -1;
        return OptionRow(x, y, "Your team", options, selected, i =>
        {
            gm.Side = (PlayerSide)i;
            if (gm.Side != PlayerSide.Spectate) gm.Net.PreferredTeam = gm.Side == PlayerSide.Terrorists ? Team.Terrorists : Team.Swat;
        }, rowWidth);
    }

    /// <summary>The map: choosing one loads it at once, so it shows behind the menu.</summary>
    float MapRow(float x, float y, float rowWidth)
    {
        var maps = MapCatalog.Playable;
        var names = new string[maps.Length];
        int selected = -1;
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = maps[i].Name;
            if (maps[i].Id == gm.Map.Id) selected = i;
        }
        return OptionRow(x, y, "Map", names, selected, i => gm.SelectMap(maps[i].Id), rowWidth,
                         i => maps[i].AccountOnly && !Accounts.LoggedIn);
    }

    float PlayersRow(float x, float y, float rowWidth) =>
        TeamCountsRow(x, y, rowWidth, "menu", gm.TerroristCount, gm.SwatCount, gm.SetTeamCounts, gm.Mode);

    /// <summary>
    /// How many players each team has (people, and bots for the rest): a number for the Terrorists and one for SWAT,
    /// typed in or changed with - and +. The teams may differ, e.g. 2 against 5.
    /// </summary>
    float TeamCountsRow(float x, float y, float rowWidth, string id, int terrorists, int swat, Action<int, int> onChange, GameMode mode)
    {
        if (mode == GameMode.HideAndSeek) return AllPlayersRow(x, y, rowWidth, id, terrorists, swat, onChange);
        Label(new Rect(x + 40f, y, rowWidth, 34f), "Players in each team", 22, Color.white);
        float half = (rowWidth - 20f) / 2f;
        int t = CountField(new Rect(x + 40f, y + 38f, half, 48f), id + "-t", "Terrorists", terrorists, 1, MostInTeam(id, terrorists));
        int s = CountField(new Rect(x + 40f + half + 20f, y + 38f, half, 48f), id + "-swat", "SWAT", swat, 1, MostInTeam(id, swat));
        if (t != terrorists || s != swat) onChange(t, s);
        return y + 105f;
    }

    // An online room keeps a team bigger than this player may make (an admin made the room).
    int MostInTeam(string id, int now) => id == "room" ? Mathf.Max(gm.MaxInTeam, now) : gm.MaxInTeam;

    // What is typed in each team's number box (it counts once it is a number).
    readonly Dictionary<string, string> countTexts = new Dictionary<string, string>();

    // "Terrorists  [-] [ 5 ] [+]": the number is typed (1 to GameManager.MaxInTeam), or changed by one.
    int CountField(Rect rect, string id, string team, int value, int least, int most)
    {
        const float labelWidth = 112f, buttonWidth = 46f, gap = 6f;
        Label(new Rect(rect.x, rect.y, labelWidth - 4f, rect.height), team, 19, Dim, TextAnchor.MiddleLeft);
        var minus = new Rect(rect.x + labelWidth, rect.y, buttonWidth, rect.height);
        var field = new Rect(minus.xMax + gap, rect.y, rect.xMax - minus.xMax - 2f * gap - buttonWidth, rect.height);
        var plus = new Rect(field.xMax + gap, rect.y, buttonWidth, rect.height);

        bool editing = OnPhone ? keyboardField == id : GUI.GetNameOfFocusedControl() == id;
        countTexts.TryGetValue(id, out string before);
        string text = TextInput(field, id, editing && before != null ? before : value.ToString(), most.ToString().Length, numbers: true);
        text = new string(Array.FindAll(text.ToCharArray(), char.IsDigit));
        if (text != before && long.TryParse(text, out long typed) && typed >= least) value = (int)Math.Min(typed, most);
        countTexts[id] = text;

        int stepped = value;
        if (Button(minus, "-", false, value > least)) stepped = value - 1;
        if (Button(plus, "+", false, value < most)) stepped = value + 1;
        if (stepped != value) countTexts[id] = stepped.ToString();
        return Mathf.Clamp(stepped, least, most);
    }

    static readonly Color ExclusiveViolet = new Color(0.74f, 0.47f, 1f);

    /// <summary>
    /// A skin's name centred in `rect` as Label would draw it, with `before` in front and, for an exclusive skin
    /// (skin.json "exclusive"), a small violet EXCLUSIVE just before the name; `under` is a second line (EQUIPPED, a price).
    /// </summary>
    void TaggedName(Rect rect, string before, WeaponSkin skin, string under, int size, Color color)
    {
        string lead = Loc.T(before), tag = skin.Exclusive ? Loc.T("EXCLUSIVE") : "";
        int tagSize;
        float leadWidth, tagWidth, nameWidth;
        // Shrinks (to 70% at most) when it does not fit, as Label does for a longer translation.
        int smallest = Mathf.Max(10, Mathf.RoundToInt(size * 0.7f));
        while (true)
        {
            tagSize = Mathf.Max(10, Mathf.RoundToInt(size * 0.62f));
            leadWidth = lead.Length > 0 ? Style(size, TextAnchor.MiddleLeft).CalcSize(new GUIContent(lead)).x : 0f;
            tagWidth = tag.Length > 0 ? Style(tagSize, TextAnchor.MiddleLeft).CalcSize(new GUIContent(tag)).x + 6f : 0f;
            nameWidth = Style(size, TextAnchor.MiddleLeft).CalcSize(new GUIContent(skin.Name)).x;
            if (leadWidth + tagWidth + nameWidth <= rect.width || size <= smallest) break;
            size--;
        }
        float line = Style(size, TextAnchor.MiddleLeft).lineHeight;
        float middle = under != null ? rect.center.y - line / 2f : rect.center.y;
        float x = rect.center.x - (leadWidth + tagWidth + nameWidth) / 2f;
        if (lead.Length > 0) Text(new Rect(x, middle - line, leadWidth + 4f, line * 2f), lead, size, color, TextAnchor.MiddleLeft);
        x += leadWidth;
        if (tag.Length > 0)
            Text(new Rect(x, middle - line, tagWidth + 4f, line * 2f), tag, tagSize,
                 new Color(ExclusiveViolet.r, ExclusiveViolet.g, ExclusiveViolet.b, color.a), TextAnchor.MiddleLeft);
        x += tagWidth;
        Text(new Rect(x, middle - line, nameWidth + 4f, line * 2f), skin.Name, size, color, TextAnchor.MiddleLeft);
        if (under != null)   // the second line, a line lower (as the button lays out two lines)
            Label(new Rect(rect.x, rect.center.y, rect.width, line), under, size, color, TextAnchor.MiddleCenter);
    }

    float DifficultyRow(float x, float y, float rowWidth)
    {
        float end = OptionRow(x, y, "Bot difficulty", new[] { "Easy", "Normal", "Hard", "Extreme" }, (int)gm.Difficulty, i => gm.Difficulty = (BotDifficulty)i,
                              rowWidth, i => (BotDifficulty)i == BotDifficulty.Extreme && !Accounts.LoggedIn);
        if (Accounts.IsOnline)   // the Tokens a match pays, times this (as in the main menu)
            Label(new Rect(x + 40f, y, rowWidth, 34f), $"Tokens ×{TokenRate(gm.Difficulty)}", 18, Pumpkin, TextAnchor.MiddleRight);
        return end;
    }

    float RoundsRow(float x, float y, float rowWidth) => LengthRow(x, y, rowWidth, gm.Mode, gm.RoundsToWin, n => gm.RoundsToWin = n);

    /// <summary>Friendly fire, and next to it whether a small match (1v1 to 3v3) closes one site's half of the map.</summary>
    float FriendlyFireAndSiteRow(float x, float y, float rowWidth)
    {
        if (HideAndSeek)   // nobody there can hurt a friend
            return MapCatalog.Find(gm.MapId)?.OneSite == true ? OneSiteRow(x, y, rowWidth)
                 : ClosedSiteRow(x, y, rowWidth, gm.TeamSize, gm.CloseHalf ? gm.ClosedSite : null, gm.SetClosedSite);
        float half = (rowWidth - 20f) / 2f;
        OptionRow(x, y, "Friendly fire", new[] { "Off", "On" }, gm.FriendlyFire ? 1 : 0, i => gm.FriendlyFire = i == 1, half);
        if (MapCatalog.Find(gm.MapId)?.OneSite == true) return OneSiteRow(x + half + 20f, y, half);
        return ClosedSiteRow(x + half + 20f, y, half, gm.TeamSize, gm.CloseHalf ? gm.ClosedSite : null, gm.SetClosedSite);
    }

    /// <summary>"Site in play" on a map with one bombsite (Bone): nothing to choose.</summary>
    float OneSiteRow(float x, float y, float rowWidth)
    {
        Label(new Rect(x + 40f, y, rowWidth, 34f), "Site in play", 22, Color.white);
        Label(new Rect(x + 40f, y + 38f, rowWidth - 40f, 48f), "One bombsite, in the middle", 20, Dim);
        return y + 105f;
    }

    /// <summary>
    /// "Site in play": A or B, and small matches (1v1, 2v2, 3v3) play on that site with the other site's half of the
    /// map shut; or the whole map. With bigger teams it shows dimmed (they always have the whole map).
    /// <paramref name="closedSite"/>: the shut site, or null for the whole map; <paramref name="onSelect"/> gets the same.
    /// </summary>
    float ClosedSiteRow(float x, float y, float rowWidth, int teamSize, string closedSite, Action<string> onSelect)
    {
        bool counts = teamSize <= 3;
        Label(new Rect(x + 40f, y, rowWidth, 34f), counts ? "Site in play" : "Site in play (1v1-3v3)", 22, counts ? Color.white : Dim);
        // The buttons, their share of the row and the site each one shuts (null: none).
        var choices = new[] { ("Site A", 0.27f, "B"), ("Site B", 0.27f, "A"), ("Whole map", 0.46f, (string)null) };
        float bx = x + 40f;
        for (int i = 0; i < choices.Length; i++)
        {
            var (text, share, shut) = choices[i];
            var rect = new Rect(bx, y + 38f, (rowWidth - 20f) * share, 48f);
            bx = rect.xMax + 10f;
            bool selected = closedSite == shut;
            if (Button(rect, text, selected && counts, true)) onSelect(shut);
            if (selected && !counts) Fill(new Rect(rect.x, rect.yMax - 4f, rect.width, 4f), Dim);
        }
        return y + 105f;
    }

    void OpenLan()
    {
        lanOpen = true;
        gm.MenuNotice = null;
        if (gm.Side == PlayerSide.Spectate) gm.Side = PlayerSide.Terrorists;
        gm.Net.PreferredTeam = gm.Side == PlayerSide.Swat ? Team.Swat : Team.Terrorists;
    }

    // ----------------------------------------------------------------- friends

    /// <summary>
    /// Friends (they need an account): add one by nickname, answer requests, and see who is online, which means
    /// the friend has the game open on the same WiFi or network. With the online status hidden (Settings) nobody
    /// sees you, and you see nobody's status either.
    /// </summary>
    void DrawFriends()
    {
        var friends = gm.Friends;
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            friendsOpen = false;
            return;
        }
        bool enter = Event.current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "friend-name" &&
                     (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
        if (enter) Event.current.Use();
        bool submit = enter || KeyboardDone("friend-name");

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.35f));
        const float top = 70f, h = 940f;
        float w = 820f, x = (width - w) / 2f, y = top;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 20f, w, 60f), Accounts.IsOnline ? "LAN FRIENDS" : "FRIENDS", 50, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 78f, w, 28f), "Friends who play on the same WiFi or network show as online", 20, Dim, TextAnchor.MiddleCenter);
        y += 130f;
        float bx = x + 40f, bw = w - 80f;
        if (Accounts.IsOnline)
        {
            if (Button(new Rect(bx, y - 14f, bw, 40f), "BACK TO ONLINE FRIENDS", false, true, 18)) friendsLan = false;
            y += 40f;
        }
        else if (Online.State == OnlineClient.Service.Online || Online.ApiUrl != null)
        {
            Label(new Rect(bx, y - 16f, bw, 26f), "Friends over the internet: log in with an online account (main menu).", 16, Dim, TextAnchor.MiddleCenter);
            y += 18f;
        }

        if (!Accounts.LoggedIn)
        {
            WrapLabel(new Rect(bx, y, bw, 60f), "Friends need an account. Log in or sign up, then add your friends by their nickname.", 21, Color.white);
            y += 80f;
            if (Button(new Rect(bx, y, bw, 60f), "LOG IN / SIGN UP", true, true, 24)) OpenAccount("Log in or sign up to have friends");
        }
        else
        {
            bool hidden = Accounts.HideStatus;
            Label(new Rect(bx, y, bw, 30f), $"You: {Accounts.Current}", 22, Gold);
            Label(new Rect(bx, y, bw, 30f), hidden ? "Your online status: hidden" : "Your online status: visible to friends", 18,
                  hidden ? Dim : MoneyGreen, TextAnchor.MiddleRight);
            y += 48f;

            Label(new Rect(bx, y, bw, 30f), "Add a friend by nickname", 20, Color.white);
            y += 34f;
            friendName = TextInput(new Rect(bx, y, bw - 250f, 44f), "friend-name", friendName, 16);
            if (Button(new Rect(bx + bw - 236f, y, 236f, 44f), "SEND REQUEST", false, !string.IsNullOrWhiteSpace(friendName), 20) ||
                (submit && !string.IsNullOrWhiteSpace(friendName)))
            {
                string name = friendName.Trim();
                string problem = friends.SendRequest(name);
                friendMessageBad = problem != null;
                friendMessage = problem ?? (Accounts.IsFriend(Accounts.FriendIdNamed(name))
                    ? $"{name} is now your friend"
                    : $"Friend request sent to {name}. They get it while their game is open on this network.");
                if (problem == null) friendName = "";
            }
            y += 52f;
            if (!string.IsNullOrEmpty(friendMessage))
                WrapLabel(new Rect(bx, y, bw, 44f), friendMessage, 17, friendMessageBad ? Danger : Gold);
            y += 46f;

            var requests = friends.Incoming;
            if (requests.Count > 0)
            {
                Label(new Rect(bx, y, bw, 30f), $"Friend requests ({requests.Count})", 20, Gold);
                y += 36f;
                foreach (var request in requests.ToArray())   // answering changes the list
                {
                    Fill(new Rect(bx, y, bw, 50f), new Color(1f, 1f, 1f, 0.06f));
                    Label(new Rect(bx + 15f, y, bw - 330f, 50f), $"{request.Name} wants to be your friend", 20, Color.white);
                    if (Button(new Rect(bx + bw - 310f, y + 6f, 150f, 38f), "ACCEPT", true, true, 18)) friends.Accept(request);
                    if (Button(new Rect(bx + bw - 150f, y + 6f, 140f, 38f), "DECLINE", false, true, 18)) friends.Decline(request);
                    y += 58f;
                }
                y += 8f;
            }

            var list = Accounts.FriendList();
            var online = new HashSet<string>();
            if (!hidden)
                foreach (var (id, _) in list)
                    if (friends.IsOnline(id)) online.Add(id);
            // Online friends first, then by name.
            list.Sort((a, b) => online.Contains(a.Id) != online.Contains(b.Id)
                ? (online.Contains(a.Id) ? -1 : 1)
                : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            Label(new Rect(bx, y, bw, 30f), $"Your friends ({list.Count})", 20, Color.white);
            if (!hidden && list.Count > 0) Label(new Rect(bx, y, bw, 30f), $"{online.Count} online", 18, MoneyGreen, TextAnchor.MiddleRight);
            y += 38f;

            float listBottom = top + h - 160f;
            if (list.Count == 0)
                Label(new Rect(bx, y, bw, 30f), "No friends yet: send a request above.", 18, Dim);
            else
            {
                const float row = 54f;
                var view = new Rect(bx, y, bw, Mathf.Max(row, listBottom - y));
                var content = new Rect(0f, 0f, list.Count * row > view.height ? bw - 20f : bw, list.Count * row);
                friendsScroll = GUI.BeginScrollView(view, friendsScroll, content, false, false);
                for (int i = 0; i < list.Count; i++)
                {
                    var (id, name) = list[i];
                    float ry = i * row;
                    bool isOnline = online.Contains(id);
                    Fill(new Rect(0f, ry, content.width, row - 6f), new Color(1f, 1f, 1f, isOnline ? 0.1f : 0.05f));
                    Color dot = hidden ? new Color(1f, 1f, 1f, 0.2f) : isOnline ? MoneyGreen : new Color(0.5f, 0.5f, 0.5f);
                    Fill(new Rect(16f, ry + 17f, 14f, 14f), dot);
                    Label(new Rect(44f, ry, 320f, row - 6f), name, 21, isOnline || hidden ? Color.white : new Color(1f, 1f, 1f, 0.75f));
                    Label(new Rect(content.width - 350f, ry, 170f, row - 6f), hidden ? "Hidden" : isOnline ? "Online" : "Offline", 19,
                          isOnline ? MoneyGreen : Dim, TextAnchor.MiddleRight);
                    bool confirm = removeConfirm == id;
                    if (Button(new Rect(content.width - 160f, ry + 7f, 150f, 34f), confirm ? "REALLY?" : "REMOVE", confirm, true, 16))
                    {
                        if (confirm)
                        {
                            friends.Remove(id);
                            removeConfirm = null;
                        }
                        else removeConfirm = id;
                    }
                }
                GUI.EndScrollView();
            }
            WrapLabel(new Rect(bx, listBottom + 10f, bw, 50f), hidden
                ? "Your online status is hidden (Settings): nobody sees when you are online, and you can't see when your friends are."
                : "Your friends see you online while the game is open on the same network. To hide it: Settings > Online status.", 16, Dim);
        }

        if (Button(new Rect(x + w / 2f - 150f, top + h - 80f, 300f, 56f), "BACK"))
        {
            friendsOpen = false;
            removeConfirm = null;
        }
    }

    // ----------------------------------------------------------------- LAN game screens

    void DrawLanMenu()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.35f));
        float w = 780f, x = (width - w) / 2f, y = 70f;
        Panel(new Rect(x, y, w, 940f));
        Label(new Rect(x, y + 20f, w, 60f), "LAN GAME", 50, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 78f, w, 28f), "Play together with PCs on the same WiFi or network", 20, Dim, TextAnchor.MiddleCenter);
        y += 125f;

        Label(new Rect(x + 40f, y, 200f, 40f), "Your name", 22, Color.white);
        if (Accounts.LoggedIn)
            Label(new Rect(x + 220f, y + 2f, w - 260f, 36f), $"{Accounts.Current}   (your account)", 22, Gold);
        else
        {
            string name = TextInput(new Rect(x + 220f, y + 2f, w - 260f, 36f), "lan-name", gm.Net.PlayerName, 16);
            if (name != gm.Net.PlayerName)
            {
                gm.Net.PlayerName = name;
                PlayerPrefs.SetString(NameKey, name);
            }
        }
        y += 60f;
        y = TeamRow(x, y, allowSpectate: false);

        if (Button(new Rect(x + 40f, y, w - 80f, 60f), "HOST A GAME", true, true, 26))
        {
            gm.MenuNotice = null;
            gm.Net.StartHost();
        }
        y += 80f;

        Label(new Rect(x + 40f, y, w - 80f, 32f), "Games on your network", 22, Color.white);
        y += 40f;
        var hosts = gm.Net.FoundHosts;
        if (hosts.Count == 0)
        {
            Label(new Rect(x + 40f, y, w - 80f, 30f), "Searching...  (start HOST A GAME on the other PC)", 18, Dim);
            y += 40f;
        }
        foreach (var host in hosts)
        {
            // The demo joins only games on Dune (a game before 1.22.5 does not say its map: that is checked on joining).
            bool otherMap = Edition.Demo && host.MapId != null && !MapCatalog.CanPlay(host.MapId);
            Fill(new Rect(x + 40f, y, w - 80f, 50f), otherMap ? new Color(0.85f, 0.25f, 0.2f, 0.14f) : new Color(1f, 1f, 1f, 0.06f));
            string state = host.InMatch ? "match running" : "in lobby";
            if (otherMap)   // says why before JOIN is clicked
                Label(new Rect(x + 55f, y, w - 300f, 50f), $"{host.Name}   ({MapCatalog.Find(host.MapId).Name}: not in the demo)", 20, new Color(1f, 0.72f, 0.66f));
            else Label(new Rect(x + 55f, y, w - 300f, 50f), $"{host.Name}   ({host.Players} players, {state})   {host.Address}", 20, Color.white);
            if (Button(new Rect(x + w - 200f, y + 6f, 150f, 38f), "JOIN", false, true, 20))
            {
                if (otherMap)
                {
                    gm.Net.ClearStatus();   // an old "No answer from..." would hide why
                    gm.MenuNotice = $"This game is on {MapCatalog.Find(host.MapId)?.Name ?? host.MapId}. The demo has only Dune.";
                }
                else gm.Net.Join(host.Address);
            }
            y += 58f;
        }

        y += 10f;
        Label(new Rect(x + 40f, y, 220f, 40f), "Or join by IP", 22, Color.white);
        joinAddress = TextInput(new Rect(x + 220f, y + 2f, w - 430f, 36f), "join-address", joinAddress, 40, false, true);
        if (Button(new Rect(x + w - 200f, y, 160f, 40f), "JOIN", false, !string.IsNullOrWhiteSpace(joinAddress), 20)) gm.Net.Join(joinAddress);
        y += 56f;

        string notice = !string.IsNullOrEmpty(gm.Net.Status) ? gm.Net.Status : gm.MenuNotice;
        if (!string.IsNullOrEmpty(notice))
        {
            Label(new Rect(x + 40f, y, w - 80f, 30f), notice, 17, Danger);
            y += 34f;
        }
        Label(new Rect(x + 40f, y, w - 80f, 30f), "Voice chat: hold V to talk, in the lobby and in the match. Everyone in the game hears you.", 15, Dim);
        y += 30f;
        Label(new Rect(x + 40f, y, w - 80f, 60f),
              "Windows may ask whether Low Strike may use the network: allow it (at least on private networks).",
              15, Dim);

        if (Button(new Rect(x + w / 2f - 150f, 70f + 940f - 80f, 300f, 56f), "BACK"))
        {
            lanOpen = false;
            gm.MenuNotice = null;
        }
    }

    void DrawHostLobby()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.35f));
        const float top = 70f;
        float w = Mathf.Min(1480f, width - 40f), x = (width - w) / 2f;
        float column = (w - 120f) / 2f, right = x + column + 40f;
        Panel(new Rect(x, top, w, 940f));
        Label(new Rect(x, top + 20f, w, 60f), "HOSTING A LAN GAME", 44, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, top + 75f, w, 28f), $"Other PCs find this game automatically. Your IP: {string.Join(", ", NetSession.LocalAddresses())}",
              18, Dim, TextAnchor.MiddleCenter);

        DrawLobbyVoice(x + 40f, top + 106f, w - 80f);
        float y = top + 160f;
        Label(new Rect(x + 40f, y, column, 32f), "Players", 22, Color.white);
        y += 36f;
        var names = new List<(string Text, Color Color, Color? Dot)>();
        if (gm.Side != PlayerSide.Spectate)
            names.Add((HideAndSeek ? $"{gm.Net.PlayerName}  (you)" : $"{gm.Net.PlayerName}  ({NetSession.TeamName(gm.Net.PreferredTeam)}, you)",
                       HideAndSeek ? Color.white : TeamColor(gm.Net.PreferredTeam), null));
        foreach (var peer in gm.Net.Peers)
            names.Add((HideAndSeek ? peer.Name : $"{peer.Name}  ({NetSession.TeamName(peer.Team)})", HideAndSeek ? Color.white : TeamColor(peer.Team), null));
        y = DrawNames(x + 60f, y, column - 20f, 32f, 12, names);
        if (gm.Net.Peers.Count == 0)
        {
            Label(new Rect(x + 60f, y, column - 20f, 30f), "Waiting for someone to join...  (bots fill the empty places)", 18, Dim);
            y += 32f;
        }
        float leftEnd = ModeRow(x, TeamRow(x, y + 14f, allowSpectate: true, column), column);

        float rightEnd = MapRow(right, top + 160f, column);
        rightEnd = PlayersRow(right, rightEnd, column);
        rightEnd = DifficultyRow(right, rightEnd, column);
        rightEnd = RoundsRow(right, rightEnd, column);
        rightEnd = FriendlyFireAndSiteRow(right, rightEnd, column);

        y = Mathf.Max(leftEnd, rightEnd) + 6f;
        if (Button(new Rect(x + (w - 640f) / 2f, y, 640f, 66f), "START MATCH", true, true, 30)) gm.StartMatch();
        y += 80f;
        if (Button(new Rect(x + w / 2f - 150f, y, 300f, 52f), "STOP HOSTING")) gm.Net.Stop();
    }

    void DrawClientLobby()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.35f));
        float w = 780f, h = 640f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        var net = gm.Net;
        Label(new Rect(x, y + 20f, w, 60f), net.Connected ? $"JOINED {net.HostName.ToUpperInvariant()}" : "CONNECTING...", 40, Gold, TextAnchor.MiddleCenter);
        string settings = net.Connected ? net.LobbySettings : net.Status;
        if (net.Connected && Accounts.IsOnline && net.HostDifficulty is BotDifficulty hostLevel)   // what this match pays
            settings += $"  ·  Tokens ×{TokenRate(hostLevel)}";
        Label(new Rect(x, y + 75f, w, 28f), settings, 18, Dim, TextAnchor.MiddleCenter);
        y += 125f;
        y = DrawNames(x + 60f, y, w - 120f, 32f, 10, net.LobbyPlayers.ConvertAll(line => (line, Color.white, (Color?)null)));
        y += 20f;
        if (net.Connected)
            Label(new Rect(x, y, w, 30f), "Waiting for the host to start the match...", 22, Color.white, TextAnchor.MiddleCenter);
        DrawLobbyVoice(x + 40f, y + 36f, w - 80f);
        if (Button(new Rect(x + w / 2f - 150f, (RefHeight + h) / 2f - 80f, 300f, 56f), "LEAVE")) net.Stop();
    }

    // `whole`: what has to fit into the box (a long number in a narrow one gets smaller letters).
    GUIStyle InputStyle(string whole = null, float width = 0f)
    {
        var style = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
        style.padding.left = 10;
        if (whole != null && style.CalcSize(new GUIContent(whole)).x > width) style.padding.left = style.padding.right = 4;
        while (whole != null && style.fontSize > 11 && style.CalcSize(new GUIContent(whole)).x > width) style.fontSize--;
        return style;
    }

    // Phones: the game's own keyboard. The phone's system keyboard (TouchScreenKeyboard) did not type into the
    // fields on every phone, so on a phone a field is a box that opens this keyboard at the bottom of the screen:
    // letters, digits, symbols, SHIFT, space, delete and DONE (DONE counts as Enter: log in, send the request).
    string keyboardField, keyboardDone, keyboardText = "";
    bool keyboardSecret, keyboardShift, keyboardSymbols;
    int keyboardMax, keyboardSeenFrame;
    const float KeyboardHeight = 430f;
    static readonly string[] LetterRows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };
    static readonly string[] SymbolRows = { "1234567890", "-_.@#$%&*+", "!?/()=:;,'", "~^[]{}<>|" };

    // -ds-keyboard-demo <nickname> <password>: types them on the game's keyboard, key by key, and logs in (tests).
    readonly Queue<string> keyboardDemo = new Queue<string>();
    int keyboardDemoFrame;

    static bool OnPhone => TouchControls.TouchScreen || GameInput.Touch;

    static string FieldName(string id) => id switch
    {
        "account-name" => "Nickname",
        "account-password" => "Password",
        "account-repeat" => "Password again",
        "forgot-nick" => "Nickname",
        "forgot-code" => "the code (8 digits)",
        "forgot-new" => "New password",
        "forgot-repeat" => "New password again",
        "email-address" => "email address",
        "email-code" => "code from the email",
        "email-password" => "Your password",
        "friend-name" => "Friend's nickname",
        "lan-name" => "Your name",
        "join-address" => "IP address",
        "online-code" => "Room code",
        "online-room-name" => "Room name",
        "online-search" => "Player's nickname",
        "pw-old" => "Current password",
        "pw-new" => "New password",
        "pw-repeat" => "New password again",
        "delete-password" => "Your password",
        "console" => "CONSOLE",
        "admin-nick" => "Player's nickname",
        "trade-nick" => "Player's nickname",
        "trade-give" => "Tokens",
        "trade-get" => "Tokens",
        "admin-amount" => "Amount",
        "promo-code" => "Promo code",
        "promo-new" => "Promo code",
        "promo-amount" => "Amount",
        "promo-players" => "Players",
        "admin-search" => "part of its name",
        "promo-search" => "part of its name",
        "market-price" => "Price",
        _ when id.EndsWith("-t") => "Terrorists",
        _ when id.EndsWith("-swat") => "SWAT",
        _ => "",
    };

    /// <summary>A text field (<paramref name="secret"/>: a password, shown as stars; <paramref name="numbers"/>:
    /// the keyboard starts on digits and symbols). On a computer IMGUI's field; on a phone a box that opens the
    /// game's keyboard when tapped.</summary>
    string TextInput(Rect rect, string id, string value, int maxLength, bool secret = false, bool numbers = false)
    {
        value ??= "";
        if (!OnPhone)
        {
            GUI.SetNextControlName(id);
            return secret ? GUI.PasswordField(rect, value, '*', maxLength, InputStyle()) : GUI.TextField(rect, value, maxLength, InputStyle(numbers ? value : null, rect.width));
        }

        bool editing = keyboardField == id;
        if (editing)
        {
            value = keyboardText;
            keyboardSeenFrame = Time.frameCount;
            Fill(new Rect(rect.x - 3f, rect.y - 3f, rect.width + 6f, rect.height + 6f), Gold);
        }
        string shown = secret ? new string('*', value.Length) : value;
        if (editing) shown += "|";
        GUI.Label(rect, shown, InputStyle(numbers ? shown : null, rect.width));
        var e = Event.current;
        if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition) && !editing)
        {
            OpenKeyboard(id, value, maxLength, secret, numbers);
            e.Use();
        }
        return value;
    }

    void OpenKeyboard(string id, string value, int maxLength, bool secret, bool numbers = false)
    {
        keyboardField = id;
        keyboardText = value ?? "";
        keyboardMax = maxLength;
        keyboardSecret = secret;
        keyboardSymbols = numbers;
        keyboardShift = false;
        keyboardSeenFrame = Time.frameCount;
    }

    bool KeyboardOpen => keyboardField != null && Time.frameCount - keyboardSeenFrame <= 2;   // its field is still drawn

    // The keys and where they are (1080p units), for drawing and for taps.
    List<(Rect Rect, string Key)> KeyboardKeys()
    {
        var keys = new List<(Rect, string)>();
        const float keyHeight = 64f, gap = 8f;
        float rowsWidth = Mathf.Min(width - 40f, 1400f), left = (width - rowsWidth) / 2f;
        float top = RefHeight - KeyboardHeight + 62f;
        float keyWidth = (rowsWidth - 9f * gap) / 10f;   // ten keys fill a row
        var rows = keyboardSymbols ? SymbolRows : LetterRows;
        for (int r = 0; r < rows.Length; r++)
        {
            string row = rows[r];
            float rowWidth = row.Length * keyWidth + (row.Length - 1) * gap;
            float x = left + (rowsWidth - rowWidth) / 2f, y = top + r * (keyHeight + gap);
            for (int i = 0; i < row.Length; i++)
            {
                string key = row[i].ToString();
                if (!keyboardSymbols && keyboardShift) key = key.ToUpperInvariant();
                keys.Add((new Rect(x + i * (keyWidth + gap), y, keyWidth, keyHeight), key));
            }
        }
        // Bottom row, in tenths of the width: SHIFT 2, ?123 / ABC 2, space 2.5, DEL 1.5, DONE 2.
        float bottom = top + rows.Length * (keyHeight + gap), unit = (rowsWidth + gap) / 10f, bx = left;
        foreach (var (key, units) in new[] { ("SHIFT", 2f), (keyboardSymbols ? "ABC" : "?123", 2f), ("SPACE", 2.5f), ("DEL", 1.5f), ("DONE", 2f) })
        {
            keys.Add((new Rect(bx, bottom, unit * units - gap, keyHeight), key));
            bx += unit * units;
        }
        return keys;
    }

    // Taps on the keyboard, before anything else on the screen sees them (the keyboard is drawn last, on top).
    void HandleGameKeyboard()
    {
        if (!KeyboardOpen) return;
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)   // Android's back button closes it
        {
            keyboardField = null;
            e.Use();
            return;
        }
        if (!new Rect(0f, RefHeight - KeyboardHeight, width, KeyboardHeight).Contains(e.mousePosition)) return;
        if (e.type == EventType.MouseDown)
        {
            foreach (var (rect, key) in KeyboardKeys())
                if (rect.Contains(e.mousePosition))
                {
                    PressKey(key);
                    break;
                }
            e.Use();
        }
        else if (e.type == EventType.MouseUp || e.type == EventType.MouseDrag) e.Use();
    }

    void PressKey(string key)
    {
        switch (key)
        {
            case "SHIFT": keyboardShift = !keyboardShift; break;
            case "?123": keyboardSymbols = true; break;
            case "ABC": keyboardSymbols = false; break;
            case "DEL": if (keyboardText.Length > 0) keyboardText = keyboardText.Substring(0, keyboardText.Length - 1); break;
            case "DONE":
                keyboardDone = keyboardField;
                keyboardField = null;
                break;
            case "SPACE": Type(" "); break;
            default:
                Type(keyboardShift && !keyboardSymbols ? key.ToUpperInvariant() : key);
                keyboardShift = false;   // SHIFT is for one letter, like on a phone
                break;
        }
    }

    void Type(string text)
    {
        if (keyboardText.Length < keyboardMax) keyboardText += text;
    }

    void DrawGameKeyboard()
    {
        RunKeyboardDemo();
        if (!KeyboardOpen) return;
        var area = new Rect(0f, RefHeight - KeyboardHeight, width, KeyboardHeight);
        Fill(area, new Color(0.07f, 0.07f, 0.08f, 0.97f));
        // What is typed, and the letters on the keys, are shown as they are: only the field's name and the long keys are texts to
        // translate (the "h" key was the Ukrainian short word for hours).
        string shown = (keyboardSecret ? new string('*', keyboardText.Length) : keyboardText) + "|", name = Loc.T(FieldName(keyboardField));
        if (name.Length > 0) shown = $"{name}:   {shown}";
        Text(new Rect(30f, area.y + 8f, width - 60f, 44f), shown, FitSize(shown, 26, width - 60f), Gold, TextAnchor.MiddleLeft);
        foreach (var (rect, key) in KeyboardKeys())
        {
            bool special = key.Length > 1;
            bool lit = key == "DONE" || (key == "SHIFT" && keyboardShift);
            Fill(rect, lit ? new Color(0.85f, 0.55f, 0.15f, 0.95f) : special ? new Color(0.27f, 0.27f, 0.3f, 0.95f) : new Color(0.19f, 0.19f, 0.21f, 0.95f));
            if (special) Label(rect, key, 20, Color.white, TextAnchor.MiddleCenter);
            else Text(rect, key, 28, Color.white, TextAnchor.MiddleCenter);
        }
    }

    // One key every quarter of a second, as a finger would.
    void RunKeyboardDemo()
    {
        if (keyboardDemo.Count == 0 || Event.current.type != EventType.Repaint || Time.frameCount < keyboardDemoFrame) return;
        keyboardDemoFrame = Time.frameCount + 15;
        string key = keyboardDemo.Dequeue();
        if (key.StartsWith("@")) OpenKeyboard(key.Substring(1), "", key == "@account-name" ? 16 : 64, key.Contains("password"));
        else PressKey(key);
    }

    /// <summary>Whether the phone keyboard of that field was just closed with Done (once).</summary>
    bool KeyboardDone(string id)
    {
        if (keyboardDone != id) return false;
        keyboardDone = null;
        return true;
    }

    void DrawInventory()
    {
        if (casesOpen)   // over People and the gloves too: their case-only items open it, and BACK returns to them
        {
            DrawCases();
            return;
        }
        if (marketOpen)
        {
            DrawMarket();
            return;
        }
        if (peopleOpen)
        {
            DrawPeople();
            return;
        }
        if (adventOpen)
        {
            DrawAdvent();
            return;
        }
        if (stickerSlot >= 0)
        {
            DrawStickerPicker();   // over the inventory; its Escape closes only the picker
            return;
        }
        if (glovesOpen)
        {
            DrawGloveInventory();
            return;
        }
        HoldClicksWhileStickerScreenChanges();   // a double-click on the picker's DONE does not go on to press BACK
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            CloseInventory();
            return;
        }

        if (buying != null)
        {
            DrawBuySkin();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        float w = 1240f, h = 820f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 15f, w, 60f), "INVENTORY", 48, Gold, TextAnchor.MiddleCenter);
        // CASES, GLOVE, PEOPLE and MARKET, left of the title: as wide as they were (124) while that leaves the title clear.
        float titleHalf = Style(48, TextAnchor.MiddleCenter).CalcSize(new GUIContent(Loc.T("INVENTORY"))).x / 2f;
        float hw = Mathf.Clamp((w / 2f - titleHalf - 20f - 30f - 3f * 10f) / 4f, 84f, 124f), hs = 22f;
        foreach (string name in new[] { "CASES", "GLOVE", "PEOPLE", "MARKET" })
            hs = Mathf.Min(hs, FitSize(Loc.T(name), 22, hw - 14f));
        int headerSize = Mathf.RoundToInt(hs);
        if (Button(new Rect(x + 30f, y + 22f, hw, 50f), "CASES", true, true, headerSize)) OpenCases();
        if (Button(new Rect(x + 30f + (hw + 10f), y + 22f, hw, 50f), "GLOVE", false, true, headerSize))
        {
            OpenGloveInventory();
            return;
        }
        if (Button(new Rect(x + 30f + 2f * (hw + 10f), y + 22f, hw, 50f), "PEOPLE", false, true, headerSize))
        {
            OpenPeople();
            return;
        }
        if (Button(new Rect(x + 30f + 3f * (hw + 10f), y + 22f, hw, 50f), "MARKET", false, true, headerSize))
        {
            OpenMarket();
            return;
        }
        if (Button(new Rect(x + w - 348f, y + 22f, 166f, 50f), "ADVENT", false, true, 21))
        {
            OpenAdvent();
            return;
        }
        if (Accounts.IsOnline && Online.Tokens >= 0)
            Label(new Rect(x + w - 176f, y + 30f, 150f, 34f), $"Tokens: {Online.Tokens}", 20, Pumpkin, TextAnchor.MiddleRight);
        Label(new Rect(x, y + 68f, w, 30f), "Pick a skin for each weapon. Hover to preview, click to equip. Your choice is saved.", 20, Dim, TextAnchor.MiddleCenter);

        // Weapon list on the left.
        float top = y + 115f;
        var weapons = WeaponSkins.SkinnableWeapons;
        if (Array.IndexOf(weapons, inventoryWeapon) < 0 && weapons.Length > 0) inventoryWeapon = weapons[0];
        for (int i = 0; i < weapons.Length; i++)
        {
            if (Button(new Rect(x + 30f, top + i * 48f, 210f, 42f), weapons[i].Name, weapons[i] == inventoryWeapon, true, 20))
            {
                inventoryWeapon = weapons[i];
                previewSkin = null;
                stickerSlot = -1;
            }
            if (FreeSkins.Ready(weapons[i])) Round(new Rect(x + 218f, top + i * 48f + 16f, 10f, 10f), MoneyGreen, 5f);
        }
        if (weapons.Length == 0)
        {
            Label(new Rect(x, top, w, 40f), "No skins found in Assets/Resources/Skins.", 22, Danger, TextAnchor.MiddleCenter);
            if (Button(new Rect(x + w / 2f - 150f, y + h - 80f, 300f, 56f), "BACK")) CloseInventory();
            return;
        }

        var previewRect = new Rect(x + 260f, top, 576f, 360f);
        float listX = previewRect.xMax + 20f, listWidth = x + w - 30f - listX;
        var equipped = WeaponSkins.Equipped(inventoryWeapon);

        // Skin list on the right (hovering a skin previews it); rows get lower when a weapon has many skins.
        WeaponSkin hovered = null;
        float rowY = top;
        var skins = WeaponSkins.For(inventoryWeapon);
        float step = Mathf.Min(64f, (y + h - 30f - top) / Mathf.Max(1, skins.Count)), rowHeight = step - 8f;
        int textSize = step >= 60f ? 20 : step >= 44f ? 17 : 15;
        foreach (var skin in skins)
        {
            var row = new Rect(listX, rowY, listWidth, rowHeight);
            if (row.Contains(Event.current.mousePosition)) hovered = skin;
            bool isEquipped = skin == equipped;
            bool locked = !WeaponSkins.CanUse(skin);
            bool forKills = locked && !FreeSkins.Unlocked(skin), ready = forKills && FreeSkins.Ready(inventoryWeapon);   // a free one, still to be earned
            if (ready) locked = false;   // a click unlocks it and puts it on
            bool gone = locked && skin.TokenPrice > 0 && skin.Retired;   // not sold any more, not (known to be) theirs
            bool forTokens = locked && skin.TokenPrice > 0 && !gone;      // sold for Tokens, not bought yet
            bool fromCase = locked && skin.FromCase != null;               // only out of a case (the Ice M4A1)
            // Up for sale on the market: still the account's, back in use once the sale is cancelled.
            bool onMarket = locked && Accounts.IsOnline && Online.IsSelling(skin.WeaponId, skin.Id);
            // One of the shop's that is theirs already: the + at the right of its row buys one more (servers from 1.22.10).
            bool oneMore = !locked && skin.TokenPrice > 0 && !skin.Retired && skin.FromCase == null && !skin.AdventReward
                           && Accounts.IsOnline && Online.KnowsCopies && Online.Owns(skin.WeaponId, skin.Id);
            var plus = new Rect(row.xMax - 40f, row.y, 40f, row.height);
            if (oneMore && Event.current.type == EventType.MouseDown && plus.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                buying = skin;
                buyProblem = null;
                return;
            }
            if (locked && Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                // One not sold any more has nothing to buy. Who bought it before has it only once logged in online
                // (until then this game cannot know it is theirs), so a player who is not is offered the log-in.
                if (onMarket) OpenMarket(MarketTab.Selling);
                else if (skin.AdventReward) OpenAdvent();
                else if (fromCase) OpenCasesOrLogInAt(skin.FromCase);
                else if (gone)
                {
                    if (!Accounts.IsOnline) OpenAccount("No longer sold. If you bought it, log in online to use it.", online: true);
                }
                else if (forTokens && Accounts.IsOnline)
                {
                    buying = skin;
                    buyProblem = null;
                }
                else if (forTokens) OpenAccount("Log in online to buy skins with Tokens", online: true);
                else if (forKills) ShowToast(FreeSkinHelp(inventoryWeapon));
                else OpenAccount($"Log in or sign up to use the {skin.Name} skin");
                return;
            }
            // Logged in online but the account's skins not known yet: no "No longer sold" on what may be theirs.
            string under = isEquipped ? "EQUIPPED" : onMarket ? "On the market" : locked && skin.AdventReward ? "Advent reward"
                         : ready ? "UNLOCK" : forKills ? $"{FreeSkins.Kills(inventoryWeapon)}/{FreeSkins.Needed(inventoryWeapon)} kills"
                         : fromCase ? CaseNames.Of(skin.FromCase)
                         : forTokens ? $"{Online.PriceOf(skin.WeaponId, skin.Id, skin.TokenPrice)} Tokens"
                         : gone && !(Accounts.IsOnline && Online.Tokens < 0) ? "No longer sold" : null;
            string text = under != null ? $"{skin.Name}\n{under}" : skin.Name;
            bool pressed = Button(row, skin.Exclusive ? "" : text, isEquipped, !locked, textSize);
            if (skin.Exclusive)
                TaggedName(new Rect(row.x + 70f, row.y, row.width - 140f, row.height), "", skin, under, textSize,   // centred like the other rows
                           !locked ? Color.white : new Color(1f, 1f, 1f, 0.4f));
            if (pressed && ready) FreeSkins.Unlock(skin);
            if (pressed && WeaponSkins.Equip(inventoryWeapon, skin))
            {
                previewSkin = null;
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.6f, 1f, false);
            }
            float middle = row.y + rowHeight / 2f;
            if (locked) DrawLock(row.xMax - 32f, middle - 10f, forTokens ? Pumpkin : gone ? GoneLockColor : LockColor);
            if (oneMore)
            {
                float side = Mathf.Min(28f, rowHeight - 4f);
                var box = new Rect(plus.center.x - side / 2f, middle - side / 2f, side, side);
                Round(box, Color.Lerp(new Color(0f, 0f, 0f, 0.5f), new Color(Pumpkin.r, Pumpkin.g, Pumpkin.b, 0.75f), Hover(plus)), 7f);
                Fill(new Rect(box.center.x - side * 0.26f, middle - 1.5f, side * 0.52f, 3f), Color.white);
                Fill(new Rect(box.center.x - 1.5f, middle - side * 0.26f, 3f, side * 0.52f), Color.white);
            }
            if (!locked) DrawCopies(row, skin.WeaponId + "/" + skin.Id, oneMore ? 44f : 10f);
            DrawSwatch(new Rect(row.x + 10f, middle - 13f, 26f, 26f), WeaponSkins.Swatch(skin, SkinPart.Main));
            DrawSwatch(new Rect(row.x + 40f, middle - 13f, 26f, 26f), WeaponSkins.Swatch(skin, SkinPart.Grip));
            rowY += step;
        }

        var shown = previewSkin ?? hovered ?? equipped;
        // The weapon's stickers show on every skin (they stay when the skin changes).
        preview.Show(inventoryWeapon, shown, WeaponStickers.Chosen(inventoryWeapon));
        GUI.DrawTexture(previewRect, preview.Texture);
        if (shown.Exclusive)
            TaggedName(new Rect(previewRect.x, previewRect.yMax + 10f, previewRect.width, 36f), $"{inventoryWeapon.Name}   |   ", shown, null, 26, Color.white);
        else Label(new Rect(previewRect.x, previewRect.yMax + 10f, previewRect.width, 36f), $"{inventoryWeapon.Name}   |   {shown.Name}", 26, Color.white, TextAnchor.MiddleCenter);
        bool stickers = WeaponStickers.Allowed(inventoryWeapon);   // not on knives
        if (stickers) DrawStickerRow(previewRect);
        else Label(new Rect(previewRect.x, previewRect.yMax + 52f, previewRect.width, 30f), "No stickers on knives.", 18, Dim, TextAnchor.MiddleCenter);
        float notes = previewRect.yMax + (stickers ? 168f : 92f);
        if (skins.Exists(skin => !FreeSkins.Unlocked(skin)))
            FitLabel(new Rect(previewRect.x, notes, previewRect.width, 28f), FreeSkinHelp(inventoryWeapon), 18,
                     FreeSkins.Ready(inventoryWeapon) ? MoneyGreen : Gold, TextAnchor.MiddleCenter);
        // Smaller when its longest line would not fit the column (in English too).
        string addYourOwn = Loc.T("Add your own: make a folder in Assets/Resources/Skins/<weapon>/<skin name>/\nwith main.png, grip.png, detail.png (and model.fbx or skin.json if you like)");
        Text(new Rect(previewRect.x, notes + 34f, previewRect.width, 60f), addYourOwn,
             FitSize(addYourOwn, 15, previewRect.width - 8f), Dim, TextAnchor.UpperCenter);

        if (Button(new Rect(x + w / 2f - 150f, y + h - 80f, 300f, 56f), "BACK")) CloseInventory();
    }

    // How a weapon's free skins are unlocked (FreeSkins).
    static string FreeSkinHelp(WeaponData weapon) =>
        FreeSkins.Ready(weapon) ? "A free skin is ready: click the one you want"
        : FreeSkins.Needed(weapon) == 1 ? "Free skins: 1 kill with the knife unlocks one, you pick it"
        : $"Free skins: {FreeSkins.Needed(weapon)} kills with the {weapon.Name} unlock one, you pick it";

    /// <summary>In a match, for a few seconds: there were enough kills for another of a weapon's free skins.</summary>
    void DrawFreeSkinNote()
    {
        if (Time.unscaledTime - FreeSkins.LastReadyAt > 5f || gm.State == MatchState.MatchOver) return;
        var box = new Rect(width / 2f - 330f, 98f, 660f, 44f);
        Round(box, new Color(0.06f, 0.06f, 0.08f, 0.85f), 12f);
        FitLabel(new Rect(box.x + 16f, box.y, box.width - 32f, box.height), $"{FreeSkins.LastReady.Name}: a free skin is ready in the INVENTORY", 22, MoneyGreen, TextAnchor.MiddleCenter);
    }

    void CloseInventory()
    {
        inventoryOpen = false;
        peopleOpen = false;
        adventOpen = false;
        glovesOpen = false;
        marketOpen = false;
        marketAsk = MarketAsk.None;
        previewGlove = null;
        previewSkin = null;
        stickerSlot = -1;
        preview.Hide();
    }

    /// <summary>"x3" at the right of an item's row: the account has three of it (servers from 1.22.10). Nothing for one.</summary>
    void DrawCopies(Rect row, string item, float inset = 10f)
    {
        int count = Accounts.IsOnline ? Online.CopiesOf(item) : 0;
        if (count < 2) return;
        var badge = new Rect(row.xMax - inset - 38f, row.center.y - 11f, 38f, 22f);
        Round(badge, new Color(0f, 0f, 0f, 0.62f), 11f);
        Text(badge, "x" + count, count < 100 ? 16 : 13, Gold, TextAnchor.MiddleCenter);
    }

    /// <summary>Small square showing a skin part; an empty dark square means the part keeps its normal look.</summary>
    static void DrawSwatch(Rect rect, Material material)
    {
        Fill(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), new Color(0f, 0f, 0f, 0.6f));
        if (material == null) Fill(rect, new Color(0.25f, 0.25f, 0.27f));
        else if (material.mainTexture != null)
        {
            GUI.color = material.color;
            GUI.DrawTexture(rect, material.mainTexture, ScaleMode.ScaleAndCrop);
            GUI.color = Color.white;
        }
        else Fill(rect, material.color);
    }

    /// <summary>A titled row of choices; `locked` marks ones that need an account (clicking one asks to log in).</summary>
    float OptionRow(float x, float y, string title, string[] options, int selected, Action<int> onSelect, float rowWidth = 700f,
                    Func<int, bool> locked = null)
    {
        Label(new Rect(x + 40f, y, rowWidth, 34f), title, 22, Color.white);
        float buttonWidth = (rowWidth - (options.Length - 1) * 10f) / options.Length;
        for (int i = 0; i < options.Length; i++)
        {
            var rect = new Rect(x + 40f + i * (buttonWidth + 10f), y + 38f, buttonWidth, 48f);
            bool isLocked = locked != null && locked(i);
            if (isLocked && Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                OpenAccount($"Log in or sign up to unlock {options[i]}");
            }
            if (Button(rect, options[i], i == selected, !isLocked)) onSelect(i);
            if (isLocked) DrawLock(rect.xMax - 26f, rect.y + 14f, LockColor);
        }
        return y + 105f;
    }

    // ----------------------------------------------------------------- account

    static readonly Color LockColor = new Color(1f, 0.82f, 0.4f, 0.95f);
    static readonly Color GoneLockColor = new Color(0.62f, 0.62f, 0.66f, 0.9f);   // a skin not sold any more: grey

    void OpenAccount(string message = null, bool? online = null)
    {
        if (Edition.Demo)   // no accounts in the demo: what they unlock (Extreme bots) is the whole game's
        {
            ShowToast("Not in the demo: get the full game");
            return;
        }
        if (inventoryOpen) CloseInventory();
        settingsOpen = false;
        accountOpen = true;
        accountMessage = message;
        accountPassword = accountRepeat = "";
        accountFocus = true;
        accountOnline = online ?? OnlineExpected;
        accountTabAuto = online == null;
    }

    /// <summary>Top left of the main menu: who is playing, and the way to log in or out.</summary>
    void DrawAccountBox(float x, float y)
    {
        if (Edition.Demo)   // no accounts: what this is, and the way to the whole game
        {
            FitLabel(new Rect(x, y, 260f, 28f), "Low Strike demo: only Dune", 20, Gold);   // no wider than its button (the classic menu's title is beside it)
            if (Button(new Rect(x, y + 32f, 260f, 38f), "GET THE FULL GAME", false, true, 18)) OpenFullGame();
            return;
        }
        if (Accounts.LoggedIn)
        {
            Label(new Rect(x, y, 420f, 28f), $"Logged in as {Accounts.Current}{(Accounts.IsOnline ? "  (online)" : "")}", 20, Gold);
            if (Button(new Rect(x, y + 32f, 140f, 38f), "LOG OUT", false, true, 18))
            {
                if (Accounts.IsOnline) Online.LogOut();
                else Accounts.LogOut();
            }
            if (Accounts.IsOnline && Button(new Rect(x + 150f, y + 32f, 140f, 38f), "ACCOUNT", false, true, 18))
            {
                onlineAccountOpen = true;
                accountPageMessage = null;
            }
            if (Accounts.IsOnline && Online.IsAdmin && Button(new Rect(x + 300f, y + 32f, 120f, 38f), "ADMIN", false, true, 18)) OpenAdmin();
        }
        else
        {
            Label(new Rect(x, y, 300f, 28f), "Playing as a guest", 20, Dim);
            if (Button(new Rect(x, y + 32f, 220f, 38f), "LOG IN / SIGN UP", false, true, 18)) OpenAccount();
        }
    }

    /// <summary>
    /// Log in or sign up (asked at every start): a nickname no other account on this computer has, and a
    /// password. With an account come Extreme bots, and the skins
    /// equipped are kept with it; "Play as guest" goes on without one.
    /// </summary>
    void DrawAccount()
    {
        if (accountName == null) accountName = Accounts.LastName;
        if (accountPassword.Length > 0) accountTabAuto = false;   // typed for the tab they see
        if (accountTabAuto) accountOnline = OnlineExpected;
        bool enter = Event.current.type == EventType.KeyDown &&
                     (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
        if (enter) Event.current.Use();
        // On a phone, Done on the (last) password keyboard logs in or creates the account.
        bool submit = enter || KeyboardDone(accountSignUp ? "account-repeat" : "account-password");
        if (KeyboardDone("account-name")) OpenKeyboard("account-password", accountPassword, 64, true);
        if (accountSignUp && KeyboardDone("account-password")) OpenKeyboard("account-repeat", accountRepeat, 64, true);

        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        float w = 760f, h = (accountSignUp ? 790f : 700f) + 100f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 20f, w, 70f), "LOW STRIKE", 58, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 88f, w, 30f), "Log in or sign up", 22, Dim, TextAnchor.MiddleCenter);
        float fx = x + 60f, fw = w - 120f, cy = y + 140f;
        // Online (one account on every computer and phone) or only on this computer.
        if (Button(new Rect(fx, cy, fw / 2f - 5f, 44f), "ONLINE ACCOUNT", accountOnline, true, 19))
        {
            accountOnline = true;
            accountTabAuto = false;
            accountMessage = null;
        }
        if (Button(new Rect(fx + fw / 2f + 5f, cy, fw / 2f - 5f, 44f), "THIS COMPUTER ONLY", !accountOnline, true, 19))
        {
            accountOnline = false;
            accountTabAuto = false;
            accountMessage = null;
        }
        if (accountOnline) OnlineStatusLine(new Rect(x, cy + 50f, w, 28f));
        cy += 96f;
        if (Button(new Rect(fx, cy, fw / 2f - 5f, 52f), "LOG IN", !accountSignUp))
        {
            accountSignUp = false;
            accountMessage = null;
            accountFocus = true;
        }
        if (Button(new Rect(fx + fw / 2f + 5f, cy, fw / 2f - 5f, 52f), "SIGN UP", accountSignUp))
        {
            accountSignUp = true;
            accountMessage = null;
            accountFocus = true;
        }
        cy += 76f;

        Label(new Rect(fx, cy, fw, 30f), accountSignUp ? "Nickname (3 to 16 letters, digits, _ or -)" : "Nickname", 20, Color.white);
        accountName = TextInput(new Rect(fx, cy + 32f, fw, 42f), "account-name", accountName, 16);
        cy += 90f;
        int minimum = accountOnline ? 8 : Accounts.MinPasswordLength;
        Label(new Rect(fx, cy, fw, 30f), accountSignUp ? $"Password (at least {minimum} characters)" : "Password", 20, Color.white);
        if (accountOnline && !accountSignUp && Button(new Rect(fx + fw - 260f, cy - 4f, 260f, 34f), "FORGOT PASSWORD?", false, true, 16))
            OpenForgotPassword(accountName);
        accountPassword = TextInput(new Rect(fx, cy + 32f, fw, 42f), "account-password", accountPassword, 64, true);
        cy += 90f;
        if (accountSignUp)
        {
            Label(new Rect(fx, cy, fw, 30f), "Password again", 20, Color.white);
            accountRepeat = TextInput(new Rect(fx, cy + 32f, fw, 42f), "account-repeat", accountRepeat, 64, true);
            cy += 90f;
        }
        if (accountFocus && Event.current.type == EventType.Repaint)
        {
            GUI.FocusControl(string.IsNullOrEmpty(accountName) || accountSignUp ? "account-name" : "account-password");
            accountFocus = false;
        }

        if (!string.IsNullOrEmpty(accountMessage))
            Label(new Rect(x + 20f, cy, w - 40f, 30f), accountMessage, 19, Danger, TextAnchor.MiddleCenter);
        cy += 42f;
        bool waiting = accountOnline && (Online.Busy || Online.ApiUrl == null && OnlineExpected);
        string action = waiting ? "CONNECTING..." : accountSignUp ? "CREATE ACCOUNT" : "LOG IN";
        if ((Button(new Rect(fx, cy, fw, 64f), action, true, !waiting, 28) || submit) && !waiting)
        {
            if (!accountOnline)
            {
                accountMessage = accountSignUp ? Accounts.SignUp(accountName, accountPassword, accountRepeat)
                                               : Accounts.LogIn(accountName, accountPassword);
                if (accountMessage == null)
                {
                    tutorialOffer = accountSignUp;   // a new account: offer the practice round
                    accountOpen = false;
                    accountPassword = accountRepeat = "";
                }
            }
            else if (accountSignUp && accountPassword != accountRepeat) accountMessage = "The two passwords are not the same";
            else if (Online.State == OnlineClient.Service.NotSetUp) accountMessage = "Online play is not open yet: use THIS COMPUTER ONLY";
            else
            {
                accountMessage = null;
                bool signingUp = accountSignUp;
                Online.LogIn(accountName, accountPassword, accountSignUp, problem =>
                {
                    accountMessage = problem;
                    if (problem != null) return;
                    tutorialOffer = signingUp;   // a new account: offer the practice round
                    accountOpen = false;
                    accountPassword = accountRepeat = "";
                });
            }
        }
        cy += 80f;
        if (Button(new Rect(fx, cy, fw, 50f), "PLAY AS GUEST", false, true, 22))
        {
            accountOpen = false;
            accountMessage = null;
            accountPassword = accountRepeat = "";
        }
        cy += 66f;
        Label(new Rect(x + 30f, cy, w - 60f, 80f), accountOnline
              ? "An online account works on every computer and phone: online rooms, friends over the internet,\nand your skins and settings kept on the server. Plus Extreme bots."
              : "With an account: Extreme bots,\nand the skins you equip are kept with your account on this computer.",
              17, Dim, TextAnchor.UpperCenter);
    }

    /// <summary>A small padlock: something that needs an account.</summary>
    static void DrawLock(float x, float y, Color color)
    {
        Fill(new Rect(x, y + 8f, 16f, 12f), color);
        Fill(new Rect(x + 2.5f, y, 2.5f, 9f), color);
        Fill(new Rect(x + 11f, y, 2.5f, 9f), color);
        Fill(new Rect(x + 2.5f, y, 11f, 2.5f), color);
    }

    // ----------------------------------------------------------------- settings

    static readonly string[] QualityHelp =
    {
        "Low: no shadows, no lights, half-size textures. Coolest and quietest for laptops.",
        "Medium: soft shadows close by, glow and smoothed edges. Recommended for MacBook Air.",
        "High: soft shadows far away, glow, gun-flash lights, smoothed edges.",
    };

    static readonly string[] VoiceModeHelp =
    {
        "You are heard only while you hold V.",
        "You are heard whenever you speak, no key needed (use headphones, or the others hear themselves).",
    };

    // Two columns: display and graphics on the left, sound and controls on the right.
    void DrawSettings()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        const float top = 50f, height = 925f;
        float w = Mathf.Min(1480f, width - 40f), x = (width - w) / 2f;
        float column = (w - 120f) / 2f, right = x + column + 40f;
        Panel(new Rect(x, top, w, height));
        Label(new Rect(x, top + 20f, w, 60f), "SETTINGS", 50, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x + 40f, top + 105f, column, 30f), "DISPLAY & GRAPHICS", 18, Gold);
        Label(new Rect(right + 40f, top + 105f, column, 30f), "SOUND & CONTROLS", 18, Gold);

        float y = top + 145f;
        if (!TouchControls.TouchScreen && !GameInput.Touch)   // a phone is always full screen
            y = OptionRow(x, y, "Display", new[] { "Fullscreen", "Window" }, GameSettings.Fullscreen ? 0 : 1,
                          i => GameSettings.SetFullscreen(i == 0), column);
        else
            y = OptionRow(x, y, "Interface size in the match", new[] { "100%", "115%", "130%", "150%" },
                          Array.IndexOf(GameSettings.HudScales, GameSettings.HudScale), i => GameSettings.SetHudScale(GameSettings.HudScales[i]), column);
        y = OptionRow(x, y, "Graphics", new[] { "Low", "Medium", "High" }, (int)GameSettings.Quality,
                      i => GameSettings.SetQuality((GraphicsQuality)i), column);
        WrapLabel(new Rect(x + 40f, y - 14f, column, 26f), QualityHelp[(int)GameSettings.Quality], 16, Dim);
        y += 24f;
        y = OptionRow(x, y, "Frame limit (lower = cooler and longer battery)", new[] { "30 FPS", "60 FPS", "120 FPS", "Unlimited" },
                      Array.IndexOf(GameSettings.FrameLimits, GameSettings.FrameLimit), i => GameSettings.SetFrameLimit(GameSettings.FrameLimits[i]), column);
        y = OptionRow(x, y, "3D resolution (lower = faster; menus stay sharp)", new[] { "100%", "75%", "50%" },
                      Array.IndexOf(GameSettings.RenderScales, GameSettings.RenderScale), i => GameSettings.SetRenderScale(GameSettings.RenderScales[i]), column);
        float half = (column - 20f) / 2f;
        OptionRow(x, y, "Show FPS counter", new[] { "Off", "On" }, GameSettings.ShowFps ? 1 : 0, i => GameSettings.SetShowFps(i == 1), half);
        y = OptionRow(x + half + 20f, y, "Start menu", new[] { "New", "Classic" }, GameSettings.ClassicMenu ? 1 : 0, i => GameSettings.SetClassicMenu(i == 1), half);
        if (Accounts.IsOnline && Online.IsAdmin)   // one row more, which nobody else sees
        {
            OptionRow(x, y, "Remove the player limit", new[] { "Off", "On" }, GameSettings.NoPlayerLimit ? 1 : 0, i => GameSettings.SetNoPlayerLimit(i == 1), half);
            WrapLabel(new Rect(x + 60f + half, y + 4f, half, 88f),
                      "Only admins see this. As many players in a team as you type, also in LAN games and in online rooms you make. The more, the slower the game.", 16, Dim);
        }

        y = VolumeRow(right + 40f, top + 145f, column);
        y = OptionRow(right, y, Edition.Demo ? "Voice chat (LAN games)" : "Voice chat (LAN and online games)", new[] { "Off", "On" }, GameSettings.VoiceChat ? 1 : 0,
                      i => GameSettings.SetVoiceChat(i == 1), column);
        y = OptionRow(right, y, "When the others hear you", new[] { "Hold V", "Open mic" }, (int)GameSettings.Voice,
                      i => GameSettings.SetVoiceMode((VoiceMode)i), column);
        WrapLabel(new Rect(right + 40f, y - 14f, column, 26f), VoiceModeHelp[(int)GameSettings.Voice], 16, Dim);
        y += 24f;
        y = MicrophoneTest(right, y, column);
        y = SensitivitySlider(right + 40f, y, column);
        if (!Edition.Demo)   // the demo has no accounts, so no friends
        {
            y = OptionRow(right, y, "Online status (friends)", new[] { "Visible", "Hidden" }, Accounts.HideStatus ? 1 : 0,
                          i => Accounts.SetHideStatus(i == 1), column, i => !Accounts.LoggedIn);
            WrapLabel(new Rect(right + 40f, y - 14f, column, 44f),
                      !Accounts.LoggedIn ? "Friends need an account: log in to choose."
                      : Accounts.HideStatus ? "Hidden: nobody sees when you are online, and you can't see when your friends are online either."
                      : "Visible: your friends see when you are online.", 16, Dim);
        }

        bool tutorial = gm.State == MatchState.Menu && gm.Net.Role == NetSession.Mode.Off;
        int count = (GameInput.Touch ? 4 : 3) + (tutorial ? 1 : 0);
        float bw = Mathf.Min(300f, (w - 80f - (count - 1) * 20f) / count), bx = x + (w - count * bw - (count - 1) * 20f) / 2f, by = top + height - 80f;
        if (tutorial)
        {
            if (Button(new Rect(bx, by, bw, 56f), "TUTORIAL"))
            {
                settingsOpen = false;
                gm.StartTutorial();
            }
            bx += bw + 20f;
        }
        if (Button(new Rect(bx, by, bw, 56f), "CROSSHAIR")) crosshairOpen = true;
        bx += bw + 20f;
        if (Button(new Rect(bx, by, bw, 56f), "LANGUAGES")) languagesOpen = true;
        bx += bw + 20f;
        if (GameInput.Touch)
        {
            // The panel shows again, even if the page was left folded (Back in a match closes it without DONE).
            if (Button(new Rect(bx, by, bw, 56f), "TOUCH CONTROLS")) { touchLayoutOpen = true; touchPanelHidden = false; }
            bx += bw + 20f;
        }
        if (Button(new Rect(bx, by, bw, 56f), "BACK")) settingsOpen = false;
    }

    float volumeSampleAt;   // when the volume has not been moved for a moment: a shot to hear it by

    /// <summary>How loud the game is, and what that covers beside it.</summary>
    float VolumeRow(float x, float y, float w)
    {
        float half = (w - 30f) / 2f, volume = GameSettings.Volume;
        float changed = StepSlider(x, y, half, $"Game volume   {Mathf.RoundToInt(volume * 100f)}%", volume, 0f, 1f, 0.05f);
        if (Mathf.RoundToInt(changed * 100f) != Mathf.RoundToInt(volume * 100f))
        {
            GameSettings.SetVolume(changed);
            volumeSampleAt = Time.unscaledTime + 0.12f;
        }
        WrapLabel(new Rect(x + half + 30f, y + 6f, half, 80f),
                  "Shots, steps and all other sounds of the game. Voices are not changed: each has its own volume in the pause menu.", 16, Dim);
        return y + 95f;
    }

    /// <summary>Settings > LANGUAGES: the website's six; a click switches at once (and is saved).</summary>
    void DrawLanguages()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            languagesOpen = false;
            Event.current.Use();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        float w = Mathf.Min(900f, width - 40f), h = 600f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h));
        Label(new Rect(x, y + 20f, w, 60f), "LANGUAGES", 50, Gold, TextAnchor.MiddleCenter);
        Label(new Rect(x, y + 84f, w, 30f), "Choose the game's language", 20, Dim, TextAnchor.MiddleCenter);
        float bw = (w - 120f) / 2f;
        for (int i = 0; i < Loc.Languages.Length; i++)
        {
            var (code, name) = Loc.Languages[i];
            var rect = new Rect(x + 40f + (i % 2) * (bw + 40f), y + 136f + (i / 2) * 92f, bw, 72f);
            if (Button(rect, name, code == Loc.Language, true, 28)) Loc.Set(code);
        }
        if (Button(new Rect(x + w / 2f - 150f, y + h - 84f, 300f, 56f), "BACK")) languagesOpen = false;
    }

    // ----------------------------------------------------------------- crosshair page (Settings > CROSSHAIR)

    /// <summary>The crosshair like Counter-Strike 2's: colour (or your own with R, G, B), length, thickness, gap,
    /// opacity, outline, centre dot, T shape, dynamic or static; with a live preview.</summary>
    void DrawCrosshairSettings()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            crosshairOpen = false;
            Event.current.Use();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.45f));
        const float top = 90f, height = 860f;
        float w = Mathf.Min(1480f, width - 40f), x = (width - w) / 2f;
        float column = (w - 120f) / 2f, right = x + column + 40f;
        Panel(new Rect(x, top, w, height));
        Label(new Rect(x, top + 20f, w, 60f), "CROSSHAIR", 50, Gold, TextAnchor.MiddleCenter);

        float y = top + 110f;
        y = OptionRow(x, y, "Color", GameSettings.CrosshairColorNames, GameSettings.CrosshairColorIndex,
                      i => GameSettings.SetCrosshair(color: i), column);
        if (GameSettings.CrosshairColorIndex == GameSettings.CrosshairColorNames.Length - 1)
        {
            var c = GameSettings.CrosshairCustom;
            float r = SettingSlider(x + 40f, y - 10f, column, "Red", c.r * 255f, 0f, 255f, "0");
            float g = SettingSlider(x + 40f, y + 40f, column, "Green", c.g * 255f, 0f, 255f, "0");
            float b = SettingSlider(x + 40f, y + 90f, column, "Blue", c.b * 255f, 0f, 255f, "0");
            var color = new Color(Mathf.Round(r) / 255f, Mathf.Round(g) / 255f, Mathf.Round(b) / 255f);
            if (color != c) GameSettings.SetCrosshair(custom: color);
            y += 150f;
        }
        y += 10f;
        float length = SettingSlider(x + 40f, y, column, "Length", GameSettings.CrosshairLength, 0f, 30f, "0");
        float thickness = SettingSlider(x + 40f, y + 70f, column, "Thickness", GameSettings.CrosshairThickness, 1f, 8f, "0");
        float gap = SettingSlider(x + 40f, y + 140f, column, "Gap", GameSettings.CrosshairGap, -5f, 20f, "0");
        float alpha = SettingSlider(x + 40f, y + 210f, column, "Opacity", GameSettings.CrosshairAlpha * 100f, 20f, 100f, "0") / 100f;
        if (!Mathf.Approximately(Mathf.Round(length), GameSettings.CrosshairLength)) GameSettings.SetCrosshair(length: Mathf.Round(length));
        if (!Mathf.Approximately(Mathf.Round(thickness), GameSettings.CrosshairThickness)) GameSettings.SetCrosshair(thickness: Mathf.Round(thickness));
        if (!Mathf.Approximately(Mathf.Round(gap), GameSettings.CrosshairGap)) GameSettings.SetCrosshair(gap: Mathf.Round(gap));
        if (Mathf.Abs(alpha - GameSettings.CrosshairAlpha) > 0.004f) GameSettings.SetCrosshair(alpha: Mathf.Round(alpha * 100f) / 100f);

        // Preview on a desert-coloured patch; a dynamic crosshair breathes as if shooting.
        var preview = new Rect(right + 40f, top + 110f, column, 230f);
        Fill(preview, new Color(0.72f, 0.62f, 0.45f));
        Fill(new Rect(preview.x, preview.y, preview.width, preview.height * 0.45f), new Color(0.45f, 0.6f, 0.8f));
        float breathing = GameSettings.CrosshairDynamic ? (Mathf.Sin(Time.unscaledTime * 2.5f) * 0.5f + 0.5f) * 14f : 0f;
        // Twice the size it has in the game, so the details show.
        var saved = GUI.matrix;
        GUI.matrix = saved * Matrix4x4.TRS(preview.center, Quaternion.identity, Vector3.one)
                           * Matrix4x4.Scale(new Vector3(2f, 2f, 1f)) * Matrix4x4.TRS(-preview.center, Quaternion.identity, Vector3.one);
        DrawCrosshairShape(preview.center, GameSettings.CrosshairGap + breathing, false);
        GUI.matrix = saved;
        Label(new Rect(preview.x + 10f, preview.yMax - 30f, preview.width - 20f, 26f),
              GameSettings.CrosshairDynamic ? "Preview, 2x (opens up as if you were shooting)" : "Preview, 2x", 15, new Color(0f, 0f, 0f, 0.6f));

        y = preview.yMax + 20f;
        y = OptionRow(right, y, "Outline", new[] { "Off", "On" }, GameSettings.CrosshairOutline ? 1 : 0, i => GameSettings.SetCrosshair(outline: i == 1), column);
        y = OptionRow(right, y, "Center dot", new[] { "Off", "On" }, GameSettings.CrosshairDot ? 1 : 0, i => GameSettings.SetCrosshair(dot: i == 1), column);
        y = OptionRow(right, y, "Shape", new[] { "Cross", "T" }, GameSettings.CrosshairT ? 1 : 0, i => GameSettings.SetCrosshair(tShape: i == 1), column);
        OptionRow(right, y, "Style (dynamic opens up with the spread)", new[] { "Static", "Dynamic" }, GameSettings.CrosshairDynamic ? 1 : 0,
                  i => GameSettings.SetCrosshair(dynamic: i == 1), column);

        if (Button(new Rect(x + w / 2f - 470f, top + height - 80f, 300f, 56f), "RESET")) GameSettings.ResetCrosshair();
        if (Button(new Rect(x + w / 2f - 150f, top + height - 80f, 300f, 56f), "BACK")) crosshairOpen = false;
    }

    float SettingSlider(float x, float y, float w, string label, float value, float min, float max, string format)
    {
        Label(new Rect(x, y, w, 30f), $"{label}   {value.ToString(format)}", 20, Color.white);
        return GUI.HorizontalSlider(new Rect(x, y + 34f, w, 24f), value, min, max);
    }

    // Shows whether the game hears the microphone, without a second computer: a level bar that moves when you
    // speak, the microphone's name, or what is wrong and how to fix it.
    float MicrophoneTest(float x, float y, float rowWidth)
    {
        var voice = VoiceChat.Instance;
        if (voice == null) return y;
        y -= 12f;
        if (Button(new Rect(x + 40f, y, 250f, 44f), voice.Testing ? "STOP TEST" : "TEST MICROPHONE", voice.Testing, true, 18))
            voice.Testing = !voice.Testing;
        LevelBar(new Rect(x + 310f, y + 15f, rowWidth - 270f, 14f), voice.Testing && voice.State == VoiceChat.MicState.On ? voice.Level : 0f);
        string status;
        bool problem = voice.Testing && voice.Problem != null;
        if (!voice.Testing) status = "Check that the game hears you: press the button and speak.";
        else if (problem) status = voice.Problem;
        else if (voice.State != VoiceChat.MicState.On) status = "Starting the microphone...";
        else status = voice.DeviceName + ": speak, the bar should move.";
        WrapLabel(new Rect(x + 40f, y + 48f, rowWidth, 44f), status, 15, problem ? Danger : Dim);
        return y + 104f;
    }

    // FPS, then how many milliseconds the CPU and the graphics chip (GPU) spend on a frame: when one of them is
    // close to 1000 / FPS, that one is what holds the frame rate back. Admins who joined a game (an online room or a
    // LAN game) also see the ping to it, and which room it is.
    bool FpsShowsPing => gm.Net.IsClient && gm.Net.PingMs >= 0f && Cheats.IsAdmin(gm);

    void DrawFps(float x, float y)
    {
        if (!GameSettings.ShowFps) return;
        float fps = PerfStats.Fps;
        var net = gm.Net;
        bool ping = FpsShowsPing;
        Panel(new Rect(x, y, 420f, ping ? 104f : 74f));
        Label(new Rect(x + 10f, y + 2f, 110f, 30f), $"{Mathf.RoundToInt(fps)} FPS", 22,
              fps >= (GameSettings.FrameLimit > 0 ? GameSettings.FrameLimit : 60) * 0.9f ? MoneyGreen : fps >= 30f ? Gold : Danger);
        string gpu = PerfStats.GpuMs > 0f ? $"{PerfStats.GpuMs:0.0} ms" : "n/a";
        Label(new Rect(x + 120f, y + 2f, 300f, 30f), $"CPU {PerfStats.CpuMs:0.0} ms    GPU {gpu}", 18, Color.white);
        Label(new Rect(x + 10f, y + 36f, 405f, 30f), PerfStats.Device, 15, Dim);
        if (!ping) return;
        Label(new Rect(x + 10f, y + 66f, 160f, 30f), $"ping {net.PingMs:0} ms", 20,
              net.PingMs < 80f ? MoneyGreen : net.PingMs < 150f ? Gold : Danger);
        string room = net.OnlineClient ? net.RoomSlot ?? net.HostName : net.HostName;
        if (net.OnlineClient && Online.Room != null && !string.IsNullOrEmpty(Online.Room.name)) room += "  ·  " + Online.Room.name;
        Label(new Rect(x + 170f, y + 66f, 245f, 30f), room, 15, Dim);
    }

    void DrawPauseMenu()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.55f));
        float w = 440f, x = (width - w) / 2f, y = 260f;
        Panel(new Rect(x, y, w, 520f));
        bool online = gm.Net.Role != NetSession.Mode.Off;
        DrawMuteList(x + w + 20f, y);
        Label(new Rect(x, y + 15f, w, 60f), online ? "MENU" : "PAUSED", 44, Gold, TextAnchor.MiddleCenter);
        if (online) Label(new Rect(x, y + 62f, w, 24f), gm.Net.OnlineClient ? "The online game keeps running" : "The LAN game keeps running", 16, Dim, TextAnchor.MiddleCenter);
        y += 90f;
        if (Button(new Rect(x + 40f, y, w - 80f, 56f), "RESUME")) gm.SetPaused(false);
        y += 70f;
        if (gm.IsClient)
        {
            if (Button(new Rect(x + 40f, y, w - 80f, 56f), gm.Net.OnlineClient ? "LEAVE ROOM" : "LEAVE GAME")) LeaveGame();
            y += 70f;
        }
        else if (gm.Tutorial == null)
        {
            if (Button(new Rect(x + 40f, y, w - 80f, 56f), "RESTART MATCH")) gm.StartMatch();
            y += 70f;
        }
        if (gm.Tutorial != null)
        {
            if (Button(new Rect(x + 40f, y, w - 80f, 56f), "SKIP TUTORIAL")) gm.EndTutorial();
        }
        else if (Button(new Rect(x + 40f, y, w - 80f, 56f), online && !gm.IsClient ? "END LAN GAME" : "MAIN MENU")) LeaveGame();
        y += 70f;
        if (Button(new Rect(x + 40f, y, w - 80f, 56f), "SETTINGS")) settingsOpen = true;
        y += 70f;
        // iPhones and iPads close apps from the app switcher, not from inside the app.
        if (Application.platform != RuntimePlatform.IPhonePlayer && !WebLink.Available && Button(new Rect(x + 40f, y, w - 80f, 56f), "QUIT GAME")) gm.QuitGame();
        y += 70f;
        // The console without a keyboard's ` key (phones), last, inside the panel: for everyone but in the tutorial, since
        // "/freecam" is everyone's (and a player flying must always be able to come back); "/cheats on" still asks for an admin.
        if (gm.Tutorial == null && Button(new Rect(x + 40f, y, w - 80f, 56f), "CONSOLE"))
        {
            gm.SetPaused(false);
            gm.ConsoleOpen = true;
        }
    }

    void DrawMatchOver()
    {
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.4f));
        bool terroristsWon = gm.TerroristWins > gm.SwatWins;
        Label(new Rect(0f, 50f, width, 80f), HideAndSeek ? (terroristsWon ? "THE HIDERS WIN THE MATCH" : "THE SEEKERS WIN THE MATCH")
                                             : terroristsWon ? "TERRORISTS WIN THE MATCH" : "SWAT WIN THE MATCH", 60,
              terroristsWon ? TerroristColor : SwatColor, TextAnchor.MiddleCenter);
        Label(new Rect(0f, 120f, width, 40f), $"{gm.TerroristWins} : {gm.SwatWins}", 36, Color.white, TextAnchor.MiddleCenter);
        DrawScoreboard(180f);
        float center = width / 2f;
        if (gm.IsClient)
        {
            bool room = gm.Net.OnlineClient;
            Label(new Rect(0f, RefHeight - 190f, width, 40f), room ? "Back to the room in a few seconds..." : "Waiting for the host to play again...",
                  22, Dim, TextAnchor.MiddleCenter);
            if (Button(new Rect(center - 120f, RefHeight - 130f, 240f, 60f), room ? "LEAVE ROOM" : "LEAVE GAME")) LeaveGame();
            return;
        }
        if (Button(new Rect(center - 260f, RefHeight - 130f, 240f, 60f), "PLAY AGAIN")) gm.StartMatch();
        if (Button(new Rect(center + 20f, RefHeight - 130f, 240f, 60f), "MAIN MENU")) gm.ReturnToMenu();
    }

    void DrawBuyMenu()
    {
        var me = gm.Player.Self;
        bool canBuy = gm.CanBuy(me), canSell = gm.CanSell(me);
        bool grenades = gm.GrenadesInShop;
        float w = 940f, h = grenades ? 806f : 690f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Fill(new Rect(x, y, w, h), new Color(0f, 0f, 0f, 0.85f));
        Label(new Rect(x + 30f, y + 15f, 400f, 50f), "BUY MENU", 36, Gold);
        Label(new Rect(x + w - 330f, y + 15f, 300f, 50f), $"$ {me.Money}", 36, MoneyGreen, TextAnchor.MiddleRight);
        string buyTime = gm.ShopsAnywhere(me) ? "Shop anywhere (cheats)" : canBuy ? $"{Mathf.Max(0f, gm.BuyTimeLeft):0}s of buy time left" : "Buy time is over";
        if (gm.Mode == GameMode.Deathmatch)
            Label(new Rect(x + 30f, y + 62f, w - 60f, 28f), $"The shop is open everywhere  ·  {(GameInput.Touch ? "CLOSE" : "B / Esc")} to close  ·  you keep your guns when you die", 18, Dim);
        else
            Label(new Rect(x + 30f, y + 62f, w - 60f, 28f), $"{buyTime}  ·  {Mathf.Max(0f, gm.SellTimeLeft):0}s to sell  ·  {(GameInput.Touch ? "CLOSE" : "B / Esc")} to close  ·  weapons carry over if you survive", 18, Dim);

        string[] titles = { "PISTOLS", "SMG / SHOTGUN", "RIFLES & HEAVY", "EQUIPMENT" };
        WeaponData[][] columns =
        {
            new[] { WeaponData.Glock, WeaponData.Usp, WeaponData.TecDc9, WeaponData.M1911, WeaponData.Deagle },
            new[] { WeaponData.Uzi, WeaponData.Mp5, WeaponData.Shotgun },
            new[] { WeaponData.Ak47, WeaponData.M4a1, WeaponData.Svd, WeaponData.Awp, WeaponData.Rpg },
        };
        float columnWidth = (w - 60f - 3 * 20f) / 4f;
        for (int c = 0; c < titles.Length; c++)
        {
            float cx = x + 30f + c * (columnWidth + 20f), cy = y + 110f;
            Label(new Rect(cx, cy, columnWidth, 30f), titles[c], 20, Dim);
            cy += 40f;
            if (c < columns.Length)
            {
                foreach (var weapon in columns[c])
                {
                    if (!weapon.AvailableTo(me.Team)) continue;
                    bool owned = me.Get(weapon.Slot)?.Data == weapon;
                    string text = $"{weapon.Name}\n{(owned ? "OWNED" : "$" + weapon.Price)}";
                    if (Button(new Rect(cx, cy, columnWidth, 80f), text, false, canBuy && !owned && me.Money >= weapon.Price))
                        gm.BuyWeapon(weapon);
                    cy += 92f;
                }
            }
            else
            {
                bool hasVest = me.Armor >= 100;
                if (Button(new Rect(cx, cy, columnWidth, 80f), $"Kevlar Vest\n{(hasVest ? "OWNED" : "$" + WeaponData.KevlarPrice)}",
                           false, canBuy && !hasVest && me.Money >= WeaponData.KevlarPrice))
                    gm.BuyArmor(false);
                cy += 92f;
                bool full = hasVest && me.Helmet;
                int helmetPrice = hasVest ? WeaponData.KevlarHelmetPrice - WeaponData.KevlarPrice : WeaponData.KevlarHelmetPrice;
                if (Button(new Rect(cx, cy, columnWidth, 80f), $"Kevlar + Helmet\n{(full ? "OWNED" : "$" + helmetPrice)}",
                           false, canBuy && !full && me.Money >= helmetPrice))
                    gm.BuyArmor(true);
                cy += 92f;
                if (me.Team == Team.Swat
                    && Button(new Rect(cx, cy, columnWidth, 80f), $"Defuse Kit\n{(me.HasDefuseKit ? "OWNED" : "$" + WeaponData.DefuseKitPrice)}",
                              false, canBuy && !me.HasDefuseKit && me.Money >= WeaponData.DefuseKitPrice))
                    gm.BuyDefuseKit();
            }
        }

        if (grenades) DrawBuyGrenades(me, canBuy, x + 30f, y + h - 246f, w - 60f);

        // Selling your own guns back (never the knife or grenades).
        float sy = y + h - 130f;
        Fill(new Rect(x + 30f, sy - 12f, w - 60f, 1f), new Color(1f, 1f, 1f, 0.15f));
        Label(new Rect(x + 30f, sy, 400f, 30f), "SELL YOUR WEAPONS", 20, Dim);
        Label(new Rect(x + w - 530f, sy, 500f, 30f), "full price in the round you bought it, half after that", 16, Dim, TextAnchor.MiddleRight);
        float sellWidth = (w - 60f - 20f) / 2f;
        var slots = new[] { WeaponSlot.Primary, WeaponSlot.Secondary };
        for (int i = 0; i < slots.Length; i++)
        {
            var weapon = me.Get(slots[i]);
            string text = weapon != null ? $"Sell {weapon.Data.Name}   +${weapon.SellPrice}"
                        : slots[i] == WeaponSlot.Primary ? "No main weapon" : "No pistol";
            if (Button(new Rect(x + 30f + i * (sellWidth + 20f), sy + 38f, sellWidth, 64f), text, false, canSell && weapon != null))
                gm.SellWeapon(slots[i]);
        }
    }

    // The shop's row of grenades: up to four, one of a kind but two flashbangs.
    void DrawBuyGrenades(Combatant me, bool canBuy, float x, float y, float w)
    {
        Fill(new Rect(x, y - 12f, w, 1f), new Color(1f, 1f, 1f, 0.15f));
        Label(new Rect(x, y, 300f, 30f), "GRENADES", 20, Dim);
        if (!gm.GrenadesOn)
        {
            string older = gm.IsClient ? null : gm.Net.OlderPlayer;
            Label(new Rect(x, y + 34f, w, 64f), older != null ? $"Not in this round: {older} plays an older version of the game, which does not know grenades."
                                                              : "Not in this round: someone plays an older version of the game, which does not know grenades.", 18, Dim);
            return;
        }
        string help = GameInput.Touch ? "up to 4  ·  hold FIRE and let go to throw" : "up to 4  ·  key 4 takes one out  ·  hold and let go to throw: left click far, right click near";
        Label(new Rect(x + 210f, y, w - 210f, 30f), help, 16, Dim, TextAnchor.MiddleRight);
        const float Gap = 14f, Left = 50f;   // between two of them; the picture's part of one
        var kinds = WeaponData.GrenadesShown;
        float cell = (w - (kinds.Length - 1) * Gap) / kinds.Length, wide = cell - Left - 6f;
        // Short names, all in one size ("GRENADES" is written above them).
        string Named(WeaponData grenade) => Loc.T(grenade == WeaponData.Smoke ? "Smoke" : grenade == WeaponData.Flash ? "Flash" : grenade.Name);
        int size = 18;
        foreach (var grenade in kinds) size = Mathf.Min(size, FitSize(Named(grenade), 18, wide));
        for (int i = 0; i < kinds.Length; i++)
        {
            var grenade = kinds[i];
            int count = me.GrenadeCount(grenade.Grenade);
            bool inPlay = gm.InPlay(grenade), all = count >= grenade.MagSize, room = me.HasRoomFor(grenade);
            var rect = new Rect(x + i * (cell + Gap), y + 36f, cell, 64f);
            bool can = canBuy && inPlay && room && me.Money >= grenade.Price;
            // The plain one needs 1.22.12 from everyone (and from the host).
            string price = !inPlay ? Edition.Named(Loc.T("needs 1.22.12")) : all ? Loc.T("OWNED") : !room ? Loc.T("4 at most") : "$" + grenade.Price + (count > 0 ? $"  ({count})" : "");
            if (Button(rect, "", false, can)) gm.BuyWeapon(grenade);
            var color = can ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            Icons.Draw(new Rect(rect.x + 8f, rect.y + 14f, 36f, 36f), grenade.Id, color);
            Text(new Rect(rect.x + Left, rect.y + 7f, wide, 26f), Named(grenade), size, color, TextAnchor.MiddleLeft);
            Text(new Rect(rect.x + Left, rect.y + 32f, wide, 26f), price, FitSize(price, 18, wide), all ? Dim : can ? MoneyGreen : color, TextAnchor.MiddleLeft);
        }
    }

    void DrawScoreboard(float top)
    {
        int all = gm.Combatants.Count;
        if (all <= 2 * GameManager.MaxPerTeam)
        {
            float w = 900f, x = (width - w) / 2f;
            Fill(new Rect(x, top, w, 2 * 70f + all * 34f + 10f), new Color(0f, 0f, 0f, 0.8f));
            top = DrawTeamScores(x, top, w, Team.Terrorists, 34f, all) + 20f;
            DrawTeamScores(x, top, w, Team.Swat, 34f, all);
            return;
        }
        // More of them (an admin's match): the teams side by side, in lower rows, and only the best of a team too big even so.
        float half = Mathf.Min(900f, (width - 50f) / 2f), left = width / 2f - half - 5f, room = RefHeight - 200f - top;
        int most = Mathf.Max(gm.Combatants.FindAll(c => c.Team == Team.Terrorists).Count, gm.Combatants.FindAll(c => c.Team == Team.Swat).Count);
        float row = Mathf.Clamp((room - 60f) / most, 22f, 34f);
        int fit = Mathf.FloorToInt((room - 60f) / row);
        foreach (var team in new[] { Team.Terrorists, Team.Swat })
        {
            float x = team == Team.Terrorists ? left : left + half + 10f;
            Fill(new Rect(x, top, half, 60f + Mathf.Min(most, fit) * row), new Color(0f, 0f, 0f, 0.8f));
            DrawTeamScores(x, top, half, team, row, fit);
        }
    }

    // A team's part of the scoreboard, at most `fit` rows; where it ends.
    float DrawTeamScores(float x, float y, float w, Team team, float rowHeight, int fit)
    {
        var me = gm.Player != null ? gm.Player.Self : null;
        bool hide = HideAndSeek;   // everyone's own points are in their money
        var members = gm.Combatants.FindAll(c => c.Team == team);
        if (hide) members.Sort((a, b) => a.Money != b.Money ? b.Money.CompareTo(a.Money) : b.Kills.CompareTo(a.Kills));
        else members.Sort((a, b) => a.Kills != b.Kills ? b.Kills.CompareTo(a.Kills) : a.Deaths.CompareTo(b.Deaths));
        int wins = team == Team.Terrorists ? gm.TerroristWins : gm.SwatWins;
        Label(new Rect(x + 20f, y + 10f, w - 420f, 36f), $"{Loc.T(SideTitle(team))}   {wins}", 28, TeamColor(team));
        Label(new Rect(x + w - 380f, y + 14f, 120f, 30f), hide ? "Found" : "Kills", 18, Dim, TextAnchor.MiddleCenter);
        Label(new Rect(x + w - 280f, y + 14f, 120f, 30f), hide ? "Was found" : "Deaths", 18, Dim, TextAnchor.MiddleCenter);
        Label(new Rect(x + w - 160f, y + 14f, 140f, 30f), hide ? "Points" : "Money", 18, Dim, TextAnchor.MiddleCenter);
        y += 50f;
        int more = 0;
        if (members.Count > fit)   // the last row says how many are left out; the player is always there
        {
            int mine = members.FindIndex(c => c.IsPlayer);
            if (mine >= fit - 1) members[fit - 2] = members[mine];
            more = members.Count - (fit - 1);
            members.RemoveRange(fit - 1, more);
        }
        int size = Mathf.RoundToInt(rowHeight * 0.65f);
        foreach (var c in members)
        {
            if (c.IsPlayer) Fill(new Rect(x + 10f, y, w - 20f, rowHeight), new Color(1f, 1f, 1f, 0.1f));
            Color color = c.IsAlive ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            Label(new Rect(x + 20f, y, w - 420f, rowHeight), c.DisplayName + (c.IsAlive ? "" : hide ? "   (found)" : "   (dead)"), size, color);
            // People with an online account: how long they have played Low Strike.
            int played = c.IsHuman && Accounts.IsOnline && w > 800f ? Online.PlayedSeconds(c.IsPlayer ? Accounts.Current : c.DisplayName) : -1;
            if (played >= 0) Label(new Rect(x + 20f, y, w - 400f, rowHeight), PlayedText(played), Mathf.Min(17, size), Dim, TextAnchor.MiddleRight);
            Label(new Rect(x + w - 360f, y, 80f, rowHeight), c.Kills.ToString(), size, color, TextAnchor.MiddleCenter);
            Label(new Rect(x + w - 260f, y, 80f, rowHeight), c.Deaths.ToString(), size, color, TextAnchor.MiddleCenter);
            bool showMoney = hide || me == null || me.Team == team;
            if (showMoney) Label(new Rect(x + w - 160f, y, 140f, rowHeight), (hide ? "" : "$") + c.Money, size, MoneyGreen, TextAnchor.MiddleCenter);
            y += rowHeight;
        }
        if (more > 0) Label(new Rect(x + 20f, y, w - 40f, rowHeight), $"and {more} more", size, Dim);
        return y;
    }

    /// <summary>A list of names in rows `row` high: more than `rows` of them stand in columns side by side, in lower rows.
    /// `dot` is the colour of a small square before a name, or nothing. Where the list ends.</summary>
    float DrawNames(float x, float y, float w, float row, int rows, List<(string Text, Color Color, Color? Dot)> names)
    {
        if (names.Count > rows)
        {
            float full = row * rows;
            row = Mathf.Min(row, 30f);
            rows = Mathf.FloorToInt(full / row);
        }
        int columns = Mathf.Max(1, (names.Count + rows - 1) / rows);
        float each = w / columns;
        for (int i = 0; i < names.Count; i++)
        {
            var place = new Rect(x + i / rows * each, y + i % rows * row, each - 12f, row);
            if (names[i].Dot is Color dot)
            {
                Fill(new Rect(place.x, place.center.y - 5f, 10f, 10f), dot);
                place.xMin += 20f;
            }
            string text = Loc.T(names[i].Text);
            Text(place, text, FitSize(text, 20, place.width), names[i].Color, TextAnchor.MiddleLeft);
        }
        return y + Mathf.Min(names.Count, rows) * row;
    }

    // ----------------------------------------------------------------- HUD

    void DrawHud()
    {
        if (gm.Player != null && gm.SeekerWaits(gm.Player.Self))
        {
            DrawSeekerWaits();
            DrawTopBar();
            DrawVoice();
            return;
        }
        DrawBlindness();
        DrawRadar();
        DrawTopBar();
        DrawStillToCome();
        DrawKillFeed();
        DrawVoice();

        var player = gm.Player;
        if (FreeCam.On)   // flying: no crosshair, and how to come back
            Label(new Rect(0f, 116f, width, 32f), "FREECAM: type /freecam in the console to go back", 20, Gold, TextAnchor.MiddleCenter);
        if (player != null && player.Self.IsAlive)
        {
            if (player.IsScoped) DrawScope(player.Self.Current?.Data == WeaponData.Svd);
            else if (!FreeCam.On) DrawCrosshair(player);
            DrawHitMarker();
            DrawVitals(player.Self);
            DrawAmmo(player.Self);
            DrawGrenades(player.Self);
            DrawMoney(player.Self);
            DrawBombHints(player.Self);
            DrawModeHints(player.Self);
            DrawDamageFlash();
        }
        else if (gm.Spectated != null)
        {
            var s = gm.Spectated;
            string weapon = s.Current != null ? s.Current.Data.Name : "";
            Label(new Rect(0f, RefHeight - 120f, width, 40f), $"Spectating {s.DisplayName}   ({s.Health} HP, {weapon})", 26, TeamColor(s.Team), TextAnchor.MiddleCenter);
            Label(new Rect(0f, RefHeight - 82f, width, 30f), GameInput.Touch ? "Tap < or > to switch player" : "Left / right click to switch player", 18, Dim, TextAnchor.MiddleCenter);
        }

        DrawModeWait();
        if (gm.State == MatchState.Freeze)
        {
            Label(new Rect(0f, 300f, width, 60f), $"ROUND {gm.Round}   -   GET READY  {Mathf.CeilToInt(gm.StateEndsAt - Time.time)}", 40, Color.white, TextAnchor.MiddleCenter);
            if (!string.IsNullOrEmpty(gm.PlayerAmmoResupply))
                Label(new Rect(0f, 360f, width, 36f), $"Free ammo:  {gm.PlayerAmmoResupply}", 24, Gold, TextAnchor.MiddleCenter);
        }
        if (gm.State == MatchState.RoundEnd && gm.Banner != null)
            DrawBanner(gm.Banner, gm.LastWinner.HasValue ? TeamColor(gm.LastWinner.Value) : Color.white);
        else if (gm.Message != null && Time.time < gm.MessageUntil)
            Label(new Rect(0f, 220f, width, 60f), gm.Message, 42, Danger, TextAnchor.MiddleCenter);
    }

    // Under the rest of the display: grey inside smoke, white after a flashbang.
    void DrawBlindness()
    {
        float smoke = gm.Grenades.ViewInSmoke;   // at 1 nothing shows through: the map is not even drawn (Grenades.BeforeDrawing)
        if (smoke > 0f) Fill(new Rect(0f, 0f, width, RefHeight), new Color(0.72f, 0.73f, 0.75f, Mathf.SmoothStep(0f, 1f, smoke)));
        float blind = gm.Player != null && gm.Player.Self.IsAlive && !FreeCam.On ? gm.Grenades.Blind : 0f;
        if (blind > 0f) Fill(new Rect(0f, 0f, width, RefHeight), new Color(1f, 1f, 1f, blind));
    }

    // Voice chat, under the radar. In a LAN match it always shows the microphone: "Hold V to talk", "You" with the
    // level while V is held, "Open mic" with the level, or what is wrong with the microphone. Then everyone who can
    // be heard right now. Outside LAN games it shows "You" only while V is held (to check the microphone).
    void DrawVoice()
    {
        var voice = VoiceChat.Instance;
        if (voice == null || !GameSettings.VoiceChat || (!voice.InMatch && !voice.Holding)) return;
        float y = GameSettings.ShowFps ? (FpsShowsPing ? 382f : 352f) : 272f;
        bool openMic = voice.InMatch && GameSettings.Voice == VoiceMode.OpenMic;
        bool micWanted = voice.Holding || openMic;
        if (micWanted && voice.Problem != null)
        {
            Panel(new Rect(20f, y, 600f, 62f));
            WrapLabel(new Rect(30f, y + 4f, 580f, 56f), voice.Problem, 16, Danger);
            y += 66f;
        }
        else if (micWanted && voice.State != VoiceChat.MicState.On)
        {
            VoiceRow(y, "Starting the microphone...", Dim);
            y += 34f;
        }
        else if (voice.Holding || voice.Talking)
        {
            VoiceRow(y, "You", MoneyGreen, voice.Level);
            if (!voice.InSession)
                Label(new Rect(272f, y, 420f, 30f), Edition.Demo ? "Voice chat works in LAN games" : "Voice chat works in LAN and online games", 16, Dim);
            y += 34f;
        }
        else if (openMic)
        {
            VoiceRow(y, "Open mic", Dim, voice.Level);
            y += 34f;
        }
        else
        {
            VoiceRow(y, $"Hold {GameInput.TalkName} to talk", Dim);
            y += 34f;
        }
        foreach (string name in voice.Speaking())
        {
            VoiceRow(y, name, SpeakerColor(name));
            y += 34f;
        }
    }

    /// <summary>
    /// Voice chat in a lobby (an online room, or a LAN game before its match), as in the match: who is talking, and
    /// how to talk (hold V; on a phone, a button to hold). One line, centred in <paramref name="w"/>.
    /// </summary>
    void DrawLobbyVoice(float x, float y, float w)
    {
        var voice = VoiceChat.Instance;
        if (voice == null || !voice.InLobby) return;
        if (!GameSettings.VoiceChat)
        {
            Label(new Rect(x, y, w, 36f), "Voice chat is off (Settings)", 17, Dim, TextAnchor.MiddleCenter);
            return;
        }
        float left = x;
        if (GameInput.Touch)
        {
            var rect = new Rect(x, y, 260f, 46f);
            bool held = voice.Holding;
            Fill(rect, held ? new Color(0.85f, 0.55f, 0.15f, 0.95f) : new Color(0.18f, 0.18f, 0.18f, 0.9f));
            Label(rect, "HOLD TO TALK", 19, Color.white, TextAnchor.MiddleCenter);
            if (GUI.RepeatButton(rect, GUIContent.none, GUIStyle.none)) voice.LobbyButtonUntil = Time.unscaledTime + 0.2f;
            left += 276f;
        }
        var names = new List<string>();
        if (voice.Talking) names.Add(Loc.T("You"));
        names.AddRange(voice.Speaking());
        bool openMic = GameSettings.Voice == VoiceMode.OpenMic;
        string text;
        Color color = Dim;
        if ((voice.Holding || openMic) && voice.Problem != null)
        {
            text = voice.Problem;
            color = Danger;
        }
        else if ((voice.Holding || openMic) && voice.State != VoiceChat.MicState.On) text = "Starting the microphone...";
        else if (names.Count > 0)
        {
            text = Loc.T("Talking now: {0}").Replace("{0}", string.Join(", ", names));
            color = MoneyGreen;
        }
        else text = openMic ? "Open mic: the others hear you when you speak" : $"Hold {GameInput.TalkName} to talk to the room";
        float width = GameInput.Touch ? w - (left - x) : w;
        Label(new Rect(left, y, width, 46f), text, 18, color, GameInput.Touch ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
        if (voice.Talking && !GameInput.Touch) LevelBar(new Rect(x + w / 2f - 60f, y + 40f, 120f, 6f), voice.Level);
    }

    void VoiceRow(float y, string name, Color color, float level = -1f)
    {
        Panel(new Rect(20f, y, 240f, 30f));
        Fill(new Rect(30f, y + 9f, 12f, 12f), color);   // a small "talking" light
        Label(new Rect(52f, y, 205f, 30f), name, 18, color);
        if (level >= 0f) LevelBar(new Rect(150f, y + 11f, 100f, 8f), level);
    }

    // How loud the microphone is (square root, so quiet speech still shows).
    void LevelBar(Rect rect, float level)
    {
        Fill(rect, new Color(0f, 0f, 0f, 0.5f));
        Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Sqrt(Mathf.Clamp01(level)), rect.height), MoneyGreen);
    }

    Color SpeakerColor(string name)
    {
        foreach (var c in gm.Combatants)
            if (c.DisplayName == name) return TeamColor(c.Team);
        return Color.white;
    }

    void DrawBombHints(Combatant me)
    {
        var bomb = gm.Bomb;
        if (bomb.User == me && bomb.UseProgress > 0f)
        {
            bool planting = bomb.State == BombState.Carried;
            float w = 420f, x = (width - w) / 2f, y = RefHeight * 0.62f;
            Label(new Rect(0f, y - 38f, width, 32f), planting ? "PLANTING THE BOMB..." : "DEFUSING THE BOMB...", 24, Gold, TextAnchor.MiddleCenter);
            Fill(new Rect(x, y, w, 14f), new Color(0f, 0f, 0f, 0.6f));
            Fill(new Rect(x, y, w * Mathf.Clamp01(bomb.UseProgress), 14f), planting ? TerroristColor : SwatColor);
            return;
        }
        if (gm.State != MatchState.Live) return;

        string hint = null;
        Color color = Color.white;
        if (bomb.State == BombState.Carried && bomb.Carrier == me)
        {
            string site = gm.Map.SiteAt(me.transform.position);
            string sites = gm.Map.OneSite ? "the bombsite in the middle" : gm.Map.ClosedSite == null ? "site A or B"
                         : gm.Map.ClosedSite == "A" ? "site B (A is closed)" : "site A (B is closed)";
            hint = site != null ? $"Hold {GameInput.UseName} to plant the bomb on {site}" : $"You have the bomb: plant it on {sites}   (knife in hand + {GameInput.DropName}: drop it)";
            color = TerroristColor;
        }
        else if (bomb.State == BombState.Planted && me.Team == Team.Swat
                 && Vector3.Distance(me.transform.position, bomb.Position) < BombManager.DefuseRadius)
        {
            hint = me.HasDefuseKit ? $"Hold {GameInput.UseName} to defuse (5 s with your kit)" : $"Hold {GameInput.UseName} to defuse (10 s; a defuse kit makes it 5 s)";
            color = SwatColor;
        }
        if (hint == null && gm.Drops.Nearest(me, WeaponDrops.SwapRadius) is WeaponDrops.Dropped gun && me.Get(gun.Data.Slot) != null)
            hint = $"{(GameInput.Touch ? "Tap" : "Press")} {GameInput.UseName} to take the {gun.Data.Name}";
        if (hint != null) Label(new Rect(0f, RefHeight - 180f, width, 30f), hint, 20, color, TextAnchor.MiddleCenter);
    }

    void DrawTopBar()
    {
        float w = 460f, x = (width - w) / 2f;   // on a phone two buttons stand right beside it
        Panel(new Rect(x, 10f, w, 76f));
        bool hide = HideAndSeek;
        int size = hide ? 21 : gm.Mode == GameMode.Deathmatch ? 28 : 34;   // Deathmatch: up to three digits a side
        Label(new Rect(x + 15f, 14f, 150f, 44f), hide ? $"HIDERS  {gm.TerroristWins}" : $"T  {gm.TerroristWins}", size, TerroristColor);
        Label(new Rect(x + w - 165f, 14f, 150f, 44f), hide ? $"{gm.SwatWins}  SEEKERS" : $"{gm.SwatWins}  SWAT", size, SwatColor, TextAnchor.MiddleRight);

        float remaining = gm.State == MatchState.Live ? Mathf.Max(0f, gm.StateEndsAt - Time.time)
                        : gm.State == MatchState.Freeze ? GameManager.RoundTime : 0f;
        Color timerColor = gm.State == MatchState.Live && gm.Hiding ? Gold : gm.State == MatchState.Live && remaining < 15f ? Danger : Color.white;
        string clock = $"{(int)remaining / 60}:{(int)remaining % 60:00}";
        if (gm.Bomb.State == BombState.Planted && gm.State == MatchState.Live)
        {
            // The round clock stops once the bomb is planted; show the bomb's instead.
            float fuse = gm.Bomb.TimeLeft;
            clock = $"C4  {(int)fuse / 60}:{(int)fuse % 60:00}";
            timerColor = Time.time % 1f < 0.5f ? Danger : Color.white;
        }
        Label(new Rect(x, 12f, w, 48f), clock, 38, timerColor, TextAnchor.MiddleCenter);

        if (gm.Mode == GameMode.Deathmatch)
        {
            Label(new Rect(x, 54f, w, 26f), remaining <= 0f && gm.State == MatchState.Live ? "The next kill wins" : $"first to {gm.KillsToWin} kills", 16, Dim, TextAnchor.MiddleCenter);
            return;
        }
        if (hide)
        {
            Label(new Rect(x + 15f, 54f, 150f, 26f), $"{gm.AliveCount(Team.Terrorists)} hidden", 18, Dim);
            if (gm.Seekers.Count > 1) Label(new Rect(x + w - 165f, 54f, 150f, 26f), $"{gm.Seekers.Count} seek", 18, Dim, TextAnchor.MiddleRight);
            else if (gm.Seeker != null) Text(new Rect(x + w - 165f, 54f, 150f, 26f), gm.Seeker.DisplayName, FitSize(gm.Seeker.DisplayName, 18, 150f), SwatColor, TextAnchor.MiddleRight);
            Label(new Rect(x, 54f, w, 26f), gm.Hiding ? "TIME TO HIDE" : $"first to {gm.RoundsToWin} points", 16, gm.Hiding ? Gold : Dim, TextAnchor.MiddleCenter);
            return;
        }
        Label(new Rect(x + 15f, 54f, 200f, 26f), $"{gm.AliveCount(Team.Terrorists)} alive", 18, Dim);
        Label(new Rect(x + w - 215f, 54f, 200f, 26f), $"{gm.AliveCount(Team.Swat)} alive", 18, Dim, TextAnchor.MiddleRight);
        Label(new Rect(x, 54f, w, 26f), gm.Warmup ? "WARMUP" : $"Round {gm.Round}  ·  first to {gm.RoundsToWin}", 16,
              gm.Warmup ? Gold : Dim, TextAnchor.MiddleCenter);
    }

    // So many bots that they are not all made yet (an admin's match): how many are there.
    void DrawStillToCome()
    {
        if (gm.StillToCome == 0) return;
        int here = gm.Combatants.Count;
        Panel(new Rect((width - 460f) / 2f, 90f, 460f, 30f));
        Label(new Rect((width - 460f) / 2f, 90f, 460f, 30f), $"{here} of {here + (long)gm.StillToCome} players are there", 18, Gold, TextAnchor.MiddleCenter);
    }

    void DrawRadar()
    {
        var area = new Rect(20f, 20f, 240f, 240f);
        Fill(area, new Color(0f, 0f, 0f, 0.45f));
        GUI.DrawTexture(area, gm.Map.Radar);
        var me = gm.Player != null ? gm.Player.Self : null;
        var bomb = gm.Bomb;
        bool terroristView = me == null || me.Team == Team.Terrorists;
        if (gm.Crowded) DrawCrowdOnRadar(area, me);
        foreach (var c in gm.Combatants)
        {
            if (!c.IsAlive || (me != null && c.Team != me.Team) || HidesFrom(me, c)) continue;
            bool carrier = terroristView && bomb.State == BombState.Carried && bomb.Carrier == c;
            if (gm.Crowded && !c.IsPlayer && !carrier) continue;
            float size = c.IsPlayer || carrier ? 10f : 8f;
            Fill(RadarDot(area, c.transform.position, size), carrier ? Danger : c.IsPlayer ? Color.white : TeamColor(c.Team));
        }

        // The planted bomb is shown to everyone; a dropped one only to the Terrorists.
        bool showBomb = bomb.State == BombState.Planted || (bomb.State == BombState.Dropped && terroristView);
        if (showBomb && (bomb.State != BombState.Planted || Time.time % 0.6f < 0.4f))
        {
            Fill(RadarDot(area, bomb.Position, 12f), Color.black);
            Fill(RadarDot(area, bomb.Position, 9f), Danger);
        }
    }

    // The dots of a crowd (hundreds of them) go into a picture, made anew ten times a second: one by one they would take longer than
    // everything else on the screen.
    void DrawCrowdOnRadar(Rect area, Combatant me)
    {
        const int Side = 192, Dot = 6;
        if (crowdDots == null)
        {
            crowdDots = new Texture2D(Side, Side, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            crowdPixels = new Color32[Side * Side];
        }
        if (Time.unscaledTime >= crowdDotsUntil)
        {
            crowdDotsUntil = Time.unscaledTime + 0.1f;
            Array.Clear(crowdPixels, 0, crowdPixels.Length);
            foreach (var c in gm.Combatants)
            {
                if (!c.IsAlive || c.IsPlayer || (me != null && c.Team != me.Team) || HidesFrom(me, c)) continue;
                Vector2 p = gm.Map.ToRadar(c.transform.position);
                int left = Mathf.RoundToInt(p.x * Side) - Dot / 2, low = Mathf.RoundToInt(p.y * Side) - Dot / 2;
                Color32 color = TeamColor(c.Team);
                for (int y = Mathf.Max(low, 0); y < Mathf.Min(low + Dot, Side); y++)
                    for (int x = Mathf.Max(left, 0); x < Mathf.Min(left + Dot, Side); x++)
                        crowdPixels[y * Side + x] = color;
            }
            crowdDots.SetPixels32(crowdPixels);
            crowdDots.Apply(false);
        }
        GUI.DrawTexture(area, crowdDots);
    }

    Texture2D crowdDots;
    Color32[] crowdPixels;
    float crowdDotsUntil;

    Rect RadarDot(Rect area, Vector3 world, float size)
    {
        Vector2 p = gm.Map.ToRadar(world);
        return new Rect(area.x + p.x * area.width - size / 2f, area.y + (1f - p.y) * area.height - size / 2f, size, size);
    }

    void DrawKillFeed()
    {
        var style = Style(20, TextAnchor.MiddleLeft);
        float y = 20f;
        foreach (var k in gm.KillFeed)
        {
            string weapon = $"  [{Loc.T(k.Weapon)}{(k.Noscope ? " NOSCOPE" : "")}{(k.Wallbang ? " WALLBANG" : "")}{(k.Headshot ? " + HEADSHOT" : "")}]  ";
            float killerWidth = style.CalcSize(new GUIContent(k.Killer)).x;
            float weaponWidth = style.CalcSize(new GUIContent(weapon)).x;
            float victimWidth = style.CalcSize(new GUIContent(k.Victim)).x;
            float total = killerWidth + weaponWidth + victimWidth + 20f;
            float x = width - total - 20f;
            Fill(new Rect(x, y, total, 32f), new Color(0f, 0f, 0f, 0.5f));
            x += 10f;
            Label(new Rect(x, y, killerWidth + 4f, 32f), k.Killer, 20, TeamColor(k.KillerTeam));
            x += killerWidth;
            Label(new Rect(x, y, weaponWidth + 4f, 32f), weapon, 20, Color.white);
            x += weaponWidth;
            Label(new Rect(x, y, victimWidth + 4f, 32f), k.Victim, 20, TeamColor(k.VictimTeam));
            y += 36f;
        }
    }

    void DrawNameTags()
    {
        var cam = gm.MainCamera;
        var me = gm.Player != null ? gm.Player.Self : null;
        // In a crowd only the names of those near: as many of them as in an ordinary match, more or less.
        float far = gm.Crowded ? 70f * Mathf.Sqrt(4f * GameManager.MaxPerTeam / gm.Combatants.Count) : 70f;
        foreach (var c in gm.Combatants)
        {
            if (!c.IsAlive || c.IsPlayer || (me != null && c.Team != me.Team) || HidesFrom(me, c)) continue;
            // Viewport coordinates, because the camera may draw to a smaller texture than the screen (RenderScaler).
            Vector3 view = cam.WorldToViewportPoint(c.transform.position + Vector3.up * (Combatant.StandHeight * c.Size + 0.3f));
            if (view.z < 0.5f || view.z > far) continue;
            var rect = new Rect(view.x * width - 100f, (1f - view.y) * RefHeight - 14f, 200f, 28f);
            Label(rect, c.DisplayName, 16, TeamColor(c.Team), TextAnchor.MiddleCenter);
        }
    }

    void DrawCrosshair(PlayerController player)
    {
        if (player.Self.Current.Data.ZoomFov > 0f) return;   // sniper rifles (AWP, SVD): no crosshair, only the scope
        var center = new Vector2(width / 2f, RefHeight / 2f);
        if (player.Self.Current.Data.IsMelee)
        {
            DrawCrosshairShape(center, 0f, true);
            return;
        }
        // Dynamic: the gap matches the real spread cone at a 75 degree field of view (it closes up when the
        // first shot is dead on). Static: always the set gap.
        float spread = GameSettings.CrosshairDynamic
            ? Mathf.Tan(player.CurrentSpread * Mathf.Deg2Rad) * RefHeight / (2f * Mathf.Tan(37.5f * Mathf.Deg2Rad))
            : 0f;
        DrawCrosshairShape(center, GameSettings.CrosshairGap + spread, false);
    }

    /// <summary>The crosshair from the settings: four lines (three for the T shape) <paramref name="gap"/> away
    /// from the centre, an optional dot and a one-pixel black outline; just the dot for the knife.</summary>
    static void DrawCrosshairShape(Vector2 center, float gap, bool dotOnly)
    {
        var color = GameSettings.CrosshairColor;
        float length = GameSettings.CrosshairLength, thick = GameSettings.CrosshairThickness;
        var rects = new List<Rect>();
        if (!dotOnly && length > 0f)
        {
            rects.Add(new Rect(center.x - gap - length, center.y - thick / 2f, length, thick));
            rects.Add(new Rect(center.x + gap, center.y - thick / 2f, length, thick));
            if (!GameSettings.CrosshairT) rects.Add(new Rect(center.x - thick / 2f, center.y - gap - length, thick, length));
            rects.Add(new Rect(center.x - thick / 2f, center.y + gap, thick, length));
        }
        if (dotOnly || GameSettings.CrosshairDot)
        {
            float dot = Mathf.Max(thick, dotOnly ? 4f : 2f);
            rects.Add(new Rect(center.x - dot / 2f, center.y - dot / 2f, dot, dot));
        }
        if (GameSettings.CrosshairOutline)
            foreach (var r in rects)
                Fill(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0f, 0f, 0f, color.a));
        foreach (var r in rects) Fill(r, color);
    }

    void DrawScope(bool svd)
    {
        float side = RefHeight, x = (width - side) / 2f;
        GUI.DrawTexture(new Rect(x, 0f, side, side), svd ? svdScopeMask : scopeMask);
        Fill(new Rect(0f, 0f, x + 1f, RefHeight), Color.black);
        Fill(new Rect(x + side - 1f, 0f, x + 1f, RefHeight), Color.black);
        if (!svd)
        {
            Fill(new Rect(x, RefHeight / 2f - 0.75f, side, 1.5f), Color.black);
            Fill(new Rect(width / 2f - 0.75f, 0f, 1.5f, RefHeight), Color.black);
            return;
        }
        // The SVD's: a thick black ring and thin lines from it towards the middle, with a small gap at the centre.
        float cx = width / 2f, cy = RefHeight / 2f, gap = side * 0.022f, reach = side * 0.46f;
        Fill(new Rect(cx - reach, cy - 0.75f, reach - gap, 1.5f), Color.black);
        Fill(new Rect(cx + gap, cy - 0.75f, reach - gap, 1.5f), Color.black);
        Fill(new Rect(cx - 0.75f, cy - reach, 1.5f, reach - gap), Color.black);
        Fill(new Rect(cx - 0.75f, cy + gap, 1.5f, reach - gap), Color.black);
    }

    void DrawHitMarker()
    {
        float age = Time.time - gm.HitMarkerTime;
        if (gm.HitMarkerTime < 0f || age > 0.2f) return;
        Color color = gm.HitMarkerKill ? Danger : Color.white;
        color.a = 1f - age / 0.2f;
        float size = gm.HitMarkerHeadshot ? 14f : 10f;
        var center = new Vector2(width / 2f, RefHeight / 2f);
        Matrix4x4 saved = GUI.matrix;
        for (int i = 0; i < 4; i++)
        {
            GUI.matrix = saved;
            GUIUtility.RotateAroundPivot(45f + 90f * i, center * scale);
            Fill(new Rect(center.x + 6f, center.y - 1f, size, 2f), color);
        }
        GUI.matrix = saved;
    }

    void DrawDamageFlash()
    {
        float age = Time.time - gm.DamageFlashTime;
        if (gm.DamageFlashTime < 0f || age > 0.4f) return;
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0.8f, 0f, 0f, 0.3f * (1f - age / 0.4f)));
    }

    float shownHealth = 100f;   // the HP bar's white part: what was lost, draining away a moment after a hit

    // Health and armor: a picture, the number and a bar each (health goes from green to red; helmet: a small helmet).
    void DrawVitals(Combatant me)
    {
        float x = 20f, y = RefHeight - 108f, w = 470f;
        Panel(new Rect(x, y, w, 88f), 14f);
        float hp = Mathf.Clamp01(me.Health / 100f);
        shownHealth = me.Health >= shownHealth ? me.Health : Mathf.MoveTowards(shownHealth, me.Health, Time.deltaTime * 45f);
        Color hpColor = hp > 0.5f ? Color.Lerp(new Color(1f, 0.82f, 0.25f), new Color(0.38f, 0.92f, 0.45f), (hp - 0.5f) * 2f)
                                  : Color.Lerp(new Color(1f, 0.28f, 0.24f), new Color(1f, 0.82f, 0.25f), hp * 2f);
        Icons.Draw(new Rect(x + 16f, y + 13f, 36f, 36f), "health", hpColor);
        Text(new Rect(x + 60f, y + 4f, 150f, 54f), me.Health.ToString(), 42, me.Health <= 25 ? Danger : Color.white, TextAnchor.MiddleLeft);
        Bar(new Rect(x + 16f, y + 63f, 200f, 10f), hp, shownHealth / 100f, hpColor);

        var armorColor = new Color(0.42f, 0.72f, 1f);
        Icons.Draw(new Rect(x + 246f, y + 13f, 36f, 36f), "armor", armorColor);
        Text(new Rect(x + 290f, y + 4f, 110f, 54f), me.Armor.ToString(), 42, Color.white, TextAnchor.MiddleLeft);
        if (me.Helmet) Icons.Draw(new Rect(x + w - 54f, y + 14f, 34f, 34f), "helmet", armorColor);
        Bar(new Rect(x + 246f, y + 63f, 206f, 10f), Mathf.Clamp01(me.Armor / 100f), 0f, armorColor);
    }

    // A rounded bar filled to `value` (0..1); `ghost` above it shows in white what was just lost.
    static void Bar(Rect r, float value, float ghost, Color color)
    {
        Round(r, new Color(0f, 0f, 0f, 0.5f), r.height / 2f);
        if (ghost > value) Round(new Rect(r.x, r.y, r.width * Mathf.Clamp01(ghost), r.height), new Color(1f, 1f, 1f, 0.55f), r.height / 2f);
        if (value > 0f) Round(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * value), r.height), color, r.height / 2f);
    }

    // The gun in hand, the bullets in it (a picture, the number and a bar) and those left.
    void DrawAmmo(Combatant me)
    {
        var weapon = me.Current;
        float w = 420f, x = width - w - 20f, y = RefHeight - 108f;
        Panel(new Rect(x, y, w, 88f), 14f);
        Label(new Rect(x + 18f, y + 8f, 190f, 30f), weapon.Data.Name, 21, Dim);
        if (weapon.Data.SelectFire)
            Label(new Rect(x + 18f, y + 40f, 190f, 26f), weapon.AutoMode ? "AUTO  (right click)" : "SEMI  (right click)", 15, Gold);
        if (weapon.Data.IsMelee)
            Text(new Rect(x + 200f, y, w - 218f, 88f), "-", 40, Color.white, TextAnchor.MiddleRight);
        else if (weapon.Data.IsGrenade)
        {
            if (!GameInput.Touch) Label(new Rect(x + 18f, y + 44f, 300f, 26f), "left click: far  ·  right click: near", 15, Gold);
            Icons.Draw(new Rect(x + w - 66f, y + 20f, 48f, 48f), weapon.Data.Id, weapon.Mag > 0 ? Color.white : new Color(1f, 1f, 1f, 0.25f));
            if (weapon.Mag > 1) Text(new Rect(x + w - 120f, y + 4f, 48f, 80f), weapon.Mag.ToString(), 34, Color.white, TextAnchor.MiddleRight);
        }
        else
        {
            bool empty = weapon.Mag == 0;
            Color color = empty ? Danger : Color.white;
            string reserve = "/ " + weapon.Reserve, mag = weapon.Mag.ToString();
            float rw = Style(24, TextAnchor.MiddleRight).CalcSize(new GUIContent(reserve)).x;
            float mw = Style(42, TextAnchor.MiddleRight).CalcSize(new GUIContent(mag)).x;
            float right = x + w - 18f;
            Text(new Rect(right - rw, y + 14f, rw, 44f), reserve, 24, Dim, TextAnchor.MiddleRight);
            Text(new Rect(right - rw - 8f - mw, y + 4f, mw, 54f), mag, 42, color, TextAnchor.MiddleRight);
            Icons.Draw(new Rect(right - rw - 8f - mw - 36f, y + 12f, 30f, 40f), "ammo", empty ? Danger : Gold);
            Bar(new Rect(x + 210f, y + 64f, w - 228f, 8f), Mathf.Clamp01(weapon.Mag / (float)Mathf.Max(1, weapon.Data.MagSize)), 0f, empty ? Danger : Gold);
        }
        if (me.IsReloading)
        {
            Round(new Rect(x, y - 8f, w * me.ReloadProgress, 5f), Gold, 2.5f);
            float room = w - (GameInput.Touch ? 0f : GrenadesWidth(me));
            Label(new Rect(x, y - 42f, room, 30f), "RELOADING", 18, Gold, TextAnchor.MiddleCenter);
        }
    }

    // The grenades carried: a picture for each kind (2: two flashbangs), the one in hand in gold. Above the gun's panel; on a
    // phone, where the buttons are above it, to its left.
    const float GrenadeCell = 46f;

    static float GrenadesWidth(Combatant me)
    {
        int kinds = 0;
        foreach (var grenade in WeaponData.GrenadesShown)
            if (me.GrenadeCount(grenade.Grenade) > 0) kinds++;
        return kinds > 0 ? kinds * GrenadeCell + 12f : 0f;
    }

    void DrawGrenades(Combatant me)
    {
        float w = GrenadesWidth(me);
        if (w <= 0f) return;
        var row = GameInput.Touch ? new Rect(width - 450f - w, RefHeight - 68f, w, 48f) : new Rect(width - 20f - w, RefHeight - 164f, w, 48f);
        Round(row, new Color(0f, 0f, 0f, 0.5f), 12f);
        float x = row.x + 6f;
        foreach (var grenade in WeaponData.GrenadesShown)
        {
            int count = me.GrenadeCount(grenade.Grenade);
            if (count == 0) continue;
            bool held = me.HeldGrenade == grenade.Grenade;
            Icons.Draw(new Rect(x + 6f, row.y + 7f, 34f, 34f), grenade.Id, held ? Gold : Color.white);
            if (count > 1) Text(new Rect(x + 22f, row.y + 22f, 22f, 24f), count.ToString(), 18, held ? Gold : Color.white, TextAnchor.MiddleRight);
            x += GrenadeCell;
        }
    }

    void DrawMoney(Combatant me)
    {
        string money = HideAndSeek ? Loc.T($"Points: {me.Money}") : $"$ {me.Money}";
        var pill = new Rect(20f, RefHeight - 160f, Style(30, TextAnchor.MiddleCenter).CalcSize(new GUIContent(money)).x + 40f, 44f);
        Round(pill, new Color(0f, 0f, 0f, 0.5f), 22f);
        Text(pill, money, 30, MoneyGreen, TextAnchor.MiddleCenter);
        if (gm.ShopsAnywhere(me) || gm.BuyMenuOpen) return;   // the shop is always there (cheats): no reminder
        if (gm.CanBuy(me))
            Label(new Rect(0f, RefHeight - 60f, width, 30f), $"{(GameInput.Touch ? "Tap" : "Press")} {GameInput.BuyName} to buy  ({gm.BuyTimeLeft:0}s)", 20, Gold, TextAnchor.MiddleCenter);
        else if (gm.CanSell(me) && (me.Primary != null || me.Secondary != null))
            Label(new Rect(0f, RefHeight - 60f, width, 30f), $"{(GameInput.Touch ? "Tap" : "Press")} {GameInput.BuyName} to sell  ({gm.SellTimeLeft:0}s)", 20, Gold, TextAnchor.MiddleCenter);
    }

    // ----------------------------------------------------------------- drawing helpers

#if UNITY_WEBGL && !UNITY_EDITOR
    Font webFont;
#endif

    // In a browser there are no fonts of the computer to borrow letters from, and the one inside Unity has no Ukrainian ones:
    // they were not drawn at all. So the browser version writes everything with the whole of that font (Liberation Sans).
    void UseWebFont()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (webFont == null) webFont = Resources.Load<Font>("Fonts/LiberationSans");
        if (webFont != null && GUI.skin.font != webFont) GUI.skin.font = webFont;
#endif
    }

    GUIStyle Style(int size, TextAnchor anchor, bool bold = true)
    {
        int key = size * 100 + (int)anchor * 2 + (bold ? 1 : 0);
        if (!styles.TryGetValue(key, out var style))
        {
            style = new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                alignment = anchor,
                fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                wordWrap = false,
                clipping = TextClipping.Overflow,
            };
            style.normal.textColor = Color.white;
            styles[key] = style;
        }
        return style;
    }

    void Label(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        text = Loc.T(text);
        if (!Loc.English) size = FitSize(text, size, rect.width);
        Text(rect, text, size, color, anchor);
    }

    /// <summary>Text as it is (already translated, or a name), with a shadow.</summary>
    void Text(Rect rect, string text, int size, Color color, TextAnchor anchor)
    {
        var style = Style(size, anchor);
        GUI.color = new Color(0f, 0f, 0f, 0.8f * color.a);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        GUI.color = color;
        GUI.Label(rect, text, style);
        GUI.color = Color.white;
    }

    // A translation can be longer than the English the layout was made for: its font shrinks (to 70% at most) to fit.
    readonly Dictionary<string, int> fitted = new Dictionary<string, int>();

    int FitSize(string text, int size, float width)
    {
        if (string.IsNullOrEmpty(text) || width <= 0f) return size;
        string key = size + "|" + (int)width + "|" + text;
        if (fitted.TryGetValue(key, out int fit)) return fit;
        fit = size;
        int smallest = Mathf.Max(10, Mathf.RoundToInt(size * 0.7f));
        var content = new GUIContent(text);
        while (fit > smallest && Style(fit, TextAnchor.MiddleLeft).CalcSize(content).x > width) fit--;
        if (fitted.Count > 3000) fitted.Clear();
        fitted[key] = fit;
        return fit;
    }

    void WrapLabel(Rect rect, string text, int size, Color color)
    {
        text = Loc.T(text);
        if (!Loc.English) (size, rect.height) = FitWrapped(text, size, rect);
        var style = WrapStyle(size);
        GUI.color = color;
        GUI.Label(rect, text, style);
        GUI.color = Color.white;
    }

    GUIStyle WrapStyle(int size)
    {
        int key = 1000000 + size;
        if (!styles.TryGetValue(key, out var style))
        {
            style = new GUIStyle(Style(size, TextAnchor.UpperLeft)) { wordWrap = true, clipping = TextClipping.Clip };
            styles[key] = style;
        }
        return style;
    }

    // The same for wrapped text: smaller until its lines fit the box (to 70% at most). A box made for one line of
    // English may take two lines of the translation, a little taller than the box.
    readonly Dictionary<string, (int, float)> fittedWrap = new Dictionary<string, (int, float)>();

    (int, float) FitWrapped(string text, int size, Rect rect)
    {
        if (string.IsNullOrEmpty(text) || rect.width <= 0f || rect.height <= 0f) return (size, rect.height);
        string key = size + "|" + (int)rect.width + "|" + (int)rect.height + "|" + text;
        if (fittedWrap.TryGetValue(key, out var fit)) return fit;
        int smallest = Mathf.Max(10, Mathf.RoundToInt(size * 0.7f)), font = size;
        var content = new GUIContent(text);
        float room = Mathf.Max(rect.height, smallest * 2.6f);
        while (font > smallest && WrapStyle(font).CalcHeight(content, rect.width) > room) font--;
        fit = (font, Mathf.Max(rect.height, Mathf.Min(room, WrapStyle(font).CalcHeight(content, rect.width))));
        if (fittedWrap.Count > 3000) fittedWrap.Clear();
        fittedWrap[key] = fit;
        return fit;
    }

    static void Fill(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    // Round, with a sheen; the pointer over it lights it up smoothly, and a chosen one is gold with a glow.
    bool Button(Rect rect, string text, bool selected = false, bool interactable = true, int size = 22)
    {
        float hover = interactable ? Hover(rect) : 0f;
        float radius = Mathf.Min(10f, rect.height * 0.28f);
        if (!interactable) Round(rect, new Color(0.14f, 0.15f, 0.17f, 0.7f), radius);
        else if (selected)
        {
            Glow(rect, new Color(1f, 0.6f, 0.15f, 0.22f + 0.18f * hover), 14f);
            Round(rect, Color.Lerp(new Color(0.86f, 0.53f, 0.13f, 0.97f), new Color(0.97f, 0.64f, 0.2f, 1f), hover), radius);
            Sheen(rect, 0.2f);
        }
        else
        {
            Round(rect, Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 0.9f), new Color(0.24f, 0.26f, 0.3f, 0.95f), hover), radius);
            Sheen(rect, 0.05f + 0.05f * hover);
            Outline(rect, new Color(1f, 1f, 1f, 0.07f + 0.2f * hover), radius);
        }
        Label(rect, text, size, interactable ? Color.white : new Color(1f, 1f, 1f, 0.4f), TextAnchor.MiddleCenter);
        return GUI.Button(rect, GUIContent.none, GUIStyle.none) && interactable;
    }

    /// <param name="ring">Where a thick black ring starts inside the lens (1: no ring, just the edge).</param>
    static Texture2D BuildScopeMask(int size, float ring = 1f)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float radius = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                float edge = Mathf.Min(ring, 1f) * 0.96f;
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01((d - edge) / 0.02f) * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// CASES (inventory, and the main menu's bar): cases bought with Tokens. OPEN asks the server (online-server/tokens.py picks
/// the prize), then a strip of the case's items rolls past a gold line and slows down on the one won, which can be put on at
/// once. A case with odds (the Ice case since 1.22.7, every case since 1.22.10) shows its chances on its card, under its
/// picture (Resources/Cases/IceCase), and gives a character, gloves, a skin or Tokens; one the account has already comes
/// once more (its count shows under the prize, and the spare one can be sold on the market). Its strip rolls by the chances.
/// A server from before 1.22.10 turns such a prize into Tokens, and has skin cases without odds too: their card shows how
/// many of the skins the account still lacks, and they give one of those.
/// </summary>
public partial class GameUI
{
    bool casesOpen;
    CaseInfo openingCase;      // the case being opened, or null
    CaseWin caseWin;           // what it gave, once the server has said
    string caseProblem;
    float reelStart = -1f;     // when the strip started rolling (-1: waiting for the server)
    float reelStop;            // where it stops (screen units along the strip)
    int reelTick;
    readonly List<string> reel = new List<string>();
    string testCase;           // -ds-cases <id>: opens that case once the cases are known (tests)
    int casePage;              // which cards are shown when there are more cases than fit (1.22.8 has seven)
    string caseFocus;          // a case to show the page of, once the cases are known (a box-only item was clicked)
    readonly List<CaseInfo> caseOrder = new List<CaseInfo>();

    const float ReelSeconds = 5.5f, TileWidth = 220f, TileGap = 12f;
    const int ReelLength = 40, ReelWinner = 32;
    // A case's items are "kind/id": a weapon's skin ("ak47/Neon Cyan"), and in a case with odds also a character
    // (CharacterSkins.ShopId), gloves (GloveSkins.ShopId) or Tokens ("tokens/250").
    const string TokensKind = "tokens";

    static readonly Dictionary<string, (Color Main, Color Second)> CaseColors = new Dictionary<string, (Color, Color)>
    {
        { "neon", (new Color(0.2f, 0.92f, 1f), new Color(1f, 0.3f, 0.82f)) },
        { "old", (new Color(0.93f, 0.72f, 0.36f), new Color(0.45f, 0.3f, 0.17f)) },
        { "halloween", (new Color(1f, 0.56f, 0.12f), new Color(0.42f, 0.18f, 0.58f)) },
        { "ice", (new Color(0.55f, 0.86f, 1f), new Color(0.16f, 0.36f, 0.62f)) },
        // The 1.22.8 boxes: red on dark steel, white on light grey, cyan on black, teal on slate.
        { "knife", (new Color(0.88f, 0.14f, 0.16f), new Color(0.21f, 0.23f, 0.26f)) },
        { "white", (new Color(0.97f, 0.98f, 1f), new Color(0.74f, 0.76f, 0.8f)) },
        { "ls", (new Color(0.12f, 0.9f, 0.97f), new Color(0.05f, 0.055f, 0.06f)) },
        { "gloves", (new Color(0.15f, 0.73f, 0.68f), new Color(0.23f, 0.28f, 0.34f)) },
    };
    // The gloves of the 1.22.8 boxes, drawn in their own colours where a picture of gloves stands for them.
    static readonly Dictionary<string, Color> GloveTints = new Dictionary<string, Color>
    {
        { "white", new Color(0.96f, 0.97f, 1f) },
        { "ls", new Color(0.2f, 0.9f, 1f) },
        { "shadow", new Color(0.42f, 0.5f, 0.64f) },   // black gloves: their steel-blue piping, so they show on dark
        { "skulls", new Color(0.2f, 0.42f, 0.95f) },
        { "rider", new Color(0.3f, 0.8f, 0.75f) },
    };
    // The cases the screen showed before the 1.22.8 boxes, in that order: they keep the first page as it was.
    static readonly string[] EarlierCases = { "neon", "old", "halloween", "ice" };
    const int CasesPerPage = 3;   // as many cards as fit at their size; more cases go on further pages
    const string StickerKind = "sticker";   // a sticker's letter in the account's items ("sticker/A")
    static readonly Color RareGold = new Color(1f, 0.76f, 0.22f), RareViolet = new Color(0.72f, 0.4f, 1f), RareBlue = new Color(0.3f, 0.62f, 1f);
    static readonly Color TokenGrey = new Color(0.72f, 0.74f, 0.78f);
    static readonly Dictionary<string, Texture2D> casePictures = new Dictionary<string, Texture2D>();

    void OpenCases()
    {
        inventoryOpen = true;
        casesOpen = true;
        openingCase = null;
        caseProblem = null;
        casePage = 0;
        preview.Hide();   // People's or the gloves' preview, when one of their case-only items opened this
        Online.RefreshTokens();
    }

    /// <summary>A case-only item (a character, the Ice gloves, the Ice M4A1) was clicked: the cases, or first the online
    /// log-in.</summary>
    void OpenCasesOrLogIn() => OpenCasesOrLogInAt(null);

    /// <summary>The same for an item of a known case or box (its id, e.g. "white"): the cases open on its page.</summary>
    void OpenCasesOrLogInAt(string caseId)
    {
        if (Accounts.IsOnline)
        {
            OpenCases();
            caseFocus = caseId;
        }
        else OpenAccount("Log in online to open cases with Tokens", online: true);
    }

    void DrawCases()
    {
        bool rolling = openingCase != null && (reelStart < 0f || Time.unscaledTime - reelStart < ReelSeconds);
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape && !rolling)
        {
            Event.current.Use();
            if (openingCase != null) openingCase = null;
            else casesOpen = false;
            preview.Hide();
            return;
        }
        Fill(new Rect(0f, 0f, width, RefHeight), new Color(0f, 0f, 0f, 0.5f));
        float w = Mathf.Min(1320f, width - 40f), h = 860f, x = (width - w) / 2f, y = (RefHeight - h) / 2f;
        Panel(new Rect(x, y, w, h), 22f);
        Label(new Rect(x, y + 18f, w, 60f), "CASES", 48, Gold, TextAnchor.MiddleCenter);
        if (Accounts.IsOnline && Online.Tokens >= 0)
            Label(new Rect(x + w - 330f, y + 30f, 300f, 34f), $"Tokens: {Online.Tokens}", 22, Pumpkin, TextAnchor.MiddleRight);

        if (!Accounts.IsOnline)
        {
            WrapLabel(new Rect(x + 120f, y + 300f, w - 240f, 80f), "Log in online to open cases with Tokens.", 26, Color.white);
            if (Button(new Rect(x + w / 2f - 160f, y + 420f, 320f, 62f), "LOG IN / SIGN UP", true, true, 22))
                OpenAccount("Log in online to open cases with Tokens", online: true);
        }
        else if (openingCase != null)
        {
            DrawCaseOpening(x, y, w, h);
            return;
        }
        else DrawCaseCards(x, y, w);
        if (Button(new Rect(x + w / 2f - 150f, y + h - 84f, 300f, 58f), "BACK")) casesOpen = false;
    }

    void DrawCaseCards(float x, float y, float w)
    {
        var cases = OrderedCases();
        if (testCase != null && !Online.Busy)
        {
            int at = cases.FindIndex(k => k.id == testCase);
            if (at >= 0)
            {
                testCase = null;
                casePage = at / CasesPerPage;   // its page, for when it has been opened
                StartOpening(cases[at]);
                return;
            }
        }
        Label(new Rect(x, y + 80f, w, 30f), cases.Count > 0 && cases.TrueForAll(HasOdds)
              ? "Every case shows its chances. You can win the same skin more than once and sell the spare ones."
              : cases.Exists(HasOdds)
              ? "A skin case gives a skin you have not got yet (the dearer, the rarer); other cases show their chances."
              : "Every case gives a skin you have not got yet; the dearer a skin, the rarer it is.", 19, Dim, TextAnchor.MiddleCenter);
        if (cases.Count == 0)
        {
            Label(new Rect(x, y + 360f, w, 40f), Online.Tokens < 0 ? "Asking the server..." : "No cases right now.", 24, Dim, TextAnchor.MiddleCenter);
            return;
        }
        if (caseFocus != null)   // a box-only item opened the cases: its box's page
        {
            int at = cases.FindIndex(k => k.id == caseFocus);
            if (at >= 0) casePage = at / CasesPerPage;
            caseFocus = null;
        }
        // Up to three cards at the size three always had; more cases (1.22.8 has seven) go on further pages.
        int pages = (cases.Count + CasesPerPage - 1) / CasesPerPage;
        casePage = Mathf.Clamp(casePage, 0, pages - 1);
        int first = casePage * CasesPerPage, onPage = Mathf.Min(CasesPerPage, cases.Count - first);
        int slots = pages > 1 ? CasesPerPage : cases.Count;
        const float gap = 30f;
        float cw = (w - 80f - gap * (slots - 1)) / slots, top = y + 130f;
        float startX = x + 40f + (slots - onPage) * (cw + gap) / 2f;   // a last page with fewer cards has them in the middle
        for (int i = 0; i < onPage; i++)
        {
            var info = cases[first + i];
            var (main, second) = CaseColors.TryGetValue(info.id, out var colors) ? colors : (Gold, new Color(0.3f, 0.3f, 0.35f));
            var card = new Rect(startX + i * (cw + gap), top, cw, 560f);
            float hover = Hover(card);
            Glow(card, new Color(main.r, main.g, main.b, 0.12f + 0.18f * hover), 22f);
            Round(card, new Color(0.06f, 0.065f, 0.08f, 0.95f), 18f);
            Fade(new Rect(card.x + 2f, card.y + 2f, card.width - 4f, 260f), new Color(main.r, main.g, main.b, 0.14f));
            Outline(card, new Color(main.r, main.g, main.b, 0.35f + 0.4f * hover), 18f);

            // Its own picture if the game has one (the Ice case's chest, the 1.22.8 boxes), else a case drawn in its colours.
            var picture = CasePicture(info.id);
            float pictureWidth = Mathf.Min(300f, card.width - 24f);
            if (picture != null)
                GUI.DrawTexture(new Rect(card.center.x - pictureWidth / 2f, card.y + 16f - 6f * hover, pictureWidth, 200f), picture, ScaleMode.ScaleToFit);
            else DrawCaseBox(new Rect(card.center.x - 120f, card.y + 40f - 6f * hover, 240f, 170f), main, second);
            Label(new Rect(card.x, card.y + 228f, card.width, 40f), info.name, 30, Color.white, TextAnchor.MiddleCenter);
            bool odds = HasOdds(info);
            int left = 0;
            if (odds) DrawCaseOdds(info, new Rect(card.x + 36f, card.y + 268f, card.width - 72f, 110f));
            else
            {
                // One the account has up for sale on the market is still theirs: the case does not give it either.
                left = info.items.FindAll(item => !OwnsItem(item) && !Online.IsSelling(item)).Count;
                bool knives = info.items.TrueForAll(item => KindOf(item) == WeaponData.Knife.Id);   // the Knife box
                bool gloves = info.items.TrueForAll(item => KindOf(item) == GloveSkins.ShopId);     // the Glove box
                Label(new Rect(card.x, card.y + 268f, card.width, 28f), knives ? $"{left} of {info.items.Count} knives still to get"
                      : gloves ? $"{left} of {info.items.Count} gloves still to get"
                      : $"{left} of {info.items.Count} skins still to get", 18, Dim, TextAnchor.MiddleCenter);

                // A few of its skins, as swatches (gloves: each pair's glove in its own colour).
                int shown = Mathf.Min(6, info.items.Count);
                float sw = 46f, sx = card.center.x - (shown * sw + (shown - 1) * 8f) / 2f;
                for (int k = 0; k < shown; k++)
                {
                    string item = info.items[k * info.items.Count / shown];
                    var chip = new Rect(sx + k * (sw + 8f), card.y + 312f, sw, sw);
                    var rarity = RarityColor(PriceOfItem(item));
                    if (KindOf(item) == GloveSkins.ShopId)
                    {
                        Round(chip, new Color(rarity.r, rarity.g, rarity.b, 0.18f), 8f);
                        DrawGloveIcon(new Rect(chip.x + sw * 0.1f, chip.y + sw * 0.1f, sw * 0.8f, sw * 0.8f), GloveColor(IdOf(item), rarity));
                    }
                    else SkinChip(chip, SkinOfItem(item, out _), rarity);
                }
            }
            var pill = new Rect(card.center.x - 90f, card.y + 384f, 180f, 44f);
            Round(pill, new Color(Pumpkin.r, Pumpkin.g, Pumpkin.b, 0.2f), 22f);
            Label(pill, $"{info.price} Tokens", 24, Pumpkin, TextAnchor.MiddleCenter);

            // A skin case with nothing left to give cannot be opened; a case with odds always gives something (Tokens).
            bool enough = Online.Tokens >= info.price, all = !odds && left == 0;
            string text = all ? "YOU HAVE THEM ALL" : !enough ? "NOT ENOUGH TOKENS" : "OPEN";
            if (Button(new Rect(card.x + 30f, card.y + 460f, card.width - 60f, 66f), text, !all && enough, !all && enough && !Online.Busy, 26))
                StartOpening(info);
        }
        if (pages > 1) DrawCasePages(x, w, top, pages);
        if (caseProblem != null) Label(new Rect(x, top + 580f, w, 30f), caseProblem, 19, Danger, TextAnchor.MiddleCenter);
        else if (Online.Tokens >= 0 && cases.TrueForAll(k => Online.Tokens < k.price))   // none affordable: how Tokens are earned
            WrapLabel(new Rect(x + 80f, top + 576f, w - 160f, 64f),
                      $"Earn more in matches: 1 for every kill and 5 for every win, times the bots' difficulty (Easy x0, Normal x1, Hard x1.5, Extreme x2).",
                      18, Dim);
    }

    // The cases in the order the screen shows them: the newest (the 1.22.8 boxes) first, then the ones the screen had
    // before, each group as the server lists it. A server without new cases keeps the order it always had.
    List<CaseInfo> OrderedCases()
    {
        caseOrder.Clear();
        foreach (var info in Online.Cases)
            if (System.Array.IndexOf(EarlierCases, info.id) < 0) caseOrder.Add(info);
        foreach (var info in Online.Cases)
            if (System.Array.IndexOf(EarlierCases, info.id) >= 0) caseOrder.Add(info);
        return caseOrder;
    }

    float nextCaseTurn;   // the mouse wheel turns one page at a time

    // The pages of cards: round arrows over the row's outer edges (beside the pictures, clear of the texts) and dots
    // under it; the mouse wheel over the cards and the Left and Right keys turn them too.
    void DrawCasePages(float x, float w, float top, int pages)
    {
        var e = Event.current;
        int turn = 0;
        if (e.type == EventType.ScrollWheel && new Rect(x, top, w, 560f).Contains(e.mousePosition) && e.delta.y != 0f)
        {
            if (Time.unscaledTime >= nextCaseTurn) turn = e.delta.y > 0f ? 1 : -1;
            nextCaseTurn = Time.unscaledTime + 0.25f;
            e.Use();
        }
        else if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow))
        {
            turn = e.keyCode == KeyCode.RightArrow ? 1 : -1;
            e.Use();
        }
        if (casePage > 0 && ArrowButton(new Rect(x + 10f, top + 86f, 60f, 60f), "prev")) turn = -1;
        if (casePage < pages - 1 && ArrowButton(new Rect(x + w - 70f, top + 86f, 60f, 60f), "next")) turn = 1;
        casePage = Mathf.Clamp(casePage + turn, 0, pages - 1);

        const float dot = 12f, step = 24f;
        float dx = x + w / 2f - (pages * step - (step - dot)) / 2f;
        for (int i = 0; i < pages; i++)
            Round(new Rect(dx + i * step, top + 566f, dot, dot), i == casePage ? Gold : new Color(1f, 1f, 1f, 0.25f), dot / 2f);
    }

    /// <summary>A round button with an arrow on it ("prev" or "next" of <see cref="Icons"/>), for turning pages.</summary>
    bool ArrowButton(Rect r, string icon, bool interactable = true)
    {
        float hover = interactable ? Hover(r) : 0f, radius = Mathf.Min(r.width, r.height) / 2f;
        if (interactable) Glow(r, new Color(Gold.r, Gold.g, Gold.b, 0.1f + 0.22f * hover), 14f);
        Round(r, Color.Lerp(new Color(0.1f, 0.105f, 0.125f, 0.96f), new Color(0.22f, 0.23f, 0.27f, 0.98f), hover), radius);
        Outline(r, new Color(Gold.r, Gold.g, Gold.b, interactable ? 0.45f + 0.4f * hover : 0.12f), radius);
        float s = Mathf.Min(r.width, r.height) * 0.5f;
        Icons.Draw(new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s), icon,
                   interactable ? Color.Lerp(Gold, Color.white, 0.5f * hover) : new Color(1f, 1f, 1f, 0.22f));
        return GUI.Button(r, GUIContent.none, GUIStyle.none) && interactable;
    }

    // A case, drawn: a box with a lid, metal corners and a lock, in the case's colours.
    static void DrawCaseBox(Rect r, Color main, Color second)
    {
        Glow(r, new Color(main.r, main.g, main.b, 0.3f), 18f);
        Round(r, Color.Lerp(second, Color.black, 0.25f), 16f);
        Round(new Rect(r.x + 8f, r.y + 8f, r.width - 16f, r.height - 16f), second, 12f);
        Sheen(r, 0.12f);
        Round(new Rect(r.x, r.y + r.height * 0.32f, r.width, 14f), main, 5f);        // the lid's edge
        Round(new Rect(r.x + 18f, r.y + 6f, 10f, r.height - 12f), new Color(main.r, main.g, main.b, 0.55f), 4f);
        Round(new Rect(r.xMax - 28f, r.y + 6f, 10f, r.height - 12f), new Color(main.r, main.g, main.b, 0.55f), 4f);
        var lockRect = new Rect(r.center.x - 22f, r.y + r.height * 0.32f - 12f, 44f, 40f);
        Round(lockRect, Color.Lerp(main, Color.white, 0.25f), 8f);
        Round(new Rect(lockRect.center.x - 4f, lockRect.y + 12f, 8f, 16f), Color.Lerp(second, Color.black, 0.4f), 4f);
        Outline(r, new Color(1f, 1f, 1f, 0.15f), 16f);
    }

    // A case's own picture, Resources/Cases/<Id>Case (IceCase; the Windows script build may carry it in its assembly),
    // or null when the game has none: then the case is drawn (DrawCaseBox). Looked for once per case.
    static Texture2D CasePicture(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (casePictures.TryGetValue(id, out var picture)) return picture;
        string name = char.ToUpperInvariant(id[0]) + id.Substring(1);   // "ice" -> "Ice"
        picture = Resources.Load<Texture2D>("Cases/" + name + "Case");
        if (picture == null)
        {
            using var stream = typeof(GameUI).Assembly.GetManifestResourceStream("LowStrike.Cases." + name + "Case.png");
            if (stream != null)
            {
                using var bytes = new System.IO.MemoryStream();
                stream.CopyTo(bytes);
                picture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name };
                if (!ImageConversion.LoadImage(picture, bytes.ToArray(), true))
                {
                    Destroy(picture);
                    picture = null;
                }
            }
        }
        casePictures[id] = picture;
        return picture;
    }

    // ----------------------------------------------------------------- cases with odds

    /// <summary>A case whose items each have a chance (the server's "odds"), like the Ice case.</summary>
    static bool HasOdds(CaseInfo info) => info.odds != null && info.odds.Count > 0 && info.odds.Count == info.items.Count;

    // One line of a case's chances: items of one kind, their name, and their chance together.
    class OddsLine
    {
        public string Kind, First;   // the items' kind, and the first item (it names the line and gives its colour)
        public float Each, Percent;  // the first item's chance, and the whole line's
        public bool Look;            // one look on several guns ("Neon Cyan skins")
        public readonly List<string> Ids = new List<string>();
    }

    // A case's chances in short lines: an item a line, but all the Token prizes on one ("Tokens 54%"), in the Ice case
    // characters with the same chance on one ("Grinch, Santa or Elf 10%": it gives one of the three), and in a case of many
    // skins one look on all the guns ("Neon Cyan skins 16%": the Neon case has 56 skins in four colours).
    static List<OddsLine> OddsLines(CaseInfo info)
    {
        var lines = new List<OddsLine>();
        bool together = info.id == "ice", looks = GroupsLooks(info);
        for (int i = 0; i < info.items.Count; i++)
        {
            string item = info.items[i], kind = KindOf(item), id = IdOf(item);
            float chance = info.odds[i];
            bool skin = IsSkinKind(kind);
            var line = lines.Find(l => skin ? looks && IsSkinKind(l.Kind) && l.Ids[0] == id
                                       : l.Kind == kind && (kind == TokensKind
                                         || together && kind == CharacterSkins.ShopId && Mathf.Abs(l.Each - chance) < 0.01f));
            if (line == null) lines.Add(line = new OddsLine { Kind = kind, First = item, Each = chance });
            else if (skin) line.Look = true;
            line.Percent += chance;
            line.Ids.Add(id);
        }
        return lines;
    }

    static bool GroupsLooks(CaseInfo info) => info.items.Count > 12;

    static bool IsSkinKind(string kind) =>
        kind != TokensKind && kind != CharacterSkins.ShopId && kind != GloveSkins.ShopId && kind != StickerKind;

    // What a line of chances says: "Tokens", a character ("Ice Mummy"), or several ("Grinch, Santa or Elf"), "Ice gloves",
    // a look on many guns ("Gold skins"), a knife ("Kukri"), or a skin ("Ice M4A1").
    static string OddsName(OddsLine line)
    {
        if (line.Kind == TokensKind) return "Tokens";
        if (line.Kind == CharacterSkins.ShopId)
        {
            if (line.Ids.Count == 1) return line.Ids[0];
            var names = line.Ids.ConvertAll(CharacterSkins.ShortName);
            return string.Join(", ", names.GetRange(0, names.Count - 1)) + " " + Loc.T("or") + " " + names[names.Count - 1];
        }
        if (line.Kind == GloveSkins.ShopId) return ItemName(line.First);
        var skin = SkinOfItem(line.First, out var weapon);
        string name = skin?.Name ?? line.Ids[0];
        if (line.Look) return $"{name} skins";
        // A knife of its own shape says what it is ("Kukri", "Balisong"); a look on the plain knife (Gold) does not.
        bool ownShape = weapon != null && weapon.IsMelee && skin != null && (skin.Model != null || Balisong.IsBalisong(weapon, skin));
        return weapon == null ? line.First : ownShape ? name : $"{name} {weapon.Name}";
    }

    // The chances on a case's card: a dot in each line's colour, its name and its percent. Up to five lines as the Ice
    // case has them; more (the White box has seven) get a little more room and a smaller font, and more than seven (the
    // Knife box has ten) go in two columns.
    void DrawCaseOdds(CaseInfo info, Rect area)
    {
        var lines = OddsLines(info);
        int columns = lines.Count > 7 ? 2 : 1, rows = (lines.Count + columns - 1) / columns;
        if (columns == 2) area = new Rect(area.x - 20f, area.y - 2f, area.width + 40f, area.height + 4f);
        else if (rows > 5) area = new Rect(area.x, area.y - 4f, area.width, area.height + 10f);
        float height = Mathf.Min(22f, area.height / Mathf.Max(1, rows)), across = (area.width - 16f * (columns - 1)) / columns;
        int size = columns == 2 ? 15 : rows > 5 ? Mathf.Max(13, Mathf.RoundToInt(height - 2.5f)) : 18;
        float percent = columns == 2 ? 38f : 70f;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var color = ChanceColor(line.First, line.Look ? line.Percent : line.Each);
            var rect = new Rect(area.x + i / rows * (across + 16f), area.y + i % rows * height, across, height);
            Round(new Rect(rect.x, rect.center.y - 5f, 10f, 10f), color, 5f);
            FitLabel(new Rect(rect.x + (columns == 2 ? 15f : 18f), rect.y, rect.width - percent - (columns == 2 ? 15f : 20f), rect.height), OddsName(line), size, Color.white);
            Text(new Rect(rect.xMax - percent, rect.y, percent, rect.height), PercentText(line.Percent), size, color, TextAnchor.MiddleRight);
        }
    }

    // "54%", or "3.3%" for a chance that is not a whole number.
    static string PercentText(float percent)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        float whole = Mathf.Round(percent);
        return (Mathf.Abs(percent - whole) < 0.05f ? whole.ToString("0", invariant) : percent.ToString("0.#", invariant)) + "%";
    }

    // In a case with odds, an item's rarity by its own chance: gold for the 1% one, violet under 5%, blue for the rest;
    // Tokens grey.
    static Color ChanceColor(string item, float chance) =>
        KindOf(item) == TokensKind ? TokenGrey : chance <= 1.01f ? RareGold : chance < 5f ? RareViolet : RareBlue;

    // An item's rarity colour: by its chance in a case with odds, else by its price (a skin case).
    Color ItemColor(CaseInfo info, string item)
    {
        if (KindOf(item) == TokensKind) return TokenGrey;
        int at = info != null && HasOdds(info) ? info.items.IndexOf(item) : -1;
        if (at < 0) return RarityColor(PriceOfItem(item));
        float chance = info.odds[at];
        if (GroupsLooks(info) && IsSkinKind(KindOf(item)))   // a look on many guns: as common as all of them, as on its card
        {
            chance = 0f;
            for (int i = 0; i < info.items.Count; i++)
                if (IsSkinKind(KindOf(info.items[i])) && IdOf(info.items[i]) == IdOf(item)) chance += info.odds[i];
        }
        return ChanceColor(item, chance);
    }

    // ----------------------------------------------------------------- opening

    void StartOpening(CaseInfo info)
    {
        openingCase = info;
        caseWin = null;
        caseProblem = null;
        reelStart = -1f;
        reel.Clear();
        for (int i = 0; i < ReelLength; i++) reel.Add(RandomItem(info));
        Online.OpenCase(info.id, (win, problem) =>
        {
            if (win == null || string.IsNullOrEmpty(win.Item))
            {
                openingCase = null;
                caseProblem = problem ?? "The case could not be opened.";
                return;
            }
            caseWin = win;
            // A prize the account had already: the strip stops on it all the same, and the Tokens it became show below.
            reel[ReelWinner] = win.Duplicate.Length > 0 ? win.Duplicate : win.Item;
            reelStart = Time.unscaledTime;
            reelTick = -1;
            // It stops somewhere on the won tile, not always in its middle.
            reelStop = ReelWinner * (TileWidth + TileGap) + Random.Range(-TileWidth * 0.38f, TileWidth * 0.38f);
        });
    }

    // An item for the strip: any of a skin case's; by the chances in a case with odds, so the strip shows what it gives.
    static string RandomItem(CaseInfo info)
    {
        if (!HasOdds(info)) return info.items[Random.Range(0, info.items.Count)];
        float total = 0f;
        foreach (float chance in info.odds) total += Mathf.Max(0f, chance);
        float pick = Random.value * total;
        for (int i = 0; i < info.items.Count; i++)
        {
            pick -= Mathf.Max(0f, info.odds[i]);
            if (pick < 0f) return info.items[i];
        }
        return info.items[info.items.Count - 1];
    }

    void DrawCaseOpening(float x, float y, float w, float h)
    {
        Label(new Rect(x, y + 80f, w, 34f), openingCase.name, 26, Color.white, TextAnchor.MiddleCenter);
        var strip = new Rect(x + 40f, y + 150f, w - 80f, 200f);
        Round(strip, new Color(0f, 0f, 0f, 0.45f), 14f);
        if (reelStart < 0f)
        {
            Label(strip, "OPENING...", 30, Gold, TextAnchor.MiddleCenter);
            return;
        }
        float t = Mathf.Clamp01((Time.unscaledTime - reelStart) / ReelSeconds);
        float eased = 1f - Mathf.Pow(1f - t, 3f);
        float position = reelStop * eased;
        int under = Mathf.RoundToInt(position / (TileWidth + TileGap));
        if (under != reelTick && t < 1f)
        {
            reelTick = under;
            SoundFX.Play(SoundFX.HitMarker, Vector3.zero, 0.25f, 1.4f, false);
        }

        GUI.BeginGroup(strip);
        for (int i = 0; i < reel.Count; i++)
        {
            float tx = i * (TileWidth + TileGap) - position + strip.width / 2f - TileWidth / 2f;
            if (tx > strip.width || tx + TileWidth < 0f) continue;
            DrawCaseTile(new Rect(tx, 16f, TileWidth, strip.height - 32f), reel[i], t >= 1f && i == ReelWinner);
        }
        GUI.EndGroup();
        Fill(new Rect(strip.center.x - 2f, strip.y - 10f, 4f, strip.height + 20f), Gold);   // the line it stops on
        Fade(new Rect(strip.x, strip.y, 140f, strip.height), new Color(0.035f, 0.04f, 0.05f, 0.9f), toRight: true);

        if (t < 1f) return;
        DrawCaseResult(x, y, w, h, strip.yMax + 30f);
    }

    // What the case gave, under the stopped strip: its name in its rarity's colour and a preview, with EQUIP for what is
    // worn (a skin on its gun, a character in both teams, gloves), OPEN ANOTHER and BACK. Tokens show as a coin, and say
    // so when the case rolled something the account had already.
    void DrawCaseResult(float x, float y, float w, float h, float ry)
    {
        string won = caseWin.Item, kind = KindOf(won), id = IdOf(won);
        var previewRect = new Rect(x + w / 2f - 240f, ry + 86f, 480f, 230f);
        System.Action equip = null;
        if (kind == TokensKind)
        {
            DrawTokenIcon(new Rect(previewRect.center.x - 60f, previewRect.y + 14f, 120f, 120f), TokenGrey);
            if (caseWin.Duplicate.Length > 0)
                Label(new Rect(x, previewRect.y + 150f, w, 34f), $"You already have {ItemName(caseWin.Duplicate)}", 22, Dim, TextAnchor.MiddleCenter);
        }
        else if (kind == CharacterSkins.ShopId)
        {
            preview.ShowCharacter(gm.Side == PlayerSide.Swat ? Team.Swat : Team.Terrorists, id);
            GUI.DrawTexture(previewRect, preview.Texture, ScaleMode.ScaleToFit);
            equip = () =>
            {
                CharacterSkins.Equip(Team.Terrorists, id);
                CharacterSkins.Equip(Team.Swat, id);
            };
        }
        else if (kind == GloveSkins.ShopId)
        {
            var gloves = KnownGlove(id);
            if (gloves != null)
            {
                preview.ShowGlove(gloves);
                GUI.DrawTexture(previewRect, preview.Texture, ScaleMode.ScaleToFit);
                equip = () => GloveSkins.Equip(gloves);
            }
            else DrawGloveIcon(new Rect(previewRect.center.x - 70f, previewRect.y + 30f, 140f, 140f), GloveColor(id, ItemColor(openingCase, won)));
        }
        else if (SkinOfItem(won, out var weapon) is WeaponSkin skin)
        {
            preview.Show(weapon, skin);
            GUI.DrawTexture(previewRect, preview.Texture, ScaleMode.ScaleToFit);
            equip = () => WeaponSkins.Equip(weapon, skin);
        }
        Label(new Rect(x, ry, w, 40f), "YOU GOT", 28, Gold, TextAnchor.MiddleCenter);
        string title = kind == TokensKind ? $"+{(caseWin.Prize > 0 ? caseWin.Prize.ToString() : id)} Tokens" : ItemName(won);
        Label(new Rect(x, ry + 40f, w, 40f), title, 32, ItemColor(openingCase, won), TextAnchor.MiddleCenter);
        int copies = Online.CopiesOf(won);
        if (copies > 1) Label(new Rect(x, previewRect.yMax + 18f, w, 30f), $"You have {copies} of these", 21, Color.white, TextAnchor.MiddleCenter);

        int buttons = equip != null ? 3 : 2;
        float bw = 280f, bx = x + w / 2f - (bw * buttons + 20f * (buttons - 1)) / 2f, by = y + h - 84f;
        if (equip != null)
        {
            if (Button(new Rect(bx, by, bw, 58f), "EQUIP", true, true, 24))
            {
                equip();
                SoundFX.Play(SoundFX.Buy, Vector3.zero, 0.8f, 1f, false);
                openingCase = null;
                preview.Hide();
            }
            bx += bw + 20f;
        }
        if (Button(new Rect(bx, by, bw, 58f), "OPEN ANOTHER", false, true, 22))
        {
            openingCase = null;
            preview.Hide();
        }
        if (Button(new Rect(bx + bw + 20f, by, bw, 58f), "BACK", false, true, 22))
        {
            openingCase = null;
            casesOpen = false;
            preview.Hide();
        }
    }

    void DrawCaseTile(Rect r, string item, bool won)
    {
        var color = ItemColor(openingCase, item);
        if (won) Glow(r, new Color(color.r, color.g, color.b, 0.6f), 16f);
        Round(r, new Color(0.08f, 0.085f, 0.1f, 0.97f), 12f);
        Fade(new Rect(r.x + 2f, r.yMax - 60f, r.width - 4f, 58f), new Color(color.r, color.g, color.b, 0.35f), up: true);
        Round(new Rect(r.x + 10f, r.yMax - 8f, r.width - 20f, 4f), color, 2f);
        string kind = KindOf(item), id = IdOf(item);
        bool character = kind == CharacterSkins.ShopId, gloves = kind == GloveSkins.ShopId, tokens = kind == TokensKind;
        if (character || gloves || tokens)
        {
            // A case with odds: a picture of the kind, the kind, and the character's or gloves' name or the Tokens.
            var icon = new Rect(r.center.x - 30f, r.y + 12f, 60f, 60f);
            if (character) DrawPersonIcon(icon, color);
            else if (gloves) DrawGloveIcon(icon, GloveColor(id, color));   // the White and LS gloves in their own colours
            else DrawTokenIcon(icon, color);
            FitLabel(new Rect(r.x + 8f, r.y + 76f, r.width - 16f, 30f), character ? "Character" : gloves ? "Gloves" : "Tokens", 19, Dim, TextAnchor.MiddleCenter);
            FitLabel(new Rect(r.x + 8f, r.y + 102f, r.width - 16f, 32f), gloves ? GloveName(id) : tokens ? "+" + id : id, 22, Color.white, TextAnchor.MiddleCenter);
        }
        else
        {
            // A skin; one this game does not have (yet) shows as a gun, with its weapon's name and the skin's id.
            var skin = SkinOfItem(item, out var weapon);
            if (skin != null && WeaponSkins.MaterialFor(skin, SkinPart.Main) != null)
            {
                DrawSwatch(new Rect(r.center.x - 52f, r.y + 18f, 48f, 48f), WeaponSkins.MaterialFor(skin, SkinPart.Main));
                DrawSwatch(new Rect(r.center.x + 4f, r.y + 18f, 48f, 48f), WeaponSkins.MaterialFor(skin, SkinPart.Grip));
            }
            else SkinChip(new Rect(r.center.x - 30f, r.y + 14f, 60f, 56f), skin, color);
            FitLabel(new Rect(r.x + 8f, r.y + 76f, r.width - 16f, 30f), weapon != null ? weapon.Name : kind, 19, Dim, TextAnchor.MiddleCenter);
            FitLabel(new Rect(r.x + 8f, r.y + 102f, r.width - 16f, 32f), skin != null ? skin.Name : id, 22, Color.white, TextAnchor.MiddleCenter);
        }
        Outline(r, new Color(color.r, color.g, color.b, won ? 1f : 0.45f), 12f);
    }

    // A character, drawn for its tile: a head over round shoulders.
    static void DrawPersonIcon(Rect r, Color color)
    {
        float s = Mathf.Min(r.width, r.height), x = r.center.x, top = r.center.y - s / 2f;
        Round(new Rect(x - s * 0.18f, top + s * 0.04f, s * 0.36f, s * 0.36f), color, s * 0.18f);
        Round(new Rect(x - s * 0.36f, top + s * 0.46f, s * 0.72f, s * 0.5f), color, s * 0.24f);
    }

    // Gloves, drawn for their tile: four fingers and a thumb on a palm, over a darker cuff.
    static void DrawGloveIcon(Rect r, Color color)
    {
        float s = Mathf.Min(r.width, r.height), left = r.center.x - s / 2f, top = r.center.y - s / 2f;
        float[] tips = { 0.14f, 0.05f, 0.09f, 0.2f };   // index, middle, ring and little finger
        for (int i = 0; i < tips.Length; i++)
            Round(new Rect(left + s * (0.3f + 0.14f * i), top + s * tips[i], s * 0.12f, s * (0.5f - tips[i])), color, s * 0.06f);
        Round(new Rect(left + s * 0.28f, top + s * 0.38f, s * 0.58f, s * 0.42f), color, s * 0.12f);   // the palm
        Round(new Rect(left + s * 0.08f, top + s * 0.42f, s * 0.28f, s * 0.14f), color, s * 0.07f);   // the thumb
        Round(new Rect(left + s * 0.26f, top + s * 0.78f, s * 0.62f, s * 0.18f), Color.Lerp(color, Color.black, 0.35f), s * 0.06f);
    }

    // A Token, drawn: a coin with a ring and a T.
    void DrawTokenIcon(Rect r, Color color)
    {
        float s = Mathf.Min(r.width, r.height);
        var coin = new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s);
        Round(coin, color, s / 2f);
        Outline(new Rect(coin.x + s * 0.12f, coin.y + s * 0.12f, s * 0.76f, s * 0.76f), new Color(1f, 1f, 1f, 0.55f), s * 0.38f);
        Text(coin, "T", Mathf.RoundToInt(s * 0.5f), new Color(0.1f, 0.11f, 0.13f, 0.9f), TextAnchor.MiddleCenter);
    }

    // A skin's colours as a square; a skin that is a model of its own (no colours to show): a gun (a knife, for a knife's
    // skin) in its rarity's colour.
    static void SkinChip(Rect r, WeaponSkin skin, Color rarity)
    {
        var material = skin != null ? WeaponSkins.MaterialFor(skin, SkinPart.Main) : null;
        if (material != null)
        {
            DrawSwatch(r, material);
            return;
        }
        Round(r, new Color(rarity.r, rarity.g, rarity.b, 0.18f), 8f);
        var inner = new Rect(r.x + r.width * 0.12f, r.y + r.height * 0.12f, r.width * 0.76f, r.height * 0.76f);
        if (skin != null && skin.WeaponId == WeaponData.Knife.Id) DrawKnifeIcon(inner, rarity);
        else Icons.Draw(inner, "gun", rarity);
    }

    // A knife, drawn level: a dark handle, a guard and a blade with a rounded point. (Not tilted: a turned GUI.matrix
    // would not follow the clipping of the reel and the market's lists.)
    static void DrawKnifeIcon(Rect r, Color color)
    {
        float s = Mathf.Min(r.width, r.height), left = r.center.x - s * 0.5f, mid = r.center.y;
        Round(new Rect(left, mid - s * 0.09f, s * 0.34f, s * 0.18f), Color.Lerp(color, Color.black, 0.4f), s * 0.07f);   // the handle
        Round(new Rect(left + s * 0.33f, mid - s * 0.18f, s * 0.07f, s * 0.36f), color, s * 0.03f);                        // the guard
        Round(new Rect(left + s * 0.4f, mid - s * 0.11f, s * 0.38f, s * 0.22f), color, s * 0.02f);                          // the blade
        Round(new Rect(left + s * 0.7f, mid - s * 0.11f, s * 0.3f, s * 0.15f), color, s * 0.075f);                          // its point
    }

    // Blue for the cheaper skins, purple, gold for the dearest.
    static Color RarityColor(int price) => price >= 700 ? RareGold : price >= 300 ? RareViolet : RareBlue;

    int PriceOfItem(string item)
    {
        var parts = item.Split('/');
        return parts.Length == 2 ? Online.PriceOf(parts[0], parts[1], 0) : 0;
    }

    bool OwnsItem(string item)
    {
        var parts = item.Split('/');
        return parts.Length == 2 && Online.Owns(parts[0], parts[1]);
    }

    /// <summary>An item's kind: "tokens", CharacterSkins.ShopId, GloveSkins.ShopId, else the weapon of a skin.</summary>
    static string KindOf(string item)
    {
        int slash = string.IsNullOrEmpty(item) ? -1 : item.IndexOf('/');
        return slash > 0 ? item.Substring(0, slash) : "";
    }

    static string IdOf(string item)
    {
        int slash = string.IsNullOrEmpty(item) ? -1 : item.IndexOf('/');
        return slash > 0 ? item.Substring(slash + 1) : "";
    }

    /// <summary>An item as the game names it: "M4A1 | Ice", "Grinch", "Ice gloves", "Sticker A", "+250 Tokens", "Gold wrap". One this
    /// game does not know shows as the server names it ("rpg/Future"), or with the id for the name it lacks.</summary>
    static string ItemName(string item)
    {
        string kind = KindOf(item), id = IdOf(item);
        if (kind.Length == 0 || id.Length == 0) return item ?? "";
        if (kind == CharacterSkins.ShopId) return id;
        if (kind == GloveSkins.ShopId) return $"{GloveName(id)} gloves";
        if (kind == TokensKind) return $"+{id} Tokens";
        if (kind == WrapKind) return $"{id} wrap";
        if (kind == StickerKind) return IsStickerLetter(id) ? $"Sticker {id}" : item;
        var skin = SkinOfItem(item, out var weapon);
        return weapon != null ? $"{weapon.Name} | {(skin != null ? skin.Name : id)}" : item;
    }

    /// <summary>The skin a case names ("weapon/skin"), and its weapon; null when this game has no such skin.</summary>
    static WeaponSkin SkinOfItem(string item, out WeaponData weapon)
    {
        weapon = null;
        if (string.IsNullOrEmpty(item)) return null;
        var parts = item.Split('/');
        if (parts.Length != 2) return null;
        weapon = WeaponById(parts[0]);
        return weapon != null ? WeaponSkins.For(weapon).Find(s => s.Id == parts[1]) : null;
    }

    /// <summary>The weapon with this id as the server names it ("ak47"), or null (an item that is no weapon's skin).</summary>
    static WeaponData WeaponById(string id) =>
        string.IsNullOrEmpty(id) ? null : System.Array.Find(WeaponData.All, w => string.Equals(w.Id, id, System.StringComparison.OrdinalIgnoreCase));

    /// <summary>The gloves with this id, or null for gloves this game does not know (GloveSkins.Find gives the default
    /// ones then).</summary>
    static GloveSkin KnownGlove(string id)
    {
        var gloves = string.IsNullOrEmpty(id) ? null : GloveSkins.Find(id);
        return gloves != null && string.Equals(gloves.Id, id, System.StringComparison.OrdinalIgnoreCase) ? gloves : null;
    }

    /// <summary>The gloves' name ("LS"), or their id for gloves this game does not know.</summary>
    static string GloveName(string id) => KnownGlove(id)?.Name ?? id;

    /// <summary>The colour a picture of these gloves is drawn in: the White box's white, the LS box's cyan; else
    /// <paramref name="otherwise"/> (the rarity's, as the Ice gloves always were).</summary>
    static Color GloveColor(string id, Color otherwise) =>
        id != null && GloveTints.TryGetValue(id.ToLowerInvariant(), out var tint) ? tint : otherwise;
}

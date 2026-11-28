using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// "HOW TO PLAY" tutorial opened from the main menu: a paged, text-based guide to the rules, roles
/// and controls in the same pixel style as the pause menu, each page with a little pixel-art picture.
/// Arrow keys / A-D flip pages, Esc closes.
/// </summary>
public partial class MultiplayerMenuUI
{
    struct TutorialPage
    {
        public string Title;
        public string Body;
        public string[][] Pictures;
        public string[] Captions;
    }

    GameObject _tutorialRoot;
    TMP_Text _tutTitle, _tutBody, _tutPageText;
    Image[] _tutPics;
    TMP_Text[] _tutCaptions;
    Button _tutPrev, _tutNext;
    int _tutPage;
    Button _tutorialMenuButton;

    // ------------------------------------------------------------------ Pages

    static readonly string[] PicChair =
    {
        "................",
        "..kkkkkkkkk.....",
        "..kbbbbbbbk.....",
        "..kbBbbbbbk.....",
        "..kbBbbbbbk.....",
        "..kbbbbbbbk.....",
        "..kbbbbbbbk.....",
        "..kbbbbbbbkkkkk.",
        "..kbbbbbbbbbbbk.",
        "..kBBBBBBBBBBBk.",
        "..kkkkkkkkkkkkk.",
        "..knk......knk..",
        "..knk......knk..",
        "..knk......knk..",
        "..kkk......kkk..",
        "................",
    };

    static readonly string[] PicSeeker =
    {
        "......kkkk......",
        ".....kssssk.....",
        ".....kskksk.....",
        ".....kssssk.....",
        "......kkkk......",
        "....krrrrrrk....",
        "...krrrrrrrrkkkk",
        "...krkrrrrkrgggk",
        "...krkrrrrkrkkkk",
        "...kskrrrrksk...",
        "....kkddddkk....",
        ".....kddddk.....",
        ".....kdkkdk.....",
        ".....kdk.kdk....",
        "....kkdk.kdkk...",
        "....kkkk.kkkk...",
    };

    static readonly string[] PicHider =
    {
        "......kkkk......",
        ".....kssssk.....",
        ".....kskksk.....",
        ".....kssssk.....",
        "......kkkk......",
        "....kccccccck...",
        "...kcccccccccck.",
        "...kckcccccckck.",
        "...kckcccccckck.",
        "...kskcccccksk..",
        "....kknnnnkk....",
        ".....knnnnk.....",
        ".....knkknk.....",
        ".....knk.knk....",
        "....kknk.knkk...",
        "....kkkk.kkkk...",
    };

    static readonly string[] PicWhistle =
    {
        "................",
        "...........k....",
        ".........k...k..",
        "..........k.....",
        "....kkkkkkk.....",
        "...kyyyyyyyk....",
        "..kyykkyyyyykkk.",
        "..kyykkyyyyyyyk.",
        "..kyyyyyyyyykkk.",
        "...kyyyyyyyk....",
        "....kkkkkkk.....",
        "................",
        "...w..w...w..w..",
        "....w..w...w....",
        "...w..w...w..w..",
        "................",
    };

    static readonly string[] PicBeacon =
    {
        "......cccc......",
        "......cwwc......",
        "......cwwc......",
        ".....ccwwcc.....",
        ".....cwwwwc.....",
        ".....cwwwwc.....",
        "....ccwwwwcc....",
        "....cwwwwwwc....",
        "....cwwwwwwc....",
        "...ccwwwwwwcc...",
        "...kkkkkkkkkk...",
        "..kyyyyyyyyyyk..",
        "..kyokyokyokyk..",
        "..kyyyyyyyyyyk..",
        "...kkkkkkkkkk...",
        "................",
    };

    static readonly string[] PicFridge =
    {
        "...kkkkkkkkkk...",
        "...kllllllllk...",
        "...kllllllkgk...",
        "...kllllllkgk...",
        "...kllllllllk...",
        "...kkkkkkkkkk...",
        "...kllllllllk...",
        "...kllllllkgk...",
        "...kllllllkgk...",
        "...kllGGGlllk...",
        "...kllGwGlllk...",
        "...kllGGGlllk...",
        "...kllllllllk...",
        "...kllllllllk...",
        "...kkkkkkkkkk...",
        "....kk....kk....",
    };

    static readonly string[] PicGhost =
    {
        "................",
        ".....kkkkkk.....",
        "....kwwwwwwk....",
        "...kwwwwwwwwk...",
        "...kwwkwwkwwk...",
        "...kwwkwwkwwk...",
        "...kwwwwwwwwk...",
        "...kwwwkkwwwk...",
        "...kwwwwwwwwk...",
        "...kwwwwwwwwk...",
        "...kwwwwwwwwk...",
        "...kwwwwwwwwk...",
        "...kwkwwkwwkk...",
        "...kk.kk.kk.k...",
        "................",
        "................",
    };

    static readonly string[] PicMouse =
    {
        "................",
        ".....kkkkkk.....",
        "....kwwwkwwwk...",
        "...kwwwwkwwwwk..",
        "...krrrrkbbbbk..",
        "...krrrrkbbbbk..",
        "...kkkkkkkkkkk..",
        "...kwwwwwwwwwk..",
        "...kwwwwwwwwwk..",
        "...kwwwwwwwwwk..",
        "...kwwwwwwwwwk..",
        "...kwwwwwwwwwk..",
        "....kwwwwwwwk...",
        ".....kkkkkkk....",
        "................",
        "................",
    };

    static readonly string[] PicKeys =
    {
        "................",
        "......kkkkk.....",
        "......kwwwk.....",
        "......kwkwk.....",
        "......kwwwk.....",
        ".kkkkkkkkkkkkkk.",
        ".kwwwkwwwkwwwwk.",
        ".kwkwkwkwkwkwwk.",
        ".kwwwkwwwkwwwwk.",
        ".kkkkkkkkkkkkkk.",
        "................",
        ".kkkkkkkkkkkkkk.",
        ".kyyyyyyyyyyyyk.",
        ".kyyyyyyyyyyyyk.",
        ".kkkkkkkkkkkkkk.",
        "................",
    };

    static readonly string[] PicSignal =
    {
        "................",
        "................",
        "............GG..",
        "............GG..",
        ".........GG.GG..",
        ".........GG.GG..",
        "......GG.GG.GG..",
        "......GG.GG.GG..",
        "...GG.GG.GG.GG..",
        "...GG.GG.GG.GG..",
        "................",
        "..kkkkkkkkkkkk..",
        "..kyyyyyyyyyyk..",
        "..kykkkkkkkkyk..",
        "..kkkkkkkkkkkk..",
        "................",
    };

    static TutorialPage[] s_tutorialPages;

    static TutorialPage[] TutorialPages => s_tutorialPages ??= new[]
    {
        new TutorialPage
        {
            Title = "WELCOME TO LARP SEEK",
            Pictures = new[] { PicHider, PicSeeker },
            Captions = new[] { "HIDER", "SEEKER" },
            Body =
                "A hide-and-seek party game.\n\n" +
                "<color=#5AD8FF>HIDERS</color> disguise themselves as props around the map and " +
                "try to power up the two <color=#FFD126>BEACONS</color>.\n\n" +
                "<color=#FF7A5A>SEEKERS</color> (shown in red) hunt them down with a pistol.\n\n" +
                "<color=#66FF88>HIDERS WIN</color> when the beacons have been held for " + $"{NetworkMatchState.BeaconTargetSeconds:0}" + " seconds in total.\n" +
                "<color=#FF7A5A>SEEKERS WIN</color> when every Hider is down, or when the match clock runs out."
        },
        new TutorialPage
        {
            Title = "HOW A MATCH WORKS",
            Pictures = new[] { PicSignal },
            Captions = new[] { "LOBBY" },
            Body =
                "<color=#FFD126>1. LOBBY</color>  Everyone waits inside the map. The host picks the rules " +
                "(hide time, seeker vision, speeds, match length, how many Seekers...).\n\n" +
                "<color=#FFD126>2. HIDE PHASE</color>  Seekers are frozen and blind while Hiders scatter and disguise.\n\n" +
                "<color=#FFD126>3. THE HUNT</color>  The clock starts. Hiders work the beacons, Seekers search.\n\n" +
                "<color=#FFD126>4. RESULTS</color>  Scoreboard. The host can press REMATCH to play again " +
                "with the same people - no new code needed."
        },
        new TutorialPage
        {
            Title = "HIDER: DISGUISES",
            Pictures = new[] { PicChair },
            Captions = new[] { "LMB ON A PROP" },
            Body =
                "Hiders play in third person so you can see yourself.\n\n" +
                "<color=#FFD126>LEFT CLICK</color> a prop (chair, bin, dispenser...) to become it.\n" +
                "<color=#FFD126>R</color> turns you back into a human.\n\n" +
                "A disguise only lasts <color=#FFD126>DISGUISE TIME</color> seconds (host setting). When it runs out " +
                "you pop back into a human and can't use that prop again for a while - pick a different one!\n\n" +
                "<color=#FFD126>E</color> (standing still) = spectate: look around freely without moving your body."
        },
        new TutorialPage
        {
            Title = "HIDER: TRICKS",
            Pictures = new[] { PicWhistle },
            Captions = new[] { "F = WHISTLE" },
            Body =
                "<color=#FFD126>F</color>  Whistle for <color=#66FF88>+10 points</color>. Seekers hear it if they are close!\n" +
                "Every Hider also whistles automatically every 30 seconds - keep moving.\n\n" +
                "<color=#FFD126>RIGHT CLICK</color>  Drop a decoy copy of your disguise (max 2) to fool the Seeker.\n\n" +
                "<color=#FFD126>JUMP ON A SEEKER'S HEAD</color>  Flashbang! The Seeker is blinded for 5 seconds.\n\n" +
                "Hiders talk on a private <color=#5AD8FF>HIDER RADIO</color> - Seekers can't hear it."
        },
        new TutorialPage
        {
            Title = "THE BEACONS",
            Pictures = new[] { PicBeacon },
            Captions = new[] { "BEACON A / B" },
            Body =
                "There are two beacons, <color=#FFD126>A</color> and <color=#FFD126>B</color>. Stand inside a beacon's " +
                "light to power it - it hums while it charges.\n\n" +
                "Time spent on either beacon adds up. Reach " + $"{NetworkMatchState.BeaconTargetSeconds:0}" + " seconds and the Hiders win.\n\n" +
                "Beacons <color=#FFD126>JUMP TO A NEW SPOT</color> every few seconds (BEACON MOVE setting). " +
                "The HUD shows \"MOVE IN Ns\" and your minimap shows where they are."
        },
        new TutorialPage
        {
            Title = "THE SEEKER",
            Pictures = new[] { PicSeeker },
            Captions = new[] { "LMB = SHOOT" },
            Body =
                "Seekers play in first person and are drawn in <color=#FF7A5A>RED</color>.\n\n" +
                "<color=#FFD126>LEFT CLICK</color>  Shoot. The pistol has to reload between shots (SEEKER RELOAD).\n" +
                "Hit a Hider to take them down.\n\n" +
                "Your view is short: far away things turn into big blurry pixels and fog, and sharpen as " +
                "you walk closer. Listen for whistles and watch for props that move!\n\n" +
                "Guard the beacons - that's where the Hiders have to go."
        },
        new TutorialPage
        {
            Title = "DOWNED & REVIVE",
            Pictures = new[] { PicGhost, PicFridge },
            Captions = new[] { "SPECTATOR", "TUCK SHOP FRIDGE" },
            Body =
                "A downed Hider becomes a flying spectator:\n" +
                "<color=#FFD126>WASD</color> fly,  <color=#FFD126>SPACE / CTRL</color> up / down,  <color=#FFD126>SHIFT</color> faster.\n" +
                "<color=#FFD126>F</color>  Fake whistle to confuse the Seeker (no points).\n\n" +
                "Teammates who are still up can revive you: stand in the circle at the " +
                "<color=#66FF88>TUCK SHOP FRIDGE</color> for " + $"{NetworkMatchState.ReviveTargetSeconds:0}" + " seconds.\n\n" +
                "The top-right list shows who is alive and who is down."
        },
        new TutorialPage
        {
            Title = "CONTROLS",
            Pictures = new[] { PicKeys, PicMouse },
            Captions = new[] { "KEYBOARD", "MOUSE" },
            Body =
                "WASD / ARROWS<pos=48%>Move\n" +
                "SHIFT<pos=48%>Sprint\n" +
                "SPACE<pos=48%>Jump\n" +
                "LEFT CLICK<pos=48%>Disguise / Shoot\n" +
                "RIGHT CLICK<pos=48%>Decoy (Hider)\n" +
                "R<pos=48%>Back to human\n" +
                "F<pos=48%>Whistle\n" +
                "E<pos=48%>Spectate (Hider)\n" +
                "V (hold)<pos=48%>Push to talk\n" +
                "B / M<pos=48%>Mic / speaker on-off\n" +
                "TAB (lobby)<pos=48%>Walk around / lobby\n" +
                "ESC<pos=48%>Pause menu\n" +
                "F7<pos=48%>Scanlines on / off"
        },
        new TutorialPage
        {
            Title = "PLAYING TOGETHER",
            Pictures = new[] { PicSignal },
            Captions = new[] { "ONLINE" },
            Body =
                "<color=#FFD126>HOST ONLINE</color>  Creates a lobby and shows a 5-letter code. Share it with friends.\n\n" +
                "<color=#FFD126>JOIN BY CODE</color>  Type a friend's code to join their lobby from anywhere.\n\n" +
                "<color=#FFD126>LAN</color>  Play with people on the same Wi-Fi using the host's IP.\n\n" +
                "<color=#FFD126>SOLO</color>  Practice alone (press H to swap between Hider and Seeker).\n\n" +
                "Your ping is shown bottom-right. If the connection hiccups the game keeps going and reconnects."
        },
    };

    // ------------------------------------------------------------------ Main menu button

    void SetupTutorialButton()
    {
        if (_tutorialMenuButton != null || openControlsModalButton == null) return;
        var src = openControlsModalButton.gameObject;
        var go = Instantiate(src, src.transform.parent, false);
        go.name = "TutorialButton";
        go.transform.SetSiblingIndex(src.transform.GetSiblingIndex()); // just above CONTROLS
        _tutorialMenuButton = go.GetComponent<Button>();
        _tutorialMenuButton.onClick = new Button.ButtonClickedEvent();
        AddClick(_tutorialMenuButton, () => OpenTutorial(0));
        // Menu buttons carry a hover "Indicator" arrow and the "Label": only rename the label.
        foreach (var t in go.GetComponentsInChildren<TMP_Text>(true))
            if (t.name == "Label" || t.text.ToUpperInvariant().Contains("CONTROL")) t.text = "TUTORIAL";
    }

    // ------------------------------------------------------------------ Open / close / paging

    void OpenTutorial(int page)
    {
        OpenSubModal(null);
        if (_tutorialRoot == null) BuildTutorial();
        _tutorialRoot.SetActive(true);
        _tutorialRoot.transform.SetAsLastSibling();
        ShowTutorialPage(page);
    }

    void CloseTutorial()
    {
        if (_tutorialRoot != null) _tutorialRoot.SetActive(false);
    }

    void ShowTutorialPage(int page)
    {
        var pages = TutorialPages;
        _tutPage = Mathf.Clamp(page, 0, pages.Length - 1);
        var p = pages[_tutPage];
        _tutTitle.text = p.Title;
        _tutBody.text = p.Body;
        _tutPageText.text = $"{_tutPage + 1} / {pages.Length}";
        for (int i = 0; i < _tutPics.Length; i++)
        {
            bool on = p.Pictures != null && i < p.Pictures.Length;
            _tutPics[i].transform.parent.gameObject.SetActive(on);
            if (!on) continue;
            _tutPics[i].sprite = ColorPixelArt(p.Pictures[i]);
            _tutCaptions[i].text = p.Captions != null && i < p.Captions.Length ? p.Captions[i] : "";
        }
        // One picture: centre it in the picture column.
        bool two = p.Pictures != null && p.Pictures.Length > 1;
        ((RectTransform)_tutPics[0].transform.parent).anchoredPosition = new Vector2(0f, two ? 112f : 0f);
        ((RectTransform)_tutPics[1].transform.parent).anchoredPosition = new Vector2(0f, -112f);
        _tutPrev.interactable = _tutPage > 0;
        var nextLabel = _tutNext.GetComponentInChildren<TMP_Text>(true);
        if (nextLabel != null) nextLabel.text = _tutPage < pages.Length - 1 ? "NEXT >" : "DONE";
    }

    void UpdateTutorial(MultiplayerSessionManager mgr)
    {
        if (_tutorialRoot == null || !_tutorialRoot.activeSelf) return;
        // Only lives on the main menu.
        if (mgr != null && mgr.ConnectionMode != SessionConnectionMode.None) { CloseTutorial(); return; }

        bool left = false, right = false, esc = false;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            left = kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame;
            right = kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame;
            esc = kb.escapeKey.wasPressedThisFrame;
        }
#else
        left = Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A);
        right = Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D);
        esc = Input.GetKeyDown(KeyCode.Escape);
#endif
        if (esc) CloseTutorial();
        else if (left && _tutPage > 0) ShowTutorialPage(_tutPage - 1);
        else if (right && _tutPage < TutorialPages.Length - 1) ShowTutorialPage(_tutPage + 1);
    }

    void OnTutorialNext()
    {
        if (_tutPage >= TutorialPages.Length - 1) CloseTutorial();
        else ShowTutorialPage(_tutPage + 1);
    }

    // ------------------------------------------------------------------ Build (pause-menu pixel style)

    void BuildTutorial()
    {
        _tutorialRoot = new GameObject("TutorialPanel", typeof(RectTransform), typeof(Image));
        var root = (RectTransform)_tutorialRoot.transform;
        root.SetParent(transform, false);
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        var dim = _tutorialRoot.GetComponent<Image>();
        dim.color = new Color(0.02f, 0.02f, 0.05f, 0.78f);
        dim.raycastTarget = true;

        const float W = 1240f, H = 700f;
        var card = NewRect("TutorialCard", root, Vector2.zero, new Vector2(W, H), new Vector2(0.5f, 0.5f));
        var cardImg = card.gameObject.AddComponent<Image>();
        if (_sprCard != null) SetSprite(cardImg, _sprCard); else cardImg.color = new Color(0.06f, 0.09f, 0.15f, 0.97f);

        // Coral header bar with the page title (like the pause menu's header).
        var header = NewRect("Header", card, new Vector2(0f, -22f), new Vector2(W - 56f, 70f), new Vector2(0.5f, 1f));
        var hImg = header.gameObject.AddComponent<Image>();
        if (_sprCoral != null) SetSprite(hImg, _sprCoral); else hImg.color = new Color(0.85f, 0.35f, 0.3f);
        var kicker = MakeTutText(header, "Kicker", new Vector2(26f, 0f), new Vector2(330f, 70f), 13f, TextAlignmentOptions.MidlineLeft);
        kicker.text = "HOW TO PLAY";
        kicker.color = new Color(_headerTextColor.r, _headerTextColor.g, _headerTextColor.b, 0.75f);
        ((RectTransform)kicker.transform).anchorMin = ((RectTransform)kicker.transform).anchorMax = ((RectTransform)kicker.transform).pivot = new Vector2(0f, 0.5f);
        _tutTitle = MakeTutText(header, "Title", Vector2.zero, new Vector2(W - 400f, 70f), 22f, TextAlignmentOptions.Center);
        _tutTitle.color = _headerTextColor;

        // Picture column (left) with up to two framed pixel-art pictures.
        var picCol = NewRect("Pictures", card, new Vector2(40f + 160f, -48f), new Vector2(320f, 480f), new Vector2(0f, 0.5f));
        picCol.pivot = new Vector2(0.5f, 0.5f);
        picCol.anchoredPosition = new Vector2(40f + 160f, -12f);
        _tutPics = new Image[2];
        _tutCaptions = new TMP_Text[2];
        for (int i = 0; i < 2; i++)
        {
            var frame = NewRect("PictureFrame" + i, picCol, Vector2.zero, new Vector2(240f, 210f), new Vector2(0.5f, 0.5f));
            var fImg = frame.gameObject.AddComponent<Image>();
            if (_sprBar != null) SetSprite(fImg, _sprBar); else fImg.color = new Color(0f, 0f, 0f, 0.4f);
            fImg.raycastTarget = false;
            var pic = NewRect("Picture", frame, new Vector2(0f, 14f), new Vector2(144f, 144f), new Vector2(0.5f, 0.5f));
            var pImg = pic.gameObject.AddComponent<Image>();
            pImg.preserveAspect = true;
            pImg.raycastTarget = false;
            _tutPics[i] = pImg;
            var cap = MakeTutText(frame, "Caption", new Vector2(0f, -82f), new Vector2(230f, 30f), 12f, TextAlignmentOptions.Center);
            cap.color = new Color(1f, 0.85f, 0.3f);
            _tutCaptions[i] = cap;
        }

        // Body text (right).
        var bodyFrame = NewRect("BodyFrame", card, new Vector2(-40f, -12f), new Vector2(W - 440f, 440f), new Vector2(1f, 0.5f));
        var bImg = bodyFrame.gameObject.AddComponent<Image>();
        if (_sprBar != null) SetSprite(bImg, _sprBar); else bImg.color = new Color(0f, 0f, 0f, 0.4f);
        bImg.raycastTarget = false;
        _tutBody = MakeTutText(bodyFrame, "Body", Vector2.zero, new Vector2(W - 440f - 56f, 440f - 40f), 16f, TextAlignmentOptions.TopLeft);
        _tutBody.enableAutoSizing = true; _tutBody.fontSizeMin = 10f; _tutBody.fontSizeMax = 16f;
        _tutBody.lineSpacing = 18f;
        _tutBody.textWrappingMode = TextWrappingModes.Normal;
        _tutBody.color = Color.white;

        // Footer: < PREV   n / N   NEXT >   CLOSE
        _tutPrev = CreateRuntimeButton(card, "TutorialPrev", "< PREV", new Vector2(220f, 56f));
        PlaceBottom(_tutPrev, new Vector2(-(W * 0.5f) + 40f + 110f, 24f));
        AddClick(_tutPrev, () => ShowTutorialPage(_tutPage - 1));
        if (_sprCoral != null) SetSprite(_tutPrev.GetComponent<Image>(), _sprCoral);

        _tutNext = CreateRuntimeButton(card, "TutorialNext", "NEXT >", new Vector2(220f, 56f));
        PlaceBottom(_tutNext, new Vector2(70f, 24f));
        AddClick(_tutNext, OnTutorialNext);
        if (_sprCoral != null) SetSprite(_tutNext.GetComponent<Image>(), _sprCoral);

        var close = CreateRuntimeButton(card, "TutorialClose", "CLOSE", new Vector2(200f, 56f));
        PlaceBottom(close, new Vector2((W * 0.5f) - 40f - 100f, 24f));
        AddClick(close, CloseTutorial);
        if (_sprQuit != null) SetSprite(close.GetComponent<Image>(), _sprQuit);

        var pageRt = NewRect("PageNumber", card, new Vector2(-200f, 24f + 28f), new Vector2(260f, 56f), new Vector2(0.5f, 0f));
        pageRt.pivot = new Vector2(0.5f, 0.5f);
        _tutPageText = MakeTutText(pageRt, "Text", Vector2.zero, new Vector2(260f, 56f), 16f, TextAlignmentOptions.Center);
        _tutPageText.color = new Color(0.75f, 0.85f, 1f);

        // Key hint sits in the gap between the content frames (bottom edge ~118 px) and the buttons (top ~80 px).
        var hint = NewRect("KeysHint", card, new Vector2(0f, 99f), new Vector2(W - 80f, 22f), new Vector2(0.5f, 0f));
        hint.pivot = new Vector2(0.5f, 0.5f);
        var hintText = MakeTutText(hint, "Text", Vector2.zero, new Vector2(W - 80f, 22f), 10f, TextAlignmentOptions.Center);
        hintText.text = "<color=#9FB4CC>ARROW KEYS / A-D TO TURN PAGES   ESC TO CLOSE</color>";
    }

    static void PlaceBottom(Button b, Vector2 pos)
    {
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = pos;
        var le = b.GetComponent<LayoutElement>();
        if (le != null) le.ignoreLayout = true;
    }

    static RectTransform NewRect(string name, Transform parent, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    TMP_Text MakeTutText(RectTransform parent, string name, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        var rt = NewRect(name, parent, pos, size, new Vector2(0.5f, 0.5f));
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (PixelFont != null) t.font = PixelFont;
        t.fontSize = fontSize;
        t.alignment = align;
        t.richText = true;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    // ------------------------------------------------------------------ Colour pixel art

    static readonly System.Collections.Generic.Dictionary<string[], Sprite> s_artCache = new();

    /// <summary>16x16 colour pixel art from character maps (see palette below), point-filtered.</summary>
    static Sprite ColorPixelArt(string[] rows)
    {
        if (s_artCache.TryGetValue(rows, out var cached) && cached != null) return cached;
        int h = rows.Length, w = 0;
        foreach (var r in rows) w = Mathf.Max(w, r.Length);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            string row = rows[h - 1 - y];
            for (int x = 0; x < w; x++)
                px[y * w + x] = Palette(x < row.Length ? row[x] : '.');
        }
        tex.SetPixels32(px);
        tex.Apply();
        var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        s_artCache[rows] = s;
        return s;
    }

    static Color32 Palette(char c) => c switch
    {
        'k' => new Color32(16, 16, 24, 255),     // outline
        'w' => new Color32(240, 240, 240, 255),  // white
        'l' => new Color32(196, 204, 214, 255),  // light grey
        'g' => new Color32(110, 116, 126, 255),  // grey
        'r' => new Color32(232, 30, 24, 255),    // seeker red
        'd' => new Color32(110, 12, 12, 255),    // dark red
        's' => new Color32(222, 170, 132, 255),  // skin
        'b' => new Color32(40, 96, 170, 255),    // blue
        'B' => new Color32(70, 140, 220, 255),   // light blue
        'n' => new Color32(28, 36, 58, 255),     // navy
        'c' => new Color32(90, 216, 255, 255),   // cyan
        'y' => new Color32(255, 209, 38, 255),   // yellow
        'o' => new Color32(255, 130, 30, 255),   // orange
        'G' => new Color32(102, 255, 136, 255),  // green
        _ => new Color32(0, 0, 0, 0)
    };
}

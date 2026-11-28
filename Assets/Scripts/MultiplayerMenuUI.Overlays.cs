using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Extra runtime overlays: end-of-match scoreboard + rematch buttons, the alive/downed roster
/// (top-right), the pre-match lobby "walk around the map" mode (TAB), the disguise-refused toast and
/// the "connection unstable" warning.
/// </summary>
public partial class MultiplayerMenuUI
{
    // ------------------------------------------------------------------ Shared: runtime button

    /// <summary>Button in the menu's pixel style (cloned from the pause menu's button when available).</summary>
    Button CreateRuntimeButton(Transform parent, string name, string label, Vector2 size)
    {
        var template = disconnectButton != null ? disconnectButton : resumeButton;
        GameObject go;
        if (template != null)
        {
            go = Instantiate(template.gameObject, parent, false);
            go.SetActive(true);
        }
        else
        {
            go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            if (_sprCoral != null) SetSprite(img, _sprCoral); else img.color = new Color(0.85f, 0.35f, 0.3f);
            var lgo = new GameObject("Label", typeof(RectTransform));
            var lrt = (RectTransform)lgo.transform;
            lrt.SetParent(go.transform, false);
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var t = lgo.AddComponent<TextMeshProUGUI>();
            if (PixelFont != null) t.font = PixelFont;
            t.alignment = TextAlignmentOptions.Center;
            t.fontSize = 18f;
        }
        go.name = name;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = size;
        var btn = go.GetComponent<Button>();
        btn.onClick = new Button.ButtonClickedEvent();
        btn.interactable = true;
        var label2 = go.GetComponentInChildren<TMP_Text>(true);
        if (label2 != null) label2.text = label;
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = size.y;
        le.preferredWidth = size.x;
        if (go.GetComponent<MenuHoverHighlight>() == null)
        {
            var hl = go.AddComponent<MenuHoverHighlight>();
            hl.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            hl.labelHighlightColor = new Color(1f, 0.9f, 0.45f);
        }
        return btn;
    }

    // ------------------------------------------------------------------ Scoreboard

    TMP_Text _scoreboardText;

    void BuildScoreboard()
    {
        if (hudMatchOverPanel == null) return;
        if (_scoreboardText == null)
        {
            var card = hudMatchOverPanel.transform.Find("MatchOverPanel_Card") ?? hudMatchOverPanel.transform;
            var go = new GameObject("Scoreboard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var rt = (RectTransform)go.transform;
            rt.SetParent(card, false);
            rt.sizeDelta = new Vector2(620f, 260f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 260f; le.minHeight = 200f; le.preferredWidth = 620f;
            var bg = go.GetComponent<Image>();
            if (_sprBar != null) { bg.sprite = _sprBar; bg.type = Image.Type.Sliced; bg.color = Color.white; }
            else bg.color = new Color(0f, 0f, 0f, 0.45f);
            bg.raycastTarget = false;

            // Keep it above the buttons (just after the subtitle).
            int idx = hudMatchOverSubtitleText != null && hudMatchOverSubtitleText.transform.parent == card
                ? hudMatchOverSubtitleText.transform.GetSiblingIndex() + 1 : card.childCount - 1;
            rt.SetSiblingIndex(Mathf.Clamp(idx, 0, card.childCount - 1));

            var tgo = new GameObject("ScoreboardText", typeof(RectTransform));
            var trt = (RectTransform)tgo.transform;
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(18f, 12f); trt.offsetMax = new Vector2(-18f, -12f);
            var t = tgo.AddComponent<TextMeshProUGUI>();
            if (PixelFont != null) t.font = PixelFont;
            t.fontSize = 15f; t.enableAutoSizing = true; t.fontSizeMin = 9f; t.fontSizeMax = 15f;
            t.lineSpacing = 14f;
            t.alignment = TextAlignmentOptions.TopLeft;
            t.richText = true;
            t.raycastTarget = false;
            _scoreboardText = t;
        }
        RefreshScoreboard();
    }

    readonly List<NetworkPlayerController> _sorted = new();

    void RefreshScoreboard()
    {
        if (_scoreboardText == null) return;
        _sorted.Clear();
        foreach (var p in NetworkPlayerController.ActivePlayers) if (p != null) _sorted.Add(p);
        _sorted.Sort((a, b) => b.Score.Value.CompareTo(a.Score.Value));

        var sb = new StringBuilder();
        sb.Append("<color=#9FB4CC>#<pos=7%>PLAYER<pos=50%>ROLE<pos=70%>STATUS<pos=88%>SCORE</color>\n");
        for (int i = 0; i < _sorted.Count; i++)
        {
            var p = _sorted[i];
            bool seeker = p.CurrentRole == PlayerRole.Hunter;
            string name = p.DisplayName;
            if (name.Length > 14) name = name.Substring(0, 14);
            string me = p.IsLocalControlled ? " <color=#FFD126>(YOU)</color>" : "";
            string role = seeker ? "<color=#FF7A5A>SEEKER</color>" : "<color=#5AD8FF>HIDER</color>";
            string status = seeker ? "-" : (p.IsEliminated.Value ? "<color=#FF5A4A>DOWN</color>" : "<color=#66FF88>ALIVE</color>");
            string medal = i == 0 ? "<color=#FFD126>1</color>" : (i + 1).ToString();
            sb.Append($"{medal}<pos=7%>{name}{me}<pos=50%>{role}<pos=70%>{status}<pos=88%><b>{p.Score.Value}</b>\n");
        }
        _scoreboardText.text = sb.ToString();
    }

    // ------------------------------------------------------------------ Rematch (end screen)

    GameObject _rematchRow;
    Button _rematchButton, _lobbyButton;
    TMP_Text _rematchWaitText;

    void EnsureRematchButtons()
    {
        if (_rematchRow != null || hudMatchOverPanel == null) return;
        var card = hudMatchOverPanel.transform.Find("MatchOverPanel_Card") ?? hudMatchOverPanel.transform;

        _rematchRow = new GameObject("RematchRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        var rowRt = (RectTransform)_rematchRow.transform;
        rowRt.SetParent(card, false);
        rowRt.sizeDelta = new Vector2(620f, 56f);
        var hlg = _rematchRow.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 16f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = false; hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = false;
        var le = _rematchRow.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = 56f;
        le.preferredWidth = 620f;

        _rematchButton = CreateRuntimeButton(rowRt, "RematchButton", "REMATCH", new Vector2(300f, 56f));
        AddClick(_rematchButton, OnRematchClicked);
        _lobbyButton = CreateRuntimeButton(rowRt, "BackToLobbyButton", "LOBBY", new Vector2(220f, 56f));
        AddClick(_lobbyButton, OnBackToLobbyClicked);

        var wgo = new GameObject("RematchWaitText", typeof(RectTransform));
        var wrt = (RectTransform)wgo.transform;
        wrt.SetParent(rowRt, false);
        wrt.sizeDelta = new Vector2(600f, 56f);
        _rematchWaitText = wgo.AddComponent<TextMeshProUGUI>();
        if (PixelFont != null) _rematchWaitText.font = PixelFont;
        _rematchWaitText.fontSize = 14f;
        _rematchWaitText.alignment = TextAlignmentOptions.Center;
        _rematchWaitText.color = new Color(0.62f, 0.71f, 0.8f);
        _rematchWaitText.raycastTarget = false;
        _rematchWaitText.text = "WAITING FOR THE HOST TO START A REMATCH...";

        // Sit just above "BACK TO MENU".
        if (_matchOverMenuButton != null && _matchOverMenuButton.transform.parent == card)
            rowRt.SetSiblingIndex(_matchOverMenuButton.transform.GetSiblingIndex());
        hudMatchOverPanel.transform.SetAsLastSibling();
    }

    void UpdateRematchButtons()
    {
        if (_rematchRow == null) return;
        var mgr = MultiplayerSessionManager.Instance;
        bool host = mgr != null && mgr.IsHostPlayer;
        bool solo = mgr != null && mgr.ConnectionMode == SessionConnectionMode.SoloOffline;
        if (_rematchButton.gameObject.activeSelf != host) _rematchButton.gameObject.SetActive(host);
        bool lobby = host && !solo;
        if (_lobbyButton.gameObject.activeSelf != lobby) _lobbyButton.gameObject.SetActive(lobby);
        if (_rematchWaitText.gameObject.activeSelf != !host) _rematchWaitText.gameObject.SetActive(!host);
    }

    void OnRematchClicked()
    {
        var ms = NetworkMatchState.Instance;
        var mgr = MultiplayerSessionManager.Instance;
        if (ms == null || mgr == null || !mgr.IsHostPlayer) return;
        ms.RematchOnHost();
        // Solo always plays as a Hider (H swaps roles).
        if (mgr.ConnectionMode == SessionConnectionMode.SoloOffline && NetworkPlayerController.LocalInstance != null)
            NetworkPlayerController.LocalInstance.SetRole(PlayerRole.Hider);
    }

    void OnBackToLobbyClicked()
    {
        var ms = NetworkMatchState.Instance;
        var mgr = MultiplayerSessionManager.Instance;
        if (ms == null || mgr == null || !mgr.IsHostPlayer) return;
        ms.ReturnToLobbyOnHost();
    }

    // ------------------------------------------------------------------ Alive / downed roster (top-right)

    RectTransform _rosterRoot;
    TMP_Text _rosterHeader;
    readonly List<(GameObject go, TMP_Text name, TMP_Text state)> _rosterRows = new();
    const float RosterWidth = 380f, RosterRowH = 24f, RosterHeaderH = 30f, RosterPad = 12f;
    const int RosterNameChars = 13;

    void UpdateRosterOverlay(MultiplayerSessionManager mgr)
    {
        var ms = NetworkMatchState.Instance;
        bool show = mgr != null && mgr.IsInMatch && ms != null && ms.MatchStarted.Value && hudPanel != null && hudPanel.activeInHierarchy;
        if (_scoreboardText != null && hudMatchOverPanel != null && hudMatchOverPanel.activeSelf) RefreshScoreboard();

        if (!show)
        {
            if (_rosterRoot != null && _rosterRoot.gameObject.activeSelf) _rosterRoot.gameObject.SetActive(false);
            return;
        }
        if (_rosterRoot == null) BuildRoster();
        if (!_rosterRoot.gameObject.activeSelf) _rosterRoot.gameObject.SetActive(true);

        // Sit under the voice overlay when it's showing (use its real height, not a guess).
        float y = -16f;
        if (_voiceRoot != null && _voiceRoot.activeSelf)
            y = -16f - ((RectTransform)_voiceRoot.transform).rect.height - 12f;
        _rosterRoot.anchoredPosition = new Vector2(-20f, y);

        int alive = 0, total = 0, count = 0;
        foreach (var p in NetworkPlayerController.ActivePlayers)
        {
            if (p == null) continue;
            count++;
            if (p.CurrentRole != PlayerRole.Hunter) { total++; if (!p.IsEliminated.Value) alive++; }
        }
        _rosterHeader.text = $"HIDERS ALIVE <color=#66FF88>{alive}</color>/{total}";

        while (_rosterRows.Count < count) _rosterRows.Add(CreateRosterRow(_rosterRows.Count));
        int row = 0;
        foreach (var p in NetworkPlayerController.ActivePlayers)
        {
            if (p == null) continue;
            var r = _rosterRows[row++];
            if (!r.go.activeSelf) r.go.SetActive(true);
            bool seeker = p.CurrentRole == PlayerRole.Hunter;
            bool dead = !seeker && p.IsEliminated.Value;
            string name = p.DisplayName;
            if (name.Length > RosterNameChars) name = name.Substring(0, RosterNameChars - 1) + ".";
            string dot = seeker ? "<color=#FF4A3A>[S]</color>" : (dead ? "<color=#FF5A4A>[X]</color>" : "<color=#66FF88>[O]</color>");
            string nameCol = dead ? "#8A8A8A" : (seeker ? "#FF9A8A" : "#FFFFFF");
            r.name.text = $"{dot} <color={nameCol}>{name}</color>{(p.IsLocalControlled ? "<color=#FFD126>*</color>" : "")}";
            r.state.text = seeker ? "<color=#FF4A3A>SEEKER</color>" : (dead ? "<color=#FF5A4A>DEAD</color>" : "<color=#66FF88>ALIVE</color>");
        }
        for (int i = row; i < _rosterRows.Count; i++)
            if (_rosterRows[i].go.activeSelf) _rosterRows[i].go.SetActive(false);

        _rosterRoot.sizeDelta = new Vector2(RosterWidth, RosterPad * 2f + RosterHeaderH + count * RosterRowH);
    }

    void BuildRoster()
    {
        var go = new GameObject("AliveRoster", typeof(RectTransform), typeof(Image));
        _rosterRoot = (RectTransform)go.transform;
        _rosterRoot.SetParent(transform, false);
        _rosterRoot.anchorMin = _rosterRoot.anchorMax = _rosterRoot.pivot = new Vector2(1f, 1f);
        _rosterRoot.sizeDelta = new Vector2(RosterWidth, 120f);
        var bg = go.GetComponent<Image>();
        if (_sprCard != null) { bg.sprite = _sprCard; bg.type = Image.Type.Sliced; bg.color = new Color(1f, 1f, 1f, 0.92f); }
        else bg.color = new Color(0.06f, 0.09f, 0.15f, 0.85f);
        bg.raycastTarget = false;

        _rosterHeader = MakeRosterText(_rosterRoot, "RosterHeader", new Vector2(RosterPad + 4f, -RosterPad),
            new Vector2(RosterWidth - RosterPad * 2f - 8f, RosterHeaderH), 13f, TextAlignmentOptions.Left);
        _rosterHeader.color = new Color(1f, 0.82f, 0.15f);
    }

    (GameObject, TMP_Text, TMP_Text) CreateRosterRow(int index)
    {
        var row = new GameObject("RosterRow" + index, typeof(RectTransform));
        var rt = (RectTransform)row.transform;
        rt.SetParent(_rosterRoot, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(RosterPad + 4f, -RosterPad - RosterHeaderH - index * RosterRowH);
        float inner = RosterWidth - RosterPad * 2f - 8f;
        rt.sizeDelta = new Vector2(inner, RosterRowH);
        // Two separate fixed-width columns: names can never run into the status text.
        var name = MakeRosterText(rt, "Name", Vector2.zero, new Vector2(inner - 96f, RosterRowH), 11f, TextAlignmentOptions.Left);
        var state = MakeRosterText(rt, "State", new Vector2(inner - 90f, 0f), new Vector2(90f, RosterRowH), 11f, TextAlignmentOptions.Right);
        return (row, name, state);
    }

    TMP_Text MakeRosterText(RectTransform parent, string name, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (PixelFont != null) t.font = PixelFont;
        t.enableAutoSizing = false;
        t.fontSize = fontSize;
        t.verticalAlignment = VerticalAlignmentOptions.Middle;
        t.horizontalAlignment = align == TextAlignmentOptions.Right ? HorizontalAlignmentOptions.Right : HorizontalAlignmentOptions.Left;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Truncate; // the pixel font has no ellipsis glyph
        t.richText = true;
        t.raycastTarget = false;
        return t;
    }

    // ------------------------------------------------------------------ Disguise refused toast (under the crosshair)

    TMP_Text _morphToast;

    void UpdateMorphErrorToast(MultiplayerSessionManager mgr)
    {
        var me = NetworkPlayerController.LocalInstance;
        bool show = me != null && mgr != null && mgr.IsInMatch && me.MorphErrorTimer > 0f && !string.IsNullOrEmpty(me.MorphErrorText) &&
                    hudPanel != null && hudPanel.activeInHierarchy;
        if (_morphToast == null)
        {
            if (!show) return;
            var go = new GameObject("MorphErrorToast", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(hudPanel.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -78f);
            rt.sizeDelta = new Vector2(1000f, 60f);
            _morphToast = go.AddComponent<TextMeshProUGUI>();
            if (PixelFont != null) _morphToast.font = PixelFont;
            _morphToast.fontSize = 18f;
            _morphToast.enableAutoSizing = true; _morphToast.fontSizeMin = 10f; _morphToast.fontSizeMax = 18f;
            _morphToast.alignment = TextAlignmentOptions.Center;
            _morphToast.color = new Color(1f, 0.32f, 0.26f);
            _morphToast.outlineWidth = 0.25f;
            _morphToast.outlineColor = new Color32(0, 0, 0, 230);
            _morphToast.raycastTarget = false;
        }
        if (_morphToast.gameObject.activeSelf != show) _morphToast.gameObject.SetActive(show);
        if (!show) return;
        _morphToast.text = "X  " + me.MorphErrorText;
        // Shake for the first moment so it reads as an error, then fade out.
        float t = me.MorphErrorTimer;
        float shake = t > 1.9f ? Mathf.Sin(Time.unscaledTime * 70f) * 6f : 0f;
        ((RectTransform)_morphToast.transform).anchoredPosition = new Vector2(shake, -78f);
        _morphToast.alpha = Mathf.Clamp01(t / 0.4f);
    }

    // ------------------------------------------------------------------ Network hiccup warning

    TMP_Text _netWarn;

    void UpdateConnectionWarning(MultiplayerSessionManager mgr)
    {
        bool show = mgr != null && !mgr.IsConnecting && mgr.IsConnectionUnstable;
        if (_netWarn == null)
        {
            if (!show) return;
            var go = new GameObject("ConnectionWarning", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 110f);
            rt.sizeDelta = new Vector2(760f, 54f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.08f, 0.05f, 0.02f, 0.85f);
            bg.raycastTarget = false;
            var tgo = new GameObject("Text", typeof(RectTransform));
            var trt = (RectTransform)tgo.transform;
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            _netWarn = tgo.AddComponent<TextMeshProUGUI>();
            if (PixelFont != null) _netWarn.font = PixelFont;
            _netWarn.fontSize = 15f;
            _netWarn.enableAutoSizing = true; _netWarn.fontSizeMin = 9f; _netWarn.fontSizeMax = 15f;
            _netWarn.alignment = TextAlignmentOptions.Center;
            _netWarn.color = new Color(1f, 0.82f, 0.2f);
            _netWarn.raycastTarget = false;
        }
        var root = _netWarn.transform.parent.gameObject;
        if (root.activeSelf != show) root.SetActive(show);
        if (!show) return;
        root.transform.SetAsLastSibling();
        bool blink = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.6f;
        _netWarn.text = (blink ? "!! " : "   ") + "CONNECTION UNSTABLE - RECONNECTING..." + (blink ? " !!" : "   ") +
                        "\n<size=70%><color=#BBBBBB>the match keeps going - hang on</color></size>";
    }

    // ------------------------------------------------------------------ Lobby: walk around the map while waiting

    bool _lobbyRoam;
    bool _lobbyAutoRoamed;
    TMP_Text _lobbyHint;
    bool _lobbyBgDimmed;

    void UpdateLobbyRoam(MultiplayerSessionManager mgr)
    {
        var me = NetworkPlayerController.LocalInstance;
        bool inLobby = mgr != null && !mgr.IsInMatch && !mgr.IsConnecting && me != null &&
                       (mgr.ConnectionMode == SessionConnectionMode.OnlineRelayCode || mgr.ConnectionMode == SessionConnectionMode.LocalLan);

        if (!inLobby)
        {
            if (_lobbyRoam) { _lobbyRoam = false; if (me != null) me.SetLobbyRoaming(false); }
            if (_lobbyHint != null && _lobbyHint.gameObject.activeSelf) _lobbyHint.gameObject.SetActive(false);
            _lobbyAutoRoamed = false;
            return;
        }

        // Joining players drop straight into the map and roam freely (no lobby card in the way);
        // only the host keeps the lobby card up by default, since it holds Start Match + settings.
        if (!_lobbyAutoRoamed)
        {
            _lobbyAutoRoamed = true;
            if (!mgr.IsHostPlayer && !_lobbyRoam)
            {
                _lobbyRoam = true;
                me.SetLobbyRoaming(true);
            }
        }

        // The world behind the lobby card is now the live map, so let it show through.
        if (!_lobbyBgDimmed && lobbyPanel != null)
        {
            var img = lobbyPanel.GetComponent<Image>();
            if (img != null) { var c = img.color; c.a = Mathf.Min(c.a, 0.55f); img.color = c; }
            _lobbyBgDimmed = true;
        }

        bool tab;
#if ENABLE_INPUT_SYSTEM
        tab = Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
#else
        tab = Input.GetKeyDown(KeyCode.Tab);
#endif
        if (tab)
        {
            _lobbyRoam = !_lobbyRoam;
            me.SetLobbyRoaming(_lobbyRoam);
            if (!_lobbyRoam) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        SetActivePanel(lobbyPanel, !_lobbyRoam);

        if (_lobbyHint == null) BuildLobbyHint();
        if (!_lobbyHint.gameObject.activeSelf) _lobbyHint.gameObject.SetActive(true);
        bool host = mgr.IsHostPlayer;
        _lobbyHint.text = _lobbyRoam
            ? (host
                ? "WALK AROUND THE MAP  -  <color=#FFD126>[TAB]</color> BACK TO LOBBY TO START THE MATCH"
                : "WAITING FOR THE HOST TO START  -  EXPLORE THE MAP") +
              $"\n<size=80%>{(host ? "" : "<color=#FFD126>[TAB]</color> LOBBY INFO   ")}(no disguises until the match starts)</size>"
            : "<color=#FFD126>[TAB]</color> WALK AROUND THE MAP WHILE YOU WAIT";
    }

    void BuildLobbyHint()
    {
        var go = new GameObject("LobbyRoamHint", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 26f);
        rt.sizeDelta = new Vector2(1100f, 70f);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (PixelFont != null) t.font = PixelFont;
        t.fontSize = 18f; t.enableAutoSizing = true; t.fontSizeMin = 10f; t.fontSizeMax = 18f;
        t.alignment = TextAlignmentOptions.Bottom;
        t.richText = true;
        t.raycastTarget = false;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 220);
        _lobbyHint = t;
    }
}

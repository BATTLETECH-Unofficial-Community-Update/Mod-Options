using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ModOptions.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModOptions
{
    internal sealed class ModOptionsOverlay : MonoBehaviour
    {
        private static readonly Color ColBackdrop = new Color(0.02f, 0.03f, 0.05f, 0.86f);
        private static readonly Color ColBorder = new Color(0.30f, 0.36f, 0.44f, 1f);
        private static readonly Color ColWindow = new Color(0.07f, 0.09f, 0.12f, 0.99f);
        private static readonly Color ColChrome = new Color(0.10f, 0.13f, 0.17f, 1f);
        private static readonly Color ColPanelDark = new Color(0.05f, 0.07f, 0.10f, 0.96f);
        private static readonly Color ColAmber = new Color(0.97f, 0.61f, 0.15f, 1f);
        private static readonly Color ColRowEven = new Color(0.10f, 0.13f, 0.17f, 1f);
        private static readonly Color ColRowOdd = new Color(0.12f, 0.15f, 0.20f, 1f);
        private static readonly Color ColModNormal = new Color(0.10f, 0.13f, 0.18f, 1f);
        private static readonly Color ColModSelected = new Color(0.17f, 0.23f, 0.31f, 1f);
        private static readonly Color ColBtnApply = new Color(0.72f, 0.42f, 0.08f, 1f);
        private static readonly Color ColBtnMuted = new Color(0.16f, 0.20f, 0.26f, 1f);
        private static readonly Color ColToggleOn = new Color(0.16f, 0.45f, 0.28f, 1f);
        private static readonly Color ColToggleOff = new Color(0.24f, 0.19f, 0.20f, 1f);
        private static readonly Color ColTextMuted = new Color(0.70f, 0.76f, 0.83f, 1f);
        private const string DefaultTooltipHint = "Hover over an option to see what it does.";

        private static ModOptionsOverlay _instance;

        private GameObject _root;
        private Transform _modListContent;
        private Transform _optionsContent;
        private TextMeshProUGUI _headerText;
        private TextMeshProUGUI _modDescText;
        private TextMeshProUGUI _tooltipText;
        private TextMeshProUGUI _statusText;
        private TMP_FontAsset _hbsFont;
        private Font _fallbackFont;

        private List<ModOptionsManifest> _manifests = new List<ModOptionsManifest>();
        private ModOptionsManifest _selected;
        private readonly Dictionary<string, object> _pendingEdits = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public static bool IsOpen
        {
            get { return _instance != null && _instance._root != null && _instance._root.activeSelf; }
        }

        public static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public static void Open()
        {
            EnsureInstance();
            _instance._root.SetActive(true);
            _instance._root.transform.SetAsLastSibling();
            _instance.RefreshMods();
        }

        public static void Close()
        {
            if (_instance != null && _instance._root != null)
                _instance._root.SetActive(false);
        }

        private static void EnsureInstance()
        {
            if (_instance != null && _instance._root != null) return;
            var host = new GameObject("ModOptionsOverlayHost");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<ModOptionsOverlay>();
            _instance.BuildUi();
        }

        private TMP_FontAsset GetHbsFont()
        {
            if (_hbsFont != null) return _hbsFont;
            TMP_Text[] activeTexts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < activeTexts.Length; i++)
            {
                TMP_FontAsset f = activeTexts[i] != null ? activeTexts[i].font : null;
                if (f != null && activeTexts[i].gameObject.scene.IsValid())
                {
                    _hbsFont = f;
                    return _hbsFont;
                }
            }
            TMP_FontAsset[] allFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (allFonts != null && allFonts.Length > 0)
                _hbsFont = allFonts[0];
            return _hbsFont;
        }

        private Font GetLegacyFont()
        {
            if (_fallbackFont != null) return _fallbackFont;
            _fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (_fallbackFont == null)
            {
                Font[] loaded = Resources.FindObjectsOfTypeAll<Font>();
                if (loaded != null && loaded.Length > 0) _fallbackFont = loaded[0];
            }
            return _fallbackFont;
        }

        private void BuildUi()
        {
            _root = new GameObject("ModOptionsCanvas");
            _root.transform.SetParent(transform, false);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            _root.AddComponent<GraphicRaycaster>();

            GameObject backdrop = CreatePanel("Backdrop", _root.transform, ColBackdrop);
            StretchFill(backdrop.GetComponent<RectTransform>());

            GameObject frame = CreatePanel("Frame", backdrop.transform, ColBorder);
            RectTransform frameRt = frame.GetComponent<RectTransform>();
            frameRt.anchorMin = new Vector2(0.11f, 0.08f);
            frameRt.anchorMax = new Vector2(0.89f, 0.92f);
            frameRt.offsetMin = Vector2.zero;
            frameRt.offsetMax = Vector2.zero;

            GameObject window = CreatePanel("Window", frame.transform, ColWindow);
            StretchFill(window.GetComponent<RectTransform>(), 2f);

            // Header bar with 2px amber rule
            GameObject header = CreatePanel("Header", window.transform, ColChrome);
            RectTransform hdrRt = header.GetComponent<RectTransform>();
            hdrRt.anchorMin = new Vector2(0f, 1f);
            hdrRt.anchorMax = new Vector2(1f, 1f);
            hdrRt.pivot = new Vector2(0.5f, 1f);
            hdrRt.sizeDelta = new Vector2(0f, 56f);

            GameObject hdrRule = CreatePanel("HeaderRule", header.transform, ColAmber);
            RectTransform hRuleRt = hdrRule.GetComponent<RectTransform>();
            hRuleRt.anchorMin = new Vector2(0f, 0f);
            hRuleRt.anchorMax = new Vector2(1f, 0f);
            hRuleRt.pivot = new Vector2(0.5f, 0f);
            hRuleRt.sizeDelta = new Vector2(0f, 2f);

            _headerText = CreateTmpText("Title", header.transform, "MOD OPTIONS", 22, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            RectTransform titleRt = _headerText.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 0f);
            titleRt.anchorMax = new Vector2(0.82f, 1f);
            titleRt.offsetMin = new Vector2(20f, 2f);
            titleRt.offsetMax = Vector2.zero;

            Button closeBtn = CreateButton("CloseButton", header.transform, "CLOSE", ColBtnMuted, () => Close());
            AnchorRight(closeBtn.GetComponent<RectTransform>(), 115f, 34f, -16f);

            // Left mod list (framed)
            GameObject leftFrame = CreatePanel("ModListFrame", window.transform, ColBorder);
            RectTransform lfRt = leftFrame.GetComponent<RectTransform>();
            lfRt.anchorMin = new Vector2(0f, 0f);
            lfRt.anchorMax = new Vector2(0.28f, 1f);
            lfRt.offsetMin = new Vector2(14f, 126f);
            lfRt.offsetMax = new Vector2(-6f, -66f);
            _modListContent = CreateScrollPanel("ModList", leftFrame.transform, ColPanelDark, 1f);

            // Right detail panel (framed)
            GameObject rightFrame = CreatePanel("RightFrame", window.transform, ColBorder);
            RectTransform rfRt = rightFrame.GetComponent<RectTransform>();
            rfRt.anchorMin = new Vector2(0.28f, 0f);
            rfRt.anchorMax = new Vector2(1f, 1f);
            rfRt.offsetMin = new Vector2(6f, 126f);
            rfRt.offsetMax = new Vector2(-14f, -66f);

            GameObject right = CreatePanel("RightPanel", rightFrame.transform, ColPanelDark);
            StretchFill(right.GetComponent<RectTransform>(), 1f);

            _modDescText = CreateTmpText("ModDesc", right.transform, "Select a mod to edit its options.", 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.TopLeft);
            RectTransform descRt = _modDescText.GetComponent<RectTransform>();
            descRt.anchorMin = new Vector2(0f, 1f);
            descRt.anchorMax = new Vector2(1f, 1f);
            descRt.pivot = new Vector2(0.5f, 1f);
            descRt.sizeDelta = new Vector2(0f, 52f);
            descRt.offsetMin = new Vector2(14f, -56f);
            descRt.offsetMax = new Vector2(-14f, -8f);

            GameObject descRule = CreatePanel("DescRule", right.transform, ColBorder);
            RectTransform dRuleRt = descRule.GetComponent<RectTransform>();
            dRuleRt.anchorMin = new Vector2(0f, 1f);
            dRuleRt.anchorMax = new Vector2(1f, 1f);
            dRuleRt.pivot = new Vector2(0.5f, 1f);
            dRuleRt.sizeDelta = new Vector2(-24f, 1f);
            dRuleRt.anchoredPosition = new Vector2(0f, -58f);

            GameObject optScrollHost = new GameObject("OptScrollHost");
            optScrollHost.transform.SetParent(right.transform, false);
            RectTransform oshRt = optScrollHost.AddComponent<RectTransform>();
            oshRt.anchorMin = Vector2.zero;
            oshRt.anchorMax = Vector2.one;
            oshRt.offsetMin = new Vector2(2f, 2f);
            oshRt.offsetMax = new Vector2(-2f, -62f);
            _optionsContent = CreateScrollPanel("OptionsList", optScrollHost.transform, ColPanelDark, 0f);

            // Hover tooltip bar above footer
            GameObject tipBox = CreatePanel("TooltipBox", window.transform, ColPanelDark);
            RectTransform tipRt = tipBox.GetComponent<RectTransform>();
            tipRt.anchorMin = new Vector2(0f, 0f);
            tipRt.anchorMax = new Vector2(1f, 0f);
            tipRt.pivot = new Vector2(0.5f, 0f);
            tipRt.sizeDelta = new Vector2(-28f, 50f);
            tipRt.anchoredPosition = new Vector2(0f, 66f);

            GameObject tipAccent = CreatePanel("TipAccent", tipBox.transform, ColAmber);
            RectTransform taRt = tipAccent.GetComponent<RectTransform>();
            taRt.anchorMin = new Vector2(0f, 0f);
            taRt.anchorMax = new Vector2(0f, 1f);
            taRt.pivot = new Vector2(0f, 0.5f);
            taRt.sizeDelta = new Vector2(3f, 0f);

            _tooltipText = CreateTmpText("TooltipText", tipBox.transform, DefaultTooltipHint, 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.MidlineLeft);
            RectTransform ttRt = _tooltipText.GetComponent<RectTransform>();
            StretchFill(ttRt);
            ttRt.offsetMin = new Vector2(14f, 4f);
            ttRt.offsetMax = new Vector2(-12f, -4f);

            // Footer bar
            GameObject footer = CreatePanel("Footer", window.transform, ColChrome);
            RectTransform ftrRt = footer.GetComponent<RectTransform>();
            ftrRt.anchorMin = new Vector2(0f, 0f);
            ftrRt.anchorMax = new Vector2(1f, 0f);
            ftrRt.pivot = new Vector2(0.5f, 0f);
            ftrRt.sizeDelta = new Vector2(0f, 58f);

            GameObject ftrRule = CreatePanel("FooterRule", footer.transform, ColBorder);
            RectTransform fRuleRt = ftrRule.GetComponent<RectTransform>();
            fRuleRt.anchorMin = new Vector2(0f, 1f);
            fRuleRt.anchorMax = new Vector2(1f, 1f);
            fRuleRt.pivot = new Vector2(0.5f, 1f);
            fRuleRt.sizeDelta = new Vector2(0f, 1f);

            _statusText = CreateTmpText("Status", footer.transform, "", 14, FontStyles.Normal, new Color(0.75f, 0.90f, 0.75f, 1f), TextAlignmentOptions.MidlineLeft);
            RectTransform stRt = _statusText.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(0f, 0f);
            stRt.anchorMax = new Vector2(0.68f, 1f);
            stRt.offsetMin = new Vector2(20f, 0f);
            stRt.offsetMax = Vector2.zero;

            Button revertBtn = CreateButton("RevertButton", footer.transform, "REVERT", ColBtnMuted, OnRevertClicked);
            AnchorRight(revertBtn.GetComponent<RectTransform>(), 120f, 36f, -150f);

            Button applyBtn = CreateButton("ApplyButton", footer.transform, "APPLY", ColBtnApply, OnApplyClicked);
            AnchorRight(applyBtn.GetComponent<RectTransform>(), 120f, 36f, -16f);

            _root.SetActive(false);
        }

        private void RefreshMods()
        {
            string modsDir = ModEntry.ModsDir;
            string profilesDir = string.IsNullOrEmpty(ModEntry.ModDir) ? null : Path.Combine(ModEntry.ModDir, "profiles");
            _manifests = ModOptionsDiscovery.ScanMods(
                modsDir,
                profilesDir,
                ModOptionsRegistry.IgnoredMods,
                ModOptionsRegistry.GetIgnoredKeys);

            ClearChildren(_modListContent);
            _pendingEdits.Clear();

            if (_manifests.Count == 0)
            {
                _selected = null;
                _modDescText.text = "No configurable mods found under " + (modsDir ?? "Mods") + ".";
                ClearChildren(_optionsContent);
                SetTooltipHint(null);
                SetStatus("No configurable mods discovered.", false);
                return;
            }

            SelectMod(_manifests[0]);
        }

        private void RebuildModListButtons()
        {
            ClearChildren(_modListContent);
            for (int i = 0; i < _manifests.Count; i++)
            {
                ModOptionsManifest m = _manifests[i];
                bool isSel = m == _selected;
                Button btn = CreateButton("Mod_" + m.ModId, _modListContent, m.ModName + "  (" + m.Options.Count + ")",
                    isSel ? ColModSelected : ColModNormal, () => SelectMod(m), TextAlignmentOptions.MidlineLeft, 14);
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 38f;
                le.flexibleWidth = 1f;
                if (isSel)
                {
                    GameObject bar = CreatePanel("SelectedBar", btn.transform, ColAmber);
                    RectTransform brt = bar.GetComponent<RectTransform>();
                    brt.anchorMin = Vector2.zero;
                    brt.anchorMax = new Vector2(0f, 1f);
                    brt.pivot = new Vector2(0f, 0.5f);
                    brt.sizeDelta = new Vector2(4f, 0f);
                }
            }
        }

        private void SelectMod(ModOptionsManifest manifest)
        {
            _selected = manifest;
            _pendingEdits.Clear();
            ModOptionsStore.LoadValues(manifest);
            _headerText.text = "MOD OPTIONS  //  " + manifest.ModName.ToUpperInvariant();
            _modDescText.text = (string.IsNullOrWhiteSpace(manifest.Description) ? manifest.ModId : manifest.Description)
                + "\n<color=#8FA0B3>Source: " + manifest.SettingsFile + " (" + manifest.SourceKind + ")</color>";
            RebuildModListButtons();
            RebuildOptionRows();
            SetTooltipHint(null);
            SetStatus("", false);
        }

        private void RebuildOptionRows()
        {
            ClearChildren(_optionsContent);
            if (_selected == null) return;

            string currentSection = null;
            for (int i = 0; i < _selected.Options.Count; i++)
            {
                OptionDescriptor opt = _selected.Options[i];
                if (!string.Equals(currentSection, opt.Section, StringComparison.Ordinal))
                {
                    currentSection = opt.Section;
                    TextMeshProUGUI secText = CreateTmpText("Sec_" + currentSection, _optionsContent, (currentSection ?? "General").ToUpperInvariant(), 14, FontStyles.Bold, ColAmber, TextAlignmentOptions.MidlineLeft);
                    var secLe = secText.gameObject.AddComponent<LayoutElement>();
                    secLe.preferredHeight = 28f;
                    secLe.flexibleWidth = 1f;
                }
                BuildOptionRow(opt, i);
            }
        }

        private void BuildOptionRow(OptionDescriptor opt, int index)
        {
            Color rowColor = (index % 2 == 0) ? ColRowEven : ColRowOdd;
            GameObject row = CreatePanel("Opt_" + opt.Key, _optionsContent, rowColor);
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 42f;
            rowLe.flexibleWidth = 1f;

            AttachHoverTooltip(row, opt);

            string badge = opt.ApplyMode == ApplyMode.Live ? "LIVE" : (opt.ApplyMode == ApplyMode.NextLoad ? "NEXT LOAD" : "RESTART");
            string badgeHex = opt.ApplyMode == ApplyMode.Live ? "#6EDB88" : (opt.ApplyMode == ApplyMode.NextLoad ? "#F7C844" : "#C98574");

            TextMeshProUGUI label = CreateTmpText("Label", row.transform, opt.Label, 15, FontStyles.Normal, Color.white, TextAlignmentOptions.MidlineLeft);
            RectTransform lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0.56f, 1f);
            lrt.offsetMin = new Vector2(12f, 0f);
            lrt.offsetMax = Vector2.zero;

            TextMeshProUGUI badgeText = CreateTmpText("Badge", row.transform, "<color=" + badgeHex + ">[" + badge + "]</color>", 12, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            RectTransform brt = badgeText.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.57f, 0f);
            brt.anchorMax = new Vector2(0.71f, 1f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            object curVal = GetPendingOrCurrent(opt);

            if (opt.Type == OptionType.Bool)
            {
                bool on = curVal is bool && (bool)curVal;
                Button toggleBtn = CreateButton("BoolBtn", row.transform, on ? "ON" : "OFF", on ? ColToggleOn : ColToggleOff, null);
                StretchControlCell(toggleBtn.GetComponent<RectTransform>());
                TextMeshProUGUI btnTxt = toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
                toggleBtn.onClick.AddListener(() =>
                {
                    object cur = GetPendingOrCurrent(opt);
                    bool next = !(cur is bool && (bool)cur);
                    _pendingEdits[opt.Key] = next;
                    btnTxt.text = next ? "ON" : "OFF";
                    ApplyButtonColors(toggleBtn, next ? ColToggleOn : ColToggleOff);
                });
            }
            else if (opt.Type == OptionType.Enum && opt.Choices != null && opt.Choices.Length > 0)
            {
                string s = Convert.ToString(curVal ?? opt.Choices[0], CultureInfo.InvariantCulture);
                Button cycleBtn = CreateButton("EnumBtn", row.transform, s, ColBtnMuted, null);
                StretchControlCell(cycleBtn.GetComponent<RectTransform>());
                TextMeshProUGUI btnTxt = cycleBtn.GetComponentInChildren<TextMeshProUGUI>();
                cycleBtn.onClick.AddListener(() =>
                {
                    string cur = Convert.ToString(GetPendingOrCurrent(opt), CultureInfo.InvariantCulture);
                    int idx = Array.FindIndex(opt.Choices, c => string.Equals(c, cur, StringComparison.OrdinalIgnoreCase));
                    string next = opt.Choices[(idx + 1) % opt.Choices.Length];
                    _pendingEdits[opt.Key] = next;
                    btnTxt.text = next;
                });
            }
            else
            {
                InputField input = CreateInputField("Input", row.transform, Convert.ToString(curVal ?? "", CultureInfo.InvariantCulture));
                StretchControlCell(input.GetComponent<RectTransform>());
                input.onValueChanged.AddListener(text => _pendingEdits[opt.Key] = text);
            }
        }

        private void AttachHoverTooltip(GameObject row, OptionDescriptor opt)
        {
            var trigger = row.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => SetTooltipHint(opt));
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => SetTooltipHint(null));
            trigger.triggers.Add(exit);
        }

        private void SetTooltipHint(OptionDescriptor opt)
        {
            if (_tooltipText == null) return;
            if (opt == null)
            {
                _tooltipText.text = DefaultTooltipHint;
                return;
            }
            string tip = string.IsNullOrWhiteSpace(opt.Tooltip) ? "No additional description." : opt.Tooltip;
            _tooltipText.text = "<b><color=#F79B26>" + opt.Label + "</color></b>  —  " + tip;
        }

        private object GetPendingOrCurrent(OptionDescriptor opt)
        {
            object pending;
            return _pendingEdits.TryGetValue(opt.Key, out pending) ? pending : opt.Value;
        }

        private void OnApplyClicked()
        {
            if (_selected == null) return;
            if (_pendingEdits.Count == 0)
            {
                SetStatus("No pending changes.", false);
                return;
            }
            try
            {
                var validated = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _selected.Options.Count; i++)
                {
                    OptionDescriptor opt = _selected.Options[i];
                    object raw;
                    if (!_pendingEdits.TryGetValue(opt.Key, out raw)) continue;
                    object coerced;
                    string err;
                    if (!ModOptionsStore.TryCoerceValue(raw, opt.Type, out coerced, out err))
                    {
                        SetStatus(opt.Label + ": " + err, true);
                        return;
                    }
                    validated[opt.Key] = coerced;
                }

                LiveReloadApplier.ApplySummary summary = LiveReloadApplier.Apply(_selected, validated);
                _pendingEdits.Clear();
                string msg = "Saved " + summary.SavedCount + " setting(s).";
                if (summary.LiveAppliedCount > 0) msg += " Applied live: " + summary.LiveAppliedCount + ".";
                if (summary.RestartRequiredCount > 0) msg += " Restart required for " + summary.RestartRequiredCount + " setting(s).";
                SetStatus(msg, false);
            }
            catch (Exception ex)
            {
                SetStatus("Save failed: " + ex.Message, true);
            }
        }

        private void OnRevertClicked()
        {
            if (_selected == null) return;
            _pendingEdits.Clear();
            ModOptionsStore.LoadValues(_selected);
            RebuildOptionRows();
            SetStatus("Reverted unsaved changes.", false);
        }

        private void SetStatus(string text, bool isError)
        {
            if (_statusText == null) return;
            _statusText.text = text ?? "";
            _statusText.color = isError ? new Color(0.96f, 0.45f, 0.45f, 1f) : new Color(0.75f, 0.92f, 0.75f, 1f);
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private Transform CreateScrollPanel(string name, Transform parent, Color bgColor, float inset)
        {
            GameObject scrollGo = CreatePanel(name, parent, bgColor);
            StretchFill(scrollGo.GetComponent<RectTransform>(), inset);

            var sr = scrollGo.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.scrollSensitivity = 30f;

            GameObject viewport = CreatePanel("Viewport", scrollGo.transform, new Color(0f, 0f, 0f, 0.01f));
            StretchFill(viewport.GetComponent<RectTransform>());
            viewport.AddComponent<RectMask2D>();
            sr.viewport = viewport.GetComponent<RectTransform>();

            var content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            var crt = content.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;

            var layout = content.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.content = crt;
            return content.transform;
        }

        private TextMeshProUGUI CreateTmpText(string name, Transform parent, string text, int size, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset f = GetHbsFont();
            if (f != null) t.font = f;
            t.text = text ?? "";
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            return t;
        }

        private Button CreateButton(string name, Transform parent, string label, Color bgColor, Action onClick,
            TextAlignmentOptions align = TextAlignmentOptions.Center, int fontSize = 14)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ApplyButtonColors(btn, bgColor);

            TextMeshProUGUI t = CreateTmpText("Text", go.transform, label, fontSize, FontStyles.Bold, Color.white, align);
            RectTransform trt = t.GetComponent<RectTransform>();
            StretchFill(trt);
            trt.offsetMin = new Vector2(align == TextAlignmentOptions.MidlineLeft ? 12f : 4f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        private static void ApplyButtonColors(Button btn, Color baseColor)
        {
            if (btn.targetGraphic != null) btn.targetGraphic.color = Color.white;
            ColorBlock cb = btn.colors;
            cb.normalColor = baseColor;
            cb.highlightedColor = Color.Lerp(baseColor, Color.white, 0.22f);
            cb.pressedColor = Color.Lerp(baseColor, Color.black, 0.25f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
        }

        private InputField CreateInputField(string name, Transform parent, string initialText)
        {
            GameObject border = CreatePanel(name + "_Border", parent, ColBorder);
            border.GetComponent<Image>().raycastTarget = false;
            GameObject go = CreatePanel(name, border.transform, new Color(0.04f, 0.05f, 0.08f, 1f));
            StretchFill(go.GetComponent<RectTransform>(), 1f);

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var t = textGo.AddComponent<Text>();
            t.font = GetLegacyFont();
            t.text = initialText ?? "";
            t.fontSize = 14;
            t.color = Color.white;
            t.alignment = TextAnchor.MiddleLeft;
            t.supportRichText = false;
            RectTransform trt = t.GetComponent<RectTransform>();
            StretchFill(trt);
            trt.offsetMin = new Vector2(8f, 2f);
            trt.offsetMax = new Vector2(-8f, -2f);

            var input = go.AddComponent<InputField>();
            input.textComponent = t;
            input.text = initialText ?? "";
            return input;
        }

        private static void AnchorRight(RectTransform rt, float w, float h, float x)
        {
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, 0f);
        }

        private static void StretchControlCell(RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.73f, 0.14f);
            rt.anchorMax = new Vector2(0.98f, 0.86f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void StretchFill(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}

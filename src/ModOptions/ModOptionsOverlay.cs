using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ModOptions.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ModOptions
{
    internal sealed class ModOptionsOverlay : MonoBehaviour
    {
        private static ModOptionsOverlay _instance;

        private GameObject _root;
        private Transform _modListContent;
        private Transform _optionsContent;
        private Text _headerText;
        private Text _modDescText;
        private Text _statusText;
        private Button _applyButton;
        private Button _revertButton;
        private Font _font;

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

        private void Update()
        {
            if (_root != null && _root.activeSelf && Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        private Font GetFont()
        {
            if (_font != null) return _font;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (_font == null)
            {
                Font[] loaded = Resources.FindObjectsOfTypeAll<Font>();
                if (loaded != null && loaded.Length > 0) _font = loaded[0];
            }
            return _font;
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

            // Backdrop
            GameObject backdrop = CreatePanel("Backdrop", _root.transform, new Color(0.03f, 0.04f, 0.06f, 0.80f));
            StretchFill(backdrop.GetComponent<RectTransform>());

            // Main window
            GameObject window = CreatePanel("Window", backdrop.transform, new Color(0.11f, 0.13f, 0.16f, 0.98f));
            var winRt = window.GetComponent<RectTransform>();
            winRt.anchorMin = new Vector2(0.12f, 0.10f);
            winRt.anchorMax = new Vector2(0.88f, 0.90f);
            winRt.offsetMin = Vector2.zero;
            winRt.offsetMax = Vector2.zero;

            // Header bar
            GameObject header = CreatePanel("Header", window.transform, new Color(0.16f, 0.19f, 0.24f, 1f));
            var hdrRt = header.GetComponent<RectTransform>();
            hdrRt.anchorMin = new Vector2(0f, 1f);
            hdrRt.anchorMax = new Vector2(1f, 1f);
            hdrRt.pivot = new Vector2(0.5f, 1f);
            hdrRt.sizeDelta = new Vector2(0f, 56f);

            _headerText = CreateText("Title", header.transform, "MOD OPTIONS", 22, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            var titleRt = _headerText.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 0f);
            titleRt.anchorMax = new Vector2(0.8f, 1f);
            titleRt.offsetMin = new Vector2(20f, 0f);
            titleRt.offsetMax = Vector2.zero;

            Button closeBtn = CreateButton("CloseButton", header.transform, "Close", new Color(0.45f, 0.18f, 0.18f, 1f), () => Close());
            var closeRt = closeBtn.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.sizeDelta = new Vector2(110f, 36f);
            closeRt.anchoredPosition = new Vector2(-16f, 0f);

            // Left mod list
            _modListContent = CreateScrollPanel("ModList", window.transform, new Vector2(0f, 0f), new Vector2(0.28f, 1f), new Vector2(14f, 70f), new Vector2(-6f, -66f));

            // Right detail panel
            GameObject right = CreatePanel("RightPanel", window.transform, new Color(0.08f, 0.10f, 0.12f, 0.9f));
            var rightRt = right.GetComponent<RectTransform>();
            rightRt.anchorMin = new Vector2(0.28f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(6f, 70f);
            rightRt.offsetMax = new Vector2(-14f, -66f);

            _modDescText = CreateText("ModDesc", right.transform, "Select a mod to edit its options.", 15, FontStyle.Normal, new Color(0.78f, 0.83f, 0.88f, 1f), TextAnchor.UpperLeft);
            var descRt = _modDescText.GetComponent<RectTransform>();
            descRt.anchorMin = new Vector2(0f, 1f);
            descRt.anchorMax = new Vector2(1f, 1f);
            descRt.pivot = new Vector2(0.5f, 1f);
            descRt.sizeDelta = new Vector2(0f, 54f);
            descRt.offsetMin = new Vector2(12f, -54f);
            descRt.offsetMax = new Vector2(-12f, -6f);

            _optionsContent = CreateScrollPanel("OptionsList", right.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(4f, 4f), new Vector2(-4f, -60f));

            // Footer bar
            GameObject footer = CreatePanel("Footer", window.transform, new Color(0.14f, 0.16f, 0.20f, 1f));
            var ftrRt = footer.GetComponent<RectTransform>();
            ftrRt.anchorMin = new Vector2(0f, 0f);
            ftrRt.anchorMax = new Vector2(1f, 0f);
            ftrRt.pivot = new Vector2(0.5f, 0f);
            ftrRt.sizeDelta = new Vector2(0f, 60f);

            _statusText = CreateText("Status", footer.transform, "", 14, FontStyle.Normal, new Color(0.75f, 0.90f, 0.75f, 1f), TextAnchor.MiddleLeft);
            var stRt = _statusText.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(0f, 0f);
            stRt.anchorMax = new Vector2(0.66f, 1f);
            stRt.offsetMin = new Vector2(20f, 0f);
            stRt.offsetMax = Vector2.zero;

            _revertButton = CreateButton("RevertButton", footer.transform, "Revert", new Color(0.28f, 0.31f, 0.36f, 1f), OnRevertClicked);
            var revRt = _revertButton.GetComponent<RectTransform>();
            revRt.anchorMin = new Vector2(1f, 0.5f);
            revRt.anchorMax = new Vector2(1f, 0.5f);
            revRt.pivot = new Vector2(1f, 0.5f);
            revRt.sizeDelta = new Vector2(120f, 38f);
            revRt.anchoredPosition = new Vector2(-150f, 0f);

            _applyButton = CreateButton("ApplyButton", footer.transform, "Apply", new Color(0.19f, 0.48f, 0.32f, 1f), OnApplyClicked);
            var appRt = _applyButton.GetComponent<RectTransform>();
            appRt.anchorMin = new Vector2(1f, 0.5f);
            appRt.anchorMax = new Vector2(1f, 0.5f);
            appRt.pivot = new Vector2(1f, 0.5f);
            appRt.sizeDelta = new Vector2(120f, 38f);
            appRt.anchoredPosition = new Vector2(-16f, 0f);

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
                SetStatus("No configurable mods discovered.", false);
                return;
            }

            for (int i = 0; i < _manifests.Count; i++)
            {
                ModOptionsManifest m = _manifests[i];
                Button btn = CreateButton("Mod_" + m.ModId, _modListContent, m.ModName + " (" + m.Options.Count + ")", new Color(0.18f, 0.21f, 0.26f, 1f), () => SelectMod(m));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 40f;
                le.flexibleWidth = 1f;
            }

            SelectMod(_manifests[0]);
        }

        private void SelectMod(ModOptionsManifest manifest)
        {
            _selected = manifest;
            _pendingEdits.Clear();
            ModOptionsStore.LoadValues(manifest);
            _headerText.text = "MOD OPTIONS — " + manifest.ModName;
            _modDescText.text = (string.IsNullOrWhiteSpace(manifest.Description) ? manifest.ModId : manifest.Description)
                + "\nFile: " + manifest.SettingsFile + " (" + manifest.SourceKind + ")";
            RebuildOptionRows();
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
                    Text secText = CreateText("Sec_" + currentSection, _optionsContent, currentSection ?? "General", 16, FontStyle.Bold, new Color(0.88f, 0.72f, 0.34f, 1f), TextAnchor.MiddleLeft);
                    var secLe = secText.gameObject.AddComponent<LayoutElement>();
                    secLe.preferredHeight = 30f;
                    secLe.flexibleWidth = 1f;
                }
                BuildOptionRow(opt);
            }
        }

        private void BuildOptionRow(OptionDescriptor opt)
        {
            GameObject row = CreatePanel("Opt_" + opt.Key, _optionsContent, new Color(0.14f, 0.16f, 0.20f, 0.95f));
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 42f;
            rowLe.flexibleWidth = 1f;

            string badge = opt.ApplyMode == ApplyMode.Live ? "[LIVE]" : (opt.ApplyMode == ApplyMode.NextLoad ? "[NEXT LOAD]" : "[RESTART]");
            Color badgeColor = opt.ApplyMode == ApplyMode.Live ? new Color(0.45f, 0.88f, 0.55f, 1f) : (opt.ApplyMode == ApplyMode.NextLoad ? new Color(0.92f, 0.78f, 0.35f, 1f) : new Color(0.85f, 0.58f, 0.50f, 1f));

            Text label = CreateText("Label", row.transform, opt.Label, 15, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft);
            var lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0.55f, 1f);
            lrt.offsetMin = new Vector2(12f, 0f);
            lrt.offsetMax = Vector2.zero;

            Text badgeText = CreateText("Badge", row.transform, badge, 12, FontStyle.Bold, badgeColor, TextAnchor.MiddleCenter);
            var brt = badgeText.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.56f, 0f);
            brt.anchorMax = new Vector2(0.70f, 1f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            object curVal = GetPendingOrCurrent(opt);

            if (opt.Type == OptionType.Bool)
            {
                bool on = curVal is bool && (bool)curVal;
                Button toggleBtn = CreateButton("BoolBtn", row.transform, on ? "ON" : "OFF", on ? new Color(0.20f, 0.52f, 0.34f, 1f) : new Color(0.32f, 0.26f, 0.26f, 1f), null);
                var trt = toggleBtn.GetComponent<RectTransform>();
                trt.anchorMin = new Vector2(0.72f, 0.15f);
                trt.anchorMax = new Vector2(0.98f, 0.85f);
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;
                Text btnTxt = toggleBtn.GetComponentInChildren<Text>();
                Image btnImg = toggleBtn.GetComponent<Image>();
                toggleBtn.onClick.AddListener(() =>
                {
                    object cur = GetPendingOrCurrent(opt);
                    bool next = !(cur is bool && (bool)cur);
                    _pendingEdits[opt.Key] = next;
                    btnTxt.text = next ? "ON" : "OFF";
                    btnImg.color = next ? new Color(0.20f, 0.52f, 0.34f, 1f) : new Color(0.32f, 0.26f, 0.26f, 1f);
                });
            }
            else if (opt.Type == OptionType.Enum && opt.Choices != null && opt.Choices.Length > 0)
            {
                string s = Convert.ToString(curVal ?? opt.Choices[0], CultureInfo.InvariantCulture);
                Button cycleBtn = CreateButton("EnumBtn", row.transform, s, new Color(0.22f, 0.27f, 0.35f, 1f), null);
                var crt = cycleBtn.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0.72f, 0.15f);
                crt.anchorMax = new Vector2(0.98f, 0.85f);
                crt.offsetMin = Vector2.zero;
                crt.offsetMax = Vector2.zero;
                Text btnTxt = cycleBtn.GetComponentInChildren<Text>();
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
                var irt = input.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.72f, 0.15f);
                irt.anchorMax = new Vector2(0.98f, 0.85f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                input.onValueChanged.AddListener(text => _pendingEdits[opt.Key] = text);
            }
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

        private Transform CreateScrollPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject scrollGo = CreatePanel(name, parent, new Color(0.08f, 0.10f, 0.12f, 0.9f));
            var srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = anchorMin;
            srt.anchorMax = anchorMax;
            srt.offsetMin = offsetMin;
            srt.offsetMax = offsetMax;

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
            layout.spacing = 6f;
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

        private Text CreateText(string name, Transform parent, string text, int size, FontStyle style, Color color, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = GetFont();
            t.text = text ?? "";
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private Button CreateButton(string name, Transform parent, string label, Color bgColor, Action onClick)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            Text t = CreateText("Text", go.transform, label, 15, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            StretchFill(t.GetComponent<RectTransform>());
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        private InputField CreateInputField(string name, Transform parent, string initialText)
        {
            GameObject go = CreatePanel(name, parent, new Color(0.06f, 0.07f, 0.09f, 1f));
            Text t = CreateText("Text", go.transform, initialText, 14, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft);
            var trt = t.GetComponent<RectTransform>();
            StretchFill(trt);
            trt.offsetMin = new Vector2(8f, 2f);
            trt.offsetMax = new Vector2(-8f, -2f);
            t.supportRichText = false;

            var input = go.AddComponent<InputField>();
            input.textComponent = t;
            input.text = initialText ?? "";
            return input;
        }

        private static void StretchFill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}

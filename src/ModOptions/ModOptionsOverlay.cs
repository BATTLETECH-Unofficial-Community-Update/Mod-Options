using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using ModOptions.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModOptions
{
    internal sealed class ModOptionsOverlay : MonoBehaviour
    {
        private static readonly Color ColBorder = new Color(0.28f, 0.34f, 0.42f, 0.95f);
        private static readonly Color ColPanelDark = new Color(0.04f, 0.06f, 0.09f, 0.94f);
        private static readonly Color ColAmber = new Color(0.97f, 0.61f, 0.15f, 1f);
        private static readonly Color ColRowEven = new Color(0.08f, 0.11f, 0.15f, 0.92f);
        private static readonly Color ColRowOdd = new Color(0.11f, 0.14f, 0.19f, 0.92f);
        private static readonly Color ColBtnMuted = new Color(0.15f, 0.19f, 0.25f, 1f);
        private static readonly Color ColTextMuted = new Color(0.72f, 0.78f, 0.84f, 1f);
        private const string DefaultTooltipHint = "Hover over an option to see what it does.";

        private static ModOptionsOverlay _instance;

        private GameObject _root;
        private GameObject _templateHolder;
        private GameObject _modTabTemplate;
        private GameObject _hbsToggleTemplate;
        private GameObject _hbsScrollbarTemplate;
        private Transform _modListContent;
        private Transform _optionsContent;
        private ScrollRect _optionsScroll;
        private LocalizableText _modHeaderLocText;
        private TextMeshProUGUI _modHeaderFallback;
        private TextMeshProUGUI _modDescText;
        private TextMeshProUGUI _tooltipText;
        private TextMeshProUGUI _statusText;
        private TMP_FontAsset _hbsFont;
        private Font _fallbackFont;

        private List<ModOptionsManifest> _manifests = new List<ModOptionsManifest>();
        private readonly List<HBSDOTweenToggle> _modTabToggles = new List<HBSDOTweenToggle>();
        private readonly List<Button> _modTabButtons = new List<Button>();
        private ModOptionsManifest _selected;
        private readonly Dictionary<string, object> _pendingEdits = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        // Does NOT implement IScrollHandler so mouse-wheel events always bubble to ScrollRect.
        private sealed class HoverNotifier : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Action OnEnter;
            public Action OnExit;

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (OnEnter != null) OnEnter();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                if (OnExit != null) OnExit();
            }
        }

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

        private void OnDestroy()
        {
            if (_templateHolder != null)
                Destroy(_templateHolder);
            if (_instance == this)
                _instance = null;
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

        private static GameObject LoadHbsPrefab(params string[] paths)
        {
            for (int i = 0; i < paths.Length; i++)
            {
                GameObject go = Resources.Load<GameObject>(paths[i]);
                if (go != null) return go;
            }
            return null;
        }

        private static GameObject InstantiateInactive(GameObject prefab, Transform targetParent, out GameObject holder)
        {
            holder = new GameObject("ModOptionsInactiveInst");
            holder.SetActive(false);
            GameObject inst = Instantiate(prefab, holder.transform, false);
            inst.SetActive(false);
            inst.transform.SetParent(targetParent, false);
            return inst;
        }

        private static void StripComponentsByName(GameObject target, string typeName, bool includeChildren)
        {
            Component[] comps = includeChildren ? target.GetComponentsInChildren<Component>(true) : target.GetComponents<Component>();
            for (int i = comps.Length - 1; i >= 0; i--)
            {
                if (comps[i] != null && string.Equals(comps[i].GetType().Name, typeName, StringComparison.Ordinal))
                    DestroyImmediate(comps[i]);
            }
        }

        private GameObject CreateTemplateHolder()
        {
            if (_templateHolder != null) return _templateHolder;
            _templateHolder = new GameObject("ModOptionsTemplates");
            _templateHolder.transform.SetParent(transform, false);
            _templateHolder.SetActive(false);
            return _templateHolder;
        }

        private void ExtractGameModuleTemplates()
        {
            GameObject gmPrefab = LoadHbsPrefab("uimodules/settingsmenus/uixPrfPanl_STG_gameModule", "UIModules/SettingsMenus/uixPrfPanl_STG_gameModule");
            if (gmPrefab == null) return;

            GameObject tempHost = new GameObject("ModOptionsGmHost");
            tempHost.SetActive(false);
            GameObject gm = Instantiate(gmPrefab, tempHost.transform, false);
            try
            {
                Transform holder = CreateTemplateHolder().transform;

                Transform sbTr = FindDeep(gm.transform, "uixPrfIndc_SIM_scrollBar-Element-MANAGED");
                if (sbTr != null)
                {
                    _hbsScrollbarTemplate = sbTr.gameObject;
                    _hbsScrollbarTemplate.transform.SetParent(holder, false);
                    _hbsScrollbarTemplate.SetActive(false);
                    var sb = _hbsScrollbarTemplate.GetComponent<Scrollbar>();
                    if (sb != null) sb.onValueChanged = new Scrollbar.ScrollEvent();
                }

                Transform togTr = FindDeep(gm.transform, "speedUpSimgameToggle");
                if (togTr != null)
                {
                    _hbsToggleTemplate = togTr.gameObject;
                    _hbsToggleTemplate.transform.SetParent(holder, false);
                    _hbsToggleTemplate.SetActive(false);
                    StripComponentsByName(_hbsToggleTemplate, "HBSTooltip", true);
                    var tog = _hbsToggleTemplate.GetComponent<HBSDOTweenToggle>();
                    if (tog != null)
                    {
                        tog.parentUIModule = null;
                        tog.OnClicked = new UnityEvent();
                    }
                }
            }
            finally
            {
                DestroyImmediate(tempHost);
            }
        }

        private void BuildUi()
        {
            _root = new GameObject("ModOptionsCanvas");
            _root.transform.SetParent(transform, false);
            _root.SetActive(false);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _root.AddComponent<GraphicRaycaster>();

            ExtractGameModuleTemplates();

            GameObject settingsPrefab = LoadHbsPrefab("uimodules/global/uixPrfPanl_settingsMenu", "UIModules/Global/uixPrfPanl_settingsMenu");
            if (settingsPrefab != null && TryBuildHbsChrome(settingsPrefab))
                return;

            BuildFallbackChrome();
        }

        private bool TryBuildHbsChrome(GameObject settingsPrefab)
        {
            GameObject tempHost;
            GameObject shell = InstantiateInactive(settingsPrefab, _root.transform, out tempHost);
            try
            {
                shell.name = "HbsSettingsChrome";
                SettingsMenu sm = shell.GetComponent<SettingsMenu>();
                if (sm != null) DestroyImmediate(sm);
                StripComponentsByName(shell, "DOTweenAnimation", false);

                Transform rep = shell.transform.Find("Representation");
                if (rep == null)
                {
                    DestroyImmediate(shell);
                    return false;
                }

                SetChildActive(rep, "languageSelectDropdown", false);
                SetChildActive(rep, "dateFormatSelectDropdown", false);
                SetChildActive(rep, "PrivacyPolicyLink", false);

                Transform bgOverlay = rep.Find("image_bgOverlay");
                if (bgOverlay != null)
                {
                    var img = bgOverlay.GetComponent<Graphic>();
                    if (img != null) img.raycastTarget = true;
                }
                else
                {
                    var blocker = rep.gameObject.AddComponent<Image>();
                    blocker.color = new Color(0f, 0f, 0f, 0.65f);
                }

                Transform settingsPanel = rep.Find("OBJ_settingsPanel");
                Transform leftPanel = settingsPanel != null ? FindDeep(settingsPanel, "OBJ_LeftPanel") : null;
                Transform rightPanel = settingsPanel != null ? FindDeep(settingsPanel, "OBJ_RightPanel") : null;
                Transform bottomBar = settingsPanel != null ? settingsPanel.Find("bottomBarButtons") : null;
                Transform topArea = settingsPanel != null ? settingsPanel.Find("topArea") : null;
                if (leftPanel == null || rightPanel == null || bottomBar == null || topArea == null)
                {
                    DestroyImmediate(shell);
                    return false;
                }

                Transform titleTr = topArea.Find("headerTitleText");
                if (titleTr != null) SetHbsText(titleTr.gameObject, "MOD OPTIONS");

                Transform closeBtnTr = FindDeep(topArea, "uixPrfBttn_SIM_backButton");
                if (closeBtnTr != null)
                {
                    var closeBtn = closeBtnTr.GetComponent<HBSDOTweenButton>();
                    if (closeBtn != null)
                    {
                        closeBtn.parentUIModule = null;
                        closeBtn.OnClicked = new UnityEvent();
                        closeBtn.OnClicked.AddListener(Close);
                    }
                }

                Transform leftHeaderTitle = FindDeep(leftPanel, "headerTitle");
                if (leftHeaderTitle != null) SetHbsText(leftHeaderTitle.gameObject, "MODS");

                Transform menuButtons = leftPanel.Find("menuButtons");
                if (menuButtons != null)
                {
                    Transform tabSample = menuButtons.Find("uixPrfBttn_BASE_TabMedium-controls")
                        ?? menuButtons.Find("uixPrfBttn_BASE_TabMedium-game");
                    if (tabSample != null)
                    {
                        _modTabTemplate = tabSample.gameObject;
                        _modTabTemplate.transform.SetParent(CreateTemplateHolder().transform, false);
                        _modTabTemplate.SetActive(false);
                        StripComponentsByName(_modTabTemplate, "HBSTooltip", true);
                        var tabTog = _modTabTemplate.GetComponent<HBSDOTweenToggle>();
                        if (tabTog != null)
                        {
                            tabTog.SetParent(null);
                            tabTog.parentUIModule = null;
                            tabTog.OnClicked = new UnityEvent();
                        }
                    }
                    var radio = menuButtons.GetComponent<HBSRadioSet>();
                    if (radio != null) DestroyImmediate(radio);
                    menuButtons.gameObject.SetActive(false);
                }

                ScrollRect modListScroll;
                _modListContent = CreateScrollPanel("ModList", leftPanel, new Color(0f, 0f, 0f, 0.18f),
                    new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(18f, 102f), new Vector2(-14f, -52f),
                    out modListScroll);

                Transform rightHeaderTitle = FindDeep(rightPanel, "headerTitle-ChangeWithSelection");
                if (rightHeaderTitle != null)
                    _modHeaderLocText = rightHeaderTitle.GetComponent<LocalizableText>();
                SetChildActive(rightPanel, "style", false);

                BuildRightPanelBody(rightPanel,
                    descTopOffset: -50f,
                    descBottomOffset: -96f,
                    ruleY: -98f,
                    scrollOffsetMin: new Vector2(16f, 126f),
                    scrollOffsetMax: new Vector2(-16f, -102f),
                    tipAnchorMinY: 56f,
                    tipAnchorMaxY: 118f,
                    sideMargin: 20f);

                SetChildActive(bottomBar, "resetToDefault_button-NEEDSTOCONTEXTUALLYRESETSELECTEDTODEFAULTS", false);
                WireBottomBarButtons(bottomBar);

                _statusText = CreateTmpText("Status", bottomBar, "", 14, FontStyles.Normal, new Color(0.75f, 0.90f, 0.75f, 1f), TextAlignmentOptions.MidlineLeft);
                _statusText.raycastTarget = false;
                var statusLe = _statusText.gameObject.AddComponent<LayoutElement>();
                statusLe.ignoreLayout = true;
                RectTransform stRt = _statusText.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(0f, 0f);
                stRt.anchorMax = new Vector2(0.56f, 1f);
                stRt.offsetMin = new Vector2(20f, 0f);
                stRt.offsetMax = Vector2.zero;

                shell.SetActive(true);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log("HBS settings shell clone failed, using fallback UI: " + ex.Message);
                DestroyImmediate(shell);
                return false;
            }
            finally
            {
                if (tempHost != null) DestroyImmediate(tempHost);
            }
        }

        private void WireBottomBarButtons(Transform bottomBar)
        {
            var actionBtns = new List<HBSDOTweenButton>();
            for (int i = 0; i < bottomBar.childCount; i++)
            {
                Transform child = bottomBar.GetChild(i);
                if (!child.gameObject.activeSelf || child.name != "uixPrfBttn_BASE_button2") continue;
                var btn = child.GetComponent<HBSDOTweenButton>();
                if (btn != null) actionBtns.Add(btn);
            }

            if (actionBtns.Count >= 1)
                ConfigureHbsActionButton(actionBtns[0], "REVERT", OnRevertClicked);
            if (actionBtns.Count >= 2)
                ConfigureHbsActionButton(actionBtns[1], "APPLY", OnApplyClicked);
        }

        private static void ConfigureHbsActionButton(HBSDOTweenButton btn, string label, Action handler)
        {
            btn.parentUIModule = null;
            btn.OnClicked = new UnityEvent();
            btn.OnClicked.AddListener(() => handler());
            SetHbsText(btn.gameObject, label);
        }

        private void BuildFallbackChrome()
        {
            GameObject backdrop = CreatePanel("Backdrop", _root.transform, new Color(0.02f, 0.03f, 0.05f, 0.86f));
            StretchFill(backdrop.GetComponent<RectTransform>());

            GameObject frame = CreatePanel("Frame", backdrop.transform, ColBorder);
            RectTransform frameRt = frame.GetComponent<RectTransform>();
            frameRt.anchorMin = new Vector2(0.11f, 0.08f);
            frameRt.anchorMax = new Vector2(0.89f, 0.92f);
            frameRt.offsetMin = Vector2.zero;
            frameRt.offsetMax = Vector2.zero;

            GameObject window = CreatePanel("Window", frame.transform, new Color(0.07f, 0.09f, 0.12f, 0.99f));
            StretchFill(window.GetComponent<RectTransform>(), 2f);

            GameObject header = CreatePanel("Header", window.transform, new Color(0.10f, 0.13f, 0.17f, 1f));
            RectTransform hdrRt = header.GetComponent<RectTransform>();
            hdrRt.anchorMin = new Vector2(0f, 1f);
            hdrRt.anchorMax = new Vector2(1f, 1f);
            hdrRt.pivot = new Vector2(0.5f, 1f);
            hdrRt.sizeDelta = new Vector2(0f, 56f);

            GameObject hdrRule = CreatePanel("HeaderRule", header.transform, ColAmber);
            RectTransform hRuleRt = hdrRule.GetComponent<RectTransform>();
            hRuleRt.anchorMin = Vector2.zero;
            hRuleRt.anchorMax = new Vector2(1f, 0f);
            hRuleRt.pivot = new Vector2(0.5f, 0f);
            hRuleRt.sizeDelta = new Vector2(0f, 2f);

            _modHeaderFallback = CreateTmpText("Title", header.transform, "MOD OPTIONS", 22, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            RectTransform titleRt = _modHeaderFallback.GetComponent<RectTransform>();
            titleRt.anchorMin = Vector2.zero;
            titleRt.anchorMax = new Vector2(0.82f, 1f);
            titleRt.offsetMin = new Vector2(20f, 2f);
            titleRt.offsetMax = Vector2.zero;

            Button closeBtn = CreateButton("CloseButton", header.transform, "CLOSE", ColBtnMuted, Close);
            AnchorRight(closeBtn.GetComponent<RectTransform>(), 115f, 34f, -16f);

            GameObject leftFrame = CreatePanel("ModListFrame", window.transform, ColBorder);
            RectTransform lfRt = leftFrame.GetComponent<RectTransform>();
            lfRt.anchorMin = Vector2.zero;
            lfRt.anchorMax = new Vector2(0.28f, 1f);
            lfRt.offsetMin = new Vector2(14f, 68f);
            lfRt.offsetMax = new Vector2(-6f, -66f);
            ScrollRect modListScroll;
            _modListContent = CreateScrollPanel("ModList", leftFrame.transform, ColPanelDark,
                Vector2.zero, Vector2.one, new Vector2(1f, 1f), new Vector2(-1f, -1f), out modListScroll);

            GameObject rightFrame = CreatePanel("RightFrame", window.transform, ColBorder);
            RectTransform rfRt = rightFrame.GetComponent<RectTransform>();
            rfRt.anchorMin = new Vector2(0.28f, 0f);
            rfRt.anchorMax = Vector2.one;
            rfRt.offsetMin = new Vector2(6f, 68f);
            rfRt.offsetMax = new Vector2(-14f, -66f);

            GameObject right = CreatePanel("RightPanel", rightFrame.transform, ColPanelDark);
            StretchFill(right.GetComponent<RectTransform>(), 1f);

            BuildRightPanelBody(right.transform,
                descTopOffset: -8f,
                descBottomOffset: -54f,
                ruleY: -56f,
                scrollOffsetMin: new Vector2(2f, 62f),
                scrollOffsetMax: new Vector2(-2f, -60f),
                tipAnchorMinY: 6f,
                tipAnchorMaxY: 56f,
                sideMargin: 12f);

            GameObject footer = CreatePanel("Footer", window.transform, new Color(0.10f, 0.13f, 0.17f, 1f));
            RectTransform ftrRt = footer.GetComponent<RectTransform>();
            ftrRt.anchorMin = Vector2.zero;
            ftrRt.anchorMax = new Vector2(1f, 0f);
            ftrRt.pivot = new Vector2(0.5f, 0f);
            ftrRt.sizeDelta = new Vector2(0f, 58f);

            _statusText = CreateTmpText("Status", footer.transform, "", 14, FontStyles.Normal, new Color(0.75f, 0.90f, 0.75f, 1f), TextAlignmentOptions.MidlineLeft);
            RectTransform stRt = _statusText.GetComponent<RectTransform>();
            stRt.anchorMin = Vector2.zero;
            stRt.anchorMax = new Vector2(0.68f, 1f);
            stRt.offsetMin = new Vector2(20f, 0f);
            stRt.offsetMax = Vector2.zero;

            Button revertBtn = CreateButton("RevertButton", footer.transform, "REVERT", ColBtnMuted, OnRevertClicked);
            AnchorRight(revertBtn.GetComponent<RectTransform>(), 120f, 36f, -150f);

            Button applyBtn = CreateButton("ApplyButton", footer.transform, "APPLY", new Color(0.72f, 0.42f, 0.08f, 1f), OnApplyClicked);
            AnchorRight(applyBtn.GetComponent<RectTransform>(), 120f, 36f, -16f);
        }

        private void BuildRightPanelBody(
            Transform rightPanel,
            float descTopOffset,
            float descBottomOffset,
            float ruleY,
            Vector2 scrollOffsetMin,
            Vector2 scrollOffsetMax,
            float tipAnchorMinY,
            float tipAnchorMaxY,
            float sideMargin)
        {
            _modDescText = CreateTmpText("ModDesc", rightPanel, "Select a mod to edit its options.", 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.TopLeft);
            _modDescText.raycastTarget = false;
            RectTransform descRt = _modDescText.GetComponent<RectTransform>();
            descRt.anchorMin = new Vector2(0f, 1f);
            descRt.anchorMax = new Vector2(1f, 1f);
            descRt.offsetMin = new Vector2(sideMargin, descBottomOffset);
            descRt.offsetMax = new Vector2(-sideMargin, descTopOffset);

            GameObject descRule = CreatePanel("DescRule", rightPanel, ColBorder);
            descRule.GetComponent<Image>().raycastTarget = false;
            RectTransform dRuleRt = descRule.GetComponent<RectTransform>();
            dRuleRt.anchorMin = new Vector2(0f, 1f);
            dRuleRt.anchorMax = new Vector2(1f, 1f);
            dRuleRt.pivot = new Vector2(0.5f, 1f);
            dRuleRt.sizeDelta = new Vector2(-sideMargin * 2f, 1f);
            dRuleRt.anchoredPosition = new Vector2(0f, ruleY);

            _optionsContent = CreateScrollPanel("OptionsList", rightPanel, new Color(0f, 0f, 0f, 0.14f),
                Vector2.zero, Vector2.one, scrollOffsetMin, scrollOffsetMax, out _optionsScroll);

            GameObject tipBorder = CreatePanel("TooltipBoxFrame", rightPanel, ColBorder);
            RectTransform tbRt = tipBorder.GetComponent<RectTransform>();
            tbRt.anchorMin = Vector2.zero;
            tbRt.anchorMax = new Vector2(1f, 0f);
            tbRt.offsetMin = new Vector2(sideMargin, tipAnchorMinY);
            tbRt.offsetMax = new Vector2(-sideMargin, tipAnchorMaxY);

            GameObject tipBox = CreatePanel("TooltipBox", tipBorder.transform, ColPanelDark);
            StretchFill(tipBox.GetComponent<RectTransform>(), 1f);

            GameObject tipAccent = CreatePanel("TipAccent", tipBox.transform, ColAmber);
            RectTransform taRt = tipAccent.GetComponent<RectTransform>();
            taRt.anchorMin = Vector2.zero;
            taRt.anchorMax = new Vector2(0f, 1f);
            taRt.pivot = new Vector2(0f, 0.5f);
            taRt.sizeDelta = new Vector2(3f, 0f);

            _tooltipText = CreateTmpText("TooltipText", tipBox.transform, DefaultTooltipHint, 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.MidlineLeft);
            _tooltipText.raycastTarget = false;
            RectTransform ttRt = _tooltipText.GetComponent<RectTransform>();
            StretchFill(ttRt);
            ttRt.offsetMin = new Vector2(14f, 4f);
            ttRt.offsetMax = new Vector2(-12f, -4f);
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

            _modTabToggles.Clear();
            _modTabButtons.Clear();
            ClearChildren(_modListContent);
            _pendingEdits.Clear();

            if (_manifests.Count == 0)
            {
                _selected = null;
                SetSelectedHeader("MOD OPTIONS");
                _modDescText.text = "No configurable mods found under " + (modsDir ?? "Mods") + ".";
                ClearChildren(_optionsContent);
                SetTooltipHint(null);
                SetStatus("No configurable mods discovered.", false);
                return;
            }

            BuildModListButtons();
            SelectMod(_manifests[0]);
        }

        private void BuildModListButtons()
        {
            for (int i = 0; i < _manifests.Count; i++)
            {
                ModOptionsManifest m = _manifests[i];
                string caption = m.ModName + "  (" + m.Options.Count + ")";
                if (_modTabTemplate != null)
                {
                    GameObject tabGo = Instantiate(_modTabTemplate, _modListContent, false);
                    tabGo.name = "Mod_" + m.ModId;
                    var le = tabGo.GetComponent<LayoutElement>() ?? tabGo.AddComponent<LayoutElement>();
                    le.preferredHeight = 44f;
                    le.flexibleWidth = 1f;
                    SetHbsText(tabGo, caption, true);
                    var toggle = tabGo.GetComponent<HBSDOTweenToggle>();
                    if (toggle != null)
                    {
                        toggle.OnClicked = new UnityEvent();
                        toggle.OnClicked.AddListener(() => SelectMod(m));
                    }
                    tabGo.SetActive(true);
                    _modTabToggles.Add(toggle);
                    _modTabButtons.Add(null);
                }
                else
                {
                    Button btn = CreateButton("Mod_" + m.ModId, _modListContent, caption,
                        new Color(0.10f, 0.13f, 0.18f, 1f),
                        () => SelectMod(m), TextAlignmentOptions.MidlineLeft, 14);
                    var le = btn.gameObject.AddComponent<LayoutElement>();
                    le.preferredHeight = 38f;
                    le.flexibleWidth = 1f;
                    _modTabToggles.Add(null);
                    _modTabButtons.Add(btn);
                }
            }
        }

        private void UpdateModListSelection()
        {
            for (int i = 0; i < _manifests.Count; i++)
            {
                bool isSel = _manifests[i] == _selected;
                if (i < _modTabToggles.Count && _modTabToggles[i] != null)
                    _modTabToggles[i].SetToggled(isSel);
                else if (i < _modTabButtons.Count && _modTabButtons[i] != null)
                    ApplyButtonColors(_modTabButtons[i], isSel ? new Color(0.17f, 0.23f, 0.31f, 1f) : new Color(0.10f, 0.13f, 0.18f, 1f));
            }
        }

        private void SelectMod(ModOptionsManifest manifest)
        {
            _selected = manifest;
            _pendingEdits.Clear();
            ModOptionsStore.LoadValues(manifest);
            SetSelectedHeader(manifest.ModName.ToUpperInvariant());
            _modDescText.text = (string.IsNullOrWhiteSpace(manifest.Description) ? manifest.ModId : manifest.Description)
                + "\n<color=#8FA0B3>Source: " + manifest.SettingsFile + " (" + manifest.SourceKind + ")</color>";
            UpdateModListSelection();
            RebuildOptionRows();
            if (_optionsScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                _optionsScroll.verticalNormalizedPosition = 1f;
            }
            SetTooltipHint(null);
            SetStatus("", false);
        }

        private void SetSelectedHeader(string text)
        {
            if (_modHeaderLocText != null)
                _modHeaderLocText.SetText("{0}", text);
            if (_modHeaderFallback != null)
                _modHeaderFallback.text = "MOD OPTIONS  //  " + text;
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
                    secText.raycastTarget = false;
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

            var hover = row.AddComponent<HoverNotifier>();
            hover.OnEnter = () => SetTooltipHint(opt);
            hover.OnExit = () => SetTooltipHint(null);

            string badge = opt.ApplyMode == ApplyMode.Live ? "LIVE" : (opt.ApplyMode == ApplyMode.NextLoad ? "NEXT LOAD" : "RESTART");
            string badgeHex = opt.ApplyMode == ApplyMode.Live ? "#6EDB88" : (opt.ApplyMode == ApplyMode.NextLoad ? "#F7C844" : "#C98574");

            TextMeshProUGUI label = CreateTmpText("Label", row.transform, opt.Label, 15, FontStyles.Normal, Color.white, TextAlignmentOptions.MidlineLeft);
            label.raycastTarget = false;
            RectTransform lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = new Vector2(0.56f, 1f);
            lrt.offsetMin = new Vector2(12f, 0f);
            lrt.offsetMax = Vector2.zero;

            TextMeshProUGUI badgeText = CreateTmpText("Badge", row.transform, "<color=" + badgeHex + ">[" + badge + "]</color>", 12, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            badgeText.raycastTarget = false;
            RectTransform brt = badgeText.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.57f, 0f);
            brt.anchorMax = new Vector2(0.71f, 1f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            object curVal = GetPendingOrCurrent(opt);

            if (opt.Type == OptionType.Bool)
            {
                bool on = curVal is bool && (bool)curVal;
                if (_hbsToggleTemplate != null)
                {
                    BuildHbsBoolControl(row.transform, opt, on);
                }
                else
                {
                    Button toggleBtn = CreateButton("BoolBtn", row.transform, on ? "ON" : "OFF",
                        on ? new Color(0.16f, 0.45f, 0.28f, 1f) : new Color(0.24f, 0.19f, 0.20f, 1f), null);
                    StretchControlCell(toggleBtn.GetComponent<RectTransform>());
                    TextMeshProUGUI btnTxt = toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
                    toggleBtn.onClick.AddListener(() =>
                    {
                        object cur = GetPendingOrCurrent(opt);
                        bool next = !(cur is bool && (bool)cur);
                        _pendingEdits[opt.Key] = next;
                        btnTxt.text = next ? "ON" : "OFF";
                        ApplyButtonColors(toggleBtn, next ? new Color(0.16f, 0.45f, 0.28f, 1f) : new Color(0.24f, 0.19f, 0.20f, 1f));
                    });
                }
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

        private void BuildHbsBoolControl(Transform row, OptionDescriptor opt, bool initialOn)
        {
            TextMeshProUGUI stateText = CreateTmpText("BoolState", row, initialOn ? "ENABLED" : "DISABLED",
                12, FontStyles.Bold, initialOn ? ColAmber : ColTextMuted, TextAlignmentOptions.MidlineRight);
            stateText.raycastTarget = false;
            RectTransform srt = stateText.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.73f, 0f);
            srt.anchorMax = new Vector2(0.91f, 1f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = new Vector2(-6f, 0f);

            GameObject togGo = Instantiate(_hbsToggleTemplate, row, false);
            togGo.name = "BoolToggle";
            RectTransform trt = togGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.95f, 0.5f);
            trt.anchorMax = new Vector2(0.95f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(22f, 22f);
            trt.anchoredPosition = Vector2.zero;

            var tog = togGo.GetComponent<HBSDOTweenToggle>();
            tog.parentUIModule = null;
            tog.OnClicked = new UnityEvent();
            togGo.SetActive(true);
            tog.SetToggled(initialOn);

            tog.OnClicked.AddListener(() =>
            {
                object cur = GetPendingOrCurrent(opt);
                bool next = !(cur is bool && (bool)cur);
                _pendingEdits[opt.Key] = next;
                tog.SetToggled(next);
                stateText.text = next ? "ENABLED" : "DISABLED";
                stateText.color = next ? ColAmber : ColTextMuted;
            });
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

        private Transform CreateScrollPanel(
            string name,
            Transform parent,
            Color bgColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            out ScrollRect scrollRect)
        {
            GameObject scrollGo = CreatePanel(name, parent, bgColor);
            RectTransform srt = scrollGo.GetComponent<RectTransform>();
            srt.anchorMin = anchorMin;
            srt.anchorMax = anchorMax;
            srt.offsetMin = offsetMin;
            srt.offsetMax = offsetMax;

            scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.inertia = true;
            scrollRect.decelerationRate = 0.135f;
            scrollRect.scrollSensitivity = 48f;

            GameObject viewport = CreatePanel("Viewport", scrollGo.transform, new Color(0f, 0f, 0f, 0.01f));
            RectTransform vrt = viewport.GetComponent<RectTransform>();
            StretchFill(vrt);
            vrt.offsetMax = new Vector2(-14f, 0f);
            viewport.AddComponent<RectMask2D>();
            scrollRect.viewport = vrt;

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
            layout.padding = new RectOffset(6, 6, 6, 6);
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = content.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Scrollbar sb = CreateVerticalScrollbar(scrollGo.transform);
            scrollRect.verticalScrollbar = sb;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scrollRect.verticalScrollbarSpacing = 2f;
            scrollRect.content = crt;
            return content.transform;
        }

        private Scrollbar CreateVerticalScrollbar(Transform parent)
        {
            if (_hbsScrollbarTemplate != null)
            {
                GameObject sbGo = Instantiate(_hbsScrollbarTemplate, parent, false);
                sbGo.name = "Scrollbar";
                RectTransform rt = sbGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.sizeDelta = new Vector2(8f, -12f);
                rt.anchoredPosition = new Vector2(-3f, 0f);
                var sb = sbGo.GetComponent<Scrollbar>();
                sb.direction = Scrollbar.Direction.BottomToTop;
                sbGo.SetActive(true);
                return sb;
            }

            GameObject track = CreatePanel("Scrollbar", parent, new Color(0.08f, 0.10f, 0.14f, 0.85f));
            RectTransform trt = track.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(1f, 0f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(1f, 0.5f);
            trt.sizeDelta = new Vector2(8f, -12f);
            trt.anchoredPosition = new Vector2(-3f, 0f);

            GameObject area = new GameObject("SlidingArea");
            area.transform.SetParent(track.transform, false);
            StretchFill(area.AddComponent<RectTransform>());

            GameObject handle = CreatePanel("Handle", area.transform, ColBorder);
            RectTransform hrt = handle.GetComponent<RectTransform>();
            StretchFill(hrt);

            var fallbackSb = track.AddComponent<Scrollbar>();
            fallbackSb.direction = Scrollbar.Direction.BottomToTop;
            fallbackSb.handleRect = hrt;
            fallbackSb.targetGraphic = handle.GetComponent<Image>();
            return fallbackSb;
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
            GameObject border = CreatePanel(name + "_Border", parent, ColBorder);
            border.GetComponent<Image>().raycastTarget = false;
            GameObject go = CreatePanel(name, border.transform, bgColor);
            StretchFill(go.GetComponent<RectTransform>(), 1f);

            var btn = border.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ApplyButtonColors(btn, bgColor);

            TextMeshProUGUI t = CreateTmpText("Text", go.transform, label, fontSize, FontStyles.Bold, Color.white, align);
            t.raycastTarget = false;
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
            GameObject go = CreatePanel(name, border.transform, new Color(0.03f, 0.05f, 0.08f, 1f));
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

        private static Transform FindDeep(Transform root, string childName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == childName) return c;
                Transform found = FindDeep(c, childName);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetChildActive(Transform parent, string name, bool active)
        {
            Transform tr = parent != null ? parent.Find(name) : null;
            if (tr != null) tr.gameObject.SetActive(active);
        }

        private static void SetHbsText(GameObject go, string text, bool singleLineEllipsis = false)
        {
            TMP_Text tmp = go.GetComponentInChildren<TMP_Text>(true);
            if (tmp == null) return;
            if (singleLineEllipsis)
            {
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
            }
            var lt = tmp as LocalizableText;
            if (lt != null) lt.SetText("{0}", text ?? "");
            else tmp.text = text ?? "";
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

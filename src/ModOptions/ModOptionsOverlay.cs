using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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
    internal sealed partial class ModOptionsOverlay : MonoBehaviour
    {
        private static readonly Color ColBorder = new Color(0.28f, 0.34f, 0.42f, 0.95f);
        private static readonly Color ColPanelDark = new Color(0.04f, 0.06f, 0.09f, 0.94f);
        private static readonly Color ColAmber = new Color(0.97f, 0.61f, 0.15f, 1f);
        private static readonly Color ColRowEven = new Color(0.08f, 0.11f, 0.15f, 0.92f);
        private static readonly Color ColRowOdd = new Color(0.11f, 0.14f, 0.19f, 0.92f);
        private static readonly Color ColBtnMuted = new Color(0.15f, 0.19f, 0.25f, 1f);
        private static readonly Color ColToggleOn = new Color(0.16f, 0.45f, 0.28f, 1f);
        private static readonly Color ColToggleOff = new Color(0.24f, 0.19f, 0.20f, 1f);
        private static readonly Color ColTextMuted = new Color(0.72f, 0.78f, 0.84f, 1f);
        private const string DefaultTooltipHint = "Hover over an option to see what it does.";
        private static readonly Color ColResetArmed = new Color(0.55f, 0.16f, 0.14f, 1f);
        private const string ResetAllLabel = "RESET ALL MODS";
        private const float ResetAllConfirmSeconds = 5f;

        private static ModOptionsOverlay _instance;

        private GameObject _root;
        private Canvas _canvas;
        private GameObject _templateHolder;
        private GameObject _modTabTemplate;
        private GameObject _hbsToggleTemplate;
        private GameObject _hbsScrollbarTemplate;
        private Transform _modListContent;
        private RectTransform _modListRect;
        private GameObject _careerOptionsButtonGo;
        private GameObject _careerOptionsDividerGo;
        private Transform _optionsContent;
        private ScrollRect _optionsScroll;
        private LocalizableText _modHeaderLocText;
        private TextMeshProUGUI _modDescText;
        private TextMeshProUGUI _tooltipText;
        private TextMeshProUGUI _statusText;
        private Button _resetAllButton;
        private Button _modDefaultsButton;
        private float _resetAllConfirmUntil;
        private TMP_FontAsset _hbsFont;
        private Font _fallbackFont;

        private List<ModOptionsManifest> _manifests = new List<ModOptionsManifest>();
        private readonly List<HBSDOTweenToggle> _modTabToggles = new List<HBSDOTweenToggle>();
        private readonly List<Button> _modTabButtons = new List<Button>();
        private ModOptionsManifest _selected;
        private readonly Dictionary<string, object> _pendingEdits = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        // Does NOT implement IScrollHandler so mouse-wheel events bubble to ScrollRect.
        private sealed class HoverNotifier : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Action OnEnter;
            public Action OnExit;

            public void OnPointerEnter(PointerEventData eventData) { if (OnEnter != null) OnEnter(); }
            public void OnPointerExit(PointerEventData eventData) { if (OnExit != null) OnExit(); }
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
            if (_instance == null || _instance._root == null) return;
            if (_instance._canvas != null && (_instance._canvas.renderMode != RenderMode.ScreenSpaceCamera || _instance._canvas.worldCamera == null))
            {
                _instance.AttachToUiCameraOrOverlay(_instance._canvas, 40);
                _instance.ApplyCareerLayer(_instance._root);
            }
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
            CleanupCareerTextures();
            if (_templateHolder != null) Destroy(_templateHolder);
            if (_instance == this) _instance = null;
            if (_careerPage == this) _careerPage = null;
        }

        private static void EnsureInstance()
        {
            if (_instance != null && _instance._root != null) return;
            if (_instance == null)
            {
                var host = new GameObject("ModOptionsOverlayHost");
                DontDestroyOnLoad(host);
                _instance = host.AddComponent<ModOptionsOverlay>();
            }
            _instance.BuildUi();
        }

        private TMP_FontAsset GetHbsFont()
        {
            if (_hbsFont != null) return _hbsFont;
            TMP_Text[] texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_FontAsset f = texts[i] != null ? texts[i].font : null;
                if (f != null && texts[i].gameObject.scene.IsValid())
                    return _hbsFont = f;
            }
            TMP_FontAsset[] all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (all != null && all.Length > 0) _hbsFont = all[0];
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

        private static GameObject CloneInactive(GameObject prefab, Transform parent)
        {
            var holder = new GameObject("ModOptionsInactiveInst");
            holder.SetActive(false);
            try
            {
                GameObject inst = Instantiate(prefab, holder.transform, false);
                inst.SetActive(false);
                inst.transform.SetParent(parent, false);
                return inst;
            }
            finally
            {
                DestroyImmediate(holder);
            }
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

        private Transform GetTemplateHolder()
        {
            if (_templateHolder == null)
            {
                _templateHolder = new GameObject("ModOptionsTemplates");
                _templateHolder.transform.SetParent(transform, false);
                _templateHolder.SetActive(false);
            }
            return _templateHolder.transform;
        }

        private void ExtractGameModuleTemplates()
        {
            GameObject gmPrefab = LoadHbsPrefab("uimodules/settingsmenus/uixPrfPanl_STG_gameModule", "UIModules/SettingsMenus/uixPrfPanl_STG_gameModule");
            if (gmPrefab == null) return;

            Transform holder = GetTemplateHolder();
            GameObject gm = CloneInactive(gmPrefab, holder);
            try
            {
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
                DestroyImmediate(gm);
            }
        }

        private void BuildUi()
        {
            _root = new GameObject("ModOptionsCanvas");
            _root.transform.SetParent(transform, false);
            _root.SetActive(false);
            _canvas = _root.AddComponent<Canvas>();
            AttachToUiCameraOrOverlay(_canvas, 40);
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _root.AddComponent<GraphicRaycaster>();

            ExtractGameModuleTemplates();

            GameObject settingsPrefab = LoadHbsPrefab("uimodules/global/uixPrfPanl_settingsMenu", "UIModules/Global/uixPrfPanl_settingsMenu");
            if (settingsPrefab == null || !BuildHbsChrome(settingsPrefab))
            {
                ModEntry.Log("Unable to build HBS settings shell.");
                Destroy(_root);
                _root = null;
                _canvas = null;
            }
            else
            {
                ApplyCareerLayer(_root);
            }
        }

        private bool BuildHbsChrome(GameObject settingsPrefab)
        {
            GameObject shell = CloneInactive(settingsPrefab, _root.transform);
            try
            {
                shell.name = "HbsSettingsChrome";
                SettingsMenu sm = shell.GetComponent<SettingsMenu>();
                if (sm != null) DestroyImmediate(sm);
                StripComponentsByName(shell, "DOTweenAnimation", false);

                Transform rep = shell.transform.Find("Representation");
                Transform settingsPanel = rep != null ? rep.Find("OBJ_settingsPanel") : null;
                Transform leftPanel = settingsPanel != null ? FindDeep(settingsPanel, "OBJ_LeftPanel") : null;
                Transform rightPanel = settingsPanel != null ? FindDeep(settingsPanel, "OBJ_RightPanel") : null;
                Transform bottomBar = settingsPanel != null ? settingsPanel.Find("bottomBarButtons") : null;
                Transform topArea = settingsPanel != null ? settingsPanel.Find("topArea") : null;
                if (leftPanel == null || rightPanel == null || bottomBar == null || topArea == null)
                {
                    DestroyImmediate(shell);
                    return false;
                }

                SetChildActive(rep, "languageSelectDropdown", false);
                SetChildActive(rep, "dateFormatSelectDropdown", false);
                SetChildActive(rep, "PrivacyPolicyLink", false);

                Transform bgOverlay = rep.Find("image_bgOverlay");
                Graphic bgGraphic = bgOverlay != null ? bgOverlay.GetComponent<Graphic>() : null;
                if (bgGraphic != null)
                {
                    bgGraphic.raycastTarget = true;
                }
                else
                {
                    var blocker = rep.gameObject.AddComponent<Image>();
                    blocker.color = new Color(0f, 0f, 0f, 0.65f);
                }

                Transform titleTr = topArea.Find("headerTitleText");
                if (titleTr != null) SetHbsText(titleTr.gameObject, "MOD OPTIONS");

                Transform closeBtnTr = FindDeep(topArea, "uixPrfBttn_SIM_backButton");
                HBSDOTweenButton closeBtn = closeBtnTr != null ? closeBtnTr.GetComponent<HBSDOTweenButton>() : null;
                if (closeBtn != null)
                {
                    closeBtn.parentUIModule = null;
                    closeBtn.OnClicked = new UnityEvent();
                    closeBtn.OnClicked.AddListener(Close);
                }

                SetChildActive(bottomBar, "resetToDefault_button-NEEDSTOCONTEXTUALLYRESETSELECTEDTODEFAULTS", false);
                SetupLeftPanel(leftPanel);
                SetupRightPanel(rightPanel);
                SetupBottomBar(bottomBar);

                shell.SetActive(true);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log("HBS settings shell clone failed: " + ex.Message);
                DestroyImmediate(shell);
                return false;
            }
        }

        private void SetupLeftPanel(Transform leftPanel)
        {
            Transform leftHeaderTitle = FindDeep(leftPanel, "headerTitle");
            if (leftHeaderTitle != null) SetHbsText(leftHeaderTitle.gameObject, "MODS");

            ExtractModTabTemplate(leftPanel);

            Button careerBtn = CreateConsoleChoice("CareerOptionsEntry", leftPanel, 0f, 0f, 0f, 0f, OnCareerOptionsClicked);
            SetConsoleSelected(careerBtn, true);
            SetRect(careerBtn.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 18f, -104f, -14f, -52f);
            TextMeshProUGUI careerLbl = CsLabel("Label", careerBtn.transform, ModStrings.Get("modOptions.careerOptionsButton"), GetConsoleHeadFont(), 19f, CsAmberLit, FontStyles.Bold);
            careerLbl.alignment = TextAlignmentOptions.MidlineLeft;
            SetRect(careerLbl.rectTransform, 0f, 0f, 0.72f, 1f, 14f, 0f, 0f, 0f);
            TextMeshProUGUI careerOpen = CsLabel("Action", careerBtn.transform, ModStrings.Get("modOptions.careerOptionsAction"), GetConsoleTextFont(), 13f, CsAmber, FontStyles.Bold);
            careerOpen.alignment = TextAlignmentOptions.MidlineRight;
            SetRect(careerOpen.rectTransform, 0.72f, 0f, 1f, 1f, 0f, 0f, -12f, 0f);
            _careerOptionsButtonGo = careerBtn.gameObject;
            _careerOptionsButtonGo.SetActive(false);

            _careerOptionsDividerGo = CreatePanel("CareerOptionsDivider", leftPanel, ColBorder);
            _careerOptionsDividerGo.GetComponent<Image>().raycastTarget = false;
            SetRect(_careerOptionsDividerGo.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 18f, -112f, -14f, -111f);
            _careerOptionsDividerGo.SetActive(false);

            ScrollRect modScroll = CreateScrollPanel("ModList", leftPanel, new Color(0f, 0f, 0f, 0.18f), 18f, 148f, -14f, -52f, out _modListContent);
            _modListRect = modScroll.GetComponent<RectTransform>();

            _resetAllButton = CreateButton("ResetAllMods", leftPanel, ResetAllLabel, ColBtnMuted, OnResetAllClicked);
            SetRect(_resetAllButton.GetComponent<RectTransform>(), 0f, 0f, 1f, 0f, 18f, 104f, -14f, 140f);
        }

        private void OnCareerOptionsClicked()
        {
            List<ModOptionsManifest> careerMods = CareerStartOptions.Collect(_manifests);
            if (careerMods.Count == 0) return;

            string previousModId = _selected != null ? _selected.ModId : null;
            if (_root != null) _root.SetActive(false);
            bool opened = OpenCareerStartFromModOptions(
                careerMods,
                () => ReturnFromCareerOptions(previousModId, true),
                () => ReturnFromCareerOptions(previousModId, false));
            if (!opened && _root != null)
                _root.SetActive(true);
        }

        private void ReturnFromCareerOptions(string previousModId, bool applied)
        {
            if (_root == null) return;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            RefreshMods(previousModId);
            if (applied) SetStatus(ModStrings.Get("modOptions.careerOptionsUpdated"), false);
        }

        private void ExtractModTabTemplate(Transform leftPanel)
        {
            Transform menuButtons = leftPanel.Find("menuButtons");
            if (menuButtons != null)
            {
                Transform tabSample = menuButtons.Find("uixPrfBttn_BASE_TabMedium-controls")
                    ?? menuButtons.Find("uixPrfBttn_BASE_TabMedium-game");
                if (tabSample != null)
                {
                    _modTabTemplate = tabSample.gameObject;
                    _modTabTemplate.transform.SetParent(GetTemplateHolder(), false);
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
        }

        private void SetupRightPanel(Transform rightPanel)
        {
            Transform rightHeaderTitle = FindDeep(rightPanel, "headerTitle-ChangeWithSelection");
            if (rightHeaderTitle != null)
                _modHeaderLocText = rightHeaderTitle.GetComponent<LocalizableText>();
            SetChildActive(rightPanel, "style", false);

            _modDescText = CreateTmpText("ModDesc", rightPanel, "Select a mod to edit its options.", 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.TopLeft);
            _modDescText.raycastTarget = false;
            SetRect(_modDescText.rectTransform, 0f, 1f, 1f, 1f, 20f, -96f, -220f, -50f);

            _modDefaultsButton = CreateButton("ModDefaults", rightPanel, "MOD DEFAULTS", ColBtnMuted, OnModDefaultsClicked);
            SetRect(_modDefaultsButton.GetComponent<RectTransform>(), 1f, 1f, 1f, 1f, -200f, -92f, -20f, -56f);

            GameObject descRule = CreatePanel("DescRule", rightPanel, ColBorder);
            descRule.GetComponent<Image>().raycastTarget = false;
            SetRect(descRule.GetComponent<RectTransform>(), 0f, 1f, 1f, 1f, 20f, -99f, -20f, -98f);

            _optionsScroll = CreateScrollPanel("OptionsList", rightPanel, new Color(0f, 0f, 0f, 0.14f), 16f, 126f, -16f, -102f, out _optionsContent);

            GameObject tipBorder = CreatePanel("TooltipBoxFrame", rightPanel, ColBorder);
            SetRect(tipBorder.GetComponent<RectTransform>(), 0f, 0f, 1f, 0f, 20f, 56f, -20f, 118f);

            GameObject tipBox = CreatePanel("TooltipBox", tipBorder.transform, ColPanelDark);
            StretchFill(tipBox.GetComponent<RectTransform>(), 1f);

            GameObject tipAccent = CreatePanel("TipAccent", tipBox.transform, ColAmber);
            SetRect(tipAccent.GetComponent<RectTransform>(), 0f, 0f, 0f, 1f, 0f, 0f, 3f, 0f);

            _tooltipText = CreateTmpText("TooltipText", tipBox.transform, DefaultTooltipHint, 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.MidlineLeft);
            _tooltipText.raycastTarget = false;
            WrapWithEllipsis(_tooltipText);
            SetRect(_tooltipText.rectTransform, 0f, 0f, 1f, 1f, 14f, 4f, -12f, -4f);
        }

        private void SetupBottomBar(Transform bottomBar)
        {
            List<HBSDOTweenButton> actionBtns = GetActionButtons(bottomBar);

            if (actionBtns.Count >= 1) ConfigureHbsActionButton(actionBtns[0], "REVERT", OnRevertClicked);
            if (actionBtns.Count >= 2) ConfigureHbsActionButton(actionBtns[1], "APPLY", OnApplyClicked);

            _statusText = CreateTmpText("Status", bottomBar, "", 14, FontStyles.Normal, new Color(0.75f, 0.90f, 0.75f, 1f), TextAlignmentOptions.MidlineLeft);
            _statusText.raycastTarget = false;
            _statusText.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            SetRect(_statusText.rectTransform, 0f, 0f, 0.56f, 1f, 20f, 0f, 0f, 0f);
        }

        private static List<HBSDOTweenButton> GetActionButtons(Transform bottomBar)
        {
            var actionBtns = new List<HBSDOTweenButton>();
            for (int i = 0; i < bottomBar.childCount; i++)
            {
                Transform child = bottomBar.GetChild(i);
                if (!child.gameObject.activeSelf || child.name != "uixPrfBttn_BASE_button2") continue;
                var btn = child.GetComponent<HBSDOTweenButton>();
                if (btn != null) actionBtns.Add(btn);
            }
            return actionBtns;
        }

        private static void ConfigureHbsActionButton(HBSDOTweenButton btn, string label, Action handler)
        {
            btn.parentUIModule = null;
            btn.OnClicked = new UnityEvent();
            btn.OnClicked.AddListener(() => handler());
            SetHbsText(btn.gameObject, label);
        }

        private void RefreshMods(string selectModId = null)
        {
            string modsDir = ModEntry.ModsDir;
            _manifests = ModEntry.ScanMods();

            bool hasCareerOptions = CareerStartOptions.Collect(_manifests).Count > 0;
            if (_careerOptionsButtonGo != null) _careerOptionsButtonGo.SetActive(hasCareerOptions);
            if (_careerOptionsDividerGo != null) _careerOptionsDividerGo.SetActive(hasCareerOptions);
            if (_modListRect != null)
                _modListRect.offsetMax = new Vector2(_modListRect.offsetMax.x, hasCareerOptions ? -118f : -52f);

            _modTabToggles.Clear();
            _modTabButtons.Clear();
            ClearChildren(_modListContent);
            _pendingEdits.Clear();

            if (_manifests.Count == 0)
            {
                _selected = null;
                if (_modHeaderLocText != null) _modHeaderLocText.SetText("{0}", "MOD OPTIONS");
                _modDescText.text = "No configurable mods found under " + (modsDir ?? "Mods") + ".";
                ClearChildren(_optionsContent);
                SetTooltipHint(null);
                SetStatus("No configurable mods discovered.", false);
                return;
            }

            BuildModListButtons();
            ModOptionsManifest target = null;
            if (!string.IsNullOrEmpty(selectModId))
            {
                for (int i = 0; i < _manifests.Count; i++)
                {
                    if (string.Equals(_manifests[i].ModId, selectModId, StringComparison.OrdinalIgnoreCase))
                    {
                        target = _manifests[i];
                        break;
                    }
                }
            }
            SelectMod(target ?? _manifests[0]);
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
                    Button btn = CreateButton("Mod_" + m.ModId, _modListContent, caption, ColBtnMuted,
                        () => SelectMod(m), TextAlignmentOptions.MidlineLeft, 14);
                    var le = btn.gameObject.AddComponent<LayoutElement>();
                    le.preferredHeight = 38f;
                    le.flexibleWidth = 1f;
                    _modTabToggles.Add(null);
                    _modTabButtons.Add(btn);
                }
            }
            ApplyCareerLayer(_modListContent.gameObject);
        }

        private void UpdateModListSelection()
        {
            for (int i = 0; i < _manifests.Count; i++)
            {
                bool isSel = _manifests[i] == _selected;
                if (i < _modTabToggles.Count && _modTabToggles[i] != null)
                    _modTabToggles[i].SetToggled(isSel);
                else if (i < _modTabButtons.Count && _modTabButtons[i] != null)
                    ApplyButtonColors(_modTabButtons[i], isSel ? new Color(0.17f, 0.23f, 0.31f, 1f) : ColBtnMuted);
            }
        }

        private void SelectMod(ModOptionsManifest manifest)
        {
            _selected = manifest;
            _pendingEdits.Clear();
            ModOptionsStore.LoadValues(manifest);
            if (_modHeaderLocText != null) _modHeaderLocText.SetText("{0}", manifest.ModName.ToUpperInvariant());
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
            ApplyCareerLayer(_optionsContent.gameObject);
        }

        private void BuildOptionRow(OptionDescriptor opt, int index)
        {
            GameObject row = CreatePanel("Opt_" + opt.Key, _optionsContent, (index % 2 == 0) ? ColRowEven : ColRowOdd);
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
            SetRect(label.rectTransform, 0f, 0f, 0.56f, 1f, 12f, 0f, 0f, 0f);

            TextMeshProUGUI badgeText = CreateTmpText("Badge", row.transform, "<color=" + badgeHex + ">[" + badge + "]</color>", 12, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            badgeText.raycastTarget = false;
            SetRect(badgeText.rectTransform, 0.57f, 0f, 0.71f, 1f);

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
                    Button toggleBtn = CreateButton("BoolBtn", row.transform, on ? "ON" : "OFF", on ? ColToggleOn : ColToggleOff, null);
                    SetRect(toggleBtn.GetComponent<RectTransform>(), 0.73f, 0.14f, 0.98f, 0.86f);
                    TextMeshProUGUI btnTxt = toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
                    toggleBtn.onClick.AddListener(() =>
                    {
                        object cur = GetPendingOrCurrent(opt);
                        bool next = !(cur is bool && (bool)cur);
                        _pendingEdits[opt.Key] = next;
                        SetTooltipHint(opt);
                        btnTxt.text = next ? "ON" : "OFF";
                        ApplyButtonColors(toggleBtn, next ? ColToggleOn : ColToggleOff);
                    });
                }
            }
            else if (opt.Type == OptionType.Enum && opt.Choices != null && opt.Choices.Length > 0)
            {
                string s = opt.GetChoiceLabel(curVal ?? opt.Choices[0]);
                Button cycleBtn = CreateButton("EnumBtn", row.transform, s, ColBtnMuted, null);
                SetRect(cycleBtn.GetComponent<RectTransform>(), 0.73f, 0.14f, 0.98f, 0.86f);
                TextMeshProUGUI btnTxt = cycleBtn.GetComponentInChildren<TextMeshProUGUI>();
                cycleBtn.onClick.AddListener(() =>
                {
                    string cur = Convert.ToString(GetPendingOrCurrent(opt), CultureInfo.InvariantCulture);
                    int idx = Array.FindIndex(opt.Choices, c => string.Equals(c, cur, StringComparison.OrdinalIgnoreCase));
                    string next = opt.Choices[(idx + 1) % opt.Choices.Length];
                    _pendingEdits[opt.Key] = next;
                    btnTxt.text = opt.GetChoiceLabel(next);
                    SetTooltipHint(opt);
                });
            }
            else
            {
                InputField input = CreateInputField("Input", row.transform, Convert.ToString(curVal ?? "", CultureInfo.InvariantCulture));
                SetRect(input.GetComponent<RectTransform>(), 0.73f, 0.14f, 0.98f, 0.86f);
                input.onValueChanged.AddListener(text => _pendingEdits[opt.Key] = text);
            }
        }

        private void BuildHbsBoolControl(Transform row, OptionDescriptor opt, bool initialOn)
        {
            TextMeshProUGUI stateText = CreateTmpText("BoolState", row, initialOn ? "ENABLED" : "DISABLED",
                12, FontStyles.Bold, initialOn ? ColAmber : ColTextMuted, TextAlignmentOptions.MidlineRight);
            stateText.raycastTarget = false;
            SetRect(stateText.rectTransform, 0.73f, 0f, 0.91f, 1f, 0f, 0f, -6f, 0f);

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
                SetTooltipHint(opt);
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
            string tip = opt.GetChoiceTooltip(GetPendingOrCurrent(opt)) ?? opt.Tooltip;
            if (string.IsNullOrWhiteSpace(tip)) tip = "No additional description.";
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
                if (summary.NextLoadAppliedCount > 0) msg += " Next load/mission: " + summary.NextLoadAppliedCount + ".";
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

        /// <summary>Stages the selected mod's default values as pending edits; APPLY saves them, REVERT drops them.</summary>
        private void OnModDefaultsClicked()
        {
            if (_selected == null) return;
            Dictionary<string, object> defaults = ModOptionsDefaults.GetResetChanges(_selected);
            _pendingEdits.Clear();
            foreach (var kv in defaults) _pendingEdits[kv.Key] = kv.Value;
            RebuildOptionRows();
            SetStatus(defaults.Count == 0
                ? "Already at this mod's defaults."
                : "Set " + defaults.Count + " option(s) to default. Press APPLY to save or REVERT to undo.", false);
        }

        /// <summary>First click arms, a second click within a few seconds saves every mod's defaults.</summary>
        private void OnResetAllClicked()
        {
            if (Time.unscaledTime > _resetAllConfirmUntil)
            {
                _resetAllConfirmUntil = Time.unscaledTime + ResetAllConfirmSeconds;
                SetResetAllArmed(true);
                SetStatus("Restores default values for all mods. Click 'Reset all mods' again to confirm.", true);
                return;
            }
            _resetAllConfirmUntil = 0f;
            SetResetAllArmed(false);

            int modsReset = 0, saved = 0, applied = 0, restart = 0;
            var failed = new List<string>();
            for (int i = 0; i < _manifests.Count; i++)
            {
                ModOptionsManifest m = _manifests[i];
                try
                {
                    ModOptionsStore.LoadValues(m);
                    Dictionary<string, object> changes = ModOptionsDefaults.GetResetChanges(m);
                    if (changes.Count == 0) continue;
                    LiveReloadApplier.ApplySummary summary = LiveReloadApplier.Apply(m, changes);
                    modsReset++;
                    saved += summary.SavedCount;
                    applied += summary.LiveAppliedCount + summary.NextLoadAppliedCount;
                    restart += summary.RestartRequiredCount;
                }
                catch (Exception ex)
                {
                    failed.Add(m.ModName);
                    ModEntry.Log("Reset to defaults failed for " + m.ModId + ": " + ex.Message);
                }
            }

            _pendingEdits.Clear();
            RebuildOptionRows();

            string msg = modsReset == 0 ? "All mods are already at their defaults." : "Reset " + saved + " setting(s) across " + modsReset + " mod(s).";
            if (applied > 0) msg += " Applied: " + applied + ".";
            if (restart > 0) msg += " Restart required for " + restart + " setting(s).";
            if (failed.Count > 0) msg += " Failed: " + string.Join(", ", failed.ToArray()) + ".";
            SetStatus(msg, failed.Count > 0);
        }

        private void Update()
        {
            if (_resetAllConfirmUntil > 0f && Time.unscaledTime > _resetAllConfirmUntil)
            {
                _resetAllConfirmUntil = 0f;
                SetResetAllArmed(false);
            }
        }

        /// <summary>While waiting for the confirming click, the button turns red so it reads as armed.</summary>
        private void SetResetAllArmed(bool armed)
        {
            if (_resetAllButton != null)
                ApplyButtonColors(_resetAllButton, armed ? ColResetArmed : ColBtnMuted);
        }

        private void SetStatus(string text, bool isError)
        {
            if (_statusText == null) return;
            _statusText.text = text ?? "";
            _statusText.color = isError ? new Color(0.96f, 0.45f, 0.45f, 1f) : new Color(0.75f, 0.92f, 0.75f, 1f);
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return go;
        }

        private ScrollRect CreateScrollPanel(
            string name,
            Transform parent,
            Color bgColor,
            float left,
            float bottom,
            float right,
            float top,
            out Transform contentTransform)
        {
            GameObject scrollGo = CreatePanel(name, parent, bgColor);
            SetRect(scrollGo.GetComponent<RectTransform>(), 0f, 0f, 1f, 1f, left, bottom, right, top);

            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.inertia = true;
            scrollRect.decelerationRate = 0.135f;
            scrollRect.scrollSensitivity = 48f;

            GameObject viewport = CreatePanel("Viewport", scrollGo.transform, new Color(0f, 0f, 0f, 0.01f));
            RectTransform vrt = viewport.GetComponent<RectTransform>();
            SetRect(vrt, 0f, 0f, 1f, 1f, 0f, 0f, _hbsScrollbarTemplate != null ? -14f : 0f, 0f);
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

            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (_hbsScrollbarTemplate != null)
            {
                GameObject sbGo = Instantiate(_hbsScrollbarTemplate, scrollGo.transform, false);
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
                scrollRect.verticalScrollbar = sb;
                scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
                scrollRect.verticalScrollbarSpacing = 2f;
            }

            scrollRect.content = crt;
            contentTransform = content.transform;
            return scrollRect;
        }

        /// <summary>
        /// Wraps the text inside its rect and ends it with an ellipsis when the last line would pass the rect's lower edge.
        /// A new TextMeshProUGUI copies its wrapping from TMP Settings, and CreateTmpText sets none, so the help
        /// text had no wrapping and ran on as one line. TMP 3.2 (UCU 3.x) replaced the bool enableWordWrapping, an
        /// error to compile against there, with textWrappingMode; retail 1.9.1 has only the bool. The member is
        /// looked up by name so the same source builds against both.
        /// </summary>
        private static void WrapWithEllipsis(TMP_Text text)
        {
            text.overflowMode = TextOverflowModes.Ellipsis;
            Wrap(text);
        }

        private static void Wrap(TMP_Text text)
        {
            PropertyInfo mode = typeof(TMP_Text).GetProperty("textWrappingMode");
            if (mode != null)
            {
                mode.SetValue(text, Enum.Parse(mode.PropertyType, "Normal"), null);
                return;
            }
            PropertyInfo flag = typeof(TMP_Text).GetProperty("enableWordWrapping");
            if (flag != null) flag.SetValue(text, true, null);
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
            SetRect(t.rectTransform, 0f, 0f, 1f, 1f, align == TextAlignmentOptions.MidlineLeft ? 12f : 4f, 0f, -4f, 0f);
            btn.onClick.AddListener(() =>
            {
                // Drop focus so Unity's white "Selected" tint doesn't wash out the white label after a click.
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                if (onClick != null) onClick();
            });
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
            SetRect(t.rectTransform, 0f, 0f, 1f, 1f, 8f, 2f, -8f, -2f);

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

        private static void StretchFill(RectTransform rt, float inset = 0f)
        {
            SetRect(rt, 0f, 0f, 1f, 1f, inset, inset, -inset, -inset);
        }

        private static void SetRect(RectTransform rt, float minX, float minY, float maxX, float maxY,
            float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }
    }
}

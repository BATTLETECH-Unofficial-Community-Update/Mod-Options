using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Data;
using BattleTech.UI;
using ModOptions.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModOptions
{
    /// <summary>
    /// The Career Options screen, styled to match UCP-CustomStarts' ConsolePage: centered 1220x764 window with a 2px white border,
    /// translucent left tab pane, dark right pane with a retail console banner (fade + scanlines), flat option cards, and a black bottom bar.
    /// Used both at new career creation (CONFIRM) and when opened from Mod Options (BACK TO MOD OPTIONS / APPLY).
    /// </summary>
    internal sealed partial class ModOptionsOverlay
    {
        private const int ChoicesPerLine = 4;
        private const float CsWinWidth = 1220f;
        private const float CsBodyHeight = 692f;
        private const float CsBarHeight = 72f;
        private const float CsLeftWidth = 420f;
        private const float CsRightWidth = CsWinWidth - CsLeftWidth;
        private const float CsMargin = 28f;
        private const float CsListWidth = CsLeftWidth - 2f * CsMargin;
        private const float CsTabHeight = 58f;
        private const float CsTabGap = 6f;
        private const float CsTextLeft = CsLeftWidth + 40f;
        private const float CsTextWidth = 730f;
        private const float CsPictureHeight = 210f;

        private const string MainBannerSprite = "uixTxrSpot_ComputerScreen";
        private const string AdditionalBannerSprite = "uixTxrSpot_DailyBriefing";

        private static readonly string[] PreferredSectionOrder =
        {
            "Combat Rules",
            "Fog of War & Weather",
            "Missions & AI",
            "Campaign & Salvage"
        };

        internal static readonly Color CsAmber = new Color32(0xF7, 0x9B, 0x26, 0xFF);
        internal static readonly Color CsAmberLit = new Color32(0xFF, 0xB3, 0x47, 0xFF);
        internal static readonly Color CsAmberDim = new Color32(0x4A, 0x30, 0x10, 0xE0);
        internal static readonly Color CsText = new Color32(0xD7, 0xD7, 0xD7, 0xFF);
        internal static readonly Color CsTextDim = new Color32(0xA1, 0xA1, 0xA1, 0xFF);
        internal static readonly Color CsRowFill = new Color32(0x1B, 0x1C, 0x20, 0xFF);
        internal static readonly Color CsChoiceFill = new Color32(0x24, 0x26, 0x29, 0x90);
        internal static readonly Color CsChoiceBorder = new Color32(0xD6, 0xD6, 0xD6, 0xFF);
        internal static readonly Color CsScrollFill = new Color32(0x7A, 0x7D, 0x82, 0xFF);
        internal static readonly Color CsPaneFill = new Color32(0x0D, 0x0D, 0x0D, 0xFF);
        internal static readonly Color CsLeftFill = new Color(0.03f, 0.03f, 0.04f, 0.82f);
        internal static readonly Color CsBarFill = Color.black;
        internal static readonly Color CsRestartColor = new Color32(0xE8, 0x9A, 0x68, 0xFF);

        private sealed class CareerOptionEntry
        {
            public ModOptionsManifest Manifest;
            public OptionDescriptor Option;
            public string Section;
        }

        private static ModOptionsOverlay _careerPage;

        private List<ModOptionsManifest> _careerMods;
        private readonly Dictionary<ModOptionsManifest, Dictionary<string, object>> _careerChoices = new Dictionary<ModOptionsManifest, Dictionary<string, object>>();
        private readonly List<CareerOptionEntry> _mainOptions = new List<CareerOptionEntry>();
        private readonly List<CareerOptionEntry> _additionalOptions = new List<CareerOptionEntry>();
        private Action _onCareerConfirmed;
        private Action _onCareerCancelled;
        private bool _fromModOptions;
        private CareerStartTab _activeTab = CareerStartTab.Main;

        private TMP_FontAsset _consoleHeadFont;
        private TMP_FontAsset _consoleTextFont;
        private Image _bannerImage;
        private AspectRatioFitter _bannerFit;
        private string _bannerSpriteId;
        private Texture2D _bannerFadeTex;
        private Texture2D _bannerScanTex;
        private TextMeshProUGUI _tabTitleText;
        private TextMeshProUGUI _tabSubtitleText;
        private Button _mainTabBtn;
        private TextMeshProUGUI _mainTabLabel;
        private TextMeshProUGUI _mainTabCount;
        private Button _additionalTabBtn;
        private TextMeshProUGUI _additionalTabLabel;
        private TextMeshProUGUI _additionalTabCount;
        private ScrollRect _careerScroll;
        private RectTransform _careerContent;
        private RectTransform _careerWindow;
        private GameObject _restartModal;
        private Action _pendingAfterRestartModal;
        private int _careerCanvasLayer = -1;

        public static bool IsCareerStartOpen
        {
            get { return _careerPage != null; }
        }

        /// <summary>Opens the Career Options screen at new career start. False when the page can't be built.</summary>
        public static bool OpenCareerStart(List<ModOptionsManifest> mods, Action onConfirmed)
        {
            return OpenCareerScreen(mods, false, onConfirmed, null);
        }

        /// <summary>Opens the Career Options screen from the Escape -> Mod Options screen.</summary>
        public static bool OpenCareerStartFromModOptions(List<ModOptionsManifest> mods, Action onApplied, Action onCancelled)
        {
            return OpenCareerScreen(mods, true, onApplied, onCancelled);
        }

        private static bool OpenCareerScreen(List<ModOptionsManifest> mods, bool fromModOptions, Action onConfirmed, Action onCancelled)
        {
            if (_careerPage != null) return false;
            var host = new GameObject("ModOptionsCareerStartHost");
            DontDestroyOnLoad(host);
            var page = host.AddComponent<ModOptionsOverlay>();
            try
            {
                page._careerMods = mods;
                page._fromModOptions = fromModOptions;
                page._onCareerConfirmed = onConfirmed;
                page._onCareerCancelled = onCancelled;
                page.CollectEntries();
                if (page._mainOptions.Count == 0 && page._additionalOptions.Count == 0)
                {
                    Destroy(host);
                    return false;
                }
                page._activeTab = page._mainOptions.Count > 0 ? CareerStartTab.Main : CareerStartTab.Additional;
                page.BuildCareerConsoleUi();
                if (page._root != null)
                {
                    page._root.SetActive(true);
                    page.SelectCareerTab(page._activeTab);
                    _careerPage = page;
                    return true;
                }
            }
            catch (Exception ex)
            {
                ModEntry.Log("Career options page not built: " + ex);
            }
            Destroy(host);
            return false;
        }

        public static void ConfirmCareerStart()
        {
            ModOptionsOverlay page = _careerPage;
            if (page == null) return;
            if (page._restartModal != null)
            {
                page.DismissRestartModal();
                return;
            }
            page.CommitCareerChoices();
        }

        public static void HandleCareerEnter()
        {
            ConfirmCareerStart();
        }

        public static void HandleCareerEscape()
        {
            ModOptionsOverlay page = _careerPage;
            if (page == null) return;
            if (page._restartModal != null)
            {
                if (page._fromModOptions) page.DismissRestartModal();
                return;
            }
            if (page._fromModOptions)
                page.CancelCareerScreen();
        }

        private void CollectEntries()
        {
            _mainOptions.Clear();
            _additionalOptions.Clear();
            _careerChoices.Clear();

            for (int i = 0; i < _careerMods.Count; i++)
            {
                ModOptionsManifest mod = _careerMods[i];
                var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (OptionDescriptor opt in CareerStartOptions.Of(mod))
                {
                    object initial = opt.Value != null ? opt.Value : opt.DefaultValue;
                    if (initial == null)
                        initial = opt.Type == OptionType.Bool ? (object)false : (opt.Choices != null && opt.Choices.Length > 0 ? (object)opt.Choices[0] : "");
                    map[opt.Key] = initial;

                    var entry = new CareerOptionEntry
                    {
                        Manifest = mod,
                        Option = opt,
                        Section = !string.IsNullOrWhiteSpace(opt.CareerStartSection)
                            ? opt.CareerStartSection.Trim()
                            : (!string.IsNullOrWhiteSpace(opt.Section) ? opt.Section.Trim() : ModStrings.Get("careerScreen.defaultSection"))
                    };
                    if (opt.CareerStartTab == CareerStartTab.Additional)
                        _additionalOptions.Add(entry);
                    else
                        _mainOptions.Add(entry);
                }
                if (map.Count > 0)
                    _careerChoices[mod] = map;
            }
        }

        private TMP_FontAsset GetConsoleHeadFont()
        {
            if (_consoleHeadFont != null) return _consoleHeadFont;
            _consoleHeadFont = Resources.Load<TMP_FontAsset>("fonts & materials/UnitedSansReg-Medium SDF") ?? GetHbsFont();
            return _consoleHeadFont;
        }

        private TMP_FontAsset GetConsoleTextFont()
        {
            if (_consoleTextFont != null) return _consoleTextFont;
            _consoleTextFont = Resources.Load<TMP_FontAsset>("fonts & materials/ProximaNova-Regular SDF") ?? GetConsoleHeadFont();
            return _consoleTextFont;
        }

        private void BuildCareerConsoleUi()
        {
            _root = new GameObject("ModOptionsCanvas");
            _root.transform.SetParent(transform, false);
            _root.SetActive(false);

            var canvas = _root.AddComponent<Canvas>();
            AttachToUiCameraOrOverlay(canvas);

            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _root.AddComponent<GraphicRaycaster>();

            // Full-screen dim blocker behind window (matches ConsolePage Representation)
            Image dim = CsChild<Image>("Representation", _root.transform);
            dim.color = new Color(0f, 0f, 0f, 0.62f);
            dim.raycastTarget = true;
            StretchFill(dim.rectTransform);

            _careerWindow = CsChild<RectTransform>("Window", dim.transform);
            _careerWindow.anchorMin = _careerWindow.anchorMax = _careerWindow.pivot = new Vector2(0.5f, 0.5f);
            _careerWindow.anchoredPosition = Vector2.zero;
            _careerWindow.sizeDelta = new Vector2(CsWinWidth, CsBodyHeight + CsBarHeight);

            // Left translucent pane, Right solid pane, Bottom black bar + hairline separator
            CsBlock("Left", _careerWindow, CsLeftFill, 0f, 0f, CsLeftWidth, CsBodyHeight);
            CsBlock("Right", _careerWindow, CsPaneFill, CsLeftWidth, 0f, CsRightWidth, CsBodyHeight);
            CsBlock("Bar", _careerWindow, CsBarFill, 0f, CsBodyHeight, CsWinWidth, CsBarHeight);
            CsBlock("BarRule", _careerWindow, new Color(1f, 1f, 1f, 0.16f), 0f, CsBodyHeight, CsWinWidth, 1f);

            // Left pane heading & note
            TextMeshProUGUI heading = CsLabel("Heading", _careerWindow, ModStrings.Get("careerScreen.heading"), GetConsoleHeadFont(), 32f, Color.white, FontStyles.Bold);
            CsPlace(heading.rectTransform, CsMargin, 28f, CsListWidth, 42f);

            string noteCopy = ResolveCareerNote();
            TextMeshProUGUI note = CsLabel("IntroNote", _careerWindow, noteCopy, GetConsoleTextFont(), 15f, CsTextDim, FontStyles.Normal);
            Wrap(note);
            note.lineSpacing = 6f;
            CsPlace(note.rectTransform, CsMargin, 78f, CsListWidth, 152f);

            // Left pane tab rows
            float tabY = 244f;
            if (_mainOptions.Count > 0)
            {
                _mainTabBtn = CreateConsoleTabRow("TabMain", _careerWindow, CsMargin, tabY, CsListWidth, CsTabHeight,
                    ModStrings.Get("careerScreen.mainTabTitle"), FormatOptionCount(_mainOptions.Count),
                    () => SelectCareerTab(CareerStartTab.Main), out _mainTabLabel, out _mainTabCount);
                tabY += CsTabHeight + CsTabGap;
            }
            if (_additionalOptions.Count > 0)
            {
                _additionalTabBtn = CreateConsoleTabRow("TabAdditional", _careerWindow, CsMargin, tabY, CsListWidth, CsTabHeight,
                    ModStrings.Get("careerScreen.additionalTabTitle"), FormatOptionCount(_additionalOptions.Count),
                    () => SelectCareerTab(CareerStartTab.Additional), out _additionalTabLabel, out _additionalTabCount);
            }

            // Restore Recommended button near bottom of left pane
            Button restoreBtn = CreateConsoleChoice("RestoreRecommended", _careerWindow, CsMargin, CsBodyHeight - 64f, CsListWidth, 42f, RestoreCareerDefaults);
            TextMeshProUGUI restoreTxt = CsLabel("Label", restoreBtn.transform, ModStrings.Get("careerScreen.restoreRecommended"), GetConsoleHeadFont(), 16f, CsText, FontStyles.Normal);
            restoreTxt.alignment = TextAlignmentOptions.Center;
            StretchFill(restoreTxt.rectTransform);

            // Right pane console banner + title + subtitle
            BuildBannerPicture(_careerWindow);

            _tabTitleText = CsLabel("TabTitle", _careerWindow, "", GetConsoleHeadFont(), 36f, Color.white, FontStyles.Bold | FontStyles.UpperCase);
            CsPlace(_tabTitleText.rectTransform, CsTextLeft, 126f, CsTextWidth, 46f);

            _tabSubtitleText = CsLabel("TabSubtitle", _careerWindow, "", GetConsoleTextFont(), 16f, CsAmber, FontStyles.Normal);
            CsPlace(_tabSubtitleText.rectTransform, CsTextLeft, 174f, CsTextWidth, 26f);

            // Right pane scrollable option area
            RectTransform scrollHost = CsChild<RectTransform>("OptionsScroll", _careerWindow);
            CsPlace(scrollHost, CsTextLeft, 212f, CsTextWidth, CsBodyHeight - 212f - 16f);
            _careerContent = (RectTransform)ConsoleScrollArea.Build(scrollHost.gameObject, CsScrollFill).transform;
            _careerScroll = scrollHost.GetComponent<ScrollRect>();
            VerticalLayoutGroup stack = _careerContent.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(0, 14, 0, 12);
            stack.spacing = 10f;
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = true;
            stack.childForceExpandHeight = false;

            // Bottom bar: optional Back (Mod Options mode) + retail HBS beveled Confirm/Apply button
            if (_fromModOptions)
            {
                Button back = CreateConsoleClickable("BackButton", _careerWindow, CsBarFill, 0f, CsBodyHeight + 1f, CsLeftWidth, CsBarHeight - 1f, CancelCareerScreen);
                TextMeshProUGUI backText = CsLabel("Label", back.transform, ModStrings.Get("careerScreen.backToModOptions"), GetConsoleHeadFont(), 20f, CsTextDim, FontStyles.Normal);
                backText.alignment = TextAlignmentOptions.MidlineLeft;
                CsPlace(backText.rectTransform, CsMargin, 0f, CsListWidth, CsBarHeight - 1f);
            }

            string confirmCaption = ModStrings.Get(_fromModOptions ? "careerScreen.apply" : "careerScreen.confirm");
            const float confirmWidth = 220f;
            const float confirmHeight = 42f;
            RectTransform confirmRt = CreateHbsPrimaryButton("CareerStartConfirm", _careerWindow, confirmCaption, confirmWidth, confirmHeight, ConfirmCareerStart);
            CsPlace(confirmRt, CsWinWidth - confirmWidth - CsMargin, CsBodyHeight + (CsBarHeight - confirmHeight) * 0.5f, confirmWidth, confirmHeight);

            // Crisp 2px white border around the whole window (exact ConsolePage.cs)
            AddConsoleBorder(_careerWindow, Color.white, 2f);
            ApplyCareerLayer(_root);
        }

        private void AttachToUiCameraOrOverlay(Canvas canvas, int orderOffset = 50)
        {
            try
            {
                UIManager ui = UIManager.Instance;
                Camera eye = ui != null ? ui.UICamera : null;
                if (eye != null && ui.PopupRoot != null)
                {
                    int layer = ui.PopupRoot.gameObject.layer;
                    if ((eye.cullingMask & (1 << layer)) == 0)
                    {
                        layer = (eye.cullingMask & (1 << 5)) != 0 ? 5 : 0;
                        if ((eye.cullingMask & (1 << layer)) == 0)
                        {
                            for (int i = 0; i < 32; i++)
                                if ((eye.cullingMask & (1 << i)) != 0) { layer = i; break; }
                        }
                    }
                    _careerCanvasLayer = layer;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = eye;
                    canvas.planeDistance = (eye.nearClipPlane + eye.farClipPlane) * 0.5f;
                    canvas.overrideSorting = true;
                    canvas.sortingLayerID = ui.PopupRoot.sortingLayerID;
                    canvas.sortingOrder = ui.PopupRoot.sortingOrder + orderOffset;
                    return;
                }
            }
            catch (Exception ex)
            {
                ModEntry.Log("Falling back to overlay canvas for Mod Options: " + ex.Message);
            }
            _careerCanvasLayer = -1;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 460 + orderOffset;
        }

        private void ApplyCareerLayer(GameObject go)
        {
            if (_careerCanvasLayer < 0 || go == null) return;
            SetLayerRecursive(go, _careerCanvasLayer);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private string ResolveCareerNote()
        {
            if (_careerMods != null)
            {
                for (int i = 0; i < _careerMods.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(_careerMods[i].CareerStartNote))
                        return _careerMods[i].CareerStartNote;
                }
            }
            return ModStrings.Get("careerScreen.defaultNote");
        }

        private static string FormatOptionCount(int count)
        {
            return count == 1
                ? ModStrings.Get("careerScreen.optionCountOne")
                : ModStrings.Format("careerScreen.optionCountMany", "count", count.ToString());
        }

        private void BuildBannerPicture(Transform parent)
        {
            RectTransform frame = CsChild<RectTransform>("Picture", parent);
            CsPlace(frame, CsLeftWidth, 0f, CsRightWidth, CsPictureHeight);
            frame.gameObject.AddComponent<RectMask2D>();

            _bannerImage = CsChild<Image>("Image", frame);
            _bannerImage.raycastTarget = false;
            _bannerImage.enabled = false;
            _bannerFit = _bannerImage.gameObject.AddComponent<AspectRatioFitter>();

            _bannerFadeTex = new Texture2D(1, 64, TextureFormat.RGBA32, false);
            _bannerFadeTex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 64; y++)
            {
                Color c = CsPaneFill;
                c.a = Mathf.Clamp01(1.18f - y / 56f);
                _bannerFadeTex.SetPixel(0, y, c);
            }
            _bannerFadeTex.Apply();
            RawImage fade = CsChild<RawImage>("Fade", frame);
            fade.texture = _bannerFadeTex;
            fade.raycastTarget = false;
            StretchFill(fade.rectTransform);

            _bannerScanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false);
            _bannerScanTex.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < 4; y++)
                _bannerScanTex.SetPixel(0, y, new Color(0f, 0f, 0f, y < 2 ? 0.14f : 0f));
            _bannerScanTex.Apply();
            RawImage scan = CsChild<RawImage>("ScanLines", frame);
            scan.texture = _bannerScanTex;
            scan.raycastTarget = false;
            scan.uvRect = new Rect(0f, 0f, 1f, CsPictureHeight / 4f);
            StretchFill(scan.rectTransform);
        }

        private void LoadBannerSprite(string spriteId, string fallbackId)
        {
            _bannerSpriteId = spriteId;
            try
            {
                DataManager dm = UnityGameInstance.BattleTechGame != null ? UnityGameInstance.BattleTechGame.DataManager : null;
                if (dm == null) return;

                LoadRequest req = dm.CreateLoadRequest();
                req.AddLoadRequest<Sprite>(BattleTechResourceType.Sprite, spriteId, (id, sprite) =>
                {
                    if (this == null || _bannerImage == null || !string.Equals(_bannerSpriteId, spriteId, StringComparison.Ordinal))
                        return;
                    if (sprite == null)
                    {
                        if (!string.IsNullOrEmpty(fallbackId) && !string.Equals(fallbackId, spriteId, StringComparison.Ordinal))
                            LoadBannerSprite(fallbackId, null);
                        return;
                    }
                    _bannerImage.sprite = sprite;
                    _bannerImage.enabled = true;
                    _bannerFit.aspectRatio = sprite.rect.width / Math.Max(1f, sprite.rect.height);
                    _bannerFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                });
                req.ProcessRequests();
            }
            catch (Exception ex)
            {
                ModEntry.Log("Banner sprite '" + spriteId + "' not loaded: " + ex.Message);
            }
        }

        private void SelectCareerTab(CareerStartTab tab)
        {
            _activeTab = tab;
            UpdateTabVisual(_mainTabBtn, _mainTabLabel, _mainTabCount, tab == CareerStartTab.Main);
            UpdateTabVisual(_additionalTabBtn, _additionalTabLabel, _additionalTabCount, tab == CareerStartTab.Additional);

            bool isMain = tab == CareerStartTab.Main;
            _tabTitleText.text = ModStrings.Get(isMain ? "careerScreen.mainTabTitle" : "careerScreen.additionalTabTitle");
            _tabSubtitleText.text = ModStrings.Get(isMain ? "careerScreen.mainTabSubtitle" : "careerScreen.additionalTabSubtitle");
            LoadBannerSprite(isMain ? MainBannerSprite : AdditionalBannerSprite, MainBannerSprite);

            RebuildCareerCards();
        }

        private static void UpdateTabVisual(Button btn, TextMeshProUGUI title, TextMeshProUGUI count, bool selected)
        {
            if (btn == null) return;
            SetConsoleSelected(btn, selected);
            if (title != null) title.color = selected ? CsAmberLit : CsText;
            if (count != null) count.color = selected ? CsAmber : CsTextDim;
        }

        private void RebuildCareerCards()
        {
            for (int i = _careerContent.childCount - 1; i >= 0; i--)
            {
                GameObject child = _careerContent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            List<CareerOptionEntry> list = _activeTab == CareerStartTab.Main ? _mainOptions : _additionalOptions;
            if (_activeTab == CareerStartTab.Additional)
            {
                foreach (IGrouping<string, CareerOptionEntry> group in OrderAdditionalSections(list))
                {
                    BuildSectionHeading(group.Key);
                    foreach (CareerOptionEntry entry in group)
                        BuildCareerOptionCard(entry.Manifest, entry.Option);
                }
            }
            else
            {
                for (int i = 0; i < list.Count; i++)
                    BuildCareerOptionCard(list[i].Manifest, list[i].Option);
            }

            ApplyCareerLayer(_careerContent.gameObject);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_careerContent);
            if (_careerScroll != null)
            {
                _careerScroll.verticalNormalizedPosition = 1f;
                _careerScroll.StopMovement();
            }
        }

        private static IEnumerable<IGrouping<string, CareerOptionEntry>> OrderAdditionalSections(List<CareerOptionEntry> entries)
        {
            return entries
                .GroupBy(e => e.Section, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => SectionRank(g.Key))
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
        }

        private static int SectionRank(string section)
        {
            for (int i = 0; i < PreferredSectionOrder.Length; i++)
                if (string.Equals(PreferredSectionOrder[i], section, StringComparison.OrdinalIgnoreCase))
                    return i;
            return PreferredSectionOrder.Length;
        }

        private void BuildSectionHeading(string title)
        {
            TextMeshProUGUI sec = CsLabel("Sec_" + title, _careerContent, title.ToUpperInvariant(), GetConsoleHeadFont(), 17f, CsAmber, FontStyles.Bold);
            sec.alignment = TextAlignmentOptions.BottomLeft;
            var le = sec.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 26f;
            le.preferredHeight = 28f;
            le.flexibleWidth = 1f;
        }

        private void BuildCareerOptionCard(ModOptionsManifest mod, OptionDescriptor opt)
        {
            Dictionary<string, object> chosen;
            if (!_careerChoices.TryGetValue(mod, out chosen))
                _careerChoices[mod] = chosen = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            bool isBool = opt.Type == OptionType.Bool;
            string[] captions = opt.ChoiceLabels ?? (isBool
                ? new[] { ModStrings.Get("careerScreen.offLabel"), ModStrings.Get("careerScreen.onLabel") }
                : opt.Choices);
            if (captions == null || captions.Length == 0) return;

            GameObject card = CreatePanel("Career_" + opt.Key, _careerContent, CsRowFill);
            card.GetComponent<Image>().raycastTarget = false;
            var cardLayout = card.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(16, 16, 12, 14);
            cardLayout.spacing = 8f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;

            // Card header: option label on left, mod name (+ [RESTART] if restart) on right
            var headerRow = new GameObject("Header", typeof(RectTransform));
            headerRow.transform.SetParent(card.transform, false);
            var hLayout = headerRow.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 10f;
            hLayout.childAlignment = TextAnchor.MiddleLeft;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;
            hLayout.childForceExpandHeight = false;
            var headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.minHeight = 26f;
            headerLe.preferredHeight = 26f;

            TextMeshProUGUI label = CsLabel("Label", headerRow.transform, opt.Label, GetConsoleHeadFont(), 20f, Color.white, FontStyles.Normal);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            if (opt.ApplyMode == ApplyMode.Restart)
            {
                TextMeshProUGUI badge = CsLabel("RestartBadge", headerRow.transform, ModStrings.Get("careerScreen.restartBadge"), GetConsoleHeadFont(), 13f, CsRestartColor, FontStyles.Bold);
                badge.alignment = TextAlignmentOptions.MidlineRight;
                badge.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0f;
            }

            TextMeshProUGUI modName = CsLabel("ModName", headerRow.transform, mod.ModName, GetConsoleTextFont(), 13f, CsTextDim, FontStyles.Normal);
            modName.alignment = TextAlignmentOptions.MidlineRight;
            modName.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0f;

            // Choice buttons row(s)
            var buttons = new Button[captions.Length];
            var btnLabels = new TextMeshProUGUI[captions.Length];
            Transform line = null;
            for (int i = 0; i < captions.Length; i++)
            {
                if (i % ChoicesPerLine == 0)
                {
                    var lineGo = new GameObject("Choices", typeof(RectTransform));
                    lineGo.transform.SetParent(card.transform, false);
                    var rowLayout = lineGo.AddComponent<HorizontalLayoutGroup>();
                    rowLayout.spacing = 8f;
                    rowLayout.childControlWidth = true;
                    rowLayout.childControlHeight = true;
                    rowLayout.childForceExpandWidth = true;
                    rowLayout.childForceExpandHeight = true;
                    var lineLe = lineGo.AddComponent<LayoutElement>();
                    lineLe.minHeight = 38f;
                    lineLe.preferredHeight = 38f;
                    line = lineGo.transform;
                }

                int index = i;
                Button choiceBtn = CreateConsoleChoice("Choice_" + captions[i], line, 0f, 0f, 0f, 38f, null);
                var cLe = choiceBtn.gameObject.AddComponent<LayoutElement>();
                cLe.minWidth = 0f;
                cLe.preferredWidth = 0f;
                cLe.flexibleWidth = 1f;
                cLe.preferredHeight = 38f;

                TextMeshProUGUI cText = CsLabel("Label", choiceBtn.transform, captions[i].ToUpperInvariant(), GetConsoleHeadFont(), 16f, CsText, FontStyles.Normal);
                cText.alignment = TextAlignmentOptions.Center;
                StretchFill(cText.rectTransform, 6f);
                buttons[i] = choiceBtn;
                btnLabels[i] = cText;
            }

            // Description text (auto-sized wrapped block)
            TextMeshProUGUI desc = CsLabel("Description", card.transform, "", GetConsoleTextFont(), 15f, CsText, FontStyles.Normal);
            Wrap(desc);
            desc.lineSpacing = 4f;
            var descLe = desc.gameObject.AddComponent<LayoutElement>();
            descLe.minHeight = 22f;

            Action<int, bool> choose = (index, rebuildLayout) =>
            {
                object value = isBool ? (object)(index == 1) : opt.Choices[index];
                chosen[opt.Key] = value;
                for (int j = 0; j < buttons.Length; j++)
                {
                    bool sel = j == index;
                    SetConsoleSelected(buttons[j], sel);
                    btnLabels[j].color = sel ? CsAmberLit : CsText;
                }
                desc.text = opt.GetChoiceTooltip(value) ?? opt.Tooltip ?? "";
                if (rebuildLayout && _careerContent != null)
                {
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_careerContent);
                }
            };

            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].onClick.AddListener(() => choose(index, true));
            }

            object currentVal;
            if (!chosen.TryGetValue(opt.Key, out currentVal)) currentVal = opt.Value;
            choose(Math.Max(0, opt.IndexOfChoice(currentVal)), false);
        }

        private void RestoreCareerDefaults()
        {
            foreach (CareerOptionEntry entry in _mainOptions.Concat(_additionalOptions))
            {
                if (entry.Option.DefaultValue == null) continue;
                object def;
                string err;
                if (!ModOptionsStore.TryCoerceValue(entry.Option.DefaultValue, entry.Option.Type, out def, out err)) continue;
                Dictionary<string, object> map;
                if (_careerChoices.TryGetValue(entry.Manifest, out map))
                    map[entry.Option.Key] = def;
            }
            RebuildCareerCards();
        }

        private void CommitCareerChoices()
        {
            var changedRestarts = new List<string>();
            bool notifyUnchanged = !_fromModOptions;
            foreach (KeyValuePair<ModOptionsManifest, Dictionary<string, object>> mod in _careerChoices)
                CareerStartOptions.Apply(mod.Key, mod.Value, notifyUnchanged, changedRestarts);

            if (changedRestarts.Count > 0)
            {
                ShowRestartRequiredModal(changedRestarts, CloseAndInvokeConfirmed);
                return;
            }
            CloseAndInvokeConfirmed();
        }

        private void ShowRestartRequiredModal(List<string> changedRestartLabels, Action onContinue)
        {
            if (_restartModal != null) Destroy(_restartModal);
            _pendingAfterRestartModal = onContinue;

            Image dim = CsChild<Image>("RestartModalBlocker", _root.transform);
            dim.color = new Color(0f, 0f, 0f, 0.72f);
            dim.raycastTarget = true;
            StretchFill(dim.rectTransform);
            _restartModal = dim.gameObject;

            RectTransform box = CsChild<RectTransform>("RestartDialog", dim.transform);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(640f, 0f);
            Image boxBg = box.gameObject.AddComponent<Image>();
            boxBg.color = CsPaneFill;
            boxBg.raycastTarget = true;
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 24, 24);
            layout.spacing = 16f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TextMeshProUGUI title = CsLabel("Title", box, ModStrings.Get("restartPrompt.title"), GetConsoleHeadFont(), 26f, CsAmber, FontStyles.Bold | FontStyles.UpperCase);
            title.gameObject.AddComponent<LayoutElement>().minHeight = 32f;

            string listText = string.Join("\n", changedRestartLabels.Select(l => "• " + l).ToArray());
            string bodyKey = _fromModOptions ? "restartPrompt.modOptionsBody" : "restartPrompt.careerStartBody";
            TextMeshProUGUI body = CsLabel("Body", box, ModStrings.Format(bodyKey, "options", listText), GetConsoleTextFont(), 16f, CsText, FontStyles.Normal);
            Wrap(body);
            body.lineSpacing = 6f;

            var btnRow = new GameObject("Buttons", typeof(RectTransform));
            btnRow.transform.SetParent(box, false);
            var h = btnRow.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 6, 6, 6);
            h.childAlignment = TextAnchor.MiddleRight;
            h.childControlWidth = false;
            h.childControlHeight = false;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            btnRow.AddComponent<LayoutElement>().preferredHeight = 54f;

            string btnKey = _fromModOptions ? "restartPrompt.okButton" : "restartPrompt.continueButton";
            RectTransform okRt = CreateHbsPrimaryButton("RestartConfirmButton", btnRow.transform, ModStrings.Get(btnKey), 190f, 40f, DismissRestartModal);
            var okLe = okRt.gameObject.GetComponent<LayoutElement>() ?? okRt.gameObject.AddComponent<LayoutElement>();
            okLe.minWidth = 190f;
            okLe.preferredWidth = 190f;
            okLe.minHeight = 40f;
            okLe.preferredHeight = 40f;

            AddConsoleBorder(box, Color.white, 2f);
            ApplyCareerLayer(_restartModal);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(box);
        }

        private void DismissRestartModal()
        {
            Action next = _pendingAfterRestartModal;
            _pendingAfterRestartModal = null;
            if (_restartModal != null)
            {
                Destroy(_restartModal);
                _restartModal = null;
            }
            if (next != null) next();
        }

        private void CloseAndInvokeConfirmed()
        {
            Action cb = _onCareerConfirmed;
            CloseCareerPageInstance();
            if (cb != null) cb();
        }

        private void CancelCareerScreen()
        {
            Action cb = _onCareerCancelled;
            CloseCareerPageInstance();
            if (cb != null) cb();
        }

        private void CloseCareerPageInstance()
        {
            if (_careerPage == this) _careerPage = null;
            if (_root != null) _root.SetActive(false);
            Destroy(gameObject);
        }

        private void CleanupCareerTextures()
        {
            if (_bannerFadeTex != null) { Destroy(_bannerFadeTex); _bannerFadeTex = null; }
            if (_bannerScanTex != null) { Destroy(_bannerScanTex); _bannerScanTex = null; }
        }

        private Button CreateConsoleTabRow(
            string name,
            Transform parent,
            float x,
            float y,
            float width,
            float height,
            string title,
            string countText,
            UnityAction onClick,
            out TextMeshProUGUI titleOut,
            out TextMeshProUGUI countOut)
        {
            Button btn = CreateConsoleChoice(name, parent, x, y, width, height, onClick);
            titleOut = CsLabel("Title", btn.transform, title, GetConsoleHeadFont(), 21f, CsText, FontStyles.Normal);
            titleOut.alignment = TextAlignmentOptions.MidlineLeft;
            CsPlace(titleOut.rectTransform, 20f, 0f, width - 116f, height);

            countOut = CsLabel("Count", btn.transform, countText, GetConsoleTextFont(), 14f, CsTextDim, FontStyles.Normal);
            countOut.alignment = TextAlignmentOptions.MidlineRight;
            CsPlace(countOut.rectTransform, width - 104f, 0f, 86f, height);
            return btn;
        }

        private RectTransform CreateHbsPrimaryButton(string name, Transform parent, string caption, float width, float height, UnityAction onClick)
        {
            GameObject prefab = LoadHbsPrefab("uimodules/global/buttons/uixPrfBttn_BASE_button2", "UIModules/Global/buttons/uixPrfBttn_BASE_button2");
            if (prefab != null)
            {
                try
                {
                    GameObject go = CloneInactive(prefab, parent);
                    go.name = name;
                    StripComponentsByName(go, "HBSTooltip", true);

                    HBSDOTweenButton hbsBtn = go.GetComponent<HBSDOTweenButton>();
                    if (hbsBtn != null)
                    {
                        hbsBtn.parentUIModule = null;
                        hbsBtn.OnClicked = new UnityEvent();
                        if (onClick != null) hbsBtn.OnClicked.AddListener(onClick);
                    }

                    // Let the label expand across our target width instead of capping at the prefab's 100px preferredWidth.
                    TMP_Text tmp = go.GetComponentInChildren<TMP_Text>(true);
                    if (tmp != null)
                    {
                        LayoutElement textLe = tmp.GetComponent<LayoutElement>();
                        if (textLe != null)
                        {
                            textLe.preferredWidth = -1f;
                            textLe.flexibleWidth = 1f;
                        }
                        tmp.alignment = TextAlignmentOptions.Center;
                    }
                    SetHbsText(go, caption);

                    RectTransform rt = go.GetComponent<RectTransform>();
                    rt.sizeDelta = new Vector2(width, height);
                    LayoutElement rootLe = go.GetComponent<LayoutElement>();
                    if (rootLe != null)
                    {
                        rootLe.preferredWidth = width;
                        rootLe.preferredHeight = height;
                    }
                    go.SetActive(true);
                    if (hbsBtn != null) hbsBtn.SetState(ButtonState.Enabled);
                    return rt;
                }
                catch (Exception ex)
                {
                    ModEntry.Log("HBS primary button clone failed, falling back: " + ex.Message);
                }
            }

            // Fallback when the HBS button prefab isn't loaded (e.g. stripped test scenes)
            Button fallback = CreateConsoleChoice(name, parent, 0f, 0f, width, height, onClick);
            SetConsoleSelected(fallback, true);
            TextMeshProUGUI lbl = CsLabel("Label", fallback.transform, caption, GetConsoleHeadFont(), 19f, CsAmberLit, FontStyles.Bold);
            lbl.alignment = TextAlignmentOptions.Center;
            StretchFill(lbl.rectTransform);
            return fallback.GetComponent<RectTransform>();
        }

        internal static Button CreateConsoleChoice(string name, Transform parent, float x, float y, float width, float height, UnityAction onClick)
        {
            Button btn = CreateConsoleClickable(name, parent, CsChoiceFill, x, y, width, height, onClick);
            AddConsoleBorder(btn.transform, CsChoiceBorder, 1.5f);
            return btn;
        }

        internal static Button CreateConsoleClickable(string name, Transform parent, Color fill, float x, float y, float width, float height, UnityAction onClick)
        {
            Image image = CsBlock(name, parent, Color.white, x, y, width, height);
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            SetConsoleFill(button, fill);
            button.onClick.AddListener(() =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                PlayClickSound();
                if (onClick != null) onClick();
            });
            return button;
        }

        private static System.Reflection.MethodInfo _playAudioMethod;
        private static bool _playAudioLookedUp;

        private static void PlayClickSound()
        {
            try
            {
                if (!_playAudioLookedUp)
                {
                    _playAudioLookedUp = true;
                    System.Reflection.MethodInfo[] methods = typeof(AudioEventManager).GetMethods(
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    for (int i = 0; i < methods.Length; i++)
                    {
                        if (methods[i].Name != "PlayAudioEvent") continue;
                        System.Reflection.ParameterInfo[] ps = methods[i].GetParameters();
                        if (ps.Length >= 2 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(string))
                        {
                            _playAudioMethod = methods[i];
                            break;
                        }
                    }
                }
                if (_playAudioMethod == null) return;
                int count = _playAudioMethod.GetParameters().Length;
                var args = new object[count];
                args[0] = "audioeventdef_uiinteractions";
                args[1] = "Generic-Pressed";
                _playAudioMethod.Invoke(null, args);
            }
            catch
            {
                // Ignore audio lookup failures on stripped/test environments.
            }
        }

        internal static void SetConsoleSelected(Button choice, bool selected)
        {
            SetConsoleFill(choice, selected ? CsAmberDim : CsChoiceFill);
            ConsoleBorder border = choice.GetComponentInChildren<ConsoleBorder>();
            if (border != null) border.color = selected ? CsAmber : CsChoiceBorder;
        }

        internal static void SetConsoleFill(Button button, Color fill)
        {
            button.colors = new ColorBlock
            {
                normalColor = fill,
                selectedColor = fill,
                highlightedColor = Color.Lerp(fill, Color.white, 0.08f),
                pressedColor = Color.Lerp(fill, Color.white, 0.16f),
                disabledColor = CsRowFill,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
        }

        internal static ConsoleBorder AddConsoleBorder(Transform parent, Color color, float thickness)
        {
            ConsoleBorder border = CsChild<ConsoleBorder>("Border", parent);
            border.Thickness = thickness;
            border.color = color;
            border.raycastTarget = false;
            var le = border.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            StretchFill(border.rectTransform);
            return border;
        }

        internal static Image CsBlock(string name, Transform parent, Color fill, float x, float y, float width, float height)
        {
            Image image = CsChild<Image>(name, parent);
            image.color = fill;
            image.raycastTarget = false;
            CsPlace(image.rectTransform, x, y, width, height);
            return image;
        }

        private static TextMeshProUGUI CsLabel(string name, Transform parent, string text, TMP_FontAsset font, float size, Color color, FontStyles style)
        {
            TextMeshProUGUI label = CsChild<TextMeshProUGUI>(name, parent);
            if (font != null) label.font = font;
            label.text = text ?? "";
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.TopLeft;
            label.raycastTarget = false;
            return label;
        }

        internal static void CsPlace(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static T CsChild<T>(string name, Transform parent) where T : Component
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return child.GetComponent<T>() ?? child.AddComponent<T>();
        }
    }
}

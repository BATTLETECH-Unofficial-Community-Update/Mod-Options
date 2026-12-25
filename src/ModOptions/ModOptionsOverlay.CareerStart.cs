using System;
using System.Collections.Generic;
using BattleTech.UI;
using ModOptions.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ModOptions
{
    /// <summary>The career start page: the settings window without the mod list, with every choice of an option side by side.</summary>
    internal sealed partial class ModOptionsOverlay
    {
        private const int ChoicesPerLine = 4;

        private static ModOptionsOverlay _careerPage;

        private List<ModOptionsManifest> _careerMods;
        private readonly Dictionary<ModOptionsManifest, Dictionary<string, object>> _careerChoices = new Dictionary<ModOptionsManifest, Dictionary<string, object>>();
        private Action _onCareerConfirmed;

        public static bool IsCareerStartOpen
        {
            get { return _careerPage != null; }
        }

        /// <summary>False when the page can't be built; the caller then goes on without it.</summary>
        public static bool OpenCareerStart(List<ModOptionsManifest> mods, Action onConfirmed)
        {
            var host = new GameObject("ModOptionsCareerStartHost");
            DontDestroyOnLoad(host);
            var page = host.AddComponent<ModOptionsOverlay>();
            try
            {
                page._careerMods = mods;
                page._onCareerConfirmed = onConfirmed;
                page.BuildUi();
                if (page._root != null)
                {
                    // The game's toggles set themselves up when they become active, so the window opens before it is filled.
                    page._root.SetActive(true);
                    foreach (ModOptionsManifest mod in mods)
                        foreach (OptionDescriptor opt in CareerStartOptions.Of(mod))
                            page.BuildCareerOption(mod, opt);
                    _careerPage = page;
                    return true;
                }
            }
            catch (Exception ex)
            {
                ModEntry.Log("Career start page not built: " + ex);
            }
            Destroy(host);
            return false;
        }

        public static void ConfirmCareerStart()
        {
            ModOptionsOverlay page = _careerPage;
            if (page == null) return;
            _careerPage = null;
            page._root.SetActive(false);
            Destroy(page.gameObject);
            foreach (var mod in page._careerChoices) CareerStartOptions.Apply(mod.Key, mod.Value);
            page._onCareerConfirmed();
        }

        private void SetupCareerStart(Transform settingsPanel, Transform topArea, Transform leftPanel, Transform rightPanel, Transform bottomBar)
        {
            ExtractModTabTemplate(leftPanel);
            List<HBSDOTweenButton> buttons = GetActionButtons(bottomBar);
            if (_modTabTemplate == null || buttons.Count == 0) throw new InvalidOperationException("the settings menu has no tab or button to copy");

            // The window shrinks to its right half, so that it stays centered.
            leftPanel.gameObject.SetActive(false);
            SetChildActive(settingsPanel, "decoElementsBottom", false);
            SetChildActive(topArea, "OBJ_closeButton (1)", false);
            var panelRect = (RectTransform)settingsPanel;
            panelRect.sizeDelta = new Vector2(((RectTransform)rightPanel).sizeDelta.x, panelRect.sizeDelta.y);
            var title = topArea.Find("headerTitleText") as RectTransform;
            if (title != null)
            {
                title.sizeDelta = new Vector2(0f, title.sizeDelta.y);
                title.anchoredPosition = new Vector2(-14f, title.anchoredPosition.y);
            }

            SetChildActive(rightPanel, "style", false);
            Transform header = FindDeep(rightPanel, "headerTitle-ChangeWithSelection");
            if (header != null) SetHbsText(header.gameObject, "CHOOSE BEFORE YOU START");
            TextMeshProUGUI note = CreateTmpText("CareerNote", rightPanel, "You can change these later under MOD OPTIONS in the Escape menu.", 14, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.MidlineLeft);
            note.raycastTarget = false;
            SetRect(note.rectTransform, 0f, 1f, 1f, 1f, 20f, -84f, -20f, -52f);
            CreateScrollPanel("CareerOptions", rightPanel, new Color(0f, 0f, 0f, 0.14f), 16f, 56f, -16f, -90f, out _optionsContent);
            var layout = _optionsContent.GetComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.spacing = 12f;

            for (int i = 0; i < buttons.Count - 1; i++) buttons[i].gameObject.SetActive(false);
            HBSDOTweenButton confirm = buttons[buttons.Count - 1];
            confirm.name = "CareerStartConfirm"; // automated tests press it by this name
            ConfigureHbsActionButton(confirm, "CONFIRM", ConfirmCareerStart);
        }

        private void BuildCareerOption(ModOptionsManifest mod, OptionDescriptor opt)
        {
            Dictionary<string, object> chosen;
            if (!_careerChoices.TryGetValue(mod, out chosen))
                _careerChoices[mod] = chosen = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            bool isBool = opt.Type == OptionType.Bool;
            string[] captions = isBool ? new[] { "Off", "On" } : opt.Choices;

            GameObject card = CreatePanel("Career_" + opt.Key, _optionsContent, ColRowEven);
            var layout = card.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 12, 14);
            layout.spacing = 8f;
            layout.childForceExpandHeight = false;

            TextMeshProUGUI label = CreateTmpText("Label", card.transform, opt.Label, 20, FontStyles.Normal, Color.white, TextAlignmentOptions.MidlineLeft);
            label.raycastTarget = false;

            var toggles = new HBSDOTweenToggle[captions.Length];
            Transform line = null;
            for (int i = 0; i < captions.Length; i++)
            {
                if (i % ChoicesPerLine == 0)
                {
                    line = new GameObject("Choices", typeof(RectTransform)).transform;
                    line.SetParent(card.transform, false);
                    line.gameObject.AddComponent<HorizontalLayoutGroup>().spacing = 8f;
                }
                GameObject go = Instantiate(_modTabTemplate, line, false);
                go.name = "Choice_" + captions[i];
                var size = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
                size.minWidth = 0f;
                size.preferredWidth = 0f;
                size.flexibleWidth = 1f;
                size.preferredHeight = 44f;
                SetHbsText(go, captions[i].ToUpperInvariant());
                go.SetActive(true);
                toggles[i] = go.GetComponent<HBSDOTweenToggle>();
            }

            TextMeshProUGUI text = CreateTmpText("Description", card.transform, "", 16, FontStyles.Normal, ColTextMuted, TextAlignmentOptions.TopLeft);
            text.raycastTarget = false;
            Wrap(text);
            text.gameObject.AddComponent<LayoutElement>().minHeight = 60f; // three lines, so that the page seldom moves on a click

            Action<int> choose = index =>
            {
                object value = isBool ? (object)(index == 1) : opt.Choices[index];
                chosen[opt.Key] = value;
                for (int i = 0; i < toggles.Length; i++) toggles[i].SetToggled(i == index);
                text.text = opt.GetChoiceTooltip(value) ?? opt.Tooltip ?? "";
            };
            for (int i = 0; i < toggles.Length; i++)
            {
                int index = i;
                toggles[i].OnClicked = new UnityEvent();
                toggles[i].OnClicked.AddListener(() => choose(index));
            }
            choose(Math.Max(0, opt.IndexOfChoice(opt.Value)));
        }
    }
}

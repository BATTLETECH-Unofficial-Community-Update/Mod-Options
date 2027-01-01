using System;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace ModOptions
{
    [HarmonyPatch(typeof(SimGameOptionsMenu))]
    internal static class EscapeMenuPatch
    {
        private const string ButtonName = "uixPrfBttn_BASE_textActionButton-modoptions";

        [HarmonyPostfix]
        [HarmonyPatch("OnAddedToHierarchy")]
        private static void PostfixOnAddedToHierarchy(SimGameOptionsMenu __instance, HBSDOTweenButton ___settings)
        {
            EnsureModOptionsButton(__instance, ___settings);
        }

        [HarmonyPrefix]
        [HarmonyPatch("HandleEscapeKeypress")]
        private static bool PrefixHandleEscapeKeypress(ref bool __result)
        {
            if (ModOptionsOverlay.IsCareerStartOpen)
            {
                ModOptionsOverlay.HandleCareerEscape();
                __result = true;
                return false;
            }
            if (ModOptionsOverlay.IsOpen)
            {
                ModOptionsOverlay.Close();
                __result = true;
                return false;
            }
            return true;
        }

        private static void EnsureModOptionsButton(SimGameOptionsMenu menu, HBSDOTweenButton settingsBtn)
        {
            try
            {
                if (menu == null || settingsBtn == null || settingsBtn.transform.parent == null)
                    return;

                Transform parent = settingsBtn.transform.parent;
                Transform existing = parent.Find(ButtonName);
                GameObject btnGo;
                if (existing != null)
                {
                    btnGo = existing.gameObject;
                }
                else
                {
                    btnGo = UnityEngine.Object.Instantiate(settingsBtn.gameObject, parent);
                    btnGo.name = ButtonName;
                    var btn = btnGo.GetComponent<HBSDOTweenButton>();
                    if (btn != null)
                    {
                        btn.OnClicked = new UnityEvent();
                        btn.OnClicked.AddListener(ModOptionsOverlay.Toggle);
                    }
                    SetButtonLabel(btnGo, "MOD OPTIONS");
                }

                Transform multiplayer = parent.Find("uixPrfBttn_BASE_textActionButton-multiplayer");
                int targetIndex = (multiplayer != null && multiplayer.gameObject.activeSelf)
                    ? multiplayer.GetSiblingIndex() + 1
                    : settingsBtn.transform.GetSiblingIndex() + 1;
                btnGo.transform.SetSiblingIndex(targetIndex);
                btnGo.SetActive(true);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Failed to add Escape menu button: " + ex.Message);
            }
        }

        private static void SetButtonLabel(GameObject btnGo, string text)
        {
            LocalizableText[] labels = btnGo.GetComponentsInChildren<LocalizableText>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i].name == "button_Text")
                {
                    labels[i].SetText(text);
                    return;
                }
            }
            if (labels.Length > 0)
                labels[0].SetText(text);
        }
    }
}

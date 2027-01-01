using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using ModOptions.Core;

namespace ModOptions
{
    /// <summary>
    /// Asks for the career start options when character creation is done, before the career's first save. The game's method waits for the
    /// answer and is then called again. It runs after all other mods' prefixes, so a mod that holds the method up for a window of its own
    /// comes first and the two windows never open together. Whatever goes wrong here, the career starts with the saved values.
    /// </summary>
    [HarmonyPatch(typeof(SimGameState), "OnCareerModeCharacterCreationComplete")]
    internal static class CareerStartPatch
    {
        private const string SkipVariable = "MODOPTIONS_SKIP_CAREER_START";
        private static readonly WeakReference Asked = new WeakReference(null);

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(SimGameState __instance, Pilot __0, bool __runOriginal)
        {
            if (!__runOriginal || ModOptionsOverlay.IsCareerStartOpen) return false;
            if (ReferenceEquals(Asked.Target, __instance)) return true;
            Asked.Target = __instance;
            if (Environment.GetEnvironmentVariable(SkipVariable) == "1") return true;
            try
            {
                List<ModOptionsManifest> mods = CareerStartOptions.Collect(ModEntry.ScanMods());
                return mods.Count == 0
                    || !ModOptionsOverlay.OpenCareerStart(mods, () => __instance.OnCareerModeCharacterCreationComplete(__0));
            }
            catch (Exception ex)
            {
                ModEntry.Log("Career start options not shown: " + ex);
                return true;
            }
        }
    }

    /// <summary>The keys go to the career options page while it is open: Enter confirms, Escape returns to Mod Options or is swallowed at career start.</summary>
    [HarmonyPatch(typeof(UIManager))]
    internal static class CareerStartKeysPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("HandleEscapeKeypress", new Type[0])]
        private static bool PrefixEscape()
        {
            if (!ModOptionsOverlay.IsCareerStartOpen) return true;
            ModOptionsOverlay.HandleCareerEscape();
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch("HandleEnterKeypress", new Type[0])]
        private static bool PrefixEnter()
        {
            if (!ModOptionsOverlay.IsCareerStartOpen) return true;
            ModOptionsOverlay.HandleCareerEnter();
            return false;
        }
    }
}

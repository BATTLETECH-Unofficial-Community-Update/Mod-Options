using System;
using System.Collections.Generic;
using System.Linq;
using ModOptions.Core;

namespace ModOptions
{
    /// <summary>The options that mods want to show on the Career Options page ("careerStart": true | "main" | "additional").</summary>
    internal static class CareerStartOptions
    {
        /// <summary>
        /// The mods that have such options, with their saved values loaded. A mod on disk can be switched off, so a live/nextLoad
        /// option counts only when the running mod can take it (through its callback or reflected type), and a restart option counts
        /// only when the mod is enabled and either has a callback, a loaded reflected type, or no live target to check.
        /// </summary>
        public static List<ModOptionsManifest> Collect(IEnumerable<ModOptionsManifest> manifests)
        {
            List<ModOptionsManifest> found = manifests.Where(m => Of(m).Any()).ToList();
            found.ForEach(m => ModOptionsStore.LoadValues(m));
            return found;
        }

        public static IEnumerable<OptionDescriptor> Of(ModOptionsManifest manifest)
        {
            if (manifest == null || !manifest.IsModEnabled) return Enumerable.Empty<OptionDescriptor>();
            bool hasCallback = ModOptionsRegistry.HasCallback(manifest.ModId);
            return manifest.Options.Where(o => o.CareerStart && IsActiveOption(o, hasCallback));
        }

        public static IEnumerable<OptionDescriptor> OfTab(ModOptionsManifest manifest, CareerStartTab tab)
        {
            return Of(manifest).Where(o => o.CareerStartTab == tab);
        }

        private static bool IsActiveOption(OptionDescriptor o, bool hasCallback)
        {
            if (hasCallback) return true;
            if (!string.IsNullOrEmpty(o.ReflectType)) return LiveReloadApplier.FindType(o.ReflectType) != null;
            return o.ApplyMode == ApplyMode.Restart;
        }

        /// <summary>
        /// Saves what differs from the saved value. On new career start, notifies unchanged non-restart options too so mods
        /// that store per-career company stats record the chosen default.
        /// </summary>
        public static void Apply(ModOptionsManifest manifest, IDictionary<string, object> chosen)
        {
            Apply(manifest, chosen, true, null);
        }

        public static void Apply(
            ModOptionsManifest manifest,
            IDictionary<string, object> chosen,
            bool notifyUnchanged,
            List<string> changedRestartLabels)
        {
            List<OptionDescriptor> options = manifest.Options.Where(o => chosen.ContainsKey(o.Key)).ToList();
            var changes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var pendingRestartLabels = new List<string>();
            foreach (OptionDescriptor o in options)
            {
                if (o.IndexOfChoice(o.Value) != o.IndexOfChoice(chosen[o.Key]))
                {
                    changes[o.Key] = chosen[o.Key];
                    if (o.ApplyMode == ApplyMode.Restart)
                        pendingRestartLabels.Add(o.Label);
                }
            }
            try
            {
                LiveReloadApplier.Apply(manifest, changes);
                if (changedRestartLabels != null && pendingRestartLabels.Count > 0)
                    changedRestartLabels.AddRange(pendingRestartLabels);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Career options of " + manifest.ModId + " not saved: " + ex.Message);
                changes.Clear();
            }
            if (notifyUnchanged)
            {
                foreach (OptionDescriptor o in options.Where(o => !changes.ContainsKey(o.Key) && o.ApplyMode != ApplyMode.Restart))
                    ModOptionsRegistry.NotifyChanged(manifest.ModId, o.Key, chosen[o.Key]);
            }
        }
    }
}

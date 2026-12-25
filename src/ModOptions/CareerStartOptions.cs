using System;
using System.Collections.Generic;
using System.Linq;
using ModOptions.Core;

namespace ModOptions
{
    /// <summary>The options that mods want to be asked when a career starts ("careerStart": true).</summary>
    internal static class CareerStartOptions
    {
        /// <summary>
        /// The mods that have such options, with their saved values loaded. A mod on disk can be switched off, so an option counts
        /// only when the running mod can take it: through its callback or through the type it reflects to.
        /// </summary>
        public static List<ModOptionsManifest> Collect(IEnumerable<ModOptionsManifest> manifests)
        {
            List<ModOptionsManifest> found = manifests.Where(m => Of(m).Any()).ToList();
            found.ForEach(m => ModOptionsStore.LoadValues(m));
            return found;
        }

        public static IEnumerable<OptionDescriptor> Of(ModOptionsManifest manifest)
        {
            return manifest.Options.Where(o => o.CareerStart
                && (ModOptionsRegistry.HasCallback(manifest.ModId)
                    || (!string.IsNullOrEmpty(o.ReflectType) && LiveReloadApplier.FindType(o.ReflectType) != null)));
        }

        /// <summary>
        /// Saves what differs from the saved value. A mod hears of every option all the same, so that it can record the value for the
        /// new career, also when the settings file can't be written.
        /// </summary>
        public static void Apply(ModOptionsManifest manifest, IDictionary<string, object> chosen)
        {
            List<OptionDescriptor> options = manifest.Options.Where(o => chosen.ContainsKey(o.Key)).ToList();
            var changes = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (OptionDescriptor o in options)
                if (o.IndexOfChoice(o.Value) != o.IndexOfChoice(chosen[o.Key])) changes[o.Key] = chosen[o.Key];
            try
            {
                LiveReloadApplier.Apply(manifest, changes);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Career options of " + manifest.ModId + " not saved: " + ex.Message);
                changes.Clear();
            }
            foreach (OptionDescriptor o in options.Where(o => !changes.ContainsKey(o.Key)))
                ModOptionsRegistry.NotifyChanged(manifest.ModId, o.Key, chosen[o.Key]);
        }
    }
}

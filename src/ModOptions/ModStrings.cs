using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ModOptions.Core;

namespace ModOptions
{
    /// <summary>Loads player-facing strings from localization/en-US.json beside mod.json, with built-in English fallbacks.</summary>
    internal static class ModStrings
    {
        private static readonly Dictionary<string, string> Fallbacks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "modOptions.careerOptionsButton", "CAREER OPTIONS" },
            { "modOptions.careerOptionsAction", "OPEN >" },
            { "modOptions.careerOptionsUpdated", "Career options updated." },
            { "careerScreen.heading", "CAREER OPTIONS" },
            { "careerScreen.defaultNote", "Review these options before starting your career. You can change them at any time from MOD OPTIONS in the Escape menu." },
            { "careerScreen.mainTabTitle", "MAIN OPTIONS" },
            { "careerScreen.mainTabSubtitle", "Core choices that shape your new career." },
            { "careerScreen.additionalTabTitle", "ADDITIONAL OPTIONS" },
            { "careerScreen.additionalTabSubtitle", "High-impact combat, sensor, AI, mission, and campaign rules." },
            { "careerScreen.optionCountOne", "1 option" },
            { "careerScreen.optionCountMany", "{count} options" },
            { "careerScreen.restoreRecommended", "RESTORE RECOMMENDED" },
            { "careerScreen.backToModOptions", "BACK TO MOD OPTIONS" },
            { "careerScreen.confirm", "CONFIRM" },
            { "careerScreen.apply", "APPLY" },
            { "careerScreen.restartBadge", "[RESTART]" },
            { "careerScreen.offLabel", "Off" },
            { "careerScreen.onLabel", "On" },
            { "careerScreen.defaultSection", "General" },
            { "restartPrompt.title", "RESTART REQUIRED" },
            { "restartPrompt.careerStartBody", "You changed options that require a game restart to take effect:\n\n{options}\n\nYour choices have been saved. Once your new career finishes loading, save your game and restart BATTLETECH so these changes apply." },
            { "restartPrompt.modOptionsBody", "You changed options that require a game restart to take effect:\n\n{options}\n\nYour choices have been saved. Save your game and restart BATTLETECH so these changes apply." },
            { "restartPrompt.continueButton", "CONTINUE" },
            { "restartPrompt.okButton", "OK" }
        };

        private static Dictionary<string, string> _loaded;
        private static string _loadedDir;

        public static string Get(string key)
        {
            EnsureLoaded();
            string value;
            if (_loaded != null && _loaded.TryGetValue(key, out value) && !string.IsNullOrEmpty(value))
                return value;
            return Fallbacks.TryGetValue(key, out value) ? value : key;
        }

        public static string Format(string key, string token, string value)
        {
            return Get(key).Replace("{" + token + "}", value ?? "");
        }

        private static void EnsureLoaded()
        {
            string dir = ModEntry.ModDir;
            if (_loaded != null && string.Equals(_loadedDir, dir, StringComparison.OrdinalIgnoreCase))
                return;

            _loadedDir = dir;
            _loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(dir)) return;

            string path = Path.Combine(Path.Combine(dir, "localization"), "en-US.json");
            if (!File.Exists(path)) return;

            try
            {
                var root = MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
                if (root != null) Flatten(root, "", _loaded);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Localization file could not be read: " + ex.Message);
            }
        }

        private static void Flatten(JsonObject obj, string prefix, Dictionary<string, string> target)
        {
            foreach (KeyValuePair<string, object> kv in obj)
            {
                if (kv.Key.StartsWith("_", StringComparison.Ordinal)) continue;
                string fullKey = string.IsNullOrEmpty(prefix) ? kv.Key : prefix + "." + kv.Key;
                var nested = kv.Value as JsonObject;
                if (nested != null)
                    Flatten(nested, fullKey, target);
                else if (kv.Value is string s)
                    target[fullKey] = s;
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace ModOptions
{
    /// <summary>Optional runtime API for mod authors to ignore mods/keys or receive live-reload notifications.</summary>
    public static class ModOptionsRegistry
    {
        internal static readonly HashSet<string> IgnoredMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, HashSet<string>> IgnoredKeys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<Action<string, object>>> Callbacks = new Dictionary<string, List<Action<string, object>>>(StringComparer.OrdinalIgnoreCase);

        public static void IgnoreMod(string modId)
        {
            if (!string.IsNullOrWhiteSpace(modId)) IgnoredMods.Add(modId.Trim());
        }

        public static void IgnoreKey(string modId, string key)
        {
            if (string.IsNullOrWhiteSpace(modId) || string.IsNullOrWhiteSpace(key)) return;
            string id = modId.Trim();
            HashSet<string> set;
            if (!IgnoredKeys.TryGetValue(id, out set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IgnoredKeys[id] = set;
            }
            set.Add(key.Trim());
        }

        public static void RegisterOnChanged(string modId, Action<string, object> onChanged)
        {
            if (string.IsNullOrWhiteSpace(modId) || onChanged == null) return;
            string id = modId.Trim();
            List<Action<string, object>> list;
            if (!Callbacks.TryGetValue(id, out list))
            {
                list = new List<Action<string, object>>();
                Callbacks[id] = list;
            }
            list.Add(onChanged);
        }

        internal static IEnumerable<string> GetIgnoredKeys(string modId)
        {
            HashSet<string> set;
            return !string.IsNullOrEmpty(modId) && IgnoredKeys.TryGetValue(modId, out set) ? (IEnumerable<string>)set : new string[0];
        }

        internal static bool HasCallback(string modId)
        {
            return !string.IsNullOrEmpty(modId) && Callbacks.ContainsKey(modId);
        }

        internal static bool NotifyChanged(string modId, string key, object value)
        {
            List<Action<string, object>> list;
            if (!Callbacks.TryGetValue(modId, out list) || list.Count == 0) return false;
            bool invoked = false;
            for (int i = 0; i < list.Count; i++)
            {
                try { list[i](key, value); invoked = true; }
                catch (Exception ex) { ModEntry.Log("Callback error for " + modId + "." + key + ": " + ex.Message); }
            }
            return invoked;
        }
    }
}

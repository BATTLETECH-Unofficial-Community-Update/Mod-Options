using System;
using System.Collections.Generic;

namespace ModOptions
{
    /// <summary>
    /// Optional runtime API for mod authors to ignore mods/keys dynamically or receive live-reload notifications.
    /// </summary>
    public static class ModOptionsRegistry
    {
        private static readonly object Sync = new object();
        private static readonly HashSet<string> IgnoredMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, HashSet<string>> IgnoredKeys = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<Action<string, object>>> Callbacks = new Dictionary<string, List<Action<string, object>>>(StringComparer.OrdinalIgnoreCase);

        public static void IgnoreMod(string modId)
        {
            if (string.IsNullOrWhiteSpace(modId)) return;
            lock (Sync) { IgnoredMods.Add(modId.Trim()); }
        }

        public static void IgnoreKey(string modId, string key)
        {
            if (string.IsNullOrWhiteSpace(modId) || string.IsNullOrWhiteSpace(key)) return;
            lock (Sync)
            {
                HashSet<string> set;
                if (!IgnoredKeys.TryGetValue(modId.Trim(), out set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    IgnoredKeys[modId.Trim()] = set;
                }
                set.Add(key.Trim());
            }
        }

        public static void RegisterOnChanged(string modId, Action<string, object> onChanged)
        {
            if (string.IsNullOrWhiteSpace(modId) || onChanged == null) return;
            lock (Sync)
            {
                List<Action<string, object>> list;
                if (!Callbacks.TryGetValue(modId.Trim(), out list))
                {
                    list = new List<Action<string, object>>();
                    Callbacks[modId.Trim()] = list;
                }
                list.Add(onChanged);
            }
        }

        internal static string[] SnapshotIgnoredMods()
        {
            lock (Sync)
            {
                var arr = new string[IgnoredMods.Count];
                IgnoredMods.CopyTo(arr);
                return arr;
            }
        }

        internal static IEnumerable<string> SnapshotIgnoredKeys(string modId)
        {
            if (string.IsNullOrEmpty(modId)) return new string[0];
            lock (Sync)
            {
                HashSet<string> set;
                if (!IgnoredKeys.TryGetValue(modId, out set)) return new string[0];
                var arr = new string[set.Count];
                set.CopyTo(arr);
                return arr;
            }
        }

        internal static void NotifyChanged(string modId, string key, object value)
        {
            List<Action<string, object>> snapshot = null;
            lock (Sync)
            {
                List<Action<string, object>> list;
                if (Callbacks.TryGetValue(modId, out list) && list.Count > 0)
                    snapshot = new List<Action<string, object>>(list);
            }
            if (snapshot == null) return;
            for (int i = 0; i < snapshot.Count; i++)
            {
                try { snapshot[i](key, value); }
                catch (Exception ex) { ModEntry.Log("Callback error for " + modId + "." + key + ": " + ex.Message); }
            }
        }
    }
}

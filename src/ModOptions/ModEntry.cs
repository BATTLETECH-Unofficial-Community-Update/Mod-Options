using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using ModOptions.Core;
using UnityEngine;

namespace ModOptions
{
    public static class ModEntry
    {
        internal static string ModDir { get; private set; }
        internal static string ModsDir { get; private set; }

        public static void Init(string directory, string settingsJSON)
        {
            ModDir = directory;
            ModsDir = ResolveModsRoot(directory);
            var harmony = new Harmony("com.ucu.modoptions");
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            Log("Initialized. ModDir=" + ModDir + ", ModsDir=" + ModsDir);
        }

        internal static List<ModOptionsManifest> ScanMods()
        {
            return ModOptionsDiscovery.ScanMods(
                ModsDir,
                string.IsNullOrEmpty(ModDir) ? null : Path.Combine(ModDir, "profiles"),
                ModOptionsRegistry.IgnoredMods,
                ModOptionsRegistry.GetIgnoredKeys);
        }

        internal static void Log(string message)
        {
            Debug.Log("[ModOptions] " + message);
        }

        private static string ResolveModsRoot(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return null;
            string full = Path.GetFullPath(directory);
            string parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent) && string.Equals(Path.GetFileName(parent), "UCU Official Mods", StringComparison.OrdinalIgnoreCase))
                return Path.GetDirectoryName(parent);
            return parent;
        }
    }
}

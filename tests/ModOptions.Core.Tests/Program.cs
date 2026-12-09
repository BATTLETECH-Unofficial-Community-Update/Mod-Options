using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModOptions.Core;

namespace ModOptions.Core.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "ModOptionsCoreTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                TestJsonCommentsAndRoundTrip(tempRoot);
                TestIniRoundTripPreservingComments(tempRoot);
                TestAuthorIgnoreAllAndPerKey(tempRoot);
                TestProfileWithAuthorIgnoreOverride(tempRoot);
                TestOfficialModsSubfolderDiscovery(tempRoot);
                TestMultiFilePreferenceAndStrictCoercion(tempRoot);
                Console.WriteLine("All ModOptions.Core tests passed.");
                return 0;
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("ASSERT FAILED: " + message);
        }

        private static void TestJsonCommentsAndRoundTrip(string root)
        {
            string modsDir = Path.Combine(root, "case1", "Mods");
            string modDir = Path.Combine(modsDir, "SampleMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), @"// leading comment
{
  ""Name"": ""SampleMod"",
  ""Description"": ""A sample mod"",
  ""Settings"": {
    ""EnableFeature"": true,
    ""MaxCount"": 5,
    ""Nested"": {
      ""Scale"": 1.5, // trailing comma test
    },
  }
}
");
            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir);
            Assert(found.Count == 1, "Expected 1 mod");
            ModOptionsManifest m = found[0];
            Assert(m.Options.Count == 3, "Expected 3 auto options, got " + m.Options.Count);
            Assert((bool)m.Options.First(o => o.Key == "EnableFeature").Value == true, "Expected EnableFeature=true");
            Assert((long)m.Options.First(o => o.Key == "MaxCount").Value == 5L, "Expected MaxCount=5");

            ModOptionsStore.SaveValues(m, new Dictionary<string, object>
            {
                { "MaxCount", 12L },
                { "Nested.Scale", 2.25 }
            });

            List<ModOptionsManifest> reloaded = ModOptionsDiscovery.ScanMods(modsDir);
            ModOptionsManifest m2 = reloaded[0];
            Assert((bool)m2.Options.First(o => o.Key == "EnableFeature").Value == true, "Untouched setting lost");
            Assert((long)m2.Options.First(o => o.Key == "MaxCount").Value == 12L, "Updated MaxCount not persisted");
            Assert(Math.Abs((double)m2.Options.First(o => o.Key == "Nested.Scale").Value - 2.25) < 0.0001, "Updated Nested.Scale not persisted");
        }

        private static void TestIniRoundTripPreservingComments(string root)
        {
            string modsDir = Path.Combine(root, "case2", "Mods");
            string modDir = Path.Combine(modsDir, "IniMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"IniMod\" }");
            File.WriteAllText(Path.Combine(modDir, "config.ini"), "# Header comment\n[General]\n; Keep this comment\nEnabled=true\nMultiplier=1.25\nUntouched=hello\n");

            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir);
            Assert(found.Count == 1, "Expected IniMod");
            ModOptionsManifest m = found[0];
            Assert(m.SettingsFormat == "ini", "Expected ini format");
            ModOptionsStore.SaveValues(m, new Dictionary<string, object> { { "General.Enabled", false } });

            string raw = File.ReadAllText(Path.Combine(modDir, "config.ini"));
            Assert(raw.Contains("# Header comment"), "Header comment lost");
            Assert(raw.Contains("; Keep this comment"), "Section comment lost");
            Assert(raw.Contains("Enabled=false"), "Enabled not updated");
            Assert(raw.Contains("Untouched=hello"), "Untouched key lost");
        }

        private static void TestAuthorIgnoreAllAndPerKey(string root)
        {
            string modsDir = Path.Combine(root, "case3", "Mods");
            string hidden1 = Path.Combine(modsDir, "HiddenViaFile");
            string hidden2 = Path.Combine(modsDir, "HiddenViaModJson");
            string partial = Path.Combine(modsDir, "PartialIgnore");
            Directory.CreateDirectory(hidden1);
            Directory.CreateDirectory(hidden2);
            Directory.CreateDirectory(partial);

            File.WriteAllText(Path.Combine(hidden1, "mod.json"), "{ \"Name\": \"HiddenViaFile\", \"Settings\": { \"A\": true } }");
            File.WriteAllText(Path.Combine(hidden1, "modoptions.json"), "{ \"ignoreAll\": true }");

            File.WriteAllText(Path.Combine(hidden2, "mod.json"), "{ \"Name\": \"HiddenViaModJson\", \"Settings\": { \"A\": true }, \"ModOptions\": { \"ignoreAll\": true } }");

            File.WriteAllText(Path.Combine(partial, "mod.json"), "{ \"Name\": \"PartialIgnore\", \"Settings\": { \"PublicFlag\": true, \"Debug\": false, \"Internal\": { \"Secret\": 42, \"Token\": \"abc\" } } }");
            File.WriteAllText(Path.Combine(partial, "modoptions.json"), "{ \"ignore\": [\"Debug\", \"Internal.*\"] }");

            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir);
            Assert(found.Count == 1 && found[0].ModId == "PartialIgnore", "Expected only PartialIgnore");
            Assert(found[0].Options.Count == 1 && found[0].Options[0].Key == "PublicFlag", "Expected only PublicFlag after ignore");
        }

        private static void TestProfileWithAuthorIgnoreOverride(string root)
        {
            string modsDir = Path.Combine(root, "case4", "Mods");
            string profilesDir = Path.Combine(root, "case4", "profiles");
            string modDir = Path.Combine(modsDir, "IRTweaks");
            Directory.CreateDirectory(modDir);
            Directory.CreateDirectory(profilesDir);

            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"IRTweaks\", \"Settings\": { \"Fixes\": { \"DisableCombatSaves\": true, \"OtherFix\": false } }, \"ModOptions\": { \"ignore\": [\"Fixes.DisableCombatSaves\"] } }");
            File.WriteAllText(Path.Combine(profilesDir, "IRTweaks.json"), @"{
  ""settingsFile"": ""mod.json"",
  ""settingsFormat"": ""mod.json"",
  ""jsonRootPath"": ""Settings"",
  ""options"": [
    { ""key"": ""Fixes.DisableCombatSaves"", ""label"": ""Disable Combat Saves"", ""type"": ""bool"", ""applyMode"": ""restart"" },
    { ""key"": ""Fixes.OtherFix"", ""label"": ""Other Fix"", ""type"": ""bool"", ""applyMode"": ""live"" }
  ]
}");

            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir, profilesDir);
            Assert(found.Count == 1, "Expected IRTweaks");
            Assert(found[0].SourceKind == "profile", "Expected profile source");
            Assert(found[0].Options.Count == 1 && found[0].Options[0].Key == "Fixes.OtherFix", "Author ignore should filter profile entry");
        }

        private static void TestOfficialModsSubfolderDiscovery(string root)
        {
            string modsDir = Path.Combine(root, "case5", "Mods");
            string official = Path.Combine(modsDir, "UCU Official Mods", "FastPathing");
            string selfDir = Path.Combine(modsDir, "UCU Official Mods", "ModOptions");
            Directory.CreateDirectory(official);
            Directory.CreateDirectory(selfDir);

            File.WriteAllText(Path.Combine(official, "mod.json"), "{ \"Name\": \"FastPathing\", \"Settings\": { \"Threads\": 4 } }");
            File.WriteAllText(Path.Combine(selfDir, "mod.json"), "{ \"Name\": \"ModOptions\", \"Settings\": { \"Dummy\": true } }");

            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir);
            Assert(found.Count == 1 && found[0].ModId == "FastPathing", "Expected FastPathing under UCU Official Mods, skipping ModOptions itself");
        }

        private static void TestMultiFilePreferenceAndStrictCoercion(string root)
        {
            string modsDir = Path.Combine(root, "case6", "Mods");
            string profilesDir = Path.Combine(root, "case6", "profiles");
            string modDir = Path.Combine(modsDir, "AbilifierLike");
            string casingMod = Path.Combine(modsDir, "CaseMod");
            Directory.CreateDirectory(modDir);
            Directory.CreateDirectory(profilesDir);
            Directory.CreateDirectory(casingMod);

            // Secondary *Settings.json has 1 scalar, mod.json:Settings has 3 -> mod.json:Settings must win
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"AbilifierLike\", \"Settings\": { \"A\": true, \"B\": 2, \"C\": 3 } }");
            File.WriteAllText(Path.Combine(modDir, "AbilityRealizerSettings.json"), "{ \"Dump\": false }");
            File.WriteAllText(Path.Combine(casingMod, "mod.json"), "{ \"Name\": \"CaseMod\", \"Settings\": { \"X\": true } }");
            File.WriteAllText(Path.Combine(profilesDir, "casemod.json"), "{ \"ignoreAll\": true }");

            List<ModOptionsManifest> found = ModOptionsDiscovery.ScanMods(modsDir, profilesDir);
            Assert(found.Count == 1 && found[0].ModId == "AbilifierLike", "Expected CaseMod ignored case-insensitively and AbilifierLike kept");
            Assert(found[0].SettingsFile == "mod.json" && found[0].Options.Count == 3, "Expected mod.json:Settings to win over sparse secondary JSON");

            object coerced;
            string err;
            Assert(!ModOptionsStore.TryCoerceValue("abc", OptionType.Int, out coerced, out err), "Invalid int must fail TryCoerceValue");
            Assert(ModOptionsStore.TryCoerceValue(" 42 ", OptionType.Int, out coerced, out err) && (long)coerced == 42L, "Valid int must parse cleanly");
        }
    }
}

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
                TestAutoDiscoveredDefaultsSnapshotAndReset(tempRoot);
                TestDefaultsAfterModUpdate(tempRoot);
                TestDeclaredDefaultsReset(tempRoot);
                TestCallbackRunsForEveryApplyMode(tempRoot);
                TestRestartOptionWithoutCallbackOrLiveFailure(tempRoot);
                TestThrowingCallbackDoesNotStopTheSave(tempRoot);
                TestCareerStartOptions(tempRoot);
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

        private static void TestAutoDiscoveredDefaultsSnapshotAndReset(string root)
        {
            string modsDir = Path.Combine(root, "case7", "Mods");
            string modDir = Path.Combine(modsDir, "AutoMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"AutoMod\", \"Version\": \"1.0\", \"Settings\": { \"Enabled\": true, \"Count\": 3, \"Scale\": 1.5 } }");

            ModOptionsManifest m = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert(File.Exists(Path.Combine(modsDir, ".modoptions", "defaults", "AutoMod.json")), "Defaults snapshot not written");
            Assert(ModOptionsDefaults.GetResetChanges(m).Count == 0, "Fresh mod should already be at defaults");

            ModOptionsStore.SaveValues(m, new Dictionary<string, object> { { "Enabled", false }, { "Count", 9L } });
            ModOptionsManifest m2 = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert((long)m2.Options.First(o => o.Key == "Count").Value == 9L, "Saved value not loaded");
            Assert((long)m2.Options.First(o => o.Key == "Count").DefaultValue == 3L, "Default must stay the original value after a save");
            Dictionary<string, object> changes = ModOptionsDefaults.GetResetChanges(m2);
            Assert(changes.Count == 2 && (bool)changes["Enabled"] && (long)changes["Count"] == 3L, "Reset changes should cover only the two edited options");

            ModOptionsStore.ResetToDefaults(m2);
            ModOptionsManifest m3 = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert((bool)m3.Options.First(o => o.Key == "Enabled").Value && (long)m3.Options.First(o => o.Key == "Count").Value == 3L, "Reset not persisted");
            Assert(ModOptionsDefaults.GetResetChanges(m3).Count == 0, "Nothing left to reset after reset");
        }

        private static void TestDefaultsAfterModUpdate(string root)
        {
            string modsDir = Path.Combine(root, "case8", "Mods");
            string modDir = Path.Combine(modsDir, "UpdMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"UpdMod\", \"Version\": \"1.0\" }");
            File.WriteAllText(Path.Combine(modDir, "settings.json"), "{ \"Speed\": 10, \"Extra\": true }");

            ModOptionsManifest m = ModOptionsDiscovery.ScanMods(modsDir)[0];
            ModOptionsStore.SaveValues(m, new Dictionary<string, object> { { "Speed", 20L } });

            // Update that keeps the user's settings file: old defaults stay.
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"UpdMod\", \"Version\": \"1.1\" }");
            ModOptionsManifest m2 = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert((long)m2.Options.First(o => o.Key == "Speed").DefaultValue == 10L, "Update that kept settings.json must keep old defaults");

            // Update that ships a new settings file: its values become the defaults.
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"UpdMod\", \"Version\": \"1.2\" }");
            File.WriteAllText(Path.Combine(modDir, "settings.json"), "{ \"Speed\": 15, \"Extra\": true }");
            ModOptionsManifest m3 = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert((long)m3.Options.First(o => o.Key == "Speed").DefaultValue == 15L, "Update that replaced settings.json must take its values as defaults");
        }

        private static void TestDeclaredDefaultsReset(string root)
        {
            string modsDir = Path.Combine(root, "case9", "Mods");
            string modDir = Path.Combine(modsDir, "AuthorMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"AuthorMod\" }");
            File.WriteAllText(Path.Combine(modDir, "settings.json"), "{ \"Mult\": 2.5, \"Mode\": \"Arcade\" }");
            File.WriteAllText(Path.Combine(modDir, "modoptions.json"), @"{
  ""settingsFile"": ""settings.json"",
  ""options"": [
    { ""key"": ""Mult"", ""type"": ""float"", ""default"": 1 },
    { ""key"": ""Mode"", ""type"": ""enum"", ""choices"": [""Standard"", ""Arcade""], ""default"": ""Standard"" }
  ]
}");
            ModOptionsManifest m = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Dictionary<string, object> changes = ModOptionsDefaults.GetResetChanges(m);
            Assert(changes.Count == 2 && (double)changes["Mult"] == 1.0 && (string)changes["Mode"] == "Standard", "Declared defaults must win over the snapshot");
            ModOptionsStore.ResetToDefaults(m);
            string raw = File.ReadAllText(Path.Combine(modDir, "settings.json"));
            Assert(raw.Contains("\"Mult\": 1.0") && raw.Contains("\"Mode\": \"Standard\""), "Declared defaults not written: " + raw);
        }

        /// <summary>Writes a mod whose modoptions.json declares one bool option per apply mode (a restart option is the default).</summary>
        private static ModOptionsManifest CreateCallbackMod(string root, string caseName, string modId)
        {
            string modsDir = Path.Combine(root, caseName, "Mods");
            string modDir = Path.Combine(modsDir, modId);
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "mod.json"), "{ \"Name\": \"" + modId + "\" }");
            File.WriteAllText(Path.Combine(modDir, "settings.json"), "{ \"LiveFlag\": false, \"NextFlag\": false, \"RestartFlag\": false, \"OtherRestartFlag\": false }");
            File.WriteAllText(Path.Combine(modDir, "modoptions.json"), @"{
  ""settingsFile"": ""settings.json"",
  ""options"": [
    { ""key"": ""LiveFlag"", ""type"": ""bool"", ""applyMode"": ""live"" },
    { ""key"": ""NextFlag"", ""type"": ""bool"", ""applyMode"": ""nextLoad"" },
    { ""key"": ""RestartFlag"", ""type"": ""bool"", ""applyMode"": ""restart"" },
    { ""key"": ""OtherRestartFlag"", ""type"": ""bool"" }
  ]
}");
            ModOptionsManifest m = ModOptionsDiscovery.ScanMods(modsDir)[0];
            Assert(m.ModId == modId && m.Options.Count == 4, "Expected the four declared options");
            Assert(m.Options.First(o => o.Key == "OtherRestartFlag").ApplyMode == ApplyMode.Restart, "Omitted applyMode must mean restart");
            return m;
        }

        private static string ReadSettings(string root, string caseName, string modId)
        {
            return File.ReadAllText(Path.Combine(root, caseName, "Mods", modId, "settings.json"));
        }

        private static void TestCallbackRunsForEveryApplyMode(string root)
        {
            ModOptionsManifest m = CreateCallbackMod(root, "case10", "CallbackMod");
            var calls = new List<KeyValuePair<string, object>>();
            ModOptionsRegistry.RegisterOnChanged("CallbackMod", (key, value) => calls.Add(new KeyValuePair<string, object>(key, value)));

            // OtherRestartFlag is declared but not changed: its callback must not run.
            var changes = new Dictionary<string, object>
            {
                { "LiveFlag", true }, { "NextFlag", true }, { "RestartFlag", true }
            };
            LiveReloadApplier.ApplySummary s = LiveReloadApplier.Apply(m, changes);

            Assert(calls.Count == 3, "Expected one callback per changed option, got " + calls.Count);
            Assert(calls.Count(c => c.Key == "LiveFlag") == 1 && calls.Count(c => c.Key == "NextFlag") == 1, "Live and next-load callbacks must run exactly once");
            Assert(calls.Count(c => c.Key == "RestartFlag") == 1, "A restart option's callback must run exactly once");
            Assert(calls.First(c => c.Key == "RestartFlag").Value is bool && (bool)calls.First(c => c.Key == "RestartFlag").Value, "The restart callback must get the new value");
            Assert(calls.All(c => c.Key != "OtherRestartFlag"), "An unchanged option must not reach the callback");
            Assert(s.SavedCount == 3, "Saved count wrong: " + s.SavedCount);
            Assert(s.LiveAppliedCount == 1, "Only the live option counts as applied live: " + s.LiveAppliedCount);
            Assert(s.NextLoadAppliedCount == 1, "Next-load count wrong: " + s.NextLoadAppliedCount);
            Assert(s.RestartRequiredCount == 1, "The restart option must count as restart required: " + s.RestartRequiredCount);

            string raw = ReadSettings(root, "case10", "CallbackMod");
            Assert(raw.Contains("\"RestartFlag\": true") && raw.Contains("\"LiveFlag\": true") && raw.Contains("\"OtherRestartFlag\": false"), "Settings not saved as expected: " + raw);

            // The option omitting applyMode is a restart option too.
            calls.Clear();
            s = LiveReloadApplier.Apply(m, new Dictionary<string, object> { { "OtherRestartFlag", true } });
            Assert(calls.Count == 1 && calls[0].Key == "OtherRestartFlag", "An option with no declared applyMode must reach the callback");
            Assert(s.LiveAppliedCount == 0 && s.NextLoadAppliedCount == 0 && s.RestartRequiredCount == 1, "Restart-only change counted wrongly");
        }

        private static void TestRestartOptionWithoutCallbackOrLiveFailure(string root)
        {
            // No callback registered for this mod: a restart option is still saved and counted, a live option with
            // nothing to apply it still falls back to restart required, as before.
            ModOptionsManifest m = CreateCallbackMod(root, "case11", "SilentMod");
            LiveReloadApplier.ApplySummary s = LiveReloadApplier.Apply(m, new Dictionary<string, object> { { "RestartFlag", true } });
            Assert(s.SavedCount == 1 && s.RestartRequiredCount == 1 && s.LiveAppliedCount == 0 && s.NextLoadAppliedCount == 0, "Restart option without a callback counted wrongly");
            s = LiveReloadApplier.Apply(m, new Dictionary<string, object> { { "LiveFlag", true } });
            Assert(s.LiveAppliedCount == 0 && s.RestartRequiredCount == 1, "A live option with no callback or reflection target must still count as restart required");
        }

        private static void TestCareerStartOptions(string root)
        {
            string modsDir = Path.Combine(root, "case13", "Mods");
            foreach (string name in new[] { "CareerMod", "SwitchedOffMod", "DisabledStateMod" })
            {
                Directory.CreateDirectory(Path.Combine(modsDir, name));
                string enabledProp = name == "SwitchedOffMod" ? "\"Enabled\": false, " : "";
                File.WriteAllText(Path.Combine(modsDir, name, "mod.json"), @"{
  ""Name"": """ + name + @""", " + enabledProp + @"
  ""Settings"": { ""Limits"": ""strict"", ""Flag"": false, ""Late"": ""A"", ""Count"": 3, ""Plain"": ""A"" },
  ""ModOptions"": { ""settingsFile"": ""mod.json"", ""settingsFormat"": ""mod.json"", ""jsonRootPath"": ""Settings"", ""careerStartNote"": ""Custom pack note."", ""options"": [
    { ""key"": ""Limits"", ""label"": ""Refit Limits"", ""choices"": [""Open"", ""Strict""], ""choiceLabels"": [""Free"", ""Locked""], ""choiceTooltips"": [""all"", ""few""], ""applyMode"": ""live"", ""careerStart"": true },
    { ""key"": ""Flag"", ""label"": ""Night Flag"", ""type"": ""bool"", ""choiceTooltips"": [""is off"", ""is on""], ""applyMode"": ""nextLoad"", ""careerStart"": ""additional"", ""careerStartSection"": ""Combat Rules"" },
    { ""key"": ""Late"", ""label"": ""Restart Rule"", ""choices"": [""A"", ""B""], ""applyMode"": ""restart"", ""careerStart"": ""additional"", ""careerStartSection"": ""Combat Rules"" },
    { ""key"": ""Count"", ""type"": ""int"", ""applyMode"": ""live"", ""careerStart"": true },
    { ""key"": ""Plain"", ""choices"": [""A"", ""B""], ""choiceLabels"": [""only one""], ""choiceTooltips"": [""only one""], ""applyMode"": ""live"" } ] }
}");
            }
            File.WriteAllText(Path.Combine(modsDir, "DisabledStateMod", "modstate.json"), "{ \"Enabled\": false }");
            var calls = new List<string>();
            ModOptionsRegistry.RegisterOnChanged("CareerMod", (key, value) => calls.Add(key + "=" + value));

            List<ModOptionsManifest> mods = CareerStartOptions.Collect(ModOptionsDiscovery.ScanMods(modsDir));
            Assert(mods.Count == 1 && mods[0].ModId == "CareerMod", "Disabled mods must stay off Career Options, got " + mods.Count);
            ModOptionsManifest m = mods[0];
            Assert(m.CareerStartNote == "Custom pack note.", "careerStartNote must be parsed");
            Assert(string.Join(",", CareerStartOptions.Of(m).Select(o => o.Key)) == "Limits,Flag,Late", "Numbers and unflagged options must stay off; restart options with choices must be included");
            Assert(string.Join(",", CareerStartOptions.OfTab(m, CareerStartTab.Main).Select(o => o.Key)) == "Limits", "Main tab must hold only main options");
            Assert(string.Join(",", CareerStartOptions.OfTab(m, CareerStartTab.Additional).Select(o => o.Key)) == "Flag,Late", "Additional tab must hold additional options");
            OptionDescriptor limits = m.Options[0], flag = m.Options[1], late = m.Options[2];
            Assert(flag.CareerStartSection == "Combat Rules", "careerStartSection must be parsed");
            Assert(limits.IndexOfChoice(limits.Value) == 1 && limits.GetChoiceTooltip(limits.Value) == "few", "The saved choice must be found whatever its case");
            Assert(limits.GetChoiceLabel("Strict") == "Locked" && limits.GetChoiceLabel("gone") == "gone", "Choice labels must map by value and fall back to the raw value");
            Assert(flag.IndexOfChoice(flag.Value) == 0 && flag.GetChoiceTooltip(true) == "is on", "A bool's texts go off, on");
            Assert(m.Options[4].ChoiceLabels == null && m.Options[4].ChoiceTooltips == null && limits.GetChoiceTooltip("gone") == null, "Texts that don't match the choices must be ignored");

            string file = Path.Combine(modsDir, "CareerMod", "mod.json");
            string before = File.ReadAllText(file);
            var restartHits = new List<string>();
            CareerStartOptions.Apply(m, new Dictionary<string, object> { { "Limits", "Strict" }, { "Flag", false }, { "Late", "A" } }, true, restartHits);
            Assert(string.Join(",", calls) == "Limits=Strict,Flag=False", "Unchanged non-restart options must reach the mod on career start, not unchanged restart options: " + string.Join(",", calls));
            Assert(restartHits.Count == 0, "Unchanged restart options must not request a restart");
            Assert(File.ReadAllText(file) == before, "Unchanged options must not rewrite the settings file");

            calls.Clear();
            restartHits.Clear();
            CareerStartOptions.Apply(m, new Dictionary<string, object> { { "Limits", "Open" }, { "Flag", false }, { "Late", "B" } }, false, restartHits);
            Assert(calls.Count == 2 && calls.Contains("Limits=Open") && calls.Contains("Late=B"), "In Mod Options mode only changed options notify: " + string.Join(",", calls));
            Assert(restartHits.Count == 1 && restartHits[0] == "Restart Rule", "Changed restart option label must be reported");
            string saved = File.ReadAllText(file);
            Assert(saved.Contains("\"Limits\": \"Open\"") && saved.Contains("\"Late\": \"B\""), "Changed options must be saved");
        }

        private static void TestThrowingCallbackDoesNotStopTheSave(string root)
        {
            ModOptionsManifest m = CreateCallbackMod(root, "case12", "ThrowingMod");
            var seen = new List<string>();
            ModOptionsRegistry.RegisterOnChanged("ThrowingMod", (key, value) =>
            {
                seen.Add(key);
                if (key == "RestartFlag") throw new InvalidOperationException("boom");
            });

            LiveReloadApplier.ApplySummary s = LiveReloadApplier.Apply(m, new Dictionary<string, object>
            {
                { "LiveFlag", true }, { "RestartFlag", true }, { "OtherRestartFlag", true }
            });

            Assert(seen.Count == 3, "Every option must still reach the callback after one throws: " + string.Join(",", seen.ToArray()));
            Assert(s.SavedCount == 3 && s.LiveAppliedCount == 1 && s.RestartRequiredCount == 2, "Counts wrong after a throwing callback");
            string raw = ReadSettings(root, "case12", "ThrowingMod");
            Assert(raw.Contains("\"LiveFlag\": true") && raw.Contains("\"RestartFlag\": true") && raw.Contains("\"OtherRestartFlag\": true"), "A throwing callback must not stop the save: " + raw);
            Assert(ModEntry.Messages.Any(x => x.Contains("Callback error for ThrowingMod.RestartFlag")), "The failure must be logged");
        }
    }
}

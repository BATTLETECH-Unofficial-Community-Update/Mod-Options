# Mod Options

In-game **Mod Options** screen (reachable from the Escape menu) and shared configuration discovery library for *BATTLETECH: Unofficial Community Update (UCU)* on both **Unity 6** and **Unity 7**.

The same core logic (`src/ModOptions.Core/ModOptionsCore.cs`) also powers the **Mod Options** tab in the UCU Launcher.

## Building

Pass a Unity 6 or Unity 7 UCU install (with ModTek in `Mods\ModTek`) via `-BattleTechDir`:

```powershell
.\build.ps1 -BattleTechDir "F:\Games\BATTLETECH-UCU"
```

This builds `ModOptions.dll` targeting `net472` (compatible with both Unity 6 Mono and Unity 7 CoreCLR) and creates `dist\ModOptions-<version>.zip` along with its SHA-256 checksum.

## Author Overrides & Ignoring Settings

Mod authors can control how Mod Options exposes (or hides) their mod's settings in three ways:

1. **`modoptions.json`** inside the mod folder (or an inline `"ModOptions": { ... }` object inside `mod.json`):
   ```json
   {
     "ignoreAll": false,
     "ignore": ["Debug", "Internal.*"],
     "settingsFile": "settings.json",
     "settingsFormat": "json",
     "options": [
       {
         "key": "MyMultiplier",
         "label": "My Multiplier",
         "tooltip": "Applies immediately.",
         "type": "float",
         "default": 1.0,
         "applyMode": "live",
         "reflectType": "MyMod.Main",
         "reflectMember": "Settings.MyMultiplier"
       }
     ]
   }
   ```
   - `"ignoreAll": true` hides the mod completely from both the in-game screen and the launcher tab.
   - `"ignore": ["Key", "Section.*"]` suppresses specific keys (exact match or `Prefix.*` wildcard) from auto-discovery, profiles, and descriptors.
   - `"applyMode"` may be `"live"`, `"nextLoad"`, or `"restart"` (default for auto-discovered settings).
2. **Runtime C# API** (in `ModOptions.ModOptionsRegistry`):
   - `ModOptionsRegistry.IgnoreMod(modId)`
   - `ModOptionsRegistry.IgnoreKey(modId, key)`
   - `ModOptionsRegistry.RegisterOnChanged(modId, (key, value) => ...)`

## Tests

```powershell
dotnet test tests/ModOptions.Core.Tests/ModOptions.Core.Tests.csproj
```

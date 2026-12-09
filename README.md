# Mod Options

In-game **Mod Options** screen (reachable from the Escape menu) and shared configuration discovery library for *BATTLETECH* (retail 1.9.1 with ModTek v4, as well as *BATTLETECH: Unofficial Community Update (UCU)* on both **Unity 6** and **Unity 7**).

The same core logic (`src/ModOptions.Core/ModOptionsCore.cs`) also powers the **Mod Options** tab in the UCU Launcher.

## Building

Pass a retail 1.9.1, UCU Unity 6, or UCU Unity 7 install (with ModTek in `Mods\ModTek`) via `-BattleTechDir`:

```powershell
.\build.ps1 -BattleTechDir "F:\Games\BATTLETECH-UCU"
```

This builds `ModOptions.dll` targeting `net472` (compatible with retail 1.9.1 Mono, Unity 6 Mono, and Unity 7 CoreCLR) and creates `dist\ModOptions-<version>.zip` along with its SHA-256 checksum.

## Author Overrides & Ignoring Settings

### Built-In Profile Database & Precedence

For existing mods that do not ship their own Mod Options metadata, Mod Options includes a local profile database under `ModOptions/profiles/<ModId>.json`. Each profile curates human-readable labels, tooltips, `applyMode` (`live` / `nextLoad` / `restart`), and hides internal data tables or debug flags (or sets `"ignoreAll": true` for infrastructure/data-only mods).

**Precedence order (applied identically in-game and in the UCU Launcher):**

1. **Mod author overrides** (`<modFolder>/modoptions.json`, `<modFolder>/mod.json` → `"ModOptions"`, or runtime `ModOptionsRegistry`) **always win** over the built-in profile database.
2. **Built-in profile database** (`ModOptions/profiles/<ModId>.json`), with any author `"ignore"` keys still filtered out.
3. **Auto-discovery fallback** from `settings.json` / `mod.json` `"Settings"` / `*.ini`, with any author `"ignore"` keys filtered out.

### How Mod Authors Override or Opt Out

Mod authors can override the built-in database or auto-discovery in three ways:

1. **Hide your mod completely** (even if a built-in profile exists) — place `modoptions.json` in your mod folder or add `"ModOptions"` to `mod.json`:
   ```json
   {
     "ignoreAll": true
   }
   ```
   Or at runtime in C#: `ModOptionsRegistry.IgnoreMod("MyMod");`

2. **Hide specific keys** (applied on top of *both* built-in profiles and auto-discovery, supporting exact keys and `Prefix.*` wildcards):
   ```json
   {
     "ignore": ["Debug", "Internal.*", "Fixes.ExperimentalFlag"]
   }
   ```
   Or at runtime in C#: `ModOptionsRegistry.IgnoreKey("MyMod", "Internal.*");`

3. **Replace the built-in profile with your own option list** — supply `"options"` in `modoptions.json` (or `mod.json` → `"ModOptions"`):
   ```json
   {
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
   - `"applyMode"` may be `"live"`, `"nextLoad"`, or `"restart"` (default for auto-discovered settings).
   - **Runtime live-reload callback (C# API):**
     ```csharp
     ModOptionsRegistry.RegisterOnChanged("MyMod", (key, value) => { /* apply live */ });
     ```

## Tests

```powershell
dotnet test tests/ModOptions.Core.Tests/ModOptions.Core.Tests.csproj
```

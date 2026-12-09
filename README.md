# Mod Options

In-game **Mod Options** screen (reachable from the Escape menu) and shared configuration discovery library for *BATTLETECH* retail 1.9.1 with ModTek v4, as well as *[BATTLETECH: Unofficial Community Update (UCU)](https://btucu.org)* with ModTek 4 (UCU 2.x) or 5+ (UCU 3.x+).

The same functionality (`src/ModOptions.Core/ModOptionsCore.cs`) also powers the **Mod Options** tab in the UCU Launcher.

## Installation (Players)

### BattleTech UCU
1. Open `BattleTechUCUSetup.exe` (or the **Official mods...** window during install/update) and ensure **Mod Options** is checked.
2. Launch the game and press **Esc** (in-game or on the Argo) → click **MOD OPTIONS**.
3. You can also edit any mod's settings out of game on the **Mod Options** tab of the UCU Launcher.

### Standalone / Retail 1.9.1 (without UCU)
Requires **ModTek v4**+ installed in `<BATTLETECH>\Mods\ModTek`.
1. Download `ModOptions-<version>.zip` from the [Releases](https://github.com/BATTLETECH-Unofficial-Community-Update/Mod-Options/releases) page.
2. Extract the zip into `<BATTLETECH>\Mods\` so that `<BATTLETECH>\Mods\ModOptions\mod.json` and `ModOptions.dll` exist (and `profiles\` beside them).
3. Start the game with ModTek enabled and press **Esc** → **MOD OPTIONS**.

### Using Mod Options
- **`[LIVE]`** and **`[NEXT LOAD]`** options apply in memory immediately (when supported by that mod) and are saved to disk.
- **`[RESTART]`** options are saved to disk and take effect the next time you restart *BATTLETECH*.

---

## For Mod Authors

### Built-In Profile Database & Precedence

For existing mods that do not ship their own Mod Options metadata, Mod Options includes a local profile database under `ModOptions/profiles/<ModId>.json`. Each profile curates human-readable labels, descriptions, `applyMode` (`live` / `nextLoad` / `restart`), and hides internal data tables or debug flags (or sets `"ignoreAll": true` for infrastructure/data-only mods).

**Precedence order (applied identically in-game and in the UCU Launcher):**

1. **Mod author overrides** (`<modFolder>/modoptions.json`, `<modFolder>/mod.json` → `"ModOptions"`, or runtime `ModOptionsRegistry`) **always win** over the built-in profile database.
2. **Built-in profile database** (`ModOptions/profiles/<ModId>.json`), with any author `"ignore"` keys still filtered out.
3. **Auto-discovery fallback** from `settings.json` / `mod.json` `"Settings"` / `*.ini`, with any author `"ignore"` keys filtered out.

### Setting Defaults, Changing Descriptions, & Hiding Settings

Place a `modoptions.json` file in your mod's folder (or add a `"ModOptions": { ... }` block inside `mod.json`).

#### 1. Change your mod's title, description, or target settings file
`name` (or `displayName`) and `description` override what appears at the top of your mod's page (falling back to `mod.json`'s `Name` and `Description`). You can use this alongside a built-in profile or auto-discovery without re-listing every option:

```json
{
  "name": "My Cool Mod",
  "description": "Short summary shown at the top of this mod's Mod Options page.",
  "settingsFile": "settings.json",
  "settingsFormat": "json",
  "jsonRootPath": ""
}
```
- `settingsFormat`: `"json"`, `"mod.json"` (with `"jsonRootPath": "Settings"`), or `"ini"`.

#### 2. Hide specific settings (or your entire mod)
`"ignore"` applies on top of *both* built-in profiles and auto-discovery, supporting exact keys and `Prefix.*` wildcards:

```json
{
  "ignore": ["Debug", "Trace", "Internal.*", "Fixes.ExperimentalFlag"]
}
```

To hide your mod completely from both the in-game menu and the UCU Launcher tab (even if a built-in profile exists):

```json
{
  "ignoreAll": true
}
```

Or at runtime in C#:
```csharp
ModOptions.ModOptionsRegistry.IgnoreMod("MyMod");
ModOptions.ModOptionsRegistry.IgnoreKey("MyMod", "Internal.*");
```

#### 3. Define options with defaults, labels, tooltips, and live reload
Supplying `"options"` replaces auto-discovery and any built-in profile for your mod (while still respecting `"ignore"`):

```json
{
  "name": "My Cool Mod",
  "description": "Adjust gameplay multipliers and behavior.",
  "ignore": ["Debug", "Internal.*"],
  "settingsFile": "settings.json",
  "settingsFormat": "json",
  "options": [
    {
      "key": "Difficulty.DamageMultiplier",
      "label": "Damage Multiplier",
      "tooltip": "Scales all weapon damage (1.0 = vanilla).",
      "section": "Difficulty",
      "type": "float",
      "default": 1.0,
      "applyMode": "live",
      "reflectType": "MyMod.Main",
      "reflectMember": "Settings.DamageMultiplier"
    },
    {
      "key": "Mode",
      "label": "Targeting Mode",
      "tooltip": "Selects targeting rule set.",
      "section": "General",
      "type": "enum",
      "choices": ["Standard", "Tabletop", "Arcade"],
      "default": "Standard",
      "applyMode": "restart"
    }
  ]
}
```

- **Option fields:**
  - `key`: Key name in `.json` (dotted path for nested objects, e.g. `"Difficulty.DamageMultiplier"`) or `[Section].Key` in `.ini`.
  - `label`: Human-readable label shown on the option row (defaults to a spaced version of `key`).
  - `tooltip`: Description shown on hover in the UCU Launcher **Mod Options** tab.
  - `section`: Group heading for the option row (defaults to `"General"` or the dotted prefix).
  - `type`: `"bool"`, `"int"`, `"float"`, `"string"`, or `"enum"` (automatically `"enum"` when `"choices"` is provided).
  - `default`: Fallback default value if the key is missing from the settings file.
  - `applyMode`: `"live"`, `"nextLoad"`, or `"restart"` (default).
  - `reflectType` + `reflectMember`: Optional static type and field/property path updated in memory on Apply for `live` / `nextLoad` options.
- **Runtime live-reload callback (C# API):**
  ```csharp
  ModOptions.ModOptionsRegistry.RegisterOnChanged("MyMod", (key, value) =>
  {
      // Apply the updated value immediately in memory
  });
  ```

---

## Building from Source

Pass a retail 1.9.1, UCU Unity 6, or UCU Unity 7 install (with ModTek in `Mods/ModTek`) via `-BattleTechDir` on Windows or `--battletech-dir` on macOS/Linux:

```powershell
# Windows (PowerShell)
.\build.ps1 -BattleTechDir "F:\Games\BATTLETECH-UCU"
```

```bash
# macOS / Linux (for macOS, pass the folder containing BattleTech.app or BattleTech.app itself)
./build.sh --battletech-dir "/path/to/BATTLETECH"
```

This builds `ModOptions.dll` targeting `net472` (compatible with retail 1.9.1 Mono, Unity 6 Mono, and Unity 7 CoreCLR) and creates `dist/ModOptions-<version>.zip` along with its SHA-256 checksum.

## Tests

```powershell
dotnet run --project tests/ModOptions.Core.Tests/ModOptions.Core.Tests.csproj
```
## AI Disclosure

This project was created with the assistance of the UCU AI Brain. 
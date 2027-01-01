# Mod Options

In-game **Mod Options** screen (reachable from the Escape menu) and shared configuration discovery library for *BATTLETECH* retail 1.9.1 with ModTek v4, as well as *[BATTLETECH: Unofficial Community Update (UCU)](https://btucu.org)* with ModTek 4 (UCU 2.x) or 5+ (UCU 3.x+).

<img src="screenshot.png" alt="In-game screenshot of Mod Options" />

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
- **MOD DEFAULTS** (top right of each mod's page) sets every option of the selected mod back to its default. Press **APPLY** to save or **REVERT** to undo.
- **Career options:** if any of your mods asks for it, a new career opens with a page of options to choose before you play. The same page is also reachable from the **CAREER OPTIONS** button at the top of the **MODS** list in Mod Options. Your choices are saved, and the next career starts from them. If you change an option marked `[RESTART]`, Mod Options reminds you to save and restart the game so the change takes effect.
- **RESET ALL MODS** (below the mod list) saves default values for every mod at once. Click it twice to confirm.

Defaults come from the mod author's `modoptions.json` or the built-in profile when they declare a `"default"`. For any other setting, Mod Options remembers the value it found the first time it saw the mod, in `Mods/.modoptions/defaults/<ModId>.json`. When a mod update ships a new settings file, that snapshot is taken again.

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
  - `tooltip`: Description shown on hover in both the in-game **Mod Options** screen and the UCU Launcher **Mod Options** tab.
  - `section`: Group heading for the option row (defaults to `"General"` or the dotted prefix).
  - `type`: `"bool"`, `"int"`, `"float"`, `"string"`, or `"enum"` (automatically `"enum"` when `"choices"` is provided).
  - `choiceLabels`: Display labels for each choice in the same order as `choices` (for a `"bool"`: off, on).
  - `choiceTooltips`: What each choice does, one text for each of the `choices` in the same order (for a `"bool"`: off, on). The career options page and the in-game help box show the text of the selected choice in place of the `tooltip`.
  - `careerStart`: `true` (or `"main"`) shows the option on the Main Options tab of the Career Options page; `"additional"` places it on the Additional Options tab (see below).
  - `careerStartSection`: Optional section heading used to group the option on the Additional Options tab (defaults to `section`).
  - `careerStartNote` (manifest-level): Optional intro paragraph shown in the left pane of the Career Options page.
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

### Asking for an Option When a Career Starts

Set `"careerStart": true` (Main Options tab) or `"careerStart": "additional"` (Additional Options tab) on an option that a player should decide before they play. When character creation is done and before the career's first save, Mod Options shows one two-tab page with these options from all active mods. The same page is reachable from the **CAREER OPTIONS** button at the top of Mod Options whenever at least one active mod declares career options; otherwise it does not appear.

- It works for `"bool"` options and options with `"choices"`, and is ignored on numbers and free text.
- Options with `"applyMode": "restart"` are tagged `[RESTART]`. If the player changes any of them, Mod Options saves the changes and prompts the player to save and restart the game so they take effect.
- When the player confirms at career start, your `RegisterOnChanged` callback runs for **every** non-restart option of yours on the page, also for one that kept its value, so per-career stats are recorded. When opened from Mod Options, only changed options are applied.
- Disabled mods (`"Enabled": false` in `mod.json` or `modstate.json`) are excluded, and live/next-load options still require a registered callback or a loaded `reflectType`.
- Screen headings, button labels, and the restart notice are loaded from `ModOptions/localization/en-US.json`. A modpack can supply its own intro note via `"careerStartNote"` at the top level of its `modoptions.json` or `"ModOptions"` block.
- The page may not appear: a player can be without Mod Options, and a page that can't be built is skipped. Give a new career the saved setting as its default.
- The environment variable `MODOPTIONS_SKIP_CAREER_START=1` starts careers without the page, for example in automated tests.

### How Live & Next-Load Reloading Works

By default, mod settings show as `[RESTART]`: Mod Options saves the updated value to disk and tells the player a restart is required. To apply changes without restarting the game, set `"applyMode"` to `"live"` or `"nextLoad"` and supply a reflection target, a runtime callback, or both.

#### Execution order when the player clicks APPLY
1. **Disk write first:** All changed settings are written to the mod's settings file (`settings.json`, `mod.json`, or `.ini`) regardless of `applyMode`.
2. **Restart-only options:** Any option with `"applyMode": "restart"` (or omitted) is not written into memory through `reflectType`/`reflectMember` and is counted in the restart notice rather than as applied. Its `RegisterOnChanged` callbacks still run (see below).
3. **In-memory update:** For `"live"` and `"nextLoad"` options:
   - If `reflectType` and `reflectMember` are set, Mod Options writes the converted value directly into the mod's live settings object in memory.
   - Next, any registered `ModOptionsRegistry.RegisterOnChanged` callbacks for that mod are invoked (so callbacks see the already-updated field values if both mechanisms are used).
4. **Honest fallback on failure:** If neither reflection nor a callback succeeds at runtime (for example, a mod update renamed a field, the holder instance is currently `null` or a `struct`, or the target field is `readonly`), the value remains saved on disk, the error is logged to the ModTek log, and the status bar counts that setting as requiring a restart instead of falsely reporting it as applied.

#### Choosing `live`, `nextLoad`, or `restart`
- `"live"` — The mod reads this setting dynamically during gameplay, UI, or simulation (for example, UI colors, damage multipliers, or hotkey toggles). Changes take effect immediately.
- `"nextLoad"` — The value is updated in memory immediately, and the mod reads it the next time you load a save, enter/leave a contract, or generate contracts/shops. No game restart is needed.
- `"restart"` — The mod reads this value only once at startup (for example, inside `Init()`, Harmony `.Prepare()` patch gating, or one-time JSON/asset loading). Mod Options intentionally never re-runs mod `Init()` methods blindly, because doing so would duplicate Harmony patches or corrupt startup state.

#### Zero-dependency reflection (`reflectType` + `reflectMember`)
Using `reflectType` and `reflectMember` lets you support in-memory reloading purely through `modoptions.json` (or `"ModOptions"` in `mod.json`), with no compile-time reference to `ModOptions.dll`:

- `reflectType`: Full .NET type name of the static root class holding your settings. Use `+` for nested classes (e.g. `"MyMod.Main+SettingsHolder"`).
- `reflectMember`: Dotted path starting from a `static` field or property on `reflectType`, traversing reference-type fields, properties (including private and base-class members), and `IDictionary` / `IDictionary<TKey, TValue>` string/numeric/enum keys.
  - Values (including `enum`s, nullable primitives, and `IDictionary<TKey, TValue>` keys/values) are automatically converted to the target member type using invariant culture.
  - **Constraints:** Intermediate objects along the path must be reference types (`class`), not `struct`s (mutating a boxed struct copy would discard the change), and the leaf field or property must be writable (not `const`, `readonly`, or getter-only).

#### Runtime C# callback (`ModOptionsRegistry.RegisterOnChanged`)
Use `ModOptionsRegistry.RegisterOnChanged(modId, handler)` when changing a setting requires side effects—such as invalidating a cache, refreshing an open UI element, or updating a `struct` or computed property. You can use a callback on its own or alongside `reflectType`/`reflectMember` (reflection runs first, then the callback receives the `(key, value)` pair and can act on the updated state). The callback runs for `restart` options too, so a mod with a callback also hears about its restart-only settings; those options keep the `[RESTART]` badge and stay in the "Restart required" count.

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
# BetterLyrics.Sdk

The BetterLyrics SDK provides the interfaces, base classes, and services required to build plugins for BetterLyrics. By implementing the provided interfaces you can extend the app with custom lyrics sources, translators, transliterators, and AI providers.

Start from the official [plugin generator](https://github.com/BetterLyrics/BetterLyrics.Plugins.Generator): install it with `dotnet tool install --global BetterLyrics.Plugins.Generator`, then run `blp-new` to scaffold a complete, buildable plugin repository.

## Compatibility

| BetterLyrics version | BetterLyrics.Sdk version |
| --- | --- |
| <= 1.3.479 | 1.0.0 |
| 1.3.480 – 1.3.564 | 1.0.3 |
| > 1.3.564 | 1.2.0 |

> Use the latest version of both. A plugin compiled against a newer SDK may use APIs that older hosts do not expose.

**1.2.0 changes:** `LyricsPostProcessLine.PrimarySyllables` exposes real word-by-word timing; return updated syllables that concatenate to the new `Text` to keep it, otherwise changed lines fall back to even timing as before. Since 1.1.0, `ILyricsTranslator.GetTranslationAsync` takes a `CancellationToken`, `ActionSettingDef.Action` is asynchronous (`Func<string, Task>`), and `SettingBuilder.Action` builds button actions from `[SettingAction]` methods. Rebuild plugins against 1.2.0.

The host loads its own copy of `BetterLyrics.Sdk.dll`; the copy inside your plugin package is stripped during packing. Target the same `net10.0` runtime the host uses.

## Plugin identity

Every plugin, official or community, follows the same naming convention:

```
BetterLyrics.Plugins.<Capability>.<Name>
```

- `<Capability>` is one of `Source`, `Translation`, `Transliteration`, `PostProcessor`, or `AI`, matching the interface the plugin primarily implements. A plugin that implements several capabilities uses its primary one.
- `<Name>` is one or more PascalCase segments, such as `LRCLIB`, `LocalAI`, or `Local.LLM`.
- The name does not indicate official status; that is determined by the publisher.

The plugin id is the assembly name, which must also be the DLL file name and the folder name inside the plugin package:

```
BetterLyrics.Plugins.Source.MySource.blp
└── BetterLyrics.Plugins.Source.MySource/
    ├── BetterLyrics.Plugins.Source.MySource.dll
    ├── Langs/
    │   ├── en.json
    │   └── zh-Hans.json
    └── config/config.json   (created by the host)
```

The host warns when you install a package whose id does not follow the convention and asks for confirmation before continuing.

## Core interfaces & base classes

### `IPlugin`

Entry point of every plugin. It exposes metadata (`Title`, `Description`, `Author`, `Id`, `Version`, `LastUpdated`, `RepositoryUrl`), the lifecycle hooks `InitializeAsync` / `DisposeAsync`, and `GetSettingDefDict()`.

### `PluginBase<TConfig>` (recommended)

Implements `IPlugin` and removes the settings boilerplate. Define a strongly typed `TConfig : PluginConfigBase`, and the base class:

- reads/writes values through `Get` / `Set`;
- generates the settings UI from your property types and attributes;
- calls `OnConfigChanged` when either side writes a value;
- exposes `[SettingAction]` methods as buttons;
- resets the lifecycle correctly when the plugin is disabled and enabled again.

```csharp
public class Config : PluginConfigBase
{
    [Display(Name = "API key", Description = "Token used for the lyrics service.")]
    [DataType(DataType.Password)]
    public string ApiKey { get => Get(""); set => Set(value); }

    [Display(Name = "Region")]
    [SettingChoice("Global", "China", "Japan")]
    public string Region { get => Get("Global"); set => Set(value); }

    [Display(Name = "Timeout (seconds)")]
    [Range(5, 120)]
    public int TimeoutSeconds { get => Get(30); set => Set(value); }
}

public class Plugin : PluginBase<Config>, ILyricsSource
{
    public override string Title { get; set; } = "My Lyrics Source";

    [SettingAction("Test connection")]
    [Display(Name = "Connection test", Description = "Sends a sample query.")]
    public async Task TestConnectionAsync()
    {
        // Context.Logger and Context.HostVersion are available after initialization.
        Context.Logger.Info("Running connection test.");
    }

    public Task<LyricsSearchResult> GetLyricsAsync(string title, string artist, string album,
        double duration, CancellationToken token) => throw new NotImplementedException();
}
```

### Settings attributes

| Attribute | Effect |
| --- | --- |
| `Display(Name, Description)` | Label and description fallback when `Langs/*.json` has no matching key. |
| `Range(min, max)` | Bounds of a numeric `NumberBox`. |
| `DataType(DataType.Password)` | Renders the text field as a `PasswordBox`. |
| `SettingChoice("a", "b", ...)` | Renders a string property as a `ComboBox`; the property value is persisted. |
| `SettingAction("Button text")` | Renders a parameterless `void` / `Task` method as a button. The button stays disabled until the task completes. |

Localization wins over attributes. Keys use `Settings.<PropertyOrMethodName>.Label`, `.Desc`, and `.Button`.

### Lifecycle

- `InitializeAsync(IPluginContext)` runs when the plugin is enabled (at startup or after the user toggles it).
- `OnInitializeAsync` / `OnShutdownAsync` are the virtual hooks for your own setup and cleanup.
- `DisposeAsync` is called when the plugin is disabled or uninstalled. A later enable uses the same instance, so do not keep state outside the hooks.
- `OnConfigChanged(key, changedBy)` is raised after `IConfigurator.Set` from either the host UI or the plugin.

## Capabilities

Implement one or more feature interfaces on the plugin class.

### `ILyricsSource`

```csharp
Task<LyricsSearchResult> GetLyricsAsync(string title, string artist, string album, double duration,
    CancellationToken token);
```

`duration` is in **seconds**. Return LRC / ESLRC / TTML text in `LyricsSearchResult.Raw`; the host detects the format. `Translation`, `Transliteration`, and `Reference` are optional. A result without `Raw` is treated as "not found". Your provider appears automatically in the per-player lyrics source list.

### `ILyricsTranslator`

```csharp
Task<string?> GetTranslationAsync(string text, LanguageTag? targetLangTag, CancellationToken token);
```

Receives a block of lines and must return the same line count. Return `null`, an empty string, or the input unchanged to let the host try the next translator plugin.

The host uses translation plugins when LibreTranslate is disabled. When LibreTranslate is enabled, it takes precedence.

### `ILyricsTransliterator`

```csharp
Task<string?> GetTransliterationAsync(string text, LanguageTag? targetLangTag, CancellationToken token);
```

Receives the whole lyric text and returns one line per input line. The first enabled plugin returning a non-empty result wins.

### `ILyricsPostProcessor`

```csharp
Task<LyricsPostProcessResult?> PostProcessAsync(LyricsPostProcessRequest request, CancellationToken token);
```

Runs on the final lines after **all** built-in lyrics processing has completed — the info-line filter, translation, transliteration, and Chinese conversion — regardless of whether the built-in filter is enabled. Every enabled post-processor runs in plugin order; each receives the previous one's output.

```csharp
public class Plugin : PluginBase<Config>, ILyricsPostProcessor
{
    public Task<LyricsPostProcessResult?> PostProcessAsync(LyricsPostProcessRequest request,
        CancellationToken token)
    {
        var lines = request.Lines
            .Where(line => !line.Text.Contains("[Chorus]"))
            .Select(line => line.Text.StartsWith('♪') ? line with { Text = "" } : line)
            .ToList();

        return Task.FromResult<LyricsPostProcessResult?>(new() { Lines = lines });
    }
}
```

Return `null` or `LyricsPostProcessResult.Unchanged` to leave the lyrics untouched. Lines can be reordered, removed, or added. Changing a line's `Text` drops its word-by-word timing unless the line also returns `PrimarySyllables` whose texts concatenate to the new text; unchanged lines keep their timing. Keep this work fast — it runs on every lyric parse, and exceptions from one plugin are logged and skipped.

### `IAIService`

```csharp
Task<string> ChatAsync(string systemPrompt, string userPrompt);
Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken token); // has a default implementation
```

An AI plugin publishes this capability so other plugins can share a model/session. Resolve it lazily through `Context.AIService`; do not cache it during initialization because the AI plugin may be enabled later or disabled at runtime.

## Context services (`IPluginContext`)

| Member | Purpose |
| --- | --- |
| `PluginDirectory` | Absolute plugin folder; host config lives in `config/config.json`. |
| `HostVersion` | `Version` of the running BetterLyrics, or `null` when unknown. |
| `Logger` | Writes to the BetterLyrics log with the plugin id prefix. Supports `Debug` / `Info` / `Warn` / `Error`. |
| `AIService` | Current enabled AI provider, or `null`. Resolve per call. |
| `Localizer` | Strings from the plugin's `Langs` folder. Missing keys return the key itself. |
| `Configurator` | Raw key/value access; `PluginBase<TConfig>.Config` wraps it. |

## Packaging

Build the plugin project with `BetterLyrics.DevTools` referenced. It produces:

- the `.blp` package under `Dist/` for installation through **Settings → Plugins**;
- the `Langs` folder referenced by `ILocalizer`.

Dependencies already shipped by the host are trimmed from the package automatically.

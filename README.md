# STranslate Lite

English | [简体中文](README_ZH.md)

STranslate Lite is a lightweight Windows tray application for selection translation. Select text, press `Alt+D`, and a streaming translation appears near the mouse pointer.

This project is a focused rewrite of [STranslate](https://github.com/STranslate/STranslate). It retains the original application name, installation identity, and MIT license while concentrating on one selection-translation workflow.

## Features

- Global `Alt+D` hotkey with customization and conflict detection.
- Captures selected text through simulated copy and makes a best effort to restore the clipboard.
- Translates Chinese into English and other languages into Simplified Chinese.
- Uses an OpenAI Chat Completions compatible API with streaming, cancellation, and retries.
- Positions the translation popup around screen edges with multi-monitor and DPI support.
- Click the translation to copy it; press `Esc`, change focus, or press the hotkey again to close it.
- Configurable API endpoint, API key, model, temperature, prompts, hotkey, and startup behavior.
- Imports the enabled DeepSeek profile from legacy settings after creating a backup.

## Usage

1. Download and install the latest release.
2. Open Settings from the tray menu.
3. Configure an OpenAI-compatible endpoint, API key, and model, then test the connection.
4. Select text in any application that supports copying.
5. Press `Alt+D` to translate it.

Settings are stored at `%APPDATA%\STranslate\Settings\LiteSettings.json`. The API key remains in the local settings file and is never written to logs.

## Build

Requires Windows 10/11, the .NET 10 SDK, and [Velopack CLI](https://docs.velopack.io/packaging/overview) when packaging an installer.

```powershell
dotnet build .\src\STranslate.slnx --configuration Release
dotnet test .\src\Tests\STranslate.Tests\STranslate.Tests.csproj --configuration Release --no-build
```

Create the installer:

```powershell
dotnet tool install -g vpk
.\build.ps1 -Version 2.1.0-lite.8
.\post_build.ps1 -Version 2.1.0-lite.8
```

Artifacts are written to the `publish` directory.

## Upstream and License

This project is derived from [STranslate/STranslate](https://github.com/STranslate/STranslate). Thanks to its original authors and contributors.

Released under the [MIT License](LICENSE).

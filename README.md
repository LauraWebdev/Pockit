![Pockit Logo](docs/images/pockit-logo-on-dark.svg#gh-dark-mode-only)
![Pockit Logo](docs/images/pockit-logo-on-light.svg#gh-light-mode-only)

Pockit is a desktop app for managing your Analogue Pocket. It is currently in development.

![Pockit](docs/images/pockit-screenshot.png)

## Features / Progress
| Feature | Progress | Comment |
|--- |--- |--- |
| Cores | 100% | Listing, installation, updates, required files, AI-score by openFPGA, settings |
| Platforms | 100% | Listing, metadata editing, custom banners, image/data packs |
| Firmware | 100% | Listing, download, changelog |
| Saves & Memories | 0% | - |
| Palettes | 0% | - |
| Screenshots | 0% | - |


## Usage
### Install

Download the latest version from [Releases](../../releases).

| Platform | File | How to run |
|---|---|---|
| Windows | `Pockit-x.y.z-win-x64-setup.exe` | Run the installer. It installs for your user and doesn't need admin rights. |
| Windows | `Pockit-x.y.z-win-x64-portable.zip` | Unzip it and run `Pockit.App.exe`. |
| Linux | `Pockit-x.y.z-linux-x86_64.AppImage` | `chmod +x` the file, then run it. |
| Linux | `Pockit-x.y.z-linux-x86_64.flatpak` | `flatpak install --user Pockit-x.y.z-linux-x86_64.flatpak`, then start Pockit from your app menu. |

Windows SmartScreen may warn you before the first start. Choose **More info** and **Run anyway**.

### Getting started
1. Put your Pocket's SD card into your computer, or connect the Pocket by USB and turn on USB mode on the Pocket.
2. Start Pockit. Connected devices show up on the start screen. You can also open any folder that holds a copy of your SD card or your device storage manually.
3. Eject the card or the Pocket before you unplug it.

## Developing
You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). Any IDE with Avalonia support works, for example JetBrains Rider or Visual Studio with the Avalonia extension.

```sh
dotnet build Pockit.slnx
dotnet run --project src/Pockit.App
dotnet test Pockit.slnx
```

| Folder | Contents |
|---|---|
| `src/Pockit.Core` | Implementations of functionality. |
| `src/Pockit.App` | The Avalonia-based UI. |
| `tests/` | xUnit tests for both projects. |

### Releasing
Tests run on every push to `dev`. To release, create a branch named `release/x.y.z` from `dev`. The [Release workflow](.github/workflows/release.yml) runs the tests, builds all four packages and creates a draft release.

## Contributing
Bug reports and ideas are welcome in [Issues](../../issues). Please keep in mind that AI-written and AI-assisted issues and pull requests may be subject to moderation due to low-effort content and copyright concerns.

## AI Disclosure
Pockit is an application created by humans for humans. This list highlights how, and if AI has been involved in the development of it.

| Part | AI usage | Comment |
| --- | --- | --- |
| Branding | ❌ No | - |
| User Interface Mockups | ❌ No | - |
| Architecture | ❌ No | - |
| Implementation logic | ❌ No | - |
| UI logic | ❌ No | - |
| Tests | ⚠ Partially | Some tests for edgecases have been drafted with AI in pseudo-code, then written by humans. |
| Github Release Workflow | ⚠ Partially | The release workflow architecture was drafted by humans and optimized for build speed and resource usage by AI. |

Note: JetBrains Rider was used during development that features LLM backed auto-complete by default. While dependencies and peer dependencies can't properly be checked on this scale, we've tried to steer away from overly AI-written packages and instead preferred alternatives written by actual developers.

## License
The source code is licensed under the [MIT License](LICENSE).

The palette preview shows a frame of [Tobu Tobu Girl](https://github.com/SimonLarsen/tobutobugirl) by Tangram Games, licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

The Pockit name and logos are not covered by the MIT License. You may use them to refer to Pockit and share unchanged builds. Forks must use their own name and logo.

Analogue and Analogue Pocket are trademarks of Analogue, Inc. Pockit is an independent project and is not affiliated with, endorsed by, or sponsored by Analogue. These names are used only to describe compatibility.

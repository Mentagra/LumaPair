![LumaPair](docs/images/banner.svg)

**English** · [Русский](README.ru.md)  |  [Website and interactive demo](https://mentagra.github.io/LumaPair/) · [User guide](docs/guide.en.md) · [Changelog](CHANGELOG.md) · [Build instructions](docs/development.md)

[![v1.2.2](docs/images/version.svg)](https://github.com/Mentagra/LumaPair/releases/tag/v1.2.2)
[![Windows CI](https://github.com/Mentagra/LumaPair/actions/workflows/windows.yml/badge.svg)](https://github.com/Mentagra/LumaPair/actions/workflows/windows.yml)
![Windows 10 and 11 x64](docs/images/windows.svg)

**Adjust all your displays with your laptop’s brightness keys or a single slider.** LumaPair keeps brightness in sync, applies a separate offset to each monitor and turns off selected screens when you close the lid.

[![Download Windows installer](docs/images/msi-en.svg)](https://github.com/Mentagra/LumaPair/releases/download/v1.2.2/LumaPair-1.2.2-x64.msi)
[![Download portable EXE](docs/images/exe-en.svg)](https://github.com/Mentagra/LumaPair/releases/download/v1.2.2/LumaPair.exe)

Requires .NET Framework 4.8. Optional Windows service. Works offline with no telemetry.

[All releases](https://github.com/Mentagra/LumaPair/releases) · [Verify downloads](SECURITY.md#checking-downloads) · [Tested displays](docs/guide.en.md#tested-displays) · [Report a problem](https://github.com/Mentagra/LumaPair/issues/new/choose)

![Two screens at 64 percent with the built-in panel as the source](docs/images/en/screens.png)

[![Illustration of brightness sync and lid control](docs/images/demo.gif)](https://mentagra.github.io/LumaPair/)

[Website and interactive demo](https://mentagra.github.io/LumaPair/) · [Share a monitor test](https://github.com/Mentagra/LumaPair/issues/new?template=compatibility.yml)

## Get started

1. Enable **DDC/CI** in your monitor’s on-screen menu. Start with a direct HDMI or DisplayPort connection. Some adapters and docks block monitor commands.
2. **Upgrading?** Right-click the tray icon and choose **Quit**. Leave the old version installed so LumaPair can migrate your settings.
3. Open **LumaPair-1.2.2-x64.msi** and select **Next**. Choose whether to install the Windows service. Both choices install the app for all users and require administrator approval. You can also run **LumaPair.exe** directly without installing a service.
4. After installation, open LumaPair from Start. On **Screens**, select a brightness source. Turn off **Sync** for screens you want to control separately. Moving the slider switches to manual mode.

**Install LumaPair as a Windows service?**

| Choose | What happens |
| --- | --- |
| **Yes** | The service starts with Windows. A tray agent opens at each sign-in and keeps the service up to date with the current user’s rules and brightness limits. |
| **No** (default on first install) | The app runs the same rules itself. Enable **Settings → Start with Windows** if you want it to open in the tray when you sign in. |

In either mode, keep LumaPair in the tray for display control. **Quit** stops monitor commands until the next launch. See the [user guide](docs/guide.en.md) for service status, updates and removal.

**New profiles start with sync and lid control enabled.** Closing the lid puts the selected external monitors in standby on both AC and battery power. When you open the lid, LumaPair wakes them once all power-off rules have ended. Windows sleep settings take priority. Clear **Off** on a screen to exclude it, or turn off **Events → When the lid closes**.

**16 interface options.** LumaPair follows the Windows display language, with English as the fallback. Change it at any time under **Settings → Interface language**. All translations are bundled in the app.

The builds are unsigned. Check each download against the SHA-256 manifest from the same build.

## Everyday use

| Scenario | What to do |
| --- | --- |
| Two identical monitors | Click the [pencil next to the display name](docs/images/en/rename.png) and call them “Left” and “Right”. |
| Switch back to the laptop after manual adjustment | Choose [Restore source](docs/images/en/return.png) to follow the source’s current level. |
| Temporarily control screens independently | Choose **Set pause duration** in the window or tray. Sync resumes automatically after 5–120 minutes. |
| Adjust brightness without leaving another app | Enable **Global shortcuts** under Presets. **Ctrl+Alt+PgUp/PgDn** changes the level, **Ctrl+Alt+1–4** selects a preset. |
| A second screen looks dimmer | Set its offset to **+7**. At 40% on the source, the other display will receive 47%. |
| Reading in the evening | Save a level under **Reading**. Press **Alt+2** in the app or pick it from the tray menu. |
| Stepping away | Enable idle dimming under **Presets**. To turn off a monitor, select an external display for blanking and enable an event under **Events**. |
| Keeping a monitor on when you close the lid | Clear **Off** for that monitor. The Windows power plan still applies. |
| Dimming for half an hour | Set a temporary cap and duration. When the timer ends, LumaPair follows the current source again, subject to any remaining limits. |

[Presets](docs/images/en/modes.png) · [Events](docs/images/en/events.png) · [Settings](docs/images/en/settings.png)

Monitor power control requires separate hardware support. Keep the physical power button within reach during your first test. The [user guide](docs/guide.en.md) covers hardware support, shortcuts and troubleshooting.

## Frequently asked questions

**Why is my monitor missing?** Enable DDC/CI in the monitor’s own menu, connect it directly and press F5. Some docks block monitor commands. See [Troubleshooting](docs/guide.en.md#troubleshooting).

**Why does my monitor keep waking with the lid closed?** Some displays wake while the video signal is active. Try **Settings → Fully power off monitors**. This affects all displays selected for power control. Some models require their power button to wake. [Test the lid rule](docs/guide.en.md#check-the-lid-rule).

**Does it work on a desktop PC?** Yes. Use the shared slider or choose an external monitor as the brightness source.

## Project

LumaPair grew out of the brightness sync feature in MonitorOff. The public history starts with version 1.2.1. [Earlier versions](CHANGELOG.md) · [Source](src) · [Tests](tests) · [Download counts](docs/development.md#download-counts--статистика-загрузок) · [Security](SECURITY.md).

Created by **Anton Tsukanov (Mentagra)** · [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com).

© 2026 Anton Tsukanov. All rights reserved. You may download, install and run unmodified official builds of LumaPair free of charge. No open-source license is granted for the source code.

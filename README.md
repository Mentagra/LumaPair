![LumaPair](docs/images/banner.svg)

**English** · [Русский](README.ru.md)  |  [Website and interactive demo](https://mentagra.github.io/LumaPair/) · [User guide](docs/guide.en.md) · [Changelog](CHANGELOG.md) · [Build instructions](docs/development.md)

[![v2.0.0](docs/images/version.svg)](https://github.com/Mentagra/LumaPair/releases/tag/v2.0.0)
[![Windows CI](https://github.com/Mentagra/LumaPair/actions/workflows/windows.yml/badge.svg)](https://github.com/Mentagra/LumaPair/actions/workflows/windows.yml)
![Windows 10 and 11 x64](docs/images/windows.svg)

**Adjust all your displays with your laptop’s brightness keys or a single slider.** LumaPair remembers which levels look equally bright on your screens, helps you match their colors and turns off selected displays when you close the lid.

[![Download Windows installer](docs/images/msi-en.svg)](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair-2.0.0-x64.msi)
[![Download portable EXE](docs/images/exe-en.svg)](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair.exe)

Requires .NET Framework 4.8. Optional Windows service. Works offline with no telemetry.

**The EXE and MSI are unsigned.** Check your download against [this release’s SHA-256 checksums](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/SHA256SUMS.txt).

[All releases](https://github.com/Mentagra/LumaPair/releases) · [Verify downloads](SECURITY.md#checking-downloads) · [Tested displays](docs/guide.en.md#tested-displays) · [Report a problem](https://github.com/Mentagra/LumaPair/issues/new/choose)

![Two screens at 64 percent with the built-in panel as the source](docs/images/en/screens.png)

*The screenshots and animation show an earlier version. In 2.0.0, use the Set to column to choose a percentage for each monitor.*

[![Illustration of brightness sync and lid control](docs/images/demo.gif)](https://mentagra.github.io/LumaPair/)

[Website and interactive demo](https://mentagra.github.io/LumaPair/) · [Share a monitor test](https://github.com/Mentagra/LumaPair/issues/new?template=compatibility.yml)

## Get started

1. Enable **DDC/CI** in your monitor’s on-screen menu. Start with a direct HDMI or DisplayPort connection. Some adapters and docks block monitor commands.
2. **Upgrading?** Finish any brightness or RGB trials, then choose **Quit** from the tray in each Windows session. Leave the previous version installed.
3. Open **LumaPair-2.0.0-x64.msi** and select **Next**. Choose whether to install the Windows service. Both choices install the app for all users and require administrator approval. You can also run **LumaPair.exe** directly without installing a service.
4. After installation, open LumaPair from Start. On **Screens**, select a brightness source. Enable **Sync** for the screens to adjust together. Moving a slider switches to manual mode.
5. Click the tray icon once for [compact controls](docs/images/en/tray.png). Adjust one synced screen or use the shared slider to clear individual levels. Double-click to open the full window.

**Install LumaPair as a Windows service?**

| Choose | What happens |
| --- | --- |
| **Yes** | The service starts with Windows. A tray agent opens at each sign-in and keeps the service up to date with the current user’s rules and brightness limits. |
| **No** (default on first install) | The app runs the same rules itself. Enable **Settings → Start with Windows** if you want it to open in the tray when you sign in. |

In either mode, keep LumaPair in the tray for display control. **Quit** stops monitor commands until the next launch. See the [user guide](docs/guide.en.md) for service status, updates and removal.

**New profiles start with sync and lid control enabled.** Closing the lid puts the selected external monitors in standby on both AC and battery power. Each monitor wakes when its last active rule ends. Windows sleep settings take priority. Clear **Off** on a screen to exclude it, or turn off **Events → When the lid closes**.

**16 languages and automatic theme selection.** LumaPair follows Windows by default. Under **Settings**, choose a language or switch to the [dark theme](docs/images/en/dark-screens.png) or light theme. Unsupported languages fall back to English.

## New in 2.0.0

[Release notes](https://github.com/Mentagra/LumaPair/releases/tag/v2.0.0) · **Settings → About** shows **2.0.0**. The EXE file version in File Explorer is `2.0.0.20`.

### Match brightness

On **Screens**, check which display is the active brightness source. Enable **Sync** for the monitor you want to adjust and click [**Match brightness**](docs/brightness-match.md#match-brightness) below its name. LumaPair can estimate a starting level from display ratings and Windows RGB settings. It does not measure nits. Choose **Use the current level** to start at the monitor’s brightness when you opened the window.

Click **Test for 90 seconds**. Adjust the monitor until the light gray bars look alike, then click **Save this point**. Change the source brightness with your usual keys and reopen **Match brightness**. Repeat at low, medium and high levels. Each save keeps the other confirmed points for this pair. To replace them, choose **Start over** before saving. [How the curve works](docs/guide.en.md#calibrate-a-display).

### Color Match

On a trusted local network, open **Screens → RGB** next to the external monitor. With two available displays in Extend mode, LumaPair shows the QR code automatically. Scan it with your phone. Keep the code private. The phone sends RGB readings and session data over unencrypted local HTTP.

[Color Match](docs/guide.en.md#color-match) shows how many photos you need. Start with the pink reference #1, then photograph each turquoise frame separately. Tap **Compare on PC**. The photos stay on your phone. Click **Try for 90 seconds** on the PC, photograph #1 and the selected monitor again, then tap **Check the new colors**. If you like the improvement, click **Keep changes** on the PC before time runs out.

Choose **Fine tune RGB** or **End session** to return to manual controls. You can also inspect ICC profiles, sample digital pixels or try [four manual presets](docs/guide.en.md#rgb-balance) with a 20-second preview. Hardware RGB changes require DDC/CI gain controls. On an MS27GQ2K-i1 over HDMI in mode `05` or `0B`, LumaPair uses Windows color correction for that display. [Release notes](CHANGELOG.md).

## Brightness automation

Open [Presets → Automation](docs/images/en/automation.png) to save workspaces and monitor groups. Set brightness by app or weekly schedule, enable smooth transitions or suspend idle dimming while you present. On the [screen map](docs/guide.en.md#screen-map-and-groups), set brightness ranges for individual screens. Compatible monitors also let you adjust contrast and volume or switch inputs. [Automation guide](docs/guide.en.md#automation).

## Everyday use

| Scenario | What to do |
| --- | --- |
| Two identical monitors | Find them on the [screen map](docs/images/en/map.png). Use the [pencil](docs/images/en/rename.png) on **Screens** to name them “Left” and “Right”. |
| Adjust a subset of screens | On the map, select one screen, open **Group**, add other synced screens and move the slider. |
| Switch between laptop keys and monitor controls | Set **Brightness source → Last screen adjusted**. The last synced display you adjust becomes the source. |
| Switch back to the laptop after using the shared slider | In 2.0.0, press a laptop brightness key to [resume sync](docs/guide.en.md#manual-control) when both displays are synced and the laptop was the source. You can also choose [Restore source](docs/images/en/return.png). |
| Temporarily control screens independently | Choose **Set pause duration** in the window or tray. Sync resumes automatically after 5–120 minutes. |
| Adjust brightness with the mouse | Scroll over the tray icon for all synced screens. Enable **Alt + wheel** in **Settings → Tray controls** to adjust the screen under the pointer. |
| Adjust brightness from another app | Enable **Presets → Global shortcuts**. Use **Ctrl+Alt+PgUp/PgDn** for brightness and **Ctrl+Alt+1–4** for presets, or [customize the keys](docs/images/en/shortcuts.png). |
| A synced screen shows 19% when the shared level is 31% | Look under the screen name for the [calibration](docs/guide.en.md#calibrate-a-display) calculation. **Level** shows the display’s actual reading. |
| A second screen looks dimmer | Under **Set to**, choose the percentage you want. The display keeps following the source. **Use calibrated brightness** clears the saved adjustment. |
| A level looks wrong | Click its percentage for **Why this brightness?** or run a [read-only check](docs/images/en/diagnostics.png). |
| Reading in the evening | Save a level under **Reading**. Press **Alt+2** in the app or pick it from the tray menu. |
| Stepping away | Enable idle dimming under **Presets**. To turn off a monitor, select an external display for blanking and enable an event under **Events**. |
| Keep one screen on with the lid closed | Click the gear beside **Off** and clear the lid event in [that monitor’s rules](docs/images/en/power.png). Windows sleep settings still apply. |
| Dimming for half an hour | Set a temporary cap and duration. When the timer ends, LumaPair follows the current source again, subject to any remaining limits. |

[Presets](docs/images/en/modes.png) · [Events](docs/images/en/events.png) · [Settings](docs/images/en/settings.png)

In **Settings**, [export or import a private JSON profile](docs/guide.en.md#profiles-and-updates). **Check for updates** contacts GitHub only on request. Updates are installed manually.

Monitor power control requires separate hardware support. Keep the physical power button within reach during your first test. The [user guide](docs/guide.en.md) covers hardware support, shortcuts and troubleshooting.

## Frequently asked questions

**Why is my monitor missing?** Enable DDC/CI in the monitor’s own menu, connect it directly and press F5. Some docks block monitor commands. See [Troubleshooting](docs/guide.en.md#troubleshooting).

**Why does my monitor keep waking with the lid closed?** Some displays wake while the video signal is active. Click the gear beside **Off** on the **Screens** tab and try **Full power-off** for the affected monitor. Some models require their power button to wake. [Test the lid rule](docs/guide.en.md#check-the-lid-rule).

**Does it work on a desktop PC?** Yes. Use the shared slider or choose an external monitor as the brightness source.

## Project

LumaPair grew out of the brightness sync feature in MonitorOff. The public history starts with version 1.2.1. [Earlier versions](CHANGELOG.md) · [Source](src) · [Tests](tests) · [Download counts](https://api.github.com/repos/Mentagra/LumaPair/releases/latest) · [Security](SECURITY.md).

Created by **Anton Tsukanov (Mentagra)** · [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com).

© 2026 Anton Tsukanov. All rights reserved. You may download, install and run unmodified official builds of LumaPair free of charge. No open-source license is granted for the source code.

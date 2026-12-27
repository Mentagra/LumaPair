# LumaPair 1.2.2 user guide

[Guide in Russian](guide.ru.md) · [Project overview](../README.md) · [Project overview in Russian](../README.ru.md)

LumaPair lets you adjust several displays from your laptop keyboard, an external monitor or one shared slider. You can set an offset for each display. You can also turn selected external monitors off when you close the lid, lock Windows or leave the computer idle.

## Install or update

You need **Windows 10 or 11 x64** and **.NET Framework 4.8**. The MSI installs LumaPair in `Program Files` for all users. Each Windows account keeps its own settings. Both installation modes require administrator approval.

Download the files from the [1.2.2 release page](https://github.com/Mentagra/LumaPair/releases/tag/v1.2.2). The package has no publisher signature. Compare the SHA-256 hashes with `SHA256SUMS.txt` from the same release.

1. **If you are updating**, sign in with the account that installed the old version. Right-click the LumaPair icon near the clock and choose **Quit**. Leave the old version installed. This lets LumaPair migrate your profile, including display choices, presets and pause settings.
2. Open `LumaPair-1.2.2-x64.msi` and select **Next**.
3. At **Install LumaPair as a Windows service?**, choose **Yes** or **No**. Approve the Windows User Account Control (UAC) prompt.
4. Select **Finish** and open LumaPair from the Start menu. Check **Settings → About** for version **1.2.2**. If prompted to close a previous copy, quit it from the tray and open the new one again.

With a Russian regional format in Windows, the installer uses **Далее**, **Да**, **Нет** and **Готово**. Other regions use English.

**Standalone EXE.** Keep `LumaPair.exe` in a permanent folder and open it there. This mode runs without a service. To update, quit from the tray and replace the file in its original folder. The standalone and installed copies share your settings. Choose one copy to run.

### Which installation mode should I choose?

| Installer choice | Startup and rules | Where to check |
|---|---|---|
| **Yes** | The Windows service starts automatically as `LocalService`. At sign-in, the tray agent sends your profile to the service and keeps it up to date as you make changes. The service evaluates events and brightness limits for the active local session. | [**Settings → Windows service**](images/en/service.png) shows **Settings sent. The agent starts at sign-in.** |
| **No** (default on first install) | The app evaluates the same rules locally. You choose whether it starts automatically for your account. | **Settings → Start with Windows** |

The tray agent sends commands to the monitors in your local Windows session. Display control starts after sign-in. If the service becomes unavailable, the agent applies the rules locally and retries the connection. You can change rules in the app without restarting the service or editing a separate file.

When updating an installation that already includes the service, **Keep the LumaPair Windows service?** defaults to **Yes**. Choose **No** to remove the service and its shared startup entry while keeping the app and your preferences.

**Upgrading from 1.0.x.** If all power options were off and no display was selected for **Off**, LumaPair enables the lid rule once for detected external monitors on both AC and battery. Existing custom power options and screen selections carry over. Changes made in 1.1.0 are remembered.

## Choose the interface language

By default, LumaPair follows the Windows display language. If it is unsupported, LumaPair opens in English. To switch immediately, open [**Settings → Interface language**](images/en/settings.png) and select a language. Choose **Use Windows language** to follow Windows again.

The interface is available in 16 languages and regional variants, including Arabic, Chinese (Simplified and Traditional), English, French, German, Hindi, Italian, Japanese, Korean, Polish, Portuguese (Brazil), Russian, Spanish, Turkish and Ukrainian.

## Tested displays

| Display | Connection | Observed behavior |
|---|---|---|
| CSW168F laptop panel | Built-in, Windows WMI | Brightness readings and adjustments worked. The panel could act as the brightness source. |
| MS27GQ2K-i1 (IPS2700) | HDMI, DDC/CI | Brightness sync and offsets worked. The monitor woke on its own in standby. With **Fully power off monitors** enabled, it stayed dark while the lid was closed and woke when the lid opened. |

The lid test used AC power and one external monitor. Windows kept the laptop awake when the lid closed. Other displays, adapters and power settings can change the result. Start with [the lid test](#check-the-lid-rule) before trying full power-off. Some models need their power button to wake.

## Start with two displays

1. Connect your monitor. Enable **DDC/CI** in the monitor's own menu if the option is available. Select **Extend** in Windows.
2. Open [**Screens**](images/en/screens.png). A new profile starts with control enabled. LumaPair selects the available displays it finds on first launch for sync. By default, closing the lid turns off all detected external monitors, even on battery power. Brightness limits are off.
3. Under **Brightness source**, choose **Built-in laptop display**. In the external monitor's row, enable **Sync** and set **Offset** to **0**.
4. Adjust brightness with the laptop keys. Compare the readings under **Level**. If a display is missing, select **Refresh** or press **F5**. Check the switches whenever you connect a new monitor.

The selected screen has a **Source** badge in place of the switch. LumaPair reads its brightness and adjusts only the selected receivers. You can also select an external monitor as the source and change its brightness through its own menu. LumaPair checks an external source every few seconds.

### Tell identical monitors apart

Under **Screens**, click the display name or the pencil beside it. In [**Screen name**](images/en/rename.png), enter up to 32 characters, such as “Left” or “By the window”, and click **Save**. To restore the original name, clear the field and save again. The name appears only in LumaPair. The device ID and Windows settings stay the same.

### Manual control

Use **−** and **+** next to the slider to adjust brightness by one step. The four buttons below the slider show the current presets. Click one to apply it immediately. When the manual level matches exactly one preset, a border highlights it on both tabs.

On Events and Settings, click a rule’s icon or label to toggle it. **Select screens** on Events takes you directly to the list of monitors.

Choose **Manual slider** or move the slider in LumaPair. You can now select the built-in screen as a receiver if Windows allows brightness control. On a desktop without a built-in screen, the first launch starts in manual mode at the brightness of the first available monitor.

Pressing **+** or **−** in the app window or scrolling the mouse wheel over the slider also switches to manual control. Set the increment under **Presets → Step size**. The default is 5 percentage points.

After a manual adjustment or a quick preset, select [**Restore source**](images/en/return.png) beside the source list or in the tray menu. This option appears when the previous source is available. LumaPair follows its **current brightness**. For example, if the laptop changed from 60% to 35% while you were in manual mode, sync now uses 35%. The command does not restore the earlier level.

### Set an offset

Two panels at the same percentage can look different. If an external monitor looks dimmer, start with **+5**. A 40% source then gives you 45% on that monitor. If it looks too bright, try **−5**. The **Screens** tab lets you set each receiver's offset from −50 to +50 percentage points.

LumaPair adds the offset, keeps the result within 0–100% and applies the lowest active limit. For example, a 60% source with a +10 offset and a 40% cap gives you 40%. A cap never raises brightness. Displays with discrete brightness steps may use the nearest supported level.

## Presets and timing

On some layouts, Ctrl+Alt may overlap with AltGr. Leave global shortcuts off if they interfere with typing.

Under [**Presets → Quick presets**](images/en/modes.png), select a brightness level below a button to save it for that preset. To apply it, click the button, use the keyboard shortcut in the LumaPair window or choose **Quick presets** in the tray menu. This switches to manual control and keeps your offsets and limits in effect.

| Preset | Default brightness | Shortcut |
|---|---|---|
| Night | 10% | Alt+1 |
| Reading | 35% | Alt+2 |
| Work | 65% | Alt+3 |
| Day | 90% | Alt+4 |

**Brightness timer** sets a temporary cap. In **Presets**, choose a limit and duration, such as 25% for 15 minutes, and click **Start**. The settings lock during the countdown. To change them, click **Cancel** and restart the timer. Time continues to run while LumaPair is paused. You can still cancel the timer during a pause.

**Presets → When idle** limits brightness after a chosen number of minutes without input. Moving the mouse or pressing a key lifts the limit. The similarly named option under **Events** turns selected external monitors off. You can use both, for example to dim after 3 minutes and turn external monitors off after 10.

Under **Events → Brightness limits**, enable **On battery power** or **On a schedule**. The schedule uses local time. A range from 22:00 to 07:00 crosses midnight. Equal start and end times disable the schedule. When a limit ends, LumaPair uses the current source level, offsets and any remaining limits.

## Turning monitors off and back on

On **Screens**, the **Off** switch controls power independently of **Sync**. While [**Events**](images/en/events.png) → **When the lid closes** is enabled, LumaPair selects each new external monitor for **Off** the first time it detects it. Clear **Off** to exclude a monitor from all power rules. LumaPair remembers your choice when you reconnect that monitor or restart the app.

### Check the lid rule

1. Plug in the laptop. Check the Windows lid action for AC power. If it puts the laptop to sleep, Windows may suspend LumaPair before it can send a monitor command. The app leaves your power plan unchanged.
2. Resume LumaPair and enable **Events → When the lid closes**. For the first test, select **Off** only for a monitor whose power button you can reach. Leave **Settings → Fully power off monitors** off.
3. Close the lid for about 15 seconds. Check that the selected display stays dark as Windows rearranges the desktop. Open the lid and wake Windows if needed. Check that the picture returns when the remaining power-off rules end.
4. Repeat with the other external displays selected. If only one monitor fails, check that display’s DDC/CI support and cable.

LumaPair retries a missed power reading and rechecks the display shortly after sending the standby command. It also checks again after a connection change. A second standby command requires a fresh reply that the monitor is on. After Windows resumes, LumaPair requests the current lid state again.

### How the rules interact

| Rule under Events | When the monitor turns off | When the picture returns |
|---|---|---|
| When the lid closes (on by default) | You close the lid on AC or battery power | When you open the lid, provided no other rule is keeping the monitor off |
| When Windows locks (off by default) | Session locked | When you unlock Windows |
| When idle (off by default) | The selected time passes without input | When you move the mouse or press a key |

If several rules apply, LumaPair restores the picture when the last condition clears. Brightness sync pauses while the lid is closed, the session is locked or Windows has turned off the display. The app remembers monitors awaiting power restoration and retries unfinished restores at the next launch.

If a monitor stops responding during a power-off command, LumaPair keeps it on the list of displays to wake. The app will try to turn it on once the rule ends. If you unplug the charger while the lid is closed, a monitor turned off by the lid rule stays off until you open the lid.

You can adjust power options under **Settings → Power management**.

- **Turn off monitors on battery too** is on by default. Turn it off to apply the lid rule only when the laptop is plugged in.
- **Stay awake with the lid closed when plugged in** is off by default. Enabling it prevents idle sleep when the lid rule is active. To use it, set the plugged-in lid action in Windows power options to **Do nothing**. LumaPair leaves your power plan unchanged. Windows sleep takes priority.
- **Fully power off monitors** is off by default. LumaPair uses the gentler DDC/CI command `D6=4`. If a monitor reports that it is awake again, the app retries standby at most once per blackout and [shows a link in the status bar](images/en/standby.png). Open it to review this option. Enabling it sends `D6=5` to all selected monitors. LumaPair stops polling after an acknowledged full power-off. **Some models require the physical power button after a full power-off.** If Windows loses the display, LumaPair can reach it again once Windows detects it.

## Pause display control

- **For a timed pause**, select **Set pause duration** at the bottom of the window or in the tray menu. Choose 5, 15 or 30 minutes, 1 hour or 2 hours. The status bar shows when control will resume in local time. To resume early, select **Resume** in the window or **Resume now** in the tray.
- **For an indefinite pause**, turn off the top-right switch or choose **Pause** in the tray. Turn the switch back on or click **Resume** to restart control.

A pause stops sync and rules. You can edit settings while paused, but you cannot move the slider, apply a preset or start a timer. LumaPair remembers when the pause ends. If you restart the app before then, the original deadline still applies. If it has passed, control resumes on launch. A pause without a deadline lasts until you resume manually.

## Window, tray and shortcuts

Click the LumaPair icon near the clock to open the window. Right-click for pause, presets, refresh and quit commands. Enable **Settings → Close to the system tray** to keep controlling the monitors after closing the window. **Quit** stops monitor commands in both modes until you launch LumaPair again.

Open [**Help**](images/en/help.png) with **F1** or go to **Settings → About** for the author’s name, **Anton Tsukanov (Mentagra)**, and email, [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com). **About** also shows the version.

| Shortcut in the LumaPair window | Action |
|---|---|
| Ctrl+1, Ctrl+2, Ctrl+3, Ctrl+4 | Screens, Presets, Events, Settings |
| Alt+1, Alt+2, Alt+3, Alt+4 | Night, Reading, Work, Day |
| + or − | Change brightness by the selected step |
| F1 | Open help |
| F5 | Detect displays again and read their brightness |

### Global shortcuts

To change brightness from another app, turn on **Presets → Global shortcuts**. This option is off by default. The shortcuts work even when LumaPair is minimized. They switch to manual control and keep offsets and limits in effect.

| Shortcut | Action |
|---|---|
| Ctrl+Alt+PgUp | Increase brightness by one step |
| Ctrl+Alt+PgDn | Decrease brightness by one step |
| Ctrl+Alt+1, Ctrl+Alt+2, Ctrl+Alt+3, Ctrl+Alt+4 | Night, Reading, Work, Day. Use the number row above the letter keys |

LumaPair releases these shortcuts while paused or whenever screen control is unavailable, including when MonitorOff is active. If another app has reserved even one shortcut, LumaPair turns off **all six** and resets the switch. Check **Presets → Global shortcuts** for the conflicting shortcut. Free it in the other app, then turn **Global shortcuts** back on in LumaPair.

## Troubleshooting

Start with the message at the bottom of the window and the affected display's row.

| Symptom | What to check |
|---|---|
| Missing monitor or no brightness reading | Enable DDC/CI on the monitor. Connect it directly using HDMI or DisplayPort. Some docks, adapters and KVM switches block the commands. Check brightness in the monitor's menu, HDR and automatic contrast. Press F5. |
| Built-in screen unavailable | Open the lid and check brightness control in Windows. LumaPair uses the built-in display driver's WMI interface. If the driver cannot report a brightness level, choose manual control for your external monitors. |
| Duplicated or mixed-up displays | LumaPair skips changes when it cannot identify a unique target. Select **Extend** in Windows and press F5. After changing ports, check the source, offsets and both switches again. |
| Slider unavailable or readings differ | Resume the app and check **Sync**, offsets and limits. If the selected source is disconnected, choose an available display or manual control. |
| A monitor ignored the new brightness | Check the message in its row. Move the slider or press F5 to retry immediately. When you turn **Sync** back on, LumaPair reads the display's current level again, even if you used the monitor's buttons to change it. |
| **Restore source** is missing | Check that manual mode is active and the previous source is connected and reporting brightness. Press F5 or choose a source from the list. |
| I want to work with the lid closed | Clear **Off** for the monitor you want to keep using or disable **Events → When the lid closes** for all monitors. Also check what Windows does when you close the lid. |
| Brightness works but power control fails | A monitor may support brightness without VCP D6 power control. Check **Off** and the corresponding rule. If the screen stays dark, use its power button, disable full power-off and press F5. |
| Service unavailable. The app applies the rules. | Leave LumaPair in the tray. Check the **LumaPair** service in Windows Services. The app reconnects automatically and sends your current settings. |
| Waiting for MonitorOff | LumaPair suspends control while the old MonitorOff service runs. To switch to LumaPair, stop **MonitorLidControl** in Windows Services and disable its automatic startup. |
| Waiting for a local session | Return to the physical computer and sign in to Windows. Display control pauses outside the local console session. |

## Privacy and removal

Each user’s profile is stored in `HKCU\Software\LumaPair`. It includes language, display names, source, offsets, rules, timer and pause deadlines, shortcuts and pending monitor restores. LumaPair identifies a display using a fingerprint of its device path. The optional service keeps the active profile in memory for that connection.

LumaPair works locally and sends no telemetry. It registers six system-wide shortcuts with Windows when you enable them. It does not record the text you type. For idle rules, Windows provides the time of the last input.

1. Make sure all monitors are on. **Without the service**, turn off **Settings → Start with Windows** in each account where you enabled it. This clears the personal `LumaPair` entry in the Windows `Run` key under `HKCU`.
2. Choose **Quit** in the tray. Open **Windows Settings → Apps** and uninstall LumaPair. If installed, the **LumaPair** service and its shared `LumaPairAgent` entry in the Windows `Run` key under `HKLM` are removed. For a standalone EXE, delete the file after quitting.

**Your profile stays on the computer** so you can reuse it after reinstalling.

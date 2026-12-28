# LumaPair 1.6.0 user guide

[Guide in Russian](guide.ru.md) · [Project overview](../README.md) · [Project overview in Russian](../README.ru.md)

LumaPair lets you adjust several displays from your laptop keyboard, an external monitor or one shared slider. You can also turn selected external monitors off when you close the lid, lock Windows or leave the computer idle.

Open [**RGB balance**](#rgb-balance) to match colors or [**Presets → Automation**](#automation) to set brightness by app or time. Open the [**Screen map**](#screen-map-and-groups) for brightness ranges and manual monitor controls.

## Install or update

You need **Windows 10 or 11 x64** and **.NET Framework 4.8**. The MSI installs LumaPair in `Program Files` for all users. Each Windows account keeps its own settings. Both installation modes require administrator approval.

Download the files from the [1.6.0 release page](https://github.com/Mentagra/LumaPair/releases/tag/v1.6.0). The package has no publisher signature. Compare the SHA-256 hashes with `SHA256SUMS.txt` from the same release.

1. **If you are updating**, sign in with the account that installed the old version. Right-click the LumaPair icon near the clock and choose **Quit**. Leave the old version installed. This lets LumaPair migrate your profile, including display choices, presets and pause settings.
2. Open `LumaPair-1.6.0-x64.msi` and select **Next**.
3. At **Install LumaPair as a Windows service?**, choose **Yes** or **No**. Approve the Windows User Account Control (UAC) prompt.
4. Select **Finish** and open LumaPair from the Start menu. Check **Settings → About** for version **1.6.0**. If prompted to close a previous copy, quit it from the tray and open the new one again.

With a Russian regional format in Windows, the installer uses **Далее**, **Да**, **Нет** and **Готово**. Other regions use English.

**Standalone EXE.** Keep `LumaPair.exe` in a permanent folder and open it there. This mode runs without a service. To update, quit from the tray and replace the file in its original folder. The standalone and installed copies share your settings. Choose one copy to run.

### Which installation mode should I choose?

| Installer choice | Startup and rules | Where to check |
|---|---|---|
| **Yes** | The Windows service starts automatically as `LocalService`. At sign-in, the tray agent sends settings to the service and updates them as you make changes. The service evaluates events and brightness limits for the active local session. | [**Settings → Windows service**](images/en/service.png) shows **Settings sent. The agent starts at sign-in.** |
| **No** (default on first install) | The app evaluates the same rules locally. You choose whether it starts automatically for your account. | **Settings → Start with Windows** |

The tray agent sends commands to the monitors in your local Windows session. Display control starts after sign-in. If the service becomes unavailable, the agent applies the rules locally and retries the connection. You can change rules in the app without restarting the service or editing a separate file.

When updating an installation that already includes the service, **Keep the LumaPair Windows service?** defaults to **Yes**. Choose **No** to remove the service and its shared startup entry while keeping the app and your preferences.

**Upgrading from 1.0.x.** If all power options were off and no display was selected for **Off**, LumaPair enables the lid rule once for detected external monitors on both AC and battery. Existing custom power options and screen selections carry over. Changes made in 1.1.0 are remembered.

## Choose a language and theme

By default, LumaPair follows the Windows display language. If it is unsupported, LumaPair opens in English. To switch immediately, open [**Settings → Language**](images/en/settings.png) and select a language. Choose **Use Windows language** to follow Windows again.

The interface is available in 16 languages and regional variants, including Arabic, Chinese (Simplified and Traditional), English, French, German, Hindi, Italian, Japanese, Korean, Polish, Portuguese (Brazil), Russian, Spanish, Turkish and Ukrainian.

Under **Settings → Theme**, choose **Match Windows** (the default), **Light** or [**Dark**](images/en/dark-screens.png). Changes take effect without restarting. A Windows contrast theme overrides this selection temporarily and leaves your preference intact.

## Tested displays

| Display | Connection | Observed behavior |
|---|---|---|
| CSW168F laptop panel | Built-in, Windows WMI | Brightness readings and adjustments worked. The panel could act as the brightness source. |
| MS27GQ2K-i1 (IPS2700) | HDMI, DDC/CI | Brightness sync and offsets worked. The monitor woke on its own in standby. With **Full power-off**, it stayed dark while the lid was closed and woke when the lid opened. On 1.5.0, the monitor reported its contrast and active HDMI input. It did not report a volume level. RGB adjustments worked in the custom color mode. |

The lid test used AC power and one external monitor. Windows kept the laptop awake when the lid closed. Other displays, adapters and power settings can change the result. Start with [the lid test](#check-the-lid-rule) before trying full power-off. Some models need their power button to wake.

## Start with two displays

1. Connect your monitor. Enable **DDC/CI** in the monitor's own menu if the option is available. Select **Extend** in Windows.
2. Open [**Screens**](images/en/screens.png). A new profile starts with control enabled. LumaPair selects the available displays it finds on first launch for sync. By default, closing the lid turns off all detected external monitors, even on battery power. Brightness limits are off.
3. Under **Brightness source**, choose **Built-in laptop display**. In the external monitor's row, enable **Sync** and set **Offset** to **0**.
4. Adjust brightness with the laptop keys. Compare the readings under **Level**. If a display is missing, select **Refresh** or press **F5**. Check the switches whenever you connect a new monitor.
5. Click the tray icon and try a slider for one synced display. Select **Restore source** to follow the laptop again.

A fixed source has a **Source** badge in place of the switch. LumaPair reads its brightness and adjusts only the selected receivers. You can also select an external monitor as the source and change its brightness through its own menu. LumaPair checks an external source every few seconds.

### Follow the last display you adjusted

Choose **Brightness source → Last screen adjusted**. Turn on **Sync** for each participating display, including the laptop. Change brightness with the laptop keys or a monitor’s own controls. The most recently detected change sets the shared level. LumaPair marks the current source in its row. It checks external displays in turn, so allow several seconds. If the source disappears, an available synced screen takes over, with preference for the built-in panel.

### Screen map and groups

Open [**Screens → Screen map**](images/en/map.png) and select a tile or pick a display from the list. If Windows reports overlapping or missing positions, the map shows a list. To inspect one screen directly, click its percentage in the **Level** column.

- **Why this brightness?** compares the screen’s reported brightness with the calculated target. Look for an individual level, a source and offset, an active limit or a reason control is unavailable.
- To adjust several displays together, select a synced display, click **Group**, check the others and move the slider. Each screen receives the same requested level, subject to its range and active limits. Selecting another display or closing the map clears the temporary selection. To reuse it, create a [saved group](#saved-groups).

### Manual monitor controls

In **Screens → Screen map**, choose an external monitor and click **Monitor controls**. Keep LumaPair active, Windows unlocked and the displays awake. Enable **DDC/CI** in the monitor menu. The dialog shows only supported controls that LumaPair can read.

- Move **Contrast** or **Volume**, then click **Apply** beside that slider. Apply one change at a time. The dialog refreshes after each command. If the monitor does not confirm the change, check its own menu and click **Refresh**.
- To change the video connection, choose a reported HDMI or DisplayPort port under **Input source**. Click **Switch input**, check the monitor and destination in the prompt, then confirm. **The picture may disappear.** Make sure you can reach the monitor’s buttons to switch back. LumaPair cannot undo the switch automatically.

These three commands are manual only. LumaPair never saves them to a profile or replays them when a workspace loads. **Run check** in **Diagnostics** only reads the monitor.

### RGB balance

If a white page looks yellow or blue on one display, compare it with another screen. This is a visual adjustment. LumaPair cannot measure the light coming from a screen. For accurate color work, use a colorimeter.

1. Extend the desktop, enable SDR and turn off Night light on both screens. Choose similar brightness levels. In the external monitor’s menu enable DDC/CI. If needed, select the custom color mode. Note the current red, green and blue settings.
2. In **Screens**, select **RGB** next to the external monitor you want to adjust. Check **Adjusted screen** and **Reference screen**. The reference can be the laptop panel. With just one external display you can still use presets and sliders without comparison patches.
3. Compare the white and gray patches. If the target looks too blue, choose **Warmer**. For a green cast, try **More magenta**. Use the sliders for fine changes. Each channel shows its own value and maximum.
4. **Neutral** recalls the starting balance recorded for this monitor. **Warm** lowers blue slightly, **Reading** lowers it further, and **Cool** lowers red. Presets are relative to the initial gains. They do not represent measured color temperatures.
5. Choose **Preview for 20 seconds**. The timer starts after the monitor confirms the change. **Revert** restores the previous values when the monitor responds. You can then refine the draft. Choose **Keep changes** during the countdown to retain the result.

**Recovery.** Keep the display awake and connected during preview. If the cable is unplugged, the PC sleeps or the monitor changes modes, restoration can fail. Return to the same connection and color mode, reopen **RGB** and click **Refresh**. Check the values in the monitor menu. If **Previous RGB** appears, select it, preview and confirm the restored settings. Use the monitor buttons if DDC/CI remains unavailable.

**Saved balance** recalls the last confirmed values into the editor. The original and saved values are local to your Windows account, display ID, reported color mode and channel ranges. The monitor itself may retain changes across restarts. Switching brightness profiles, importing a profile and reconnecting do not send RGB settings.

### Color Match

Open **Screens → RGB** beside the external monitor. Enable **Compare colors**. Color Match appears when LumaPair can show both test charts on the extended desktop. Check which display is labeled **Reference screen**. Only the adjusted screen receives RGB changes. If a previous preview was interrupted, resolve it before starting a new comparison.

If the monitor reports a successful command but the RGB values stay unchanged, open its on-screen menu and choose a color mode with editable RGB gains. Click **Refresh** in LumaPair before editing again. Note the previous mode and the gains in each mode separately. A switch can change all three numbers. For example, one MS27GQ2K-i1 accepted gain changes in DDC mode `0C` but ignored them in `05` and `0B`. Other displays may use different codes. LumaPair does not switch modes automatically.

#### Match using your phone

1. Use a private network you trust. Connect the phone to the same local network as the PC. Ethernet on the PC is fine if both devices are on the same subnet. Turn off flash and avoid reflections. Leave the laptop open, the displays awake and the lighting unchanged.
2. Choose **Phone camera**. If several addresses are available, select the one on the phone’s network. Click **Create QR code**. Scan the code with the phone and open the page in its browser. No installation or sign-in is needed. Both gray squares stay in view during pairing. Click either frame on your PC to return to the controls. The QR code opens the page and can stay outside the photo.
3. Tap **Take a photo**. Fit **both colored frames fully in one photo**, with a little space around each. The phone finds the gray centers automatically, regardless of which screen is on the left. Check that **1** is centered inside the pink reference frame and **2** inside the turquoise frame on the adjusted screen. If a marker is off, choose **New photo**. Otherwise tap **Send RGB values to the PC** to send the six readings.
4. Review the suggested red, green and blue gains on the PC. If the difference is too small for a useful correction, leave the monitor as it is. Otherwise select **Preview for 45 seconds**. Wait for the countdown before taking another picture.
5. Tap **Take the next photo** and photograph both complete frames again from the same position. Check the markers and tap **Send RGB values to the PC** again. A lower score means the camera sees a closer tint match. This relative score ignores overall intensity. It is neither a percentage of accuracy nor a calibrated ΔE measurement.
6. If there is a clear improvement, compare the screens by eye. Select **Keep changes** before time runs out or **Revert** if the result looks worse. If the second reading shows no clear improvement, LumaPair tries to restore the previous gains immediately. Without a valid confirmation it does so at timeout. If contact is lost, follow the recovery steps above.
7. Select **New comparison** for another pair of photos or **End session** to close the connection.

**Privacy and connection.** The Windows app starts a temporary HTTP endpoint only when you request a QR code. The session lasts up to ten minutes. The browser processes the image locally and sends six RGB numbers with a session key. Your camera app may keep a copy in your photo library. Keep the QR code private. Local HTTP is unencrypted. Do not use public Wi-Fi or an untrusted network. No cloud upload or internet connection is required.

| Problem | What to do |
| --- | --- |
| The page won't open | Confirm the same subnet, check guest network isolation and choose the correct PC address. Windows Firewall may ask for access. Only consider allowing the app on a trusted private network. Leave the firewall on. You can still use manual controls. |
| The session expired or the page was reloaded | End the old session, create a new QR code and scan again. |
| The browser offers the photo library | Take a photo with the system camera and choose it from the library. A fresh JPEG is a useful fallback. |
| A frame is missing or the phone finds extra frames | Include one complete pink frame and one complete turquoise frame. Move closer if the frames look small. Avoid reflections or objects covering either frame. |
| A marker is off center or the sample is rejected | Retake the photo without flash, glare or shadows. Match the brightness of both screens and try a different distance to reduce moiré. |
| The phone could not measure both screens | When a frame is hard to detect, the phone automatically analyzes the same photo again. Check the message above the photo. Tap **Choose a photo** to try a saved image. The phone sends nothing until both markers appear and you confirm. |
| The second photo was too late | Wait for the previous RGB values to return. Start a new comparison. |

#### Eyedropper and ICC profiles

**Eyedropper** reads one digital pixel after a four-second delay. Choose **Pick reference**, move the pointer onto the reference screen and hold it still. Repeat with **Pick target** on the adjusted screen. Compare the RGB triplets, HEX values and swatches. Identical values can look different on two panels. The eyedropper does not change the display or save a screenshot.

**ICC profiles** reads the profiles assigned by Windows and displays the information available for both screens. A compatible RGB matrix profile with reliable chromatic adaptation data can provide a white point estimate. When both estimates are available, **Use ICC estimate** prepares a draft for the normal 20-second preview. A generic or stale profile may describe the display poorly. LumaPair never installs or edits a profile. If a white point cannot be inferred, use the phone or manual controls.

### Tell identical monitors apart

Under **Screens**, click the display name or the pencil beside it. In [**Screen name**](images/en/rename.png), enter up to 32 characters, such as “Left” or “By the window”, and click **Save**. To restore the original name, clear the field and save again. The name appears only in LumaPair. The device ID and Windows settings stay the same.

### Manual control

Use **−** and **+** next to the slider to adjust brightness by one step. The four buttons below the slider show the current presets. Click one to apply it immediately. When the manual level matches exactly one preset, a border highlights it on both tabs.

On Events and Settings, click a rule’s icon or label to toggle it. **Select screens** on Events takes you directly to the list of monitors.

Choose **Manual slider** or move the slider in LumaPair. You can now select the built-in screen as a receiver if Windows allows brightness control. On a desktop without a built-in screen, the first launch starts in manual mode at the brightness of the first available monitor.

Pressing **+** or **−** in the app window or scrolling the mouse wheel over the slider also switches to manual control. Set the increment under **Presets → Step size**. The default is 5 percentage points.

After a manual adjustment or a quick preset, select [**Restore source**](images/en/return.png) beside the source list or in the tray menu. This option appears when the previous source is available. LumaPair follows its **current brightness**. For example, if the laptop changed from 60% to 35% while you were in manual mode, sync now uses 35%. The command does not restore the earlier level.

### Set an offset

Two panels at the same percentage can look different. With default calibration and no limits, a **+5** offset maps a 40% source to 45%. If it looks too bright, try **−5**. The **Screens** tab lets you set each receiver's offset from −50 to +50 percentage points.

### Calibrate a display

Open [**Brightness calibration**](images/en/calibration.png) for a display on the map. Set the output for source levels of **0, 25, 50, 75 and 100%**. Each value must equal or exceed the previous one. LumaPair interpolates the levels between points.

Use **Preview** to try a level without changing the display. **Save** applies the curve when the screen receives brightness. To restore a straight line, select **Reset to defaults** and **Save**.

### Set a brightness range

In **Screens → Screen map**, select a display and click **Brightness range**. Set **Minimum** and **Maximum**, then click **Save**. The minimum can equal the maximum. To remove the range, save **0%** and **100%**.

For shared brightness, LumaPair applies the calibration curve, adds the offset, then keeps the result within the screen’s range. Individual and group levels skip the curve and offset. The lowest active battery, scheduled, idle or timer limit applies last and can take brightness **below the minimum**.

For example, a curve maps 50% to 38%. An offset of +5 gives 43%. A minimum of 45% raises it to 45%, then a 40% timer limit brings it down to 40%. A monitor may round to its nearest supported step.

## Automation

Open **Presets** and click **Automation** beside **Quick presets**. Click it again to return to the timer, idle and step settings.

### Workspaces

Use a workspace to switch between a desk with a dock and a laptop on its own. LumaPair matches the exact set of display IDs, including screens you leave out of sync. Their positions and display names can change.

1. Connect the screens for this desk. Press **F5** and check **Screens**.
2. Open **Presets → Automation → Workspaces**, select **+ New** and enter a name. Choose **Brightness source**, set the level if using **Manual slider** and check the screens to sync.
3. Check **Apply automatically** to use this setup whenever the same displays are detected. Only one workspace can be automatic for a given set. Click **Save** to store the settings or **Save and apply** to select them now.

To return to your previous source, shared level and sync choices, open **Workspaces → Use original settings** while the workspace is active. A manual choice lasts until the display set changes or the app restarts. When the setup changes, LumaPair restores your original settings and looks for another automatic match. Calibration, power rules and Windows display layout stay unchanged.

### Saved groups

Open **Presets → Automation → Saved groups → + New**. Enter a name, select the synced screens and set **Individual brightness**. For example, group two side monitors at 35%. **Save** keeps the group for later. **Save and apply** switches to manual control and sets the members’ levels immediately. All members must be connected and available for sync.

To reuse the group on the map, select a member and open **Group**. Choose the saved name below the screen list. Moving the slider with the exact group selected updates its saved level. A shared adjustment clears the individual levels while keeping the saved group.

You can store 16 workspaces and 16 groups, each with a unique name of up to 32 characters within its list. Select an entry to edit it, or choose **Delete → Confirm deletion**.

### Automatic brightness

**Presets → Automation → Automatic brightness** is on by default. It needs an app profile or an enabled weekly interval. LumaPair uses the foreground app’s profile first, then the current interval. When neither applies, your selected source or manual levels take over. The heading above the shared slider shows which rule is active.

Rules change only synced receivers. A display serving as the brightness source keeps its own level. To include **every screen**, first choose **Screens → Brightness source → Manual slider**, turn on **Sync** for each screen, then enable **Automatic brightness**.

Moving a brightness slider, applying a preset or group, or changing the source turns off configured app and weekly rules until you enable them again. The rules stay saved. Use **Presets → Automation → Automatic brightness** or right-click the tray icon and choose **Resume automatic brightness**. **Restore source** returns to a display’s current brightness. It leaves automation off.

### App profiles

1. Open **Presets → Automation → App profiles**. Click **Choose EXE** or enter a file name such as `notepad.exe` under **Application file name**.
2. Select a percentage and click **Save**. Bring that app to the foreground to try the rule. Different installations with the same EXE name use the same profile.
3. To change the level, select the saved app, change its percentage and click **Save**. To remove it, select it and click **Delete**. You can save up to 40 apps.

### Weekly schedule

1. Open **Presets → Automation → Weekly schedule → Add interval**. Select one or more days. Set **Start time** and **End time** in local time.
2. Choose **Start brightness** and **End brightness**. Click **Save**. A change from 30% at 07:00 to 70% at 09:00 requests 50% at 08:00. Choose equal percentages for a constant level.
3. For an overnight interval, select the day it **starts**. Sunday 23:00 to 01:00 runs into Monday. At 01:00 the next rule or your usual source takes over.

Start and end times must differ. Intervals can meet at a boundary but cannot overlap, even when switched off. Use the switch beside an interval to suspend it, **Edit** to change it or **Delete → Yes** to free the slot. You can save up to 64 intervals. **Events → On a schedule** sets a separate daily upper limit.

### Smooth transitions

In **Presets → Automation → Smooth transitions**, choose a duration from 0.5 to 10 seconds or **Disabled** (default). Try two seconds when switching presets or apps. Weekly intervals already change brightness gradually. If a new limit or range puts a display outside its allowed levels, LumaPair corrects it immediately. Slow monitors may skip intermediate steps.

### Presentation and cinema

Under **Presets → Automation → Presentation and cinema**, choose 15, 30 or 60 minutes, 2 hours or 4 hours and click **Turn on**. Click **Turn off** to finish early. For a one-hour session, right-click the tray icon and select **Presentation and cinema · 1 hour**. The same menu item ends an active session.

This temporarily skips LumaPair’s idle dimming and idle power-off actions. Lid and lock rules, other limits and Windows sleep settings still apply. The exception ends when time runs out or LumaPair exits.

## Presets and timing

Under [**Presets → Quick presets**](images/en/modes.png), select a brightness level below a button to save it for that preset. To apply it, click the button, use the keyboard shortcut in the LumaPair window or choose **Quick presets** in the tray menu. This switches to manual control and keeps your offsets and limits in effect.

| Preset | Default brightness | Shortcut |
|---|---|---|
| Night | 10% | Alt+1 |
| Reading | 35% | Alt+2 |
| Work | 65% | Alt+3 |
| Day | 90% | Alt+4 |

**Brightness timer** sets a temporary cap. In **Presets**, choose a limit and duration, such as 25% for 15 minutes, and click **Start**. The settings lock during the countdown. To change them, click **Cancel** and restart the timer. Time continues to run while LumaPair is paused. You can still cancel the timer during a pause.

**Presets → When idle** limits brightness after a chosen number of minutes without input. Moving the mouse or pressing a key lifts the limit. The similarly named option under **Events** turns selected external monitors off. You can use both, for example to dim after 3 minutes and turn external monitors off after 10.

Under **Events → Brightness limits**, enable **On battery power** or **On a schedule**. The daily limit uses local time. A range from 22:00 to 07:00 crosses midnight. Equal start and end times disable this limit. When a limit ends, LumaPair recalculates brightness using the current rule or source and any remaining limits.

## Turning monitors off and back on

On **Screens**, the **Off** switch controls power independently of **Sync**. While [**Events**](images/en/events.png) → **When the lid closes** is enabled, LumaPair selects each new external monitor for **Off** the first time it detects it. Clear **Off** to exclude a monitor from all power rules. LumaPair remembers your choice when you reconnect that monitor or restart the app.

### Choose events per monitor

Click the gear beside **Off** to open [**Power-off rules**](images/en/power.png). Select at least one event for this monitor and click **Save**. Only events also enabled under **Events** can trigger it. Each display wakes when its own last rule ends. For example, one monitor can wake when Windows unlocks while a second stays off until you open the lid.

Choose **Use global setting** (default), **Standby** (`D6=4`) or **Full power-off** (`D6=5`). Clearing **Off** preserves these preferences. If the screen wakes by itself, try full power-off for that monitor only. **Some monitors require their power button to wake.**

### Check the lid rule

1. Plug in the laptop. Check the Windows lid action for AC power. If it puts the laptop to sleep, Windows may suspend LumaPair before it can send a monitor command. The app leaves your power plan unchanged.
2. Resume LumaPair and enable **Events → When the lid closes**. For the first test, select **Off** only for a monitor whose power button you can reach. In that monitor’s rules, select **When the lid closes** and **Standby**.
3. Close the lid for about 15 seconds. Check that the selected display stays dark as Windows rearranges the desktop. Open the lid and wake Windows if needed. Check that the picture returns when the remaining power-off rules end.
4. Repeat with the other external displays selected. If only one monitor fails, check that display’s DDC/CI support and cable.

LumaPair retries a missed power reading and rechecks the display shortly after sending the standby command. It also checks again after a connection change. A second standby command requires a fresh reply that the monitor is on. After Windows resumes, LumaPair requests the current lid state again.

### How the rules interact

| Rule under Events | When the monitor turns off | When the picture returns |
|---|---|---|
| When the lid closes (on by default) | You close the lid on AC or battery power | When you open the lid, provided no other rule is keeping the monitor off |
| When Windows locks (off by default) | Session locked | When you unlock Windows |
| When idle (off by default) | The selected time passes without input | When you move the mouse or press a key |

Brightness sync pauses while a power-off rule is active, the lid is closed, the session is locked or Windows has turned off the display. The app remembers monitors awaiting power restoration and retries unfinished restores at the next launch.

If a monitor stops responding during a power-off command, LumaPair keeps it on the list of displays to wake. The app will try to turn it on once the rule ends. If you unplug the charger while the lid is closed, a monitor turned off by the lid rule stays off until you open the lid.

You can adjust power options under **Settings → Power management**.

- **Turn off monitors on battery too** is on by default. Turn it off to apply the lid rule only when the laptop is plugged in.
- **Stay awake with the lid closed when plugged in** is off by default. Enabling it prevents idle sleep when the lid rule is active. To use it, set the plugged-in lid action in Windows power options to **Do nothing**. LumaPair leaves your power plan unchanged. Windows sleep takes priority.
- **Fully power off monitors** sets the default method for displays using the global setting. It is off by default. If a display reports waking by itself, LumaPair retries standby at most once per blackout and [shows a link in the status bar](images/en/standby.png). Polling stops after the monitor acknowledges full power-off.

## Pause display control

- **For a timed pause**, select **Set pause duration** at the bottom of the window or in the tray menu. Choose 5, 15 or 30 minutes, 1 hour or 2 hours. The status bar shows when control will resume in local time. To resume early, select **Resume** in the window or **Resume now** in the tray.
- **For an indefinite pause**, turn off the top-right switch or choose **Pause** in the tray. Turn the switch back on or click **Resume** to restart control.

A pause stops sync and rules. You can edit settings while paused, but you cannot move the slider, apply a preset or start a timer. LumaPair remembers when the pause ends. If you restart the app before then, the original deadline still applies. If it has passed, control resumes on launch. A pause without a deadline lasts until you resume manually.

## Window, tray and shortcuts

Click the icon near the clock to open the [compact panel](images/en/tray.png). Double-click the icon or select **Open LumaPair** for the full window. Right-click for pause, presets, refresh and quit commands. Press **Esc** or click outside to dismiss the panel.

The panel shows a shared slider, four presets, and a slider for each display selected for sync. An individual slider switches to manual mode and sets that display directly, without applying its curve or offset. Brightness limits still apply. The percentage next to the display shows its reported level.

- A shared adjustment, a preset or a source change clears individual levels. **Restore source** resumes following the previous source if it is available.
- Individual levels last for this session. Restarting LumaPair restores the source used before the first individual adjustment. Changing the calibration or offset, or turning **Sync** off, clears the individual level for that display.

### Tray controls

Open **Settings → Tray controls** to change these options independently.

| Option | Default | Behavior |
|---|---|---|
| Compact controls | On | Turn off to open the full window with one click. |
| Scroll over the tray icon | On | Turn the mouse wheel without modifier keys to change shared brightness. Set the step under **Presets → Step size**. |
| Alt + wheel | Off | Hold **Alt** alone and scroll over a synced display to adjust its individual level. The display must be available and uniquely identifiable. This gesture takes priority over scrolling in the active app. |
| Brightness indicator | On | Shows the requested level briefly after a wheel gesture or global shortcut when the panel is closed. Limits, offsets and hardware steps may change the actual brightness. |

If the wheel controls are unavailable, use the panel sliders. If Windows duplicates screens, choose **Extend** and press **F5**. To keep control active when you close the main window, enable **Settings → Close to the system tray**. **Quit** stops monitor commands until the next launch.

### In the main window

Open [**Help**](images/en/help.png) with **F1** or go to **Settings → About** for the author’s name, **Anton Tsukanov (Mentagra)**, and email, [anton.tsu@gmail.com](mailto:anton.tsu@gmail.com). **About** also shows the version.

| Shortcut in the LumaPair window | Action |
|---|---|
| Ctrl+1, Ctrl+2, Ctrl+3, Ctrl+4 | Screens, Presets, Events, Settings |
| Alt+1, Alt+2, Alt+3, Alt+4 | Night, Reading, Work, Day |
| + or − | Change brightness by the selected step |
| F1 | Open help |
| F5 | Detect displays again and read their brightness |

### Global shortcuts

To change brightness from another app, turn on **Presets → Global shortcuts**. This option is off by default. The shortcuts work even when LumaPair is minimized. They switch to manual control and keep offsets and limits in effect. The table shows the defaults.

| Shortcut | Action |
|---|---|
| Ctrl+Alt+PgUp | Increase brightness by one step |
| Ctrl+Alt+PgDn | Decrease brightness by one step |
| Ctrl+Alt+1, Ctrl+Alt+2, Ctrl+Alt+3, Ctrl+Alt+4 | Night, Reading, Work, Day. Use the number row above the letter keys |

Choose [**Customize**](images/en/shortcuts.png) next to **Global shortcuts**. Select a field, then press **Ctrl+Alt**, **Ctrl+Shift** or **Alt+Shift** with a letter, digit, **F1–F11**, **+**, **−**, an arrow, **Home**, **End**, **PgUp** or **PgDn**. Assign a unique combination to each of the six commands and click **Save**. **Reset to defaults** fills the fields with the original bindings. Click **Save** to apply them. If **Ctrl+Alt** conflicts with **AltGr** on your keyboard, choose another modifier pair.

LumaPair releases the shortcuts during editing, while paused and whenever display control is unavailable. If a shortcut is already taken when you save an active set, the editor keeps your previous settings. When shortcuts are inactive, Windows checks availability at activation. A conflict then disables all six. Change the conflicting binding and enable global shortcuts again.

## Profiles and updates

- **Settings → Export profile** saves display names and identifiers, calibration, brightness ranges, presets, shortcuts and rules to JSON. It also includes app EXE names, schedules, workspaces and saved groups. Keep this file private.
- **Import profile** accepts a LumaPair JSON file up to 256 KB. Review the summary before choosing **Replace profile**. Brightness and rules apply immediately when control is active. Startup, pause and timer settings and the current presentation deadline stay unchanged. Recheck the display assignments on a different PC.
- **Check for updates** sends a single request to GitHub to check the latest public version. It sends no profile or display data. If a newer version is available, you can choose to open its release page. Download and install the update manually.

Connect a display before importing. The preview lists the connected displays selected for sync and power-off. A profile from a different computer leaves unmatched local displays unselected. If the display list changes during confirmation, open the file again to review the new list.

## Troubleshooting

Open [**Screens → Diagnostics**](images/en/diagnostics.png), choose a display and click **Run check**. Keep the session unlocked, the lid open and the displays awake. The check reads built-in brightness through Windows. For external monitors it queries brightness, contrast, volume, input and power over DDC/CI. It makes no changes. A response only confirms a reading. **No response** can mean an unsupported feature or a connection issue.

| Symptom | What to check |
|---|---|
| Missing monitor or no brightness reading | Enable DDC/CI on the monitor. Connect it directly using HDMI or DisplayPort. Some docks, adapters and KVM switches block the commands. Check brightness in the monitor's menu, HDR and automatic contrast. Press F5. |
| Built-in screen unavailable | Open the lid and check brightness control in Windows. LumaPair uses the built-in display driver's WMI interface. If the driver cannot report a brightness level, choose manual control for your external monitors. |
| Duplicated or mixed-up displays | LumaPair skips changes when it cannot identify a unique target. Select **Extend** in Windows and press F5. After changing ports, check the source, offsets and both switches again. |
| Slider unavailable or readings differ | Resume the app and check **Sync**, offsets and limits. If the selected source is disconnected, choose an available display or manual control. |
| An app profile or interval seems inactive | Check **Automatic brightness** and the heading above the slider. A foreground app can override the interval. Check the local start day and the receiver’s **Sync** switch. A source display keeps its own brightness. |
| A workspace does not load | Press **F5**. Check the exact set of displays and **Apply automatically**. A different port or dock can change a display ID. Recreate the workspace for the new setup if needed. |
| A monitor ignored the new brightness | Check the message in its row. Move the slider or press F5 to retry immediately. When you turn **Sync** back on, LumaPair reads the display's current level again, even if you used the monitor's buttons to change it. |
| **Restore source** is missing | Check that manual mode is active and the previous source is connected and reporting brightness. Press F5 or choose a source from the list. |
| I want to work with the lid closed | Clear **When the lid closes** for that monitor or turn off **Off** to exclude it from every power rule. Also check what Windows does when you close the lid. |
| Brightness works but power control fails | A monitor may support brightness without VCP D6 power control. Check **Off**, the monitor’s individual events and the corresponding global rule. If the screen stays dark, use its power button, disable full power-off and press F5. |
| Service unavailable. The app applies the rules. | Leave LumaPair in the tray. Check the **LumaPair** service in Windows Services. The app reconnects automatically and sends your current settings. |
| Waiting for MonitorOff | LumaPair suspends control while the old MonitorOff service runs. To switch to LumaPair, stop **MonitorLidControl** in Windows Services and disable its automatic startup. |
| Waiting for a local session | Return to the physical computer and sign in to Windows. Display control pauses outside the local console session. |

## Privacy and removal

[Color Match](#color-match) stores the original and saved RGB values and pending recovery values under `HKCU\Software\LumaPair\RGB`, outside the exported profile. The optional phone session uses a local HTTP connection. The phone processes photos. The desktop receives numerical samples and keeps them in memory for the comparison. End the session before leaving the PC.

Each user’s profile is stored in `HKCU\Software\LumaPair`. It includes language, theme, tray preferences, display names, source, calibration, offsets, rules, timer and pause deadlines, shortcuts and pending monitor restores. LumaPair identifies a display using a fingerprint of its device path. The optional service keeps the settings it receives in memory while the tray agent is connected. The agent handles app profiles, workspaces and the weekly schedule itself.

The registry and exported JSON also contain the EXE names you choose, weekly intervals, workspace and group names, display assignments and brightness ranges. With app rules enabled and profiles configured, LumaPair checks the foreground process name locally. It saves no executable paths, window titles or app usage history. Manual contrast, volume and input commands stay out of both the registry profile and JSON.

Display control works offline. LumaPair sends no telemetry. The optional GitHub update check needs internet access. LumaPair registers the six global shortcuts with Windows when enabled and available. It does not record typed text. For idle rules, Windows provides the time of the last input.

Wheel control uses a Windows mouse hook to handle vertical wheel events. With **Alt + wheel** off, the listener runs only while the pointer is over the tray icon and tray scrolling is available. Enabling **Alt + wheel** also keeps it active while eligible displays are available. LumaPair checks modifier keys and pointer location to identify the target. It saves no pointer history. Turn both wheel options off to disable this listener.

1. Make sure all monitors are on. **Without the service**, turn off **Settings → Start with Windows** in each account where you enabled it. This clears the personal `LumaPair` entry in the Windows `Run` key under `HKCU`.
2. Choose **Quit** in the tray. Open **Windows Settings → Apps** and uninstall LumaPair. If installed, the **LumaPair** service and its shared `LumaPairAgent` entry in the Windows `Run` key under `HKLM` are removed. For a standalone EXE, delete the file after quitting.

**Your profile stays on the computer** so you can reuse it after reinstalling.

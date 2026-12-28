# Battery Percentage Icon

1. See your battery percentage and charging status in the Windows system tray.
2. Get Windows notification when your battery is critical, low, high, and full, or at [battery levels](#battery-levels) that you add yourself.
3. See everything about your battery on one clear [details page](#battery-details): remaining time, charge rate, health, capacity,
   charge cycles, temperature, voltage and more.
4. Show the percentage in a [floating window](#floating-window) that stays on top of other windows.
5. Switch the Windows [power mode](#power-mode) from the menu of the tray icon.
6. Get a [notification](#charger-and-sleep-notifications) when your charger is too weak or disconnected, or when the battery drains during sleep.
7. Send [feedback](#feedback) to the developer from the app.

**Note**: the native battery percentage icon is also available in Windows 11 Build 26200.7019 or Build 26100.7019. See
more details
on [Windows Latest](https://www.windowslatest.com/2025/11/09/windows-11-gets-a-colourful-taskbar-battery-with-percentage-that-actually-helps-now-rolling-out/).

## Getting the app

This app requires Windows 11.

1. Install it from [Microsoft Store](https://apps.microsoft.com/detail/9PCKT2B7DZMW) or search the store for "Battery
   Percentage Icon" if you prefer an effortless always up-to-date app experience.
2. Manually download it from the [Releases](https://github.com/soleon/Percentage/releases) page if you prefer a portable
   single exe file.
    * Choose `Percentage.App.x64.exe` for Intel and AMD PCs, or `Percentage.App.arm64.exe` for Windows on Arm PCs.
    * It needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for the same processor
      type (x64 or Arm64).
    * To start it when you sign in to Windows, turn on "Auto start" on the "Settings" page.
    * It tells you about [new versions](#updates-of-the-portable-version), and can install them by itself.
    * To move or rename the exe, exit the app first (right-click the tray icon or the floating window, then
      "Exit").

GitHub releases are often a few hours or days prior to the Microsoft Store release because store apps must go through
Microsoft certification process.

## Battery details

Click the tray icon to see everything that Windows and your battery report, on one page:

- **At a glance**: the charge, whether the battery is charging, the remaining time, and the time of day when the battery will be
  empty or full.
- **Power**: the charge rate, whether the PC is plugged in, whether the power supply is strong enough and energy saver is on, and how
  much the battery lost in the last sleep without the charger.
- **Capacity and health**: the battery health now and about half a year ago, how long a full battery lasts at the current use, and
  the remaining, full charge and design capacity. The app saves the health once a week, so the earlier value appears after four weeks.
- **About this battery**: the battery type, manufacturer, model, serial number, manufacture date, charge cycles, voltage,
  temperature and more. A PC with two batteries shows each one.

Open and close the groups as you like. "Copy" copies all details as text. Not every battery reports every detail: Windows gets them
from the battery, and the app shows "Unknown" for the ones that yours does not report.

| Power, capacity and health | About this battery |
| --- | --- |
| ![Details page with the charge, the remaining time, the charge rate, the last sleep, the battery health now and earlier, and the capacities](docs/images/details.png) | ![Details page with the type, manufacturer, model, charge cycles, voltage and temperature of the battery](docs/images/details-battery.png) |

## Battery levels

On the "Battery levels" page you can change or delete the levels critical, low, high and full, and add your own:

- Each level has a name and a condition: when the battery drops to a percentage, when it charges to a percentage, or when the
  remaining time drops to a value such as 1 hour.
- Each level can show a notification, once each time the battery reaches it. As an alarm, the notification rings and stays on the screen until you close it, or until you plug in or unplug the charger.
- Each notification can play your own sound, from a WAV file on your PC.
- Each level can make the tray icon and the floating window blink while it applies, for example when the battery is critical.
- Each level can switch the Windows [power mode](#power-mode) while it applies, for example to best power efficiency when the battery
  is low. After that, the app switches back.
- The tray icon uses the font, colour and background of the global look, or of the level if it has its own. The global look can change while the battery is charging.
- On the "Settings" page you can add a % sign to the number in the tray icon, and show 100 instead of a battery symbol when the battery is full.
- Point at the tray icon to see the remaining time, the charge rate and the battery health.
- A click on the tray icon opens the battery details, and another click closes them. If you prefer the battery settings of Windows, turn on "Open Windows battery settings on click" on the "Settings" page.
- "Reset levels" brings back the four original levels and the original look.

| Your levels | Edit a level |
| --- | --- |
| ![Battery levels page with the four original levels and an added one](docs/images/battery-levels.png) | ![Name, remaining time, alarm, sound, blinking icon, power mode and look of an added battery level](docs/images/battery-level-editor.png) |

## Floating window

Windows keeps tray icons small. For a bigger number, choose "Floating window" or "Both" under "Show battery percentage in"
on the "Settings" page:

- It stays on top of other windows, except full-screen apps.
- Drag it anywhere, also onto the taskbar. Drag an edge or corner, or turn the mouse wheel over it, to resize it.
- Right-click it to move it to a corner of the screen ("Move to") or to choose one of four sizes ("Size").
- It uses the font, colour and background of the tray icon, and follows your battery levels.
- Click it to open the battery details and click again to close them, or double-click if "Double click activation" is on.
- On the "Settings" page you can add the remaining time next to the number, for example 2:35.
- Choose a keyboard shortcut on the "Settings" page to show or hide the window, for example Ctrl+Alt+B.

<img src="docs/images/floating-window.png" width="500" alt="Floating window showing 72% and 4:10 remaining, with the battery details below it">

<img src="docs/images/floating-window-menu.png" width="470" alt="Menu of the floating window with the four sizes: small, medium, large and extra large">

## Power mode

Right-click the tray icon or the floating window and point at "Power mode" to switch between best power efficiency, balanced and
best performance:

- A [battery level](#battery-levels) can also switch it for you.
- Windows keeps one power mode for when your PC is plugged in and one for when it runs on battery. The menu changes the one that
  applies now.
- "Power mode" is grey while energy saver is on. It is hidden when Windows does not let apps change the power mode, for example on
  older versions of Windows 11, or when the power plan does not use it, for example "High performance".

<img src="docs/images/power-mode.png" width="470" alt="Menu of the floating window with the three power modes; Balanced has a check mark">

## Charger and sleep notifications

Turn these on under "Charger and sleep notifications" on the "Settings" page:

- **Weak charger**: when the charger is too weak, or when the battery drains although the charger is connected.
- **Charger disconnected**: for example by a loose cable.
- **Battery use during sleep**: when the battery has lost 5% or more while the PC was asleep without the charger.

## Take your settings to another PC

"Export" on the "Settings" page saves your settings and battery levels to a file. "Import" reads them on another PC.
Sound files are not included: copy them to the same folder there, or choose them again.

## Updates of the portable version

The portable version asks GitHub for the latest version after it starts and once a day. Choose what happens under "Updates" on the
"Settings" page:

- **Notify me about new versions** (default)
- **Download new versions and ask me to restart**
- **Install new versions and restart automatically**
- **Do not check for new versions**

The app checks each download before it uses it, and keeps the old version if the new one does not start. Smart App Control in Windows
can block a new version, because the exe file is not signed. The Microsoft Store installs new versions of the Store app, so that one
does not have this setting. The [privacy policy](https://soleon.github.io/Percentage/privacy-policy.htm) describes what GitHub sees.

<img src="docs/images/updates.png" width="500" alt="Settings page with the group Updates open">

## Feedback

On the "About" page you can write feedback and send it to the developer. You can include the app version, the Windows and
.NET versions, the processor type and the app language. The page shows these details before you send them. The app does
not add your name or contact details, so you will not get a reply. See the
[privacy policy](https://soleon.github.io/Percentage/privacy-policy.htm) for the details.

<img src="docs/images/feedback.png" width="500" alt="About page with a feedback text and the app and Windows details that go with it">

## Screenshots

### Tray icon

<img src="docs/images/tray-icon.png" width="500" alt="Tray icon showing 72 with the battery status above it">

### Notification

<img src="docs/images/notification.png" width="470" alt="Notification for the battery level High at 80%">

### Settings

<img src="docs/images/settings.png" width="500" alt="Settings page with the groups General, Updates, Tray icon and floating window, Clicks and tray menu, and Charger and sleep notifications">

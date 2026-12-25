# Battery Percentage Icon

1. See your battery percentage and charging status in the Windows system tray.
2. Get Windows notification when your battery is critical, low, high, and full, or at [battery levels](#battery-levels) that you add yourself.
3. See more battery details such as charge rate, designed capacity and battery health in the main app window.
4. Send an [error report](#error-reports) to the developer from the app when something goes wrong. Nothing is sent without your permission.
5. Send feedback to the developer from the "About" page.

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
    * Note that to use the in-app auto start setting, you need to run the app as a Microsoft Store app.
    * Otherwise, you need to manually create a shortcut of the app in your start menu startup folder located at:
      `C:\Users\<user name>\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup`.

GitHub releases are often a few hours or days prior to the Microsoft Store release because store apps must go through
Microsoft certification process.

## Battery levels

On the "Battery levels" page you can change or delete the levels critical, low, high and full, and add your own:

- Each level has a name, a percentage and a direction: when the battery drops to it, or when it charges to it.
- Each level can show a notification, once each time the battery reaches it.
- The tray icon uses the font, colour and background of the global look, or of the level if it has its own. The global look can change while the battery is charging.
- "Reset levels" brings back the four original levels and the original look.

| Your levels | Edit a level |
| --- | --- |
| ![Battery levels page with four original levels and an added one](docs/images/battery-levels.png) | ![Name, percentage and look of an added battery level](docs/images/battery-level-editor.png) |

## Error reports

When the app runs into an error, it asks if you want to send a report to the developer. Reports that you do not send stay
on your PC, and the app reminds you of them after it starts and then once a day. You can read, send or delete them on the
"Error report" page. You can also turn on "Send error reports automatically" in the settings, which is off by default and
also sends the saved reports. A report contains the error, the app language, and the app, .NET and Windows versions. The
name of your user folder is removed. See the
[privacy policy](https://soleon.github.io/Percentage/privacy-policy.htm) for the details.

<img src="docs/images/error-report-reminder.png" width="470" alt="Reminder about one unsent error report, with the buttons Send report and Always send">

<img src="docs/images/error-report.png" width="500" alt="Error report page showing everything that an example report contains">

## Screenshots

### Tray icon

<img src="docs/images/tray-icon.png" width="300" alt="Tray icon showing 80 with the battery status above it">

### Notification

<img src="docs/images/notification.png" width="470" alt="Notification for the battery level High at 80%">

### Battery details and settings

| Details | Settings |
| --- | --- |
| ![Battery details page](docs/images/details.png) | ![Settings page](docs/images/settings.png) |

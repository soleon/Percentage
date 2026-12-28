using System.Windows;
using Percentage.App.Pages;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Extensions;

/// <summary>
///     <see cref="Application" /> extension members for finding the app's two top-level windows
///     (<see cref="MainWindow" /> and <see cref="NotifyIconWindow" />). Used by tray-menu clicks
///     and toast activations to surface UI without touching the WPF window list directly.
/// </summary>
internal static class ApplicationExtensions
{
    extension(Application app)
    {
        /// <summary>
        ///     Returns the existing <see cref="MainWindow" /> (activating it) or shows a new one. Single
        ///     entry point used by tray-menu clicks and toast activations.
        /// </summary>
        internal MainWindow ActivateMainWindow()
        {
            var window = app.FindMainWindow();
            if (window is not null)
            {
                if (window.WindowState == WindowState.Minimized)
                {
                    SystemCommands.RestoreWindow(window);
                }

                window.Activate();
                return window;
            }

            window = new MainWindow();
            window.Show();
            return window;
        }

        /// <summary>Whether a window or a dialog is open that the user opened.</summary>
        internal bool HasOpenWindow => app.Windows.OfType<Window>()
            .Any(window => window.IsVisible && window is not (NotifyIconWindow or FloatingWindow));

        // A window whose constructor threw stays in the list without a handle and cannot be used.
        internal MainWindow? FindMainWindow() => app.Windows.OfType<MainWindow>()
            .FirstOrDefault(w => PresentationSource.FromVisual(w) is not null);

        /// <summary>
        ///     What a click on the tray icon or the floating window does: opens the Windows settings if the user
        ///     chose that, or else opens the battery details, or closes them when they are already in front.
        /// </summary>
        internal void HandleBatteryClick()
        {
            if (Default.ClickOpensPowerSettings)
            {
                ExternalProcessExtensions.OpenPowerSettings();
            }
            else if (app.FindMainWindow() is { IsShowingDetails: true } window)
            {
                window.Close();
            }
            else
            {
                app.ActivateMainWindow().NavigateToPage<DetailsPage>();
            }
        }

        /// <summary>
        ///     Returns the running <see cref="NotifyIconWindow" />. Throws if startup failed to create
        ///     it, since the tray icon is the app's primary surface and absence is unrecoverable.
        /// </summary>
        internal NotifyIconWindow GetNotifyIconWindow()
        {
            return app.Windows.OfType<NotifyIconWindow>().FirstOrDefault() ??
                   throw new InvalidOperationException("NotifyIconWindow not found");
        }
    }
}

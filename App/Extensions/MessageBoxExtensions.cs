using System.Windows;
using System.Windows.Interop;
using Percentage.App.Resources;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace Percentage.App.Extensions;

internal static class MessageBoxExtensions
{
    /// <summary>
    ///     Shows the dialog without using the graphics card. With it, the dialog sometimes stays blank
    ///     (seen in a Parallels virtual machine, in about one of three dialogs).
    /// </summary>
    internal static Task<MessageBoxResult> ShowSoftwareRenderedAsync(this MessageBox messageBox)
    {
        messageBox.SourceInitialized += (_, _) =>
            ((HwndSource)PresentationSource.FromVisual(messageBox)!).CompositionTarget!.RenderMode =
            RenderMode.SoftwareOnly;

        if (messageBox.ReadLocalValue(MessageBox.CloseButtonTextProperty) == DependencyProperty.UnsetValue)
        {
            // The default of WPF-UI is always English.
            messageBox.CloseButtonText = Strings.Details_TrayIconHintClose;
        }

        return messageBox.ShowDialogAsync();
    }
}

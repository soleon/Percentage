namespace Percentage.App.Controls;

/// <summary>Edits the <see cref="Services.BatteryLook" /> in its data context.</summary>
internal sealed partial class BatteryLookEditor
{
    public BatteryLookEditor()
    {
        InitializeComponent();
    }

    /// <summary>Whether this is the global look. Set only in XAML, before the bindings read it.</summary>
    public bool IsGlobal { get; set; }
}

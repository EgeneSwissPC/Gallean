using Avalonia;
using Avalonia.Controls;

namespace Gallean.Client;

internal sealed partial class HotkeyHint : ContentControl
{
    public HotkeyHint()
    {
        PseudoClasses.Set(":no-key", true);
    }

    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Text { get; set; }

    // Gallean Upgrade (v0.21.0 merge Q3): :no-key while Text is empty, so a button whose key currently does something
    // else shows no keycap with Alt (GameView.axaml).
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TextProperty)
        {
            PseudoClasses.Set(":no-key", string.IsNullOrEmpty(Text));
        }
    }
}

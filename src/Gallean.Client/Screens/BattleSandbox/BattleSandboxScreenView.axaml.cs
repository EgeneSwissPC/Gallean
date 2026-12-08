using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Gallean.Client;

internal sealed partial class BattleSandboxScreenView : UserControl
{
    public BattleSandboxScreenView()
    {
        AvaloniaXamlLoader.Load(this);
        // Units are moved and removed by dragging, like on the map editor's army screen.
        DragDropBehavior.Attach(this);
    }
}

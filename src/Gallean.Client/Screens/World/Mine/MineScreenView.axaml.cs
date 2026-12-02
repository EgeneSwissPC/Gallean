using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Gallean.Client;

internal sealed partial class MineScreenView : UserControl
{
    public MineScreenView()
    {
        AvaloniaXamlLoader.Load(this);
    }
}

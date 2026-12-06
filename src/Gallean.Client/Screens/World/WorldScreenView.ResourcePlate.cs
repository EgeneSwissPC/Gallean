using Avalonia;
using Avalonia.Media;

namespace Gallean.Client;

// Gallean Upgrade (docs/cities-overview.md): with the fourth top-left button (Cities), the centred resource plate would
// run into the buttons once it shows three or more resources (Russian labels) or four (English). Slide the plate to the
// right just enough to keep a gap; it stays centred whenever there is room. A render transform, so layout never loops.
// Finances overview (docs/finances-overview.md): with the fifth button there may be no room left before the turn label
// and minimap at the top right (all six resources in Russian at 1366x768); the plate then moves under the buttons.
internal sealed partial class WorldScreenView
{
    private const double ResourcePlateGap = 12;

    private Point resourcePlateShift;

    private void KeepResourcePlateClearOfNav(object? sender, EventArgs e)
    {
        Point? navOrigin = Nav.TranslatePoint(default, this);
        Point? centerOrigin = TopCenter.TranslatePoint(default, this);
        Point? clusterOrigin = SystemCluster.TranslatePoint(default, this);

        if (navOrigin is null || centerOrigin is null || clusterOrigin is null)
        {
            return;
        }

        double navRight = navOrigin.Value.X + Nav.Bounds.Width;
        double plateLeft = centerOrigin.Value.X + ResourcePlate.Bounds.X;
        double plateTop = centerOrigin.Value.Y + ResourcePlate.Bounds.Y;
        double shiftX = Math.Max(0, Math.Ceiling(navRight + ResourcePlateGap - plateLeft));
        double shiftY = 0;

        if (shiftX > 0 && plateLeft + shiftX + ResourcePlate.Bounds.Width + ResourcePlateGap > clusterOrigin.Value.X)
        {
            shiftX = Math.Floor(navOrigin.Value.X - plateLeft);
            shiftY = Math.Ceiling(navOrigin.Value.Y + Nav.Bounds.Height + ResourcePlateGap / 2 - plateTop);
        }

        Point shift = new(shiftX, shiftY);

        if (shift != resourcePlateShift)
        {
            resourcePlateShift = shift;
            ResourcePlate.RenderTransform = shift != default ? new TranslateTransform(shiftX, shiftY) : null;
        }
    }
}

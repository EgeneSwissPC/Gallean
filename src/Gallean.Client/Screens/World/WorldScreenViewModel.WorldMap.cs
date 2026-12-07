using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Common;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade: the full-screen world map overlay (docs/world-map-overlay.md). M opens and closes it, Esc closes
// it, a left click on the map closes it and moves the camera there. It opens at any time, also during other players'
// turns and animations: it only reads the snapshot and moves the camera.
internal sealed partial class WorldScreenViewModel
{
    [ObservableProperty]
    public partial bool IsWorldMapOpen { get; private set; }

    // Phase 2: the land ownership layer (O inside the overlay); stays on across openings.
    [ObservableProperty]
    public partial bool IsOwnershipLayerOn { get; private set; }

    // Phase 2: the hover label and where the pointer is, in the overlay map's coordinates.
    [ObservableProperty]
    public partial string? WorldMapHoverText { get; private set; }

    [ObservableProperty]
    public partial Point WorldMapHoverPoint { get; private set; }

    // Phase 2: the legend's colour for owned markers (the player's own colour).
    public Avalonia.Media.Color WorldMapPlayerColor => WorldMapOwnership.GetRaceColor(WorldState.Players[ViewPlayerId].Race);

    [RelayCommand]
    private void ToggleWorldMap()
    {
        IsWorldMapOpen = !IsWorldMapOpen;
    }

    [RelayCommand]
    private void ToggleOwnershipLayer()
    {
        IsOwnershipLayerOn = !IsOwnershipLayerOn;
    }

    public void CloseWorldMap()
    {
        IsWorldMapOpen = false;
    }

    // A left click on the overlay's map: close it and centre the camera on that tile.
    public void JumpFromWorldMap(WorldPosition position)
    {
        IsWorldMapOpen = false;
        FocusCamera(position, TimeSpan.Zero);
    }

    // W/A/S/D and arrow direction held while the world map is open (set by WorldVisual, read by WorldMapVisual).
    internal Vector WorldMapKeyPan { get; set; }

    internal void SetWorldMapHover(string? text, Point point)
    {
        WorldMapHoverText = text;
        WorldMapHoverPoint = point;
    }

    partial void OnIsWorldMapOpenChanged(bool value)
    {
        WorldMapHoverText = null;

        if (!value)
        {
            worldMapOwnership = null;
        }
    }

    // The hover label for a marker of the overlay (null when the object has gone since the snapshot was drawn).
    internal string? DescribeWorldMapMarker(MinimapState.Marker marker)
    {
        return WorldMapHover.Describe(marker, WorldState, ViewPlayerId, GameModel.Definitions, GameModel.Texts);
    }

    private (WorldMap Map, ImmutableBitmap? Explored, WorldMapOwnership Ownership)? worldMapOwnership;

    // The ownership layer's data for the current state, rebuilt only when the terrain or the explored tiles change.
    internal WorldMapOwnership GetWorldMapOwnership()
    {
        WorldMap map = WorldState.Map;
        ImmutableBitmap? explored = FogEnabled ? WorldState.Players[ViewPlayerId].FogOfWar : null;

        if (worldMapOwnership is { } cached && ReferenceEquals(cached.Map, map) && ReferenceEquals(cached.Explored, explored))
        {
            return cached.Ownership;
        }

        WorldMapOwnership ownership = WorldMapOwnership.Build(WorldState, explored);
        worldMapOwnership = (map, explored, ownership);

        return ownership;
    }

    // Esc closes the map before anything else (cancelling a move, the game menu).
    private bool TryCloseWorldMap()
    {
        if (!IsWorldMapOpen)
        {
            return false;
        }

        IsWorldMapOpen = false;

        return true;
    }
}

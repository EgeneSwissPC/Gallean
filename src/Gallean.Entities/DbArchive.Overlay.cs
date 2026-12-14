namespace Gallean.Entities;

internal sealed partial class DbArchive
{
    // Gallean Upgrade: an optional overlay data folder for the packed game data, in the archive's own layout
    // (Scens/<id>/, Scens/Sinfo.json, Languages/<code>/Scens/..., Campaign/CScen.json, ...). It is read after a mod's
    // folder and before the archive, with a mod's semantics: a file there replaces the archive's whole file, scenario
    // folders are added to the archive's. Our test-map tools (tools/LargeMapGenerator, tools/NeutralSplitter) write
    // their scenarios (S900, S901) there, so they survive rebuilds without repacking the archive.
    // The folder is the GALLEAN_DATA_OVERLAY environment variable when it is set, else CommonOverlay next to the archive
    // (the game's executable folder); no overlay when that folder doesn't exist.
    public const string OverlayDirectoryName = "CommonOverlay";
    public const string OverlayEnvironmentVariable = "GALLEAN_DATA_OVERLAY";

    public static string GetOverlayPath(string archivePath)
    {
        string? configured = Environment.GetEnvironmentVariable(OverlayEnvironmentVariable);

        return string.IsNullOrEmpty(configured)
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? string.Empty, OverlayDirectoryName)
            : Path.GetFullPath(configured);
    }

    private static DbArchive? OpenOverlay(string archivePath)
    {
        string overlayPath = GetOverlayPath(archivePath);

        return System.IO.Directory.Exists(overlayPath) ? new DbArchive(overlayPath, new Folder(overlayPath, dataFolder: true)) : null;
    }
}

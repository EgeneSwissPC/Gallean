using System.Collections.Immutable;
using System.IO.Compression;
using Gallean.Engine;
using Gallean.Engine.Contracts;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Configuration.Tests;

// Gallean Upgrade: planned moves sidecar next to each save (docs/move-orders-save.md).
public sealed class GameSaveStoreMoveOrdersTests
{
    private static readonly ImmutableArray<GameSaveMoveOrder> Orders =
    [
        new("stack-1", 4, 7, AvoidBattles: true, AutoExplore: false, AutoRod: false),
        new("stack-2", null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
        new("stack-3", null, null, AvoidBattles: false, AutoExplore: false, AutoRod: true),
    ];

    private static WorldState CreateState()
    {
        WorldMap map = TestHelpers.SimpleMap(1, 1);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Human, map);
        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .BuildSession();

        return session.World.State;
    }

    private static GameSaveMetadata CreateMetadata(string name, GameSaveType type, int turnNumber, int day = 2)
    {
        return new GameSaveMetadata(name, type, "scenario-1", "Scenario One", turnNumber, new DateTimeOffset(2026, 1, day, 3, 4, 5, TimeSpan.Zero), "0.1.0+2d40300");
    }

    [Test]
    public async Task RoundTripTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveMetadata metadata = CreateMetadata("First", GameSaveType.Manual, 5);
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), metadata, state, Orders);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.EqualTo(Orders));
        Assert.That(await store.TryLoadAsync(new GameSaveId(1)), Is.EqualTo(GameSave.Create(metadata, state)));
        Assert.That(sb.GetTree(), Is.EquivalentTo(["saves/", "saves/save-1.json.gz", "saves/save-1.moves.json"]));
    }

    // The save file itself is identical with and without planned moves.
    [Test]
    public async Task SaveFileUnchangedTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveMetadata metadata = CreateMetadata("First", GameSaveType.Manual, 5);
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), metadata, state);
        await store.SaveAsync(new GameSaveId(2), metadata, state, Orders);

        Assert.That(
            Decompress(sb.GetPath(Path.Combine("saves", "save-2.json.gz"))),
            Is.EqualTo(Decompress(sb.GetPath(Path.Combine("saves", "save-1.json.gz")))));
        Assert.That(Decompress(sb.GetPath(Path.Combine("saves", "save-2.json.gz"))), Does.Not.Contain("stack-1"));
    }

    [Test]
    public async Task NoOrdersNoSidecarTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, []);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.Null);
        Assert.That(sb.GetTree(), Is.EquivalentTo(["saves/", "saves/save-1.json.gz"]));
    }

    // Overwriting a save without planned moves removes the old sidecar.
    [Test]
    public async Task OverwriteWithoutOrdersTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);
        await store.SaveAsync(new GameSaveId(1), CreateMetadata("Second", GameSaveType.Manual, 5), state);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.Null);
        Assert.That(sb.GetTree(), Is.EquivalentTo(["saves/", "saves/save-1.json.gz"]));
    }

    // A build without sidecar support overwrote the save: the hash no longer matches.
    [Test]
    public async Task SaveReplacedTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);
        GameSaveStore other = new(sb.GetPath("other"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);
        await other.SaveAsync(new GameSaveId(1), CreateMetadata("Replacement", GameSaveType.Manual, 5, day: 9), state);
        File.Copy(sb.GetPath(Path.Combine("other", "save-1.json.gz")), sb.GetPath(Path.Combine("saves", "save-1.json.gz")), overwrite: true);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.Null);
    }

    [Test]
    public async Task TurnMismatchTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 6), Is.Null);
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("""{"formatVersion":99,"turnNumber":5,"saveHash":"","orders":[]}""")]
    public async Task UnreadableSidecarTest(string text)
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);
        File.WriteAllText(sb.GetPath(Path.Combine("saves", "save-1.moves.json")), text);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.Null);
    }

    [Test]
    public async Task MissingSaveTest()
    {
        using Sandbox sb = Sandbox.Create();

        GameSaveStore store = new(sb.GetPath("saves"), 10);

        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(1), 5), Is.Null);
    }

    [Test]
    public async Task DeleteTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);
        await store.SaveAsync(new GameSaveId(2), CreateMetadata("Second", GameSaveType.Manual, 6), state, Orders);
        await store.DeleteAsync(new GameSaveId(1));

        Assert.That(sb.GetTree(), Is.EquivalentTo(["saves/", "saves/save-2.json.gz", "saves/save-2.moves.json"]));
    }

    // Autosaves pruned past the limit take their sidecars with them; orphans (save deleted by an older build) go too.
    [Test]
    public async Task PruneTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 2);

        await store.SaveAsync(null, CreateMetadata("Turn 3", GameSaveType.Turn, 3, day: 2), state, Orders);
        await store.SaveAsync(null, CreateMetadata("Turn 4", GameSaveType.Turn, 4, day: 3), state, Orders);
        File.WriteAllText(sb.GetPath(Path.Combine("saves", "save-9.moves.json")), "{}");
        await store.SaveAsync(null, CreateMetadata("Turn 5", GameSaveType.Turn, 5, day: 4), state, Orders);

        Assert.That(
            sb.GetTree(),
            Is.EquivalentTo(["saves/", "saves/save-2.json.gz", "saves/save-2.moves.json", "saves/save-3.json.gz", "saves/save-3.moves.json"]));
        Assert.That(await store.TryLoadMoveOrdersAsync(new GameSaveId(3), 5), Is.EqualTo(Orders));
    }

    // Saves still list normally: the sidecar is not mistaken for a save.
    [Test]
    public async Task EnumerateIgnoresSidecarTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldState state = CreateState();
        GameSaveStore store = new(sb.GetPath("saves"), 10);

        await store.SaveAsync(new GameSaveId(1), CreateMetadata("First", GameSaveType.Manual, 5), state, Orders);

        Assert.That((await store.EnumerateAsync()).Select(entry => entry.Id), Is.EqualTo([new GameSaveId(1)]));
    }

    private static string Decompress(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using GZipStream gzip = new(stream, CompressionMode.Decompress);
        using StreamReader reader = new(gzip);

        return reader.ReadToEnd();
    }
}

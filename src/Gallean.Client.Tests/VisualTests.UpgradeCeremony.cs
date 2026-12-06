using Avalonia.Headless.NUnit;
using Gallean.Common;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/upgrade-ceremony.md): the Upgrade ceremony button in the spellbook popup of a summon spell on a
// real 256x256 custom map, the cursor prompt it starts, and the plain neutral army a ceremony leaves on the player's land.
public sealed partial class VisualTests
{
    private static readonly WorldSpellDefinitionId EmpireSummonSpellId = new("g000ss0008");

    [AvaloniaTest]
    public async Task UpgradeCeremonyTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, WorldScreenViewModel world) = await StartLargeMapAsync(sb, state =>
        {
            WorldPlayer human = state.Players.Values.Single(player => player.Race == WorldRace.Human);
            WorldPlayer learned = human with
            {
                Resources = new WorldResourceSet(5000, 0, 0, 1000, 0, 0),
                Spellbook = human.Spellbook with { Acquired = [.. human.Spellbook.Acquired, EmpireSummonSpellId] }
            };

            return state with { Players = state.Players.SetItem(human.Id, learned) };
        });

        ManagementScreenViewModel screen = ManagementScreenViewModel.CreateForSpellbook(model, gameViewModel);
        gameViewModel.OpenScreen(screen);
        SpellbookTabViewModel spellbook = Assert.IsOfType<SpellbookTabViewModel>(screen.Tabs[0]);
        SpellbookItemViewModel summon = spellbook.Levels.SelectMany(level => level.Spells).Single(item => item.SpellId == EmpireSummonSpellId);
        spellbook.SelectSpellCommand.Execute(summon);
        await SkipFramesAsync(10);

        Assert.That(summon.HasCeremony, Is.True);
        Assert.That(summon.CeremonyStatus!.IsAvailable, Is.True);
        Assert.That(spellbook.HoldCeremonyCommand.CanExecute(null), Is.True);
        await CaptureAsync(window, "1-popup");

        spellbook.HoldCeremonyCommand.Execute(null);
        await SkipFramesAsync(10);
        Assert.That(world.ActionPromptText, Is.EqualTo("Select a place on your own land for the upgrade ceremony."));
        await CaptureAsync(window, "2-cursor");

        WorldPosition place = new(23, 17);
        int manaBefore = model.Snapshot.WorldState.Players[model.Snapshot.ViewPlayerId].Resources.LifeMana;
        IWorldCommand<Empty> command = new WorldCursorAction.CastSpell(EmpireSummonSpellId, IsUpgradeCeremony: true).CreateCommand(place);
        Assert.That((await model.World.DispatchCommandAsync(command)).Error, Is.Null);
        world.CancelSelectedActionCommand.Execute(null);
        await SkipFramesAsync(30);

        WorldState state = model.Snapshot.WorldState;
        WorldStack neutral = state.Stacks.Values.Single(stack => stack.Position == place);
        Assert.That(state.Players[neutral.OwnerId].Race, Is.EqualTo(WorldRace.Neutral));
        // 4 x 200 life mana.
        Assert.That(state.Players[model.Snapshot.ViewPlayerId].Resources.LifeMana, Is.EqualTo(manaBefore - 800));
        await CaptureAsync(window, "3-neutral");
    }
}

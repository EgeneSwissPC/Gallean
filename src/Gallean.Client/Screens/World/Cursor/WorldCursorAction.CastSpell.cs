using Gallean.Common;
using Gallean.Engine;

namespace Gallean.Client;

internal closed partial record WorldCursorAction
{
    // Gallean Upgrade: IsUpgradeCeremony summons the army as a plain neutral on the player's own land.
    public sealed record CastSpell(WorldSpellDefinitionId SpellId, bool IsUpgradeCeremony = false) : WorldCursorAction
    {
        public override WorldStackId? SelectedStackId => null;
        public override string SelectionText => IsUpgradeCeremony
            ? Tr("Select a place on your own land for the upgrade ceremony.")
            : Tr("Select a target for the spell on the map.");

        public override IWorldCommand<Empty> CreateCommand(WorldPosition position)
        {
            return new WorldCastSpellCommand(SpellId, new WorldSpellTarget(position, Radius: 0)) { IsUpgradeCeremony = IsUpgradeCeremony };
        }
    }
}

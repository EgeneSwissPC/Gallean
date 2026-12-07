namespace Gallean.Engine;

public sealed record WorldSpellCastEvent(
    WorldPlayerId? CasterId,
    WorldSpellDefinitionId SpellId,
    WorldSpellTarget? Target,
    WorldResourceSet Cost,
    WorldSpellCastSource Source) : WorldEvent
{
    // Gallean Upgrade: the summon was cast as an upgrade ceremony, so the army is created as a plain neutral.
    public bool IsUpgradeCeremony { get; init; }

    public override TResult Accept<TContext, TResult>(IWorldEventVisitor<TContext, TResult> visitor, TContext context)
    {
        return visitor.Visit(this, context);
    }
}

using Gallean.Engine.Contracts;

namespace Gallean.Assets.Tests;

// Gallean Upgrade: new units can borrow another unit's art (docs/courier-leader.md). The Ram Rider borrowed the Clans
// Engineer's art until his own pack shipped; the mechanism is kept for the other races' Couriers.
public sealed class UnitArtAliasesTests
{
    private static readonly IReadOnlyDictionary<string, string> RiderOnEngineer = new Dictionary<string, string>
    {
        ["g000uu5991"] = "g000uu0045"
    };

    [Test]
    public void RamRiderUsesHisOwnPackTest()
    {
        Assert.That(UnitArtAliases.NewToBorrowed, Does.Not.ContainKey("g000uu5991"));

        Dictionary<string, int> lookup = new() { ["unit-face/g000uu0045"] = 1 };

        UnitArtAliases.Apply(lookup);

        Assert.That(lookup, Has.Count.EqualTo(1), "the Engineer's art is no longer copied to the Ram Rider");
    }

    [Test]
    public void BorrowedArtIsRegisteredUnderTheNewIdTest()
    {
        Dictionary<string, int> lookup = new()
        {
            ["battle-unit/g000uu0045/idle/attacker"] = 1,
            ["battle-unit-shadow/g000uu0045/hit/defender"] = 2,
            ["stack-unit/g000uu0045/move/3"] = 3,
            ["unit-face/g000uu0045"] = 4,
            ["unit-portrait/g000uu0045"] = 5,
            ["unit-event-portrait/g000uu0045"] = 6,
            ["battle-unit-attack/g000uu0045/0"] = 7,
            ["unit-face/g000uu0044"] = 8,
            ["unit-face/g000uu00450"] = 9,
            ["unit-portrait/g000uu5991"] = 10
        };

        UnitArtAliases.Apply(lookup, RiderOnEngineer);

        Assert.That(lookup["battle-unit/g000uu5991/idle/attacker"], Is.EqualTo(1));
        Assert.That(lookup["battle-unit-shadow/g000uu5991/hit/defender"], Is.EqualTo(2));
        Assert.That(lookup["stack-unit/g000uu5991/move/3"], Is.EqualTo(3));
        Assert.That(lookup["unit-face/g000uu5991"], Is.EqualTo(4));
        Assert.That(lookup["unit-portrait/g000uu5991"], Is.EqualTo(10), "a pack's own art wins over the alias");
        Assert.That(lookup["unit-event-portrait/g000uu5991"], Is.EqualTo(6));
        Assert.That(lookup["battle-unit-attack/g000uu5991/0"], Is.EqualTo(7));
        Assert.That(lookup, Has.Count.EqualTo(16));
    }

    [Test]
    public void KeysUseTheUnitIdAsATokenTest()
    {
        UnitDefinitionId rider = new("g000uu5991");

        Assert.That(new AssetSpriteKey.UnitFace(rider) { ModId = null }.CanonicalId, Is.EqualTo("unit-face/g000uu5991"));
        Assert.That(new AssetSpriteKey.UnitPortrait(rider) { ModId = null }.CanonicalId, Is.EqualTo("unit-portrait/g000uu5991"));
        Assert.That(new AssetSpriteKey.UnitEventPortrait(ScenarioEventPortraitId.Unit(rider)) { ModId = null }.CanonicalId, Is.EqualTo("unit-event-portrait/g000uu5991"));
        Assert.That(new AssetAnimationKey.StackUnit(rider, AssetAnimationKey.StackUnitPose.Move, 3) { ModId = null }.CanonicalId, Is.EqualTo("stack-unit/g000uu5991/move/3"));
        Assert.That(new AssetAnimationKey.BattleUnit(rider, AssetAnimationKey.BattleUnitPose.Idle, BattleSide.Attacker) { ModId = null }.CanonicalId, Is.EqualTo("battle-unit/g000uu5991/idle/attacker"));
    }
}

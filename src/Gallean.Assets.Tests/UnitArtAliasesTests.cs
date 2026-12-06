using Gallean.Engine.Contracts;

namespace Gallean.Assets.Tests;

// Gallean Upgrade: the Ram Rider borrows the Clans Engineer's art (docs/courier-leader.md, phase 1).
public sealed class UnitArtAliasesTests
{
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

        UnitArtAliases.Apply(lookup);

        Assert.That(lookup["battle-unit/g000uu5991/idle/attacker"], Is.EqualTo(1));
        Assert.That(lookup["battle-unit-shadow/g000uu5991/hit/defender"], Is.EqualTo(2));
        Assert.That(lookup["stack-unit/g000uu5991/move/3"], Is.EqualTo(3));
        Assert.That(lookup["unit-face/g000uu5991"], Is.EqualTo(4));
        Assert.That(lookup["unit-portrait/g000uu5991"], Is.EqualTo(10), "a pack's own art wins over the alias");
        Assert.That(lookup["unit-event-portrait/g000uu5991"], Is.EqualTo(6));
        Assert.That(lookup["battle-unit-attack/g000uu5991/0"], Is.EqualTo(7));
        Assert.That(lookup, Has.Count.EqualTo(16));
    }

    // Phase 4: each race's Courier borrows that race's Explorer leader's art.
    [TestCase("g000uu5992", "g000uu0020")]
    [TestCase("g000uu5993", "g000uu0071")]
    [TestCase("g000uu5994", "g000uu0097")]
    [TestCase("g000uu5995", "g000uu8011")]
    public void Phase4CouriersBorrowTheirExplorerArtTest(string courier, string explorer)
    {
        Assert.That(UnitArtAliases.NewToBorrowed[courier], Is.EqualTo(explorer));

        Dictionary<string, int> lookup = new()
        {
            [$"unit-face/{explorer}"] = 1,
            [$"stack-unit/{explorer}/move/3"] = 2,
            [$"battle-unit/{explorer}/idle/attacker"] = 3
        };

        UnitArtAliases.Apply(lookup);

        Assert.That(lookup[$"unit-face/{courier}"], Is.EqualTo(1));
        Assert.That(lookup[$"stack-unit/{courier}/move/3"], Is.EqualTo(2));
        Assert.That(lookup[$"battle-unit/{courier}/idle/attacker"], Is.EqualTo(3));
        Assert.That(lookup, Has.Count.EqualTo(6), "only this Courier gets the Explorer's art");
    }

    [Test]
    public void KeysUseTheUnitIdAsATokenTest()
    {
        UnitDefinitionId rider = new("g000uu5991");

        Assert.That(new AssetSpriteKey.UnitFace(rider).CanonicalId, Is.EqualTo("unit-face/g000uu5991"));
        Assert.That(new AssetSpriteKey.UnitPortrait(rider).CanonicalId, Is.EqualTo("unit-portrait/g000uu5991"));
        Assert.That(new AssetSpriteKey.UnitEventPortrait(ScenarioEventPortraitId.Unit(rider)).CanonicalId, Is.EqualTo("unit-event-portrait/g000uu5991"));
        Assert.That(new AssetAnimationKey.StackUnit(rider, AssetAnimationKey.StackUnitPose.Move, 3).CanonicalId, Is.EqualTo("stack-unit/g000uu5991/move/3"));
        Assert.That(new AssetAnimationKey.BattleUnit(rider, AssetAnimationKey.BattleUnitPose.Idle, BattleSide.Attacker).CanonicalId, Is.EqualTo("battle-unit/g000uu5991/idle/attacker"));
    }
}

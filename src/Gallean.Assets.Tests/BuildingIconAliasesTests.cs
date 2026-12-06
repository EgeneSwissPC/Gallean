using Gallean.Engine.Contracts;

namespace Gallean.Assets.Tests;

// Gallean Upgrade: the Ram Pens borrow the Clans Guild's icon (docs/courier-leader.md, phase 1b).
public sealed class BuildingIconAliasesTests
{
    [Test]
    public void BorrowedIconIsRegisteredUnderTheNewIdTest()
    {
        Dictionary<string, int> lookup = new()
        {
            ["building-icon/g000bb0049"] = 1,
            ["capital-building/g000bb0049"] = 2,
            ["building-icon/g000bb0048"] = 3
        };

        BuildingIconAliases.Apply(lookup);

        Assert.That(lookup["building-icon/g000bb5991"], Is.EqualTo(1));
        Assert.That(lookup.ContainsKey("capital-building/g000bb5991"), Is.False, "no capital picture");
        Assert.That(lookup, Has.Count.EqualTo(4));
    }

    // Phase 4: each race's Courier building borrows that race's Guild icon.
    [TestCase("g000bb5992", "g000bb0025")]
    [TestCase("g000bb5993", "g000bb0074")]
    [TestCase("g000bb5994", "g000bb0099")]
    [TestCase("g000bb5995", "g000bb0120")]
    public void Phase4BuildingsBorrowTheirGuildIconTest(string building, string guild)
    {
        Assert.That(BuildingIconAliases.NewToBorrowed[building], Is.EqualTo(guild));

        Dictionary<string, int> lookup = new() { [$"building-icon/{guild}"] = 1 };

        BuildingIconAliases.Apply(lookup);

        Assert.That(lookup[$"building-icon/{building}"], Is.EqualTo(1));
        Assert.That(lookup, Has.Count.EqualTo(2));
    }

    [Test]
    public void PackIconWinsTest()
    {
        Dictionary<string, int> lookup = new()
        {
            ["building-icon/g000bb0049"] = 1,
            ["building-icon/g000bb5991"] = 2
        };

        BuildingIconAliases.Apply(lookup);

        Assert.That(lookup["building-icon/g000bb5991"], Is.EqualTo(2));
    }

    [Test]
    public void KeyUsesTheBuildingIdTest()
    {
        Assert.That(new AssetSpriteKey.BuildingIcon(new WorldPlayerBuildingDefinitionId("g000bb5991")).CanonicalId, Is.EqualTo("building-icon/g000bb5991"));
    }
}

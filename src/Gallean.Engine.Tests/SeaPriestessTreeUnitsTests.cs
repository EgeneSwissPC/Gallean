using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: the Sea Priestess upgrade tree (Pearl Priestess, Siren, Abbess of the Deep, Tide Chantress) ships as
// new neutral sea units with their own attack rows, stats copied from the Empire healer line and the Mermaid
// (design: ~/work/gallean-tools/art/units/water-support/TREE.md). The water race doesn't exist yet, so no upgrade links.
public sealed class SeaPriestessTreeUnitsTests
{
    private static readonly UnitDefinitionId PearlPriestess = new("g000uu5971");
    private static readonly UnitDefinitionId Siren = new("g000uu5972");
    private static readonly UnitDefinitionId Abbess = new("g000uu5973");
    private static readonly UnitDefinitionId TideChantress = new("g000uu5974");
    private static readonly UnitDefinitionId Mermaid = new("g000uu5026");
    private static readonly UnitDefinitionId Priest = new("g000uu0012");
    private static readonly UnitDefinitionId ImperialPriest = new("g000uu0013");
    private static readonly UnitDefinitionId Cleric = new("g000uu0016");
    private static readonly UnitDefinitionId Matriarch = new("g000uu0017");

    private IGameDefinitionProvider definitions = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(GameDataCommon.Path);
        definitions = new GameDefinitionProvider(globalDb, modId: null);
    }

    [TestCase("g000uu5971", 2)]
    [TestCase("g000uu5972", 2)]
    [TestCase("g000uu5973", 3)]
    [TestCase("g000uu5974", 3)]
    public void NeutralSeaSoldiersTest(string id, int level)
    {
        UnitDefinition unit = definitions.GetUnit(new UnitDefinitionId(id));
        UnitDefinition mermaid = definitions.GetUnit(Mermaid);

        Assert.That(unit.Race, Is.EqualTo(WorldRace.Neutral));
        Assert.That(unit.Subrace, Is.EqualTo(mermaid.Subrace));
        Assert.That(unit.Category, Is.EqualTo(mermaid.Category));
        Assert.That(unit.IsMale, Is.False);
        Assert.That(unit.IsLarge, Is.False);
        Assert.That(unit.Level, Is.EqualTo(level));
        Assert.That(unit.PreviousUnitId, Is.Null);
        Assert.That(definitions.GetUnitUpgrades(unit.Id), Is.Empty);
        Assert.That(unit.Attack.Id.Value, Is.EqualTo("g000aa" + id[6..]).IgnoreCase);
    }

    [Test]
    public void PearlPriestessHealsLikeThePriestTest()
    {
        AssertHealer(PearlPriestess, Priest, heal: 40, hitpoints: 75);
    }

    [Test]
    public void AbbessHealsLikeTheImperialPriestTest()
    {
        AssertHealer(Abbess, ImperialPriest, heal: 80, hitpoints: 100);
    }

    [Test]
    public void TideChantressHealsTheWholePartyTest()
    {
        AssertHealer(TideChantress, Matriarch, heal: 30, hitpoints: 100);
        Assert.That(definitions.GetUnit(TideChantress).Attack.Reach, Is.EqualTo(definitions.GetUnit(Cleric).Attack.Reach));
    }

    [Test]
    public void SirenHitsAllEnemiesAndParalysesTest()
    {
        UnitDefinition siren = definitions.GetUnit(Siren);
        UnitDefinition mermaid = definitions.GetUnit(Mermaid);

        Assert.That(siren.MaxHitpoints, Is.EqualTo(75));
        Assert.That(siren.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(siren.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(siren.Attack.Damage, Is.EqualTo(20));
        Assert.That(siren.Attack.Reach, Is.EqualTo(mermaid.Attack.Reach));
        Assert.That(siren.SecondaryAttack, Is.Not.Null);
        Assert.That(siren.SecondaryAttack!.Id, Is.Not.EqualTo(mermaid.SecondaryAttack!.Id));
        Assert.That(siren.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Paralyze));
        Assert.That(siren.SecondaryAttack.Source, Is.EqualTo(UnitAttackSource.Mind));
        Assert.That(siren.SecondaryAttack.Accuracy, Is.EqualTo(30));
        Assert.That(mermaid.SecondaryAttack.Accuracy, Is.EqualTo(50));
    }

    private void AssertHealer(UnitDefinitionId id, UnitDefinitionId statsFrom, int heal, int hitpoints)
    {
        UnitDefinition unit = definitions.GetUnit(id);
        UnitDefinition source = definitions.GetUnit(statsFrom);

        Assert.That(unit.MaxHitpoints, Is.EqualTo(hitpoints));
        Assert.That(unit.MaxHitpoints, Is.EqualTo(source.MaxHitpoints));
        Assert.That(unit.PurchaseCost, Is.EqualTo(source.PurchaseCost));
        Assert.That(unit.ExperienceNextLevel, Is.EqualTo(source.ExperienceNextLevel));
        Assert.That(unit.Attack.Type, Is.EqualTo(UnitAttackType.Heal));
        Assert.That(unit.Attack.Heal, Is.EqualTo(heal));
        Assert.That(unit.SecondaryAttack, Is.Null);
    }
}

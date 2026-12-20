using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: the Sea Priestess upgrade tree (Pearl Priestess, Siren, Abbess of the Deep, Tide Chantress, Wreck
// Singer, Coral Gorgon, Pearl Hierophant, Mother of Tides, Dirge Siren, Abyssal Gorgon) ships as new neutral sea units with their own attack rows, stats copied from the Empire healer line and the Mermaid
// (design: ~/work/gallean-tools/art/units/water-support/TREE.md). The water race doesn't exist yet, so no upgrade links.
public sealed class SeaPriestessTreeUnitsTests
{
    private static readonly UnitDefinitionId PearlPriestess = new("g000uu5971");
    private static readonly UnitDefinitionId Siren = new("g000uu5972");
    private static readonly UnitDefinitionId Abbess = new("g000uu5973");
    private static readonly UnitDefinitionId TideChantress = new("g000uu5974");
    private static readonly UnitDefinitionId WreckSinger = new("g000uu5975");
    private static readonly UnitDefinitionId CoralGorgon = new("g000uu5976");
    private static readonly UnitDefinitionId PearlHierophant = new("g000uu5977");
    private static readonly UnitDefinitionId MotherOfTides = new("g000uu5978");
    private static readonly UnitDefinitionId DirgeSiren = new("g000uu5979");
    private static readonly UnitDefinitionId AbyssalGorgon = new("g000uu5980");
    private static readonly UnitDefinitionId Medusa = new("g000uu5025");
    private static readonly UnitDefinitionId Hierophant = new("g000uu0150");
    private static readonly UnitDefinitionId Prophetess = new("g000uu0151");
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
    [TestCase("g000uu5975", 3)]
    [TestCase("g000uu5976", 3)]
    [TestCase("g000uu5977", 4)]
    [TestCase("g000uu5978", 4)]
    [TestCase("g000uu5979", 4)]
    [TestCase("g000uu5980", 4)]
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

    [Test]
    public void WreckSingerHitsAllEnemiesAndParalysesTest()
    {
        UnitDefinition singer = definitions.GetUnit(WreckSinger);
        UnitDefinition mermaid = definitions.GetUnit(Mermaid);

        AssertStats(WreckSinger, ImperialPriest, hitpoints: 100);
        Assert.That(singer.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(singer.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(singer.Attack.Damage, Is.EqualTo(25));
        Assert.That(singer.Attack.Reach, Is.EqualTo(mermaid.Attack.Reach));
        Assert.That(singer.SecondaryAttack, Is.Not.Null);
        Assert.That(singer.SecondaryAttack!.Id, Is.Not.EqualTo(mermaid.SecondaryAttack!.Id));
        Assert.That(singer.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Paralyze));
        Assert.That(singer.SecondaryAttack.Source, Is.EqualTo(UnitAttackSource.Mind));
        Assert.That(singer.SecondaryAttack.Accuracy, Is.EqualTo(35));
        Assert.That(definitions.GetUnit(Siren).SecondaryAttack!.Accuracy, Is.EqualTo(30));
    }

    [Test]
    public void DirgeSirenHitsAllEnemiesAndParalysesTest()
    {
        UnitDefinition dirge = definitions.GetUnit(DirgeSiren);
        UnitDefinition mermaid = definitions.GetUnit(Mermaid);

        AssertStats(DirgeSiren, Hierophant, hitpoints: 125);
        Assert.That(dirge.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(dirge.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(dirge.Attack.Damage, Is.EqualTo(30));
        Assert.That(dirge.Attack.Reach, Is.EqualTo(mermaid.Attack.Reach));
        Assert.That(dirge.SecondaryAttack, Is.Not.Null);
        Assert.That(dirge.SecondaryAttack!.Id, Is.Not.EqualTo(mermaid.SecondaryAttack!.Id));
        Assert.That(dirge.SecondaryAttack.Id, Is.Not.EqualTo(definitions.GetUnit(WreckSinger).SecondaryAttack!.Id));
        Assert.That(dirge.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Paralyze));
        Assert.That(dirge.SecondaryAttack.Source, Is.EqualTo(UnitAttackSource.Mind));
        Assert.That(dirge.SecondaryAttack.Accuracy, Is.EqualTo(40));
        Assert.That(definitions.GetUnit(WreckSinger).SecondaryAttack!.Accuracy, Is.EqualTo(35));
        Assert.That(definitions.GetUnit(WreckSinger).Attack.Damage, Is.EqualTo(25));
    }

    [Test]
    public void CoralGorgonHitsAllEnemiesAndPetrifiesTest()
    {
        UnitDefinition gorgon = definitions.GetUnit(CoralGorgon);
        UnitDefinition medusa = definitions.GetUnit(Medusa);

        AssertStats(CoralGorgon, ImperialPriest, hitpoints: 100);
        Assert.That(gorgon.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(gorgon.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(gorgon.Attack.Damage, Is.EqualTo(35));
        Assert.That(gorgon.Attack.Reach, Is.EqualTo(definitions.GetUnit(Mermaid).Attack.Reach));
        Assert.That(gorgon.SecondaryAttack, Is.Not.Null);
        Assert.That(gorgon.SecondaryAttack!.Id, Is.Not.EqualTo(medusa.Attack.Id));
        Assert.That(gorgon.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Petrify));
        Assert.That(gorgon.SecondaryAttack.Source, Is.EqualTo(medusa.Attack.Source));
        Assert.That(gorgon.SecondaryAttack.Source, Is.EqualTo(UnitAttackSource.Earth));
        Assert.That(gorgon.SecondaryAttack.Accuracy, Is.EqualTo(25));
        Assert.That(medusa.Attack.Accuracy, Is.EqualTo(60));
    }

    [Test]
    public void AbyssalGorgonHitsAllEnemiesAndPetrifiesTest()
    {
        UnitDefinition gorgon = definitions.GetUnit(AbyssalGorgon);
        UnitDefinition coral = definitions.GetUnit(CoralGorgon);
        UnitDefinition medusa = definitions.GetUnit(Medusa);

        AssertStats(AbyssalGorgon, Hierophant, hitpoints: 125);
        Assert.That(gorgon.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(gorgon.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(gorgon.Attack.Damage, Is.EqualTo(45));
        Assert.That(gorgon.Attack.Reach, Is.EqualTo(definitions.GetUnit(Mermaid).Attack.Reach));
        Assert.That(gorgon.SecondaryAttack, Is.Not.Null);
        Assert.That(gorgon.SecondaryAttack!.Id, Is.Not.EqualTo(medusa.Attack.Id));
        Assert.That(gorgon.SecondaryAttack.Id, Is.Not.EqualTo(coral.SecondaryAttack!.Id));
        Assert.That(gorgon.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Petrify));
        Assert.That(gorgon.SecondaryAttack.Source, Is.EqualTo(UnitAttackSource.Earth));
        Assert.That(gorgon.SecondaryAttack.Accuracy, Is.EqualTo(30));
        Assert.That(gorgon.SecondaryAttack.Accuracy, Is.LessThan(medusa.Attack.Accuracy));
        Assert.That(coral.SecondaryAttack.Accuracy, Is.EqualTo(25));
        Assert.That(coral.Attack.Damage, Is.EqualTo(35));
    }

    [Test]
    public void PearlHierophantHealsAndRevivesLikeTheHierophantTest()
    {
        UnitDefinition unit = definitions.GetUnit(PearlHierophant);
        UnitDefinition hierophant = definitions.GetUnit(Hierophant);

        AssertStats(PearlHierophant, Hierophant, hitpoints: 125);
        Assert.That(unit.Attack.Type, Is.EqualTo(UnitAttackType.Heal));
        Assert.That(unit.Attack.Heal, Is.EqualTo(120));
        Assert.That(unit.Attack.Reach, Is.EqualTo(hierophant.Attack.Reach));
        Assert.That(unit.SecondaryAttack, Is.Not.Null);
        Assert.That(unit.SecondaryAttack!.Id, Is.Not.EqualTo(hierophant.SecondaryAttack!.Id));
        Assert.That(unit.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Revive));
        Assert.That(unit.SecondaryAttack.Heal, Is.EqualTo(hierophant.SecondaryAttack.Heal));
    }

    [Test]
    public void MotherOfTidesHealsAndCuresTheWholePartyTest()
    {
        UnitDefinition unit = definitions.GetUnit(MotherOfTides);
        UnitDefinition prophetess = definitions.GetUnit(Prophetess);

        AssertStats(MotherOfTides, Prophetess, hitpoints: 125);
        Assert.That(unit.Attack.Type, Is.EqualTo(UnitAttackType.Heal));
        Assert.That(unit.Attack.Heal, Is.EqualTo(60));
        Assert.That(prophetess.Attack.Heal, Is.EqualTo(70));
        Assert.That(unit.Attack.Reach, Is.EqualTo(prophetess.Attack.Reach));
        Assert.That(unit.SecondaryAttack, Is.Not.Null);
        Assert.That(unit.SecondaryAttack!.Id, Is.Not.EqualTo(prophetess.SecondaryAttack!.Id));
        Assert.That(unit.SecondaryAttack.Type, Is.EqualTo(UnitAttackType.Cure));
    }

    private void AssertStats(UnitDefinitionId id, UnitDefinitionId statsFrom, int hitpoints)
    {
        UnitDefinition unit = definitions.GetUnit(id);
        UnitDefinition source = definitions.GetUnit(statsFrom);

        Assert.That(unit.MaxHitpoints, Is.EqualTo(hitpoints));
        Assert.That(unit.MaxHitpoints, Is.EqualTo(source.MaxHitpoints));
        Assert.That(unit.PurchaseCost, Is.EqualTo(source.PurchaseCost));
        Assert.That(unit.ExperienceNextLevel, Is.EqualTo(source.ExperienceNextLevel));
        Assert.That(unit.Level, Is.EqualTo(source.Level));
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

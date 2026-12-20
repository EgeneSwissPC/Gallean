using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: the five base units of the planned water race (Sea Priestess, Brine Witch, Reef Harpooner, Shark
// Brute, Leviathan King) ship as new neutral sea units with their own attack rows and the stats of the matching Empire
// unit (Acolyte, Apprentice with a water source, Archer, Titan) or of a capital guardian (Myzrael). The water race
// doesn't exist yet, so they are plain neutral soldiers without upgrade links.
public sealed class WaterBaseUnitsTests
{
    private static readonly UnitDefinitionId SeaPriestess = new("g000uu5981");
    private static readonly UnitDefinitionId BrineWitch = new("g000uu5982");
    private static readonly UnitDefinitionId ReefHarpooner = new("g000uu5983");
    private static readonly UnitDefinitionId SharkBrute = new("g000uu5984");
    private static readonly UnitDefinitionId LeviathanKing = new("g000uu5985");
    private static readonly UnitDefinitionId Archer = new("g000uu0006");
    private static readonly UnitDefinitionId Apprentice = new("g000uu0008");
    private static readonly UnitDefinitionId Acolyte = new("g000uu0011");
    private static readonly UnitDefinitionId Titan = new("g000uu0018");
    private static readonly UnitDefinitionId Myzrael = new("g000uu3001");
    private static readonly UnitDefinitionId Mermaid = new("g000uu5026");
    private static readonly UnitDefinitionId Merman = new("g000uu5028");
    private static readonly UnitDefinitionId Kraken = new("g000uu5027");

    private IGameDefinitionProvider definitions = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(GameDataCommon.Path);
        definitions = new GameDefinitionProvider(globalDb, modId: null);
    }

    [TestCase("g000uu5981", false, false)]
    [TestCase("g000uu5982", false, false)]
    [TestCase("g000uu5983", true, false)]
    [TestCase("g000uu5984", true, true)]
    [TestCase("g000uu5985", true, false)]
    public void NeutralSeaSoldiersTest(string id, bool male, bool large)
    {
        UnitDefinition unit = definitions.GetUnit(new UnitDefinitionId(id));
        UnitDefinition merman = definitions.GetUnit(Merman);

        Assert.That(unit.Race, Is.EqualTo(WorldRace.Neutral));
        Assert.That(unit.Subrace, Is.EqualTo(merman.Subrace));
        Assert.That(unit.Category, Is.EqualTo(merman.Category));
        Assert.That(unit.IsMale, Is.EqualTo(male));
        Assert.That(unit.IsLarge, Is.EqualTo(large));
        Assert.That(unit.Level, Is.EqualTo(1));
        Assert.That(unit.PreviousUnitId, Is.Null);
        Assert.That(definitions.GetUnitUpgrades(unit.Id), Is.Empty);
        Assert.That(unit.Attack.Id.Value, Is.EqualTo("g000aa" + id[6..]).IgnoreCase);
        Assert.That(unit.SecondaryAttack, Is.Null);
    }

    [Test]
    public void SeaPriestessHealsLikeTheAcolyteTest()
    {
        UnitDefinition unit = definitions.GetUnit(SeaPriestess);
        UnitDefinition acolyte = definitions.GetUnit(Acolyte);

        AssertStats(SeaPriestess, Acolyte, hitpoints: 50);
        Assert.That(unit.Attack.Type, Is.EqualTo(UnitAttackType.Heal));
        Assert.That(unit.Attack.Heal, Is.EqualTo(20));
        Assert.That(unit.Attack.Reach, Is.EqualTo(acolyte.Attack.Reach));
        Assert.That(unit.Attack.Initiative, Is.EqualTo(acolyte.Attack.Initiative));
    }

    [Test]
    public void BrineWitchHitsAllEnemiesWithWaterTest()
    {
        UnitDefinition witch = definitions.GetUnit(BrineWitch);
        UnitDefinition apprentice = definitions.GetUnit(Apprentice);

        AssertStats(BrineWitch, Apprentice, hitpoints: 35);
        Assert.That(witch.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(witch.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(apprentice.Attack.Source, Is.EqualTo(UnitAttackSource.Air));
        Assert.That(witch.Attack.Damage, Is.EqualTo(15));
        Assert.That(witch.Attack.Reach, Is.EqualTo(apprentice.Attack.Reach));
        Assert.That(witch.Attack.Reach, Is.EqualTo(definitions.GetUnit(Mermaid).Attack.Reach));
        Assert.That(witch.Attack.Initiative, Is.EqualTo(apprentice.Attack.Initiative));
        Assert.That(witch.Attack.Accuracy, Is.EqualTo(apprentice.Attack.Accuracy));
    }

    [Test]
    public void ReefHarpoonerShootsLikeTheArcherTest()
    {
        UnitDefinition harpooner = definitions.GetUnit(ReefHarpooner);
        UnitDefinition archer = definitions.GetUnit(Archer);

        AssertStats(ReefHarpooner, Archer, hitpoints: 45);
        Assert.That(harpooner.Attack.Type, Is.EqualTo(archer.Attack.Type));
        Assert.That(harpooner.Attack.Source, Is.EqualTo(archer.Attack.Source));
        Assert.That(harpooner.Attack.Damage, Is.EqualTo(25));
        Assert.That(harpooner.Attack.Reach, Is.EqualTo(archer.Attack.Reach));
        Assert.That(harpooner.Attack.Reach, Is.Not.EqualTo(definitions.GetUnit(Merman).Attack.Reach));
        Assert.That(harpooner.Attack.Initiative, Is.EqualTo(archer.Attack.Initiative));
        Assert.That(harpooner.Attack.Accuracy, Is.EqualTo(archer.Attack.Accuracy));
    }

    [Test]
    public void SharkBruteSmashesLikeTheTitanTest()
    {
        UnitDefinition shark = definitions.GetUnit(SharkBrute);
        UnitDefinition titan = definitions.GetUnit(Titan);

        AssertStats(SharkBrute, Titan, hitpoints: 250);
        Assert.That(shark.IsLarge, Is.EqualTo(titan.IsLarge));
        Assert.That(shark.IsLarge, Is.EqualTo(definitions.GetUnit(Kraken).IsLarge));
        Assert.That(shark.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(shark.Attack.Damage, Is.EqualTo(60));
        Assert.That(shark.Attack.Reach, Is.EqualTo(titan.Attack.Reach));
        Assert.That(shark.Attack.Initiative, Is.EqualTo(titan.Attack.Initiative));
    }

    [Test]
    public void LeviathanKingHasTheStatsOfACapitalGuardianTest()
    {
        UnitDefinition king = definitions.GetUnit(LeviathanKing);
        UnitDefinition myzrael = definitions.GetUnit(Myzrael);

        AssertStats(LeviathanKing, Myzrael, hitpoints: 900);
        Assert.That(king.Armor, Is.EqualTo(50));
        Assert.That(king.Armor, Is.EqualTo(myzrael.Armor));
        Assert.That(king.Category, Is.Not.EqualTo(myzrael.Category));
        Assert.That(king.Attack.Type, Is.EqualTo(UnitAttackType.Damage));
        Assert.That(king.Attack.Source, Is.EqualTo(UnitAttackSource.Water));
        Assert.That(king.Attack.Damage, Is.EqualTo(250));
        Assert.That(king.Attack.Reach, Is.EqualTo(myzrael.Attack.Reach));
        Assert.That(king.Attack.Initiative, Is.EqualTo(myzrael.Attack.Initiative));
        Assert.That(king.Attack.Accuracy, Is.EqualTo(myzrael.Attack.Accuracy));
    }

    private void AssertStats(UnitDefinitionId id, UnitDefinitionId statsFrom, int hitpoints)
    {
        UnitDefinition unit = definitions.GetUnit(id);
        UnitDefinition source = definitions.GetUnit(statsFrom);

        Assert.That(unit.MaxHitpoints, Is.EqualTo(hitpoints));
        Assert.That(unit.MaxHitpoints, Is.EqualTo(source.MaxHitpoints));
        Assert.That(unit.PurchaseCost, Is.EqualTo(source.PurchaseCost));
        Assert.That(unit.ExperienceNextLevel, Is.EqualTo(source.ExperienceNextLevel));
        Assert.That(unit.ExperienceKilled, Is.EqualTo(source.ExperienceKilled));
    }
}

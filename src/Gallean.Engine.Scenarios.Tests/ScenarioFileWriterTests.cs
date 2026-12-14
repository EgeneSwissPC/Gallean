namespace Gallean.Engine.Scenarios.Tests;

// Gallean Upgrade (map editor "Export as .sg"): the writer is the inverse of the parser.
public sealed class ScenarioFileWriterTests
{
    [Test]
    public void RoundTripTest()
    {
        ScenarioFile original = ScenarioFileLoader.Load(TestScenarios.GreywaterCrossingPath, TestScenarios.Encoding);
        using MemoryStream stream = new();

        ScenarioFileWriter.Write(original.Tables, stream);
        stream.Position = 0;

        ScenarioTextEncoding encoding = ScenarioFileLoader.DetectEncoding(stream);
        ScenarioFile written = ScenarioFileLoader.Load(stream, encoding);
        ScenarioFileTables expected = original.Tables;
        ScenarioFileTables actual = written.Tables;

        Assert.That(written.ScenarioId, Is.EqualTo(original.ScenarioId));
        Assert.That(written.Format, Is.EqualTo(ScenarioFileFormat.Scenario));
        Assert.That(actual.ScenarioInfos, Is.EqualTo(expected.ScenarioInfos));
        Assert.That(actual.ScenarioPlayers, Is.EquivalentTo(expected.ScenarioPlayers));
        Assert.That(actual.ScenarioSubraces, Is.EquivalentTo(expected.ScenarioSubraces));
        Assert.That(actual.ScenarioUnits, Is.EquivalentTo(expected.ScenarioUnits.Select(unit => unit with { Transf = false })));
        Assert.That(actual.ScenarioUnitModifiers, Is.EquivalentTo(expected.ScenarioUnitModifiers));
        Assert.That(actual.ScenarioUnitGroups, Is.EquivalentTo(expected.ScenarioUnitGroups));
        Assert.That(actual.ScenarioStacks, Is.EquivalentTo(expected.ScenarioStacks));
        Assert.That(actual.ScenarioStackTemplates, Is.EquivalentTo(expected.ScenarioStackTemplates));
        Assert.That(actual.ScenarioStackTemplateModifiers, Is.EquivalentTo(expected.ScenarioStackTemplateModifiers));
        Assert.That(actual.ScenarioItems, Is.EquivalentTo(expected.ScenarioItems));
        Assert.That(actual.ScenarioInventories, Is.EquivalentTo(expected.ScenarioInventories));
        Assert.That(actual.ScenarioFortifications, Is.EquivalentTo(expected.ScenarioFortifications));
        Assert.That(actual.ScenarioRuins, Is.EquivalentTo(expected.ScenarioRuins));
        Assert.That(actual.ScenarioBags, Is.EquivalentTo(expected.ScenarioBags));
        Assert.That(actual.ScenarioCrystals, Is.EquivalentTo(expected.ScenarioCrystals));
        Assert.That(actual.ScenarioLandmarks, Is.EquivalentTo(expected.ScenarioLandmarks));
        Assert.That(actual.ScenarioLocations, Is.EquivalentTo(expected.ScenarioLocations));
        Assert.That(actual.ScenarioRoads, Is.EquivalentTo(expected.ScenarioRoads));
        Assert.That(actual.ScenarioMountains, Is.EquivalentTo(expected.ScenarioMountains));
        Assert.That(actual.ScenarioRelations, Is.EquivalentTo(expected.ScenarioRelations));
        Assert.That(actual.ScenarioMapBlocks, Is.EquivalentTo(expected.ScenarioMapBlocks));
        Assert.That(actual.ScenarioMapElements, Is.EquivalentTo(expected.ScenarioMapElements));
        Assert.That(actual.ScenarioFogs, Is.EquivalentTo(expected.ScenarioFogs));
        Assert.That(actual.ScenarioSpells, Is.EquivalentTo(expected.ScenarioSpells));
        Assert.That(actual.ScenarioSites, Is.EquivalentTo(expected.ScenarioSites));
        Assert.That(actual.ScenarioBuildings, Is.EquivalentTo(expected.ScenarioBuildings));
        Assert.That(actual.ScenarioMages, Is.EquivalentTo(expected.ScenarioMages));
        Assert.That(actual.ScenarioMercenaries, Is.EquivalentTo(expected.ScenarioMercenaries));
        Assert.That(actual.ScenarioMerchants, Is.EquivalentTo(expected.ScenarioMerchants));
        Assert.That(actual.ScenarioRods, Is.EquivalentTo(expected.ScenarioRods));
        Assert.That(actual.ScenarioEvents, Is.EquivalentTo(expected.ScenarioEvents));
        Assert.That(actual.ScenarioEventConditions, Is.EquivalentTo(expected.ScenarioEventConditions));
        Assert.That(actual.ScenarioEventEffects, Is.EquivalentTo(expected.ScenarioEventEffects));
        Assert.That(actual.ScenarioEventUnfogs, Is.EquivalentTo(expected.ScenarioEventUnfogs));
        Assert.That(actual.ScenarioVariables, Is.EquivalentTo(expected.ScenarioVariables));
        Assert.That(actual.ScenarioTalismanCharges, Is.EquivalentTo(expected.ScenarioTalismanCharges));
        Assert.That(actual.TextScenarios, Is.EquivalentTo(expected.TextScenarios));
    }

    // Gallean Upgrade: the event condition kinds upstream's reader added in 0.21 (0ef9e18b, 4b1ec927) round-trip too.
    [Test]
    public void NewConditionKindsRoundTripTest()
    {
        ScenarioFile original = ScenarioFileLoader.Load(TestScenarios.GreywaterCrossingPath, TestScenarios.Encoding);
        Db.ScenarioEvent scenarioEvent = original.Tables.ScenarioEvents.First();
        Db.ScenarioEventCondition[] added =
        [
            Condition(scenarioEvent, Db.ScenarioEventConditionType.OwningResource) with { Bank = new Db.ResourceSet(500, 0, 100, 0, 0, 0), GreaterOrEqual = true },
            Condition(scenarioEvent, Db.ScenarioEventConditionType.GameMode) with { Mode = 2 },
            Condition(scenarioEvent, Db.ScenarioEventConditionType.PlayerType) with { Ai = true },
            Condition(scenarioEvent, Db.ScenarioEventConditionType.VariableComparison) with { Variable1 = 3, Variable2 = 4, Comparison = 1 },
            Condition(scenarioEvent, Db.ScenarioEventConditionType.Script) with { Code = "return true", Description = "Always" }
        ];
        ScenarioFileTables tables = original.Tables with { ScenarioEventConditions = [.. original.Tables.ScenarioEventConditions, .. added] };
        using MemoryStream stream = new();

        ScenarioFileWriter.Write(tables, stream);
        stream.Position = 0;

        ScenarioFile written = ScenarioFileLoader.Load(stream, ScenarioFileLoader.DetectEncoding(stream));

        Assert.That(written.Tables.ScenarioEventConditions.Where(condition => condition.Id.Value == scenarioEvent.Id), Is.EquivalentTo(tables.ScenarioEventConditions.Where(condition => condition.Id.Value == scenarioEvent.Id)));
    }

    private static Db.ScenarioEventCondition Condition(Db.ScenarioEvent scenarioEvent, Db.ScenarioEventConditionType category)
    {
        return new Db.ScenarioEventCondition(
            scenarioEvent.ScenarioId,
            new Db.Id(scenarioEvent.Id),
            null,
            category,
            null, null, null, null, null, null, null, null,
            null, null, null, null,
            null, null, null, null, null, null, null);
    }

    [Test]
    public void SixbitDecodeTest()
    {
        byte[] bytes = [.. Enumerable.Range(0, 128).Select(value => (byte)(value * 7))];

        Assert.That(SixbitTextEncoder.Decode(SixbitTextEncoder.Encode(bytes), bytes.Length), Is.EqualTo(bytes));
    }

    [Test]
    public void CyrillicTextsChooseCodePage1251Test()
    {
        ScenarioFile original = ScenarioFileLoader.Load(TestScenarios.GreywaterCrossingPath, TestScenarios.Encoding);
        ScenarioFileTables tables = original.Tables with
        {
            ScenarioInfos = [original.Tables.ScenarioInfos.Single() with { Name = "Серый брод" }]
        };
        using MemoryStream stream = new();

        ScenarioFileWriter.Write(tables, stream);
        stream.Position = 0;

        // The map's own texts hold a stray Latin letter that code page 1251 lacks: the Cyrillic name still wins, and the
        // importer's detection reads it back.
        ScenarioTextEncoding encoding = ScenarioFileLoader.DetectEncoding(stream);
        ScenarioFile written = ScenarioFileLoader.Load(stream, encoding);

        Assert.That(written.Tables.ScenarioInfos.Single().Name, Is.EqualTo("Серый брод"));
    }
}

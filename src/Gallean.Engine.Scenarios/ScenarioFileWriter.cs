using System.Buffers.Binary;
using System.Text;

namespace Gallean.Engine.Scenarios;

// Gallean Upgrade (map editor "Export as .sg"): writes scenario tables as an original-format scenario file (.sg), the
// inverse of ScenarioFileParser: every object is written with the fields, in the order, that the parser (and so the
// game's scenario importer) reads. Saved-game-only objects (spell effects, quest log, turn summary, tombs) and fields
// the parser skips are left out or written empty.
public static class ScenarioFileWriter
{
    private const string BeginObjectMarker = "BEGOBJECT\0";
    private const string EndObjectMarker = "ENDOBJECT\0";
    private const string EmptyId = "G000000000";
    private const int ScenarioIdLength = 11;
    private const int HeaderSize = 27;
    private const int UnnamedCountNameLength = 10;
    private const int MapBlockByteCount = 128;

    // The code pages tried in order: the one that loses the fewest characters is used (the first on a tie; the importer
    // detects it). A single stray character (an accented letter in an otherwise Cyrillic map) must not push every text
    // to the default code page.
    private static readonly int[] CodePages = [1252, 1251, 1250];

    public static void Write(ScenarioFileTables tables, Stream stream)
    {
        Db.ScenarioInfo info = tables.ScenarioInfos.Single();
        Encoding encoding = ChooseEncoding(tables);
        Writer writer = new(encoding);
        Texts texts = new(tables.TextScenarios);
        List<Action> objects = [];
        string prefix = info.ScenarioId.Value[..4];

        void Add(string what, string objectId, Action<Writer> body)
        {
            objects.Add(() =>
            {
                writer.String("WHAT", what);
                writer.String("OBJ_ID", objectId);
                writer.Name(BeginObjectMarker);
                body(writer);
                writer.Name(EndObjectMarker);
            });
        }

        Add(".?AVCScenarioInfo@@", info.InfoId.Value, w => WriteInfo(w, info));
        Add(".?AVCMidgardMap@@", $"{prefix}MP0000", w => w.Count(info.MapSize));

        foreach (Db.ScenarioMapBlock block in tables.ScenarioMapBlocks)
        {
            Add(".?AVCMidgardMapBlock@@", block.BlockId.Value, w =>
            {
                byte[] data = SixbitTextEncoder.Decode(block.BlockData, MapBlockByteCount);
                w.Id("BLOCKID", block.BlockId);
                w.Int("BLOCKDATA", data.Length);
                w.Bytes(data);
            });
        }

        Add(".?AVCMidgardPlan@@", $"{prefix}PN0000", w =>
        {
            w.Count(info.MapSize);
            w.Count(tables.ScenarioMapElements.Count);

            foreach (Db.ScenarioMapElement element in tables.ScenarioMapElements)
            {
                w.Position(element.PositionX, element.PositionY);
                w.Id("ELEMENT", element.ElementId);
            }
        });

        foreach (Db.ScenarioSubrace subrace in tables.ScenarioSubraces)
        {
            Add(".?AVCMidSubRace@@", subrace.SubraceId.Value, w =>
            {
                w.Id("SUBRACE_ID", subrace.SubraceId);
                w.Int("SUBRACE", subrace.Subrace);
                w.Id("PLAYER_ID", subrace.PlayerId);
                w.Int("NUMBER", 0);
                w.String("NAME_TXT", texts.Get(subrace.SubraceId, Db.TextScenario.NameTextId));
                w.Int("BANNER", subrace.Banner);
            });
        }

        // Gallean Upgrade: a player's prebuilt buildings (upstream f721472c reads them; editor maps have none).
        ILookup<Db.Id, Db.ScenarioBuilding> buildings = tables.ScenarioBuildings.ToLookup(building => building.BuildsId);

        foreach (Db.ScenarioPlayer player in tables.ScenarioPlayers)
        {
            Add(".?AVCMidPlayer@@", player.PlayerId.Value, w => WritePlayer(w, player, texts));
            Add(".?AVCPlayerBuildings@@", player.BuildsId.Value, w =>
            {
                w.Count(buildings[player.BuildsId].Count());

                foreach (Db.ScenarioBuilding building in buildings[player.BuildsId])
                {
                    w.Id("BUILD_ID", building.BuildingId);
                }
            });
        }

        foreach (IGrouping<Db.Id, Db.ScenarioSpell> known in GroupBy(tables.ScenarioSpells, spell => spell.KnownSpellsId, tables.ScenarioPlayers.Select(player => player.KnownId)))
        {
            Add(".?AVCPlayerKnownSpells@@", known.Key.Value, w =>
            {
                w.Count(known.Count());

                foreach (Db.ScenarioSpell spell in known)
                {
                    w.Id("SPELL_ID", spell.SpellId);
                }
            });
        }

        foreach (IGrouping<Db.Id, Db.ScenarioFog> fog in GroupBy(tables.ScenarioFogs, fog => fog.FogId, tables.ScenarioPlayers.Select(player => player.FogId)))
        {
            Add(".?AVCMidgardMapFog@@", fog.Key.Value, w =>
            {
                w.Count(fog.Count());

                foreach (Db.ScenarioFog row in fog)
                {
                    byte[] data = SixbitTextEncoder.Decode(row.Fog, byteCount: null);
                    w.Int("POS_Y", row.PositionY);
                    w.Int("FOG", data.Length);
                    w.Bytes(data);
                }
            });
        }

        if (tables.ScenarioRelations.Count > 0)
        {
            Add(".?AVCMidDiplomacy@@", $"{prefix}DP0000", w =>
            {
                w.Count(tables.ScenarioRelations.Count);

                foreach (Db.ScenarioRelation relation in tables.ScenarioRelations)
                {
                    w.Int("RACE_1", (int)relation.Race1);
                    w.Int("RACE_2", (int)relation.Race2);
                    w.Int("RELATION", relation.Relation);
                }
            });
        }

        Dictionary<Db.Id, Db.ScenarioUnitGroup> groups = tables.ScenarioUnitGroups.ToDictionary(group => group.GroupId);
        ILookup<Db.Id, Db.Id> inventories = tables.ScenarioInventories.ToLookup(entry => entry.InventoryId, entry => entry.ItemId);
        ILookup<Db.Id, Db.Id> unitModifiers = tables.ScenarioUnitModifiers.ToLookup(entry => entry.UnitId, entry => entry.ModifierId);

        foreach (Db.ScenarioUnit unit in tables.ScenarioUnits)
        {
            Add(".?AVCMidUnit@@", unit.UnitId.Value, w =>
            {
                w.Id("UNIT_ID", unit.UnitId);
                w.Id("TYPE", unit.TypeId);
                w.Int("LEVEL", unit.Level);
                w.Count(unitModifiers[unit.UnitId].Count());

                foreach (Db.Id modifier in unitModifiers[unit.UnitId])
                {
                    w.Id("MODIF_ID", modifier);
                }

                w.Int("CREATION", unit.Creation);
                w.String("NAME_TXT", texts.Get(unit.UnitId, Db.TextScenario.NameTextId));
                // A transformed unit's original type isn't kept in the tables: it is written as its current type.
                w.Bool("TRANSF", false);

                if (unit.DynLevel is { } dynamicLevel)
                {
                    w.Bool("DYNLEVEL", dynamicLevel);
                }

                w.Int("HP", unit.Hp);
                w.Int("XP", unit.Xp);
            });
        }

        foreach (Db.ScenarioItem item in tables.ScenarioItems)
        {
            Add(".?AVCMidItem@@", item.ItemId.Value, w =>
            {
                w.Id("ITEM_ID", item.ItemId);
                w.Id("ITEM_TYPE", item.ItemType);
            });
        }

        foreach (Db.ScenarioStack stack in tables.ScenarioStacks)
        {
            Add(".?AVCMidStack@@", stack.StackId.Value, w => WriteStack(w, stack, groups, inventories[stack.StackId]));
        }

        ILookup<Db.Id, Db.ScenarioStackTemplateModifier> templateModifiers = tables.ScenarioStackTemplateModifiers.ToLookup(entry => entry.TemplateId);

        foreach (Db.ScenarioStackTemplate template in tables.ScenarioStackTemplates)
        {
            Add(".?AVCMidStackTemplate@@", template.Id.Value, w => WriteStackTemplate(w, template, templateModifiers[template.Id], texts));
        }

        foreach (Db.ScenarioFortification fortification in tables.ScenarioFortifications)
        {
            bool isCapital = fortification.Size is null;

            Add(isCapital ? ".?AVCCapital@@" : ".?AVCMidVillage@@", fortification.CityId.Value, w =>
            {
                WriteCity(w, fortification, groups, texts);
                List<Db.Id> items = [.. inventories[fortification.CityId]];
                w.Count(items.Count);

                foreach (Db.Id item in items)
                {
                    w.Id("ITEM_ID", item);
                }

                w.Int("AIPRIORITY", fortification.AiPriority);

                if (!isCapital)
                {
                    w.OptionalId("PROTECT_B", fortification.ProtectionBuildingId);
                    w.Int("REGEN_B", fortification.RegenerationBonus ?? 0);
                    w.Int("MORALE", fortification.Morale ?? 0);
                    w.Int("GROWTH_T", fortification.GrowthTurn ?? 0);
                    w.Int("SIZE", fortification.Size ?? 1);
                    w.Bool("P_O_UN", fortification.ProtectedFromUndead ?? false);
                    w.Bool("P_O_HE", fortification.ProtectedFromHeretic ?? false);
                    w.Bool("P_O_HU", fortification.ProtectedFromHuman ?? false);
                    w.Bool("P_O_DW", fortification.ProtectedFromDwarf ?? false);

                    if (fortification.ProtectedFromElf is { } elf)
                    {
                        w.Bool("P_O_EL", elf);
                    }

                    w.Int("RIOT_T", fortification.RiotTurns ?? 0);
                }
            });
        }

        foreach (Db.ScenarioRuin ruin in tables.ScenarioRuins)
        {
            Add(".?AVCMidRuin@@", ruin.RuinId.Value, w =>
            {
                w.Id("RUIN_ID", ruin.RuinId);
                w.String("TITLE", texts.Get(ruin.RuinId, Db.TextScenario.RuinTitleTextId));
                w.String("DESC", texts.Get(ruin.RuinId, Db.TextScenario.RuinDescriptionTextId));
                w.Int("IMAGE", ruin.Image);
                w.Position(ruin.PositionX, ruin.PositionY);
                w.String("CASH", ruin.Cash);
                w.OptionalId("ITEM", ruin.Item);
                w.OptionalId("LOOTER", ruin.Looter);
                w.Int("AIPRIORITY", ruin.AiPriority);
                w.Count(0);
                WriteUnitGroup(w, ruin.RuinId, groups);
            });
        }

        foreach (Db.ScenarioBag bag in tables.ScenarioBags)
        {
            Add(".?AVCMidBag@@", bag.BagId.Value, w =>
            {
                List<Db.Id> items = [.. inventories[bag.BagId]];
                w.Id("BAG_ID", bag.BagId);
                w.Position(bag.PositionX, bag.PositionY);
                w.Int("IMAGE", bag.Image);
                w.Int("AIPRIORITY", bag.AiPriority);
                w.Count(items.Count);

                foreach (Db.Id item in items)
                {
                    w.Id("ITEM_ID", item);
                }
            });
        }

        foreach (Db.ScenarioCrystal crystal in tables.ScenarioCrystals)
        {
            Add(".?AVCMidCrystal@@", crystal.CrystalId.Value, w =>
            {
                w.Id("CRYSTAL_ID", crystal.CrystalId);
                w.Int("RESOURCE", crystal.Resource);
                w.Position(crystal.PositionX, crystal.PositionY);
                w.Int("AIPRIORITY", crystal.AiPriority);
            });
        }

        foreach (Db.ScenarioLandmark landmark in tables.ScenarioLandmarks)
        {
            Add(".?AVCMidLandmark@@", landmark.LandmarkId.Value, w =>
            {
                w.Id("LMARK_ID", landmark.LandmarkId);
                w.Id("TYPE", landmark.TypeId);
                w.Position(landmark.PositionX, landmark.PositionY);
                w.String("DESC_TXT", landmark.DescriptionText ?? texts.Get(landmark.LandmarkId, Db.TextScenario.DescriptionTextId));
            });
        }

        foreach (Db.ScenarioLocation location in tables.ScenarioLocations)
        {
            Add(".?AVCMidLocation@@", location.LocationId.Value, w =>
            {
                w.Id("LOC_ID", location.LocationId);
                w.Position(location.PositionX, location.PositionY);
                w.String("NAME_TXT", texts.Get(location.LocationId, Db.TextScenario.NameTextId));
                w.Int("RADIUS", location.Radius);
            });
        }

        foreach (Db.ScenarioRoad road in tables.ScenarioRoads)
        {
            Add(".?AVCMidRoad@@", road.RoadId.Value, w =>
            {
                w.Id("ROAD_ID", road.RoadId);
                w.Int("INDEX", road.Index);
                w.Int("VAR", road.Var);
                w.Position(road.PositionX, road.PositionY);
            });
        }

        if (tables.ScenarioMountains.Count > 0)
        {
            Add(".?AVCMidMountains@@", $"{prefix}ML0000", w =>
            {
                w.Count(tables.ScenarioMountains.Count);

                foreach (Db.ScenarioMountain mountain in tables.ScenarioMountains)
                {
                    w.Int("ID_MOUNT", mountain.IdMountain);
                    w.Int("SIZE_X", mountain.SizeX);
                    w.Int("SIZE_Y", mountain.SizeY);
                    w.Position(mountain.PositionX, mountain.PositionY);
                    w.Int("IMAGE", mountain.Image);
                    w.Int("RACE", mountain.Race);
                }
            });
        }

        foreach (Db.ScenarioRod rod in tables.ScenarioRods)
        {
            Add(".?AVCMidRod@@", rod.RodId.Value, w =>
            {
                w.Id("ROD_ID", rod.RodId);
                w.Id("OWNER", rod.OwnerId);
                w.Position(rod.PositionX, rod.PositionY);
            });
        }

        ILookup<Db.Id, Db.Id> mages = tables.ScenarioMages.ToLookup(entry => entry.SiteId, entry => entry.SpellId);
        ILookup<Db.Id, Db.ScenarioMercenary> mercenaries = tables.ScenarioMercenaries.ToLookup(entry => entry.SiteId);
        ILookup<Db.Id, Db.ScenarioMerchant> merchants = tables.ScenarioMerchants.ToLookup(entry => entry.SiteId);

        foreach (Db.ScenarioSite site in tables.ScenarioSites)
        {
            if (site.QuantitySpell is not null || mages.Contains(site.SiteId))
            {
                Add(".?AVCMidSiteMage@@", site.SiteId.Value, w =>
                {
                    WriteSite(w, site, texts);
                    w.Int("QTY_SPELL", mages[site.SiteId].Count());

                    foreach (Db.Id spell in mages[site.SiteId])
                    {
                        w.Id("SPELL_ID", spell);
                    }

                    w.Count(0);
                });
            }
            else if (site.QuantityUnit is not null || mercenaries.Contains(site.SiteId))
            {
                Add(".?AVCMidSiteMercs@@", site.SiteId.Value, w =>
                {
                    WriteSite(w, site, texts);
                    w.Int("QTY_UNIT", mercenaries[site.SiteId].Count());

                    foreach (Db.ScenarioMercenary mercenary in mercenaries[site.SiteId])
                    {
                        w.Id("UNIT_ID", mercenary.UnitId);
                        w.Int("UNIT_LEVEL", mercenary.UnitLevel);
                        w.Bool("UNIT_UNIQ", mercenary.UnitUniq);
                    }

                    w.Count(0);
                });
            }
            else if (site.QuantityItem is not null || site.BuyArmor is not null || merchants.Contains(site.SiteId))
            {
                Add(".?AVCMidSiteMerchant@@", site.SiteId.Value, w =>
                {
                    WriteSite(w, site, texts);
                    w.Bool("BUY_ARMOR", site.BuyArmor ?? false);
                    w.Bool("BUY_JEWEL", site.BuyJewel ?? false);
                    w.Bool("BUY_WEAPON", site.BuyWeapon ?? false);
                    w.Bool("BUY_BANNER", site.BuyBanner ?? false);
                    w.Bool("BUY_POTION", site.BuyPotion ?? false);
                    w.Bool("BUY_SCROLL", site.BuyScroll ?? false);
                    w.Bool("BUY_WAND", site.BuyWand ?? false);
                    w.Bool("BUY_VALUE", site.BuyValue ?? false);
                    w.Int("QTY_ITEM", merchants[site.SiteId].Count());

                    foreach (Db.ScenarioMerchant merchant in merchants[site.SiteId])
                    {
                        w.Id("ITEM_ID", merchant.ItemId);
                        w.Int("ITEM_COUNT", merchant.ItemCount);
                    }

                    w.Bool("MISSION", site.Mission ?? false);
                    w.Count(0);
                });
            }
            else if (site.Bank is { } bank)
            {
                // Gallean Upgrade: upstream's resource markets (d5767b5b), written as ScenarioFileParser reads them.
                Add(".?AVCMidSiteResourceMarket@@", site.SiteId.Value, w =>
                {
                    WriteSite(w, site, texts);
                    w.Bool("CUSTOM", false);
                    w.String("BANK", bank);
                    w.Int("INF", site.Infinite ?? 0);
                    w.Count(0);
                });
            }
            else
            {
                Add(".?AVCMidSiteTrainer@@", site.SiteId.Value, w =>
                {
                    WriteSite(w, site, texts);
                    w.Count(0);
                });
            }
        }

        ILookup<Db.Id, Db.ScenarioEventCondition> conditions = tables.ScenarioEventConditions.ToLookup(entry => entry.Id);
        ILookup<Db.Id, Db.ScenarioEventEffect> effects = tables.ScenarioEventEffects.ToLookup(entry => entry.Id);
        ILookup<Db.Id, Db.ScenarioEventUnfog> unfogs = tables.ScenarioEventUnfogs.ToLookup(entry => entry.EventId);

        foreach (Db.ScenarioEvent scenarioEvent in tables.ScenarioEvents)
        {
            Db.Id eventId = new(scenarioEvent.Id);

            Add(".?AVCMidEvent@@", scenarioEvent.Id, w => WriteEvent(w, scenarioEvent, eventId, conditions[eventId], effects[eventId], unfogs[eventId], texts));
        }

        if (tables.ScenarioVariables.Count > 0)
        {
            Add(".?AVCMidScenVariables@@", $"{prefix}SV0000", w =>
            {
                w.Count(tables.ScenarioVariables.Count);

                foreach (Db.ScenarioVariable variable in tables.ScenarioVariables)
                {
                    w.Int("ID", variable.Id);
                    w.String("NAME", variable.Name);
                    w.Int("VALUE", variable.Value);
                }
            });
        }

        if (tables.ScenarioTalismanCharges.Count > 0)
        {
            Add(".?AVCMidTalismanCharges@@", $"{prefix}TC0000", w =>
            {
                w.Count(tables.ScenarioTalismanCharges.Count);

                foreach (Db.ScenarioTalismanCharges charges in tables.ScenarioTalismanCharges)
                {
                    w.Id("ID_TALIS", charges.IdTalisman);
                    w.Int("CHARGES", charges.Charges);
                }
            });
        }

        // Header: signature, the header size at 16, the scenario ID at 32; the object count record follows the header.
        writer.Fixed(ScenarioFileFormat.ScenarioSignature, 16);
        writer.Int32(HeaderSize);
        writer.Fixed(string.Empty, 12);
        writer.Fixed(info.ScenarioId.Value, ScenarioIdLength);
        writer.Name(string.Concat(info.ScenarioId.Value.AsSpan(0, 4), "OB", info.ScenarioId.Value.AsSpan(6)));
        writer.Int32(objects.Count);

        foreach (Action write in objects)
        {
            write();
        }

        writer.CopyTo(stream);
    }

    private static void WriteInfo(Writer w, Db.ScenarioInfo info)
    {
        w.Id("INFO_ID", info.InfoId);
        w.Id("CAMPAIGN", info.CampaignId);
        w.Bool("SOURCE_M", info.SourceM);
        w.Int("QTY_CITIES", info.QuantityCities);
        w.String("NAME", info.Name);
        w.String("DESC", info.Description ?? string.Empty);
        w.String("BRIEFING", info.Briefing);
        w.String("DEBUNKW", info.DebunkWin);
        w.String("DEBUNKW2", info.DebunkWin2 ?? string.Empty);
        w.String("DEBUNKW3", info.DebunkWin3 ?? string.Empty);
        w.String("DEBUNKW4", info.DebunkWin4 ?? string.Empty);
        w.String("DEBUNKW5", info.DebunkWin5 ?? string.Empty);
        w.String("DEBUNKL", info.DebunkLose ?? string.Empty);
        w.String("BRIEFLONG1", info.BriefingLong1 ?? string.Empty);
        w.String("BRIEFLONG2", info.BriefingLong2 ?? string.Empty);
        w.String("BRIEFLONG3", info.BriefingLong3 ?? string.Empty);
        w.String("BRIEFLONG4", info.BriefingLong4 ?? string.Empty);
        w.String("BRIEFLONG5", info.BriefingLong5 ?? string.Empty);
        w.Bool("O", info.O);
        w.Int("CUR_TURN", info.CurrentTurn);
        w.Int("MAX_UNIT", info.MaxUnit);
        w.Int("MAX_SPELL", info.MaxSpell);
        w.Int("MAX_LEADER", info.MaxLeader);
        w.Int("MAX_CITY", info.MaxCity);
        w.Int("MAP_SIZE", info.MapSize);
        w.Int("DIFFSCEN", (int)info.DifficultyScenario);
        w.Int("DIFFGAME", (int)info.DifficultyGame);
        w.String("CREATOR", info.Creator);

        int[] slots =
        [
            info.Player1, info.Player2, info.Player3, info.Player4, info.Player5, info.Player6, info.Player7,
            info.Player8, info.Player9, info.Player10, info.Player11, info.Player12, info.Player13
        ];

        for (int i = 0; i < slots.Length; i++)
        {
            w.Int($"PLAYER_{i + 1}", slots[i]);
        }

        w.Int("SUGG_LVL", info.SuggestedLevel);
        w.Int("MAP_SEED", info.MapSeed);
    }

    private static void WritePlayer(Writer w, Db.ScenarioPlayer player, Texts texts)
    {
        w.Id("PLAYER_ID", player.PlayerId);
        w.String("NAME_TXT", texts.Get(player.PlayerId, Db.TextScenario.NameTextId));
        w.String("DESC_TXT", texts.Get(player.PlayerId, Db.TextScenario.DescriptionTextId));
        w.Id("LORD_ID", player.LordId);
        w.Id("RACE_ID", player.RaceId);
        w.Id("FOG_ID", player.FogId);
        w.Id("KNOWN_ID", player.KnownId);
        w.Id("BUILDS_ID", player.BuildsId);
        w.Int("FACE", player.Face);
        w.Int("QTY_BREAKS", player.QuantityBreaks);
        w.Bank("BANK", player.Bank);
        w.Bool("IS_HUMAN", player.IsHuman);
        w.Bank("SPELL_BANK", player.SpellBank);
        w.Int("ATTITUDE", (int)player.Attitude);
        w.Int("RESEAR_T", player.ResearchTurn);
        w.Int("CONSTR_T", player.ConstructTurn);
        w.OptionalId("SPY_1", player.Spy1Id);
        w.OptionalId("SPY_2", player.Spy2Id);
        w.OptionalId("SPY_3", player.Spy3Id);
        w.OptionalId("CAPT_BY", player.CapturedById);
        w.Bool("ALWAYSAI", player.AlwaysAi ?? false);
        w.OptionalId("EXMAPID1", player.ExMapId1);
        w.Int("EXMAPTURN1", player.ExMapTurn1);
        w.OptionalId("EXMAPID2", player.ExMapId2);
        w.Int("EXMAPTURN2", player.ExMapTurn2);
        w.OptionalId("EXMAPID3", player.ExMapId3);
        w.Int("EXMAPTURN3", player.ExMapTurn3);
    }

    private static void WriteStack(Writer w, Db.ScenarioStack stack, Dictionary<Db.Id, Db.ScenarioUnitGroup> groups, IEnumerable<Db.Id> inventory)
    {
        List<Db.Id> items = [.. inventory];

        WriteUnitGroup(w, stack.StackId, groups);
        w.Count(items.Count);

        foreach (Db.Id item in items)
        {
            w.Id("ITEM_ID", item);
        }

        w.Id("STACK_ID", stack.StackId);
        w.OptionalId("SRCTMPL_ID", stack.SourceTemplateId);
        w.Id("LEADER_ID", stack.LeaderId);
        w.Bool("LEADR_ALIV", stack.LeaderAlive);
        w.Position(stack.PositionX, stack.PositionY);
        w.Int("MORALE", stack.Morale);
        w.Int("MOVE", stack.Move);
        w.Int("FACING", stack.Facing);
        w.OptionalId("BANNER", stack.BannerId);
        w.OptionalId("TOME", stack.TomeId);
        w.OptionalId("BATTLE1", stack.Battle1Id);
        w.OptionalId("BATTLE2", stack.Battle2Id);
        w.OptionalId("ARTIFACT1", stack.Artifact1Id);
        w.OptionalId("ARTIFACT2", stack.Artifact2Id);
        w.OptionalId("BOOTS", stack.BootsId);
        w.Id("OWNER", stack.OwnerId);
        w.OptionalId("INSIDE", stack.InsideId);
        w.Id("SUBRACE", stack.SubraceId);
        w.Bool("INVISIBLE", stack.Invisible);
        w.Bool("AI_IGNORE", stack.AiIgnore);
        w.Int("UPGCOUNT", stack.UpgradeCount);
        w.Int("ORDER", (int)stack.Order);
        w.OptionalId("ORDER_TARG", stack.OrderTargetId);
        w.Int("AIORDER", (int)stack.AiOrder);
        w.OptionalId("AIORDERTAR", stack.AiOrderTargetId);
        w.Int("AIPRIORITY", stack.AiPriority);
        w.Int("CREAT_LVL", stack.CreationLevel);
        w.Int("NBBATTLE", stack.NumberOfBattles);
    }

    private static void WriteStackTemplate(Writer w, Db.ScenarioStackTemplate template, IEnumerable<Db.ScenarioStackTemplateModifier> modifiers, Texts texts)
    {
        List<Db.ScenarioStackTemplateModifier> modifierList = [.. modifiers];

        w.Id("ID", template.Id);
        w.Id("OWNER", template.OwnerId);
        w.Id("LEADER", template.Leader);
        w.Int("LEADER_LVL", template.LeaderLevel);
        w.String("NAME_TXT", texts.Get(template.Id, Db.TextScenario.NameTextId));
        w.OptionalId("ORDER_TARG", template.OrderTargetId);
        w.Id("SUBRACE", template.SubraceId);
        w.Int("ORDER", (int)template.Order);

        (Db.Id? Unit, int Level)[] units =
        [
            (template.Unit0Id, template.Unit0Level), (template.Unit1Id, template.Unit1Level), (template.Unit2Id, template.Unit2Level),
            (template.Unit3Id, template.Unit3Level), (template.Unit4Id, template.Unit4Level), (template.Unit5Id, template.Unit5Level)
        ];

        for (int i = 0; i < units.Length; i++)
        {
            w.OptionalId($"UNIT_{i}", units[i].Unit);
            w.Int($"UNIT_{i}_LVL", units[i].Level);
        }

        int[] positions = [template.Position0, template.Position1, template.Position2, template.Position3, template.Position4, template.Position5];

        for (int i = 0; i < positions.Length; i++)
        {
            w.Int($"POS_{i}", positions[i]);
        }

        w.Bool("USE_FACING", template.UseFacing);
        w.Int("FACING", template.Facing);
        w.Count(modifierList.Count);

        foreach (Db.ScenarioStackTemplateModifier modifier in modifierList)
        {
            w.Int("UNIT_POS", modifier.UnitPos);
            w.Id("MODIF_ID", modifier.ModifierId);
        }

        w.Int("AIPRIORITY", template.AiPriority);
    }

    private static void WriteCity(Writer w, Db.ScenarioFortification fortification, Dictionary<Db.Id, Db.ScenarioUnitGroup> groups, Texts texts)
    {
        w.Id("CITY_ID", fortification.CityId);
        w.String("NAME_TXT", texts.Get(fortification.CityId, Db.TextScenario.NameTextId));
        w.String("DESC_TXT", texts.Get(fortification.CityId, Db.TextScenario.DescriptionTextId));
        w.Id("OWNER", fortification.OwnerId);
        w.Id("SUBRACE", fortification.SubraceId);
        w.OptionalId("STACK", fortification.Stack);
        w.Position(fortification.PositionX, fortification.PositionY);
        WriteUnitGroup(w, fortification.CityId, groups);
    }

    private static void WriteSite(Writer w, Db.ScenarioSite site, Texts texts)
    {
        w.Id("SITE_ID", site.SiteId);
        w.Int("IMG_ISO", site.ImageIso);
        w.String("IMG_INTF", site.ImageInterface ?? string.Empty);
        w.String("TXT_TITLE", texts.Get(site.SiteId, Db.TextScenario.SiteTitleTextId));
        w.String("TXT_DESC", texts.Get(site.SiteId, Db.TextScenario.SiteDescriptionTextId));
        w.Position(site.PositionX, site.PositionY);
        w.OptionalId("VISITER", site.VisiterId);
        w.Int("AIPRIORITY", site.AiPriority);
    }

    // An object without a unit group row (an empty garrison) gets an empty group: the parser reads one for every city,
    // stack and ruin.
    private static void WriteUnitGroup(Writer w, Db.Id ownerId, Dictionary<Db.Id, Db.ScenarioUnitGroup> groups)
    {
        groups.TryGetValue(ownerId, out Db.ScenarioUnitGroup? group);

        w.Id("GROUP_ID", ownerId);
        w.OptionalId("UNIT_0", group?.Unit0Id);
        w.OptionalId("UNIT_1", group?.Unit1Id);
        w.OptionalId("UNIT_2", group?.Unit2Id);
        w.OptionalId("UNIT_3", group?.Unit3Id);
        w.OptionalId("UNIT_4", group?.Unit4Id);
        w.OptionalId("UNIT_5", group?.Unit5Id);
        w.Int("POS_0", group?.Pos0 ?? -1);
        w.Int("POS_1", group?.Pos1 ?? -1);
        w.Int("POS_2", group?.Pos2 ?? -1);
        w.Int("POS_3", group?.Pos3 ?? -1);
        w.Int("POS_4", group?.Pos4 ?? -1);
        w.Int("POS_5", group?.Pos5 ?? -1);
    }

    private static void WriteEvent(
        Writer w,
        Db.ScenarioEvent scenarioEvent,
        Db.Id eventId,
        IEnumerable<Db.ScenarioEventCondition> conditions,
        IEnumerable<Db.ScenarioEventEffect> effects,
        IEnumerable<Db.ScenarioEventUnfog> unfogs,
        Texts texts)
    {
        List<Db.ScenarioEventCondition> conditionList = [.. conditions];
        List<Db.ScenarioEventEffect> effectList = [.. effects.OrderBy(effect => effect.Number)];
        List<Db.ScenarioEventUnfog> unfogList = [.. unfogs];

        w.Id("ID", eventId);
        w.String("NAME_TXT", texts.Get(eventId, Db.TextScenario.NameTextId));
        w.Bool("HUMAN", scenarioEvent.Human);
        w.Bool("DWARF", scenarioEvent.Dwarf);
        w.Bool("UNDEAD", scenarioEvent.Undead);
        w.Bool("HERETIC", scenarioEvent.Heretic);
        w.Bool("NEUTRAL", scenarioEvent.Neutral);

        if (scenarioEvent.Elf is { } elf)
        {
            w.Bool("ELF", elf);
        }

        w.Bool("VERHUMAN", scenarioEvent.VerifiedHuman);
        w.Bool("VERDWARF", scenarioEvent.VerifiedDwarf);
        w.Bool("VERUNDEAD", scenarioEvent.VerifiedUndead);
        w.Bool("VERHERETIC", scenarioEvent.VerifiedHeretic);
        w.Bool("VERNEUTRAL", scenarioEvent.VerifiedNeutral);

        if (scenarioEvent.VerifiedElf is { } verifiedElf)
        {
            w.Bool("VERELF", verifiedElf);
        }

        w.Bool("ENABLED", scenarioEvent.Enabled);
        w.Bool("OCCUR_ONCE", scenarioEvent.OccurOnce);
        w.Int("CHANCE", scenarioEvent.Chance);
        w.Int("ORDER", scenarioEvent.Order);
        w.Int("COND_QTY", conditionList.Count);

        foreach (Db.ScenarioEventCondition condition in conditionList)
        {
            WriteCondition(w, condition);
        }

        w.Int("EFFECT_QTY", effectList.Count);

        foreach (Db.ScenarioEventEffect effect in effectList)
        {
            WriteEffect(w, effect, eventId, unfogList, texts);
        }
    }

    private static void WriteCondition(Writer w, Db.ScenarioEventCondition condition)
    {
        w.Int("CATEGORY", (int)condition.Category);

        switch (condition.Category)
        {
            case Db.ScenarioEventConditionType.Frequency:
                w.Int("FREQUENCY", condition.Frequency ?? 0);
                break;
            case Db.ScenarioEventConditionType.EnteringZone:
                w.OptionalId("ID_LOC", condition.IdLocation);
                break;
            case Db.ScenarioEventConditionType.EnteringCity:
            case Db.ScenarioEventConditionType.OwningCity:
                w.OptionalId("ID_CITY", condition.IdCity);
                break;
            case Db.ScenarioEventConditionType.DestroyingStack:
                w.OptionalId("ID_STACK", condition.IdStack);
                break;
            case Db.ScenarioEventConditionType.OwningItem:
                w.OptionalId("TYPE_ITEM", condition.TypeItem);
                break;
            case Db.ScenarioEventConditionType.LeaderOwningItem:
                w.OptionalId("TYPE_ITEM", condition.TypeItem);
                w.OptionalId("ID_STACK", condition.IdStack);
                break;
            case Db.ScenarioEventConditionType.DiplomacyRelations:
                w.OptionalId("ID_PLAYER1", condition.IdPlayer1);
                w.OptionalId("ID_PLAYER2", condition.IdPlayer2);
                w.Int("DIPLOMACY", condition.Diplomacy ?? 0);
                break;
            case Db.ScenarioEventConditionType.Alliance:
                w.OptionalId("ID_PLAYER1", condition.IdPlayer1);
                w.OptionalId("ID_PLAYER2", condition.IdPlayer2);
                break;
            case Db.ScenarioEventConditionType.LootingRuin:
                w.OptionalId("ID_RUIN", condition.IdRuin);
                break;
            case Db.ScenarioEventConditionType.TransformingLand:
                w.Int("PCT_LAND", condition.PercentLand ?? 0);
                break;
            case Db.ScenarioEventConditionType.VisitingSite:
                w.OptionalId("ID_SITE", condition.IdSite);
                break;
            case Db.ScenarioEventConditionType.StackToLocation:
                w.OptionalId("ID_STACK", condition.IdStack);
                w.OptionalId("ID_LOC", condition.IdLocation);
                break;
            case Db.ScenarioEventConditionType.StackToCity:
                w.OptionalId("ID_STACK", condition.IdStack);
                w.OptionalId("ID_CITY", condition.IdCity);
                break;
            case Db.ScenarioEventConditionType.ItemToLocation:
                w.OptionalId("TYPE_ITEM", condition.TypeItem);
                w.OptionalId("ID_LOC", condition.IdLocation);
                break;
            case Db.ScenarioEventConditionType.StackExistence:
                w.OptionalId("ID_STACK", condition.IdStack);
                w.Int("MISC_INT", condition.MiscInt ?? 0);
                break;
            case Db.ScenarioEventConditionType.VariableInRange:
                w.Int("MISC_INT", condition.MiscInt ?? 0);
                w.Int("MISC_INT2", condition.MiscInt2 ?? 0);
                w.Int("MISC_INT3", condition.MiscInt3 ?? 0);
                w.Int("MISC_INT4", condition.MiscInt4 ?? 0);
                w.Int("MISC_INT5", condition.MiscInt5 ?? 0);
                w.Int("MISC_INT6", condition.MiscInt6 ?? 0);
                w.Int("MISC_INT7", condition.MiscInt7 ?? 0);
                break;
            // Gallean Upgrade: the kinds upstream's reader added (0ef9e18b), written as ScenarioFileParser reads them.
            case Db.ScenarioEventConditionType.OwningResource:
                w.Bank("BANK", condition.Bank ?? new Db.ResourceSet(0, 0, 0, 0, 0, 0));
                w.Bool("GRE", condition.GreaterOrEqual ?? false);
                break;
            case Db.ScenarioEventConditionType.GameMode:
                w.Int("MODE", condition.Mode ?? 0);
                break;
            case Db.ScenarioEventConditionType.PlayerType:
                w.Bool("AI", condition.Ai ?? false);
                break;
            case Db.ScenarioEventConditionType.VariableComparison:
                w.Int("VAR1", condition.Variable1 ?? 0);
                w.Int("VAR2", condition.Variable2 ?? 0);
                w.Int("CMP", condition.Comparison ?? 0);
                break;
            case Db.ScenarioEventConditionType.Script:
                w.StringWithLength("CODE_LEN", "CODE", condition.Code ?? string.Empty);
                w.StringWithLength("DESCR_LEN", "DESCR", condition.Description ?? string.Empty);
                break;
            default:
                throw new InvalidDataException($"Event condition category '{condition.Category}' has no .sg form.");
        }
    }

    private static void WriteEffect(Writer w, Db.ScenarioEventEffect effect, Db.Id eventId, List<Db.ScenarioEventUnfog> unfogs, Texts texts)
    {
        w.Int("CATEGORY", (int)effect.Category);
        w.Int("NUM", effect.Number);

        switch (effect.Category)
        {
            case Db.ScenarioEventEffectType.Win:
                w.Bool("WIN_SCEN", effect.WinScenario ?? false);
                w.OptionalIdIfSet("ID_PLAYER1", effect.IdPlayer1);
                break;
            case Db.ScenarioEventEffectType.CreateStack:
                w.OptionalId("ID_STKTEMP", effect.IdStackTemplate);
                w.OptionalId("ID_LOC", effect.IdLocation);
                break;
            case Db.ScenarioEventEffectType.CastSpell:
                w.OptionalId("TYPE_SPELL", effect.TypeSpell);
                w.OptionalIdIfSet("ID_PLAYER1", effect.IdPlayer1);
                break;
            case Db.ScenarioEventEffectType.CastSpellMap:
                w.OptionalId("TYPE_SPELL", effect.TypeSpell);
                w.OptionalId("ID_LOC", effect.IdLocation);
                w.OptionalIdIfSet("ID_PLAYER1", effect.IdPlayer1);
                break;
            case Db.ScenarioEventEffectType.ChangeOwner:
                w.OptionalId("ID_STACK", effect.IdStack);
                w.OptionalId("ID_PLAYER1", effect.IdPlayer1);
                w.BoolIfSet("FIRST_ONLY", effect.FirstOnly);
                w.BoolIfSet("PLAY_ANIM", effect.PlayAnim);
                break;
            case Db.ScenarioEventEffectType.MoveBeside:
                w.OptionalId("ID_STACK", effect.IdStack);
                break;
            case Db.ScenarioEventEffectType.Battle:
                w.OptionalId("ID_STACK", effect.IdStack);
                w.BoolIfSet("FIRST_ONLY", effect.FirstOnly);
                break;
            case Db.ScenarioEventEffectType.EnableEvent:
                w.OptionalId("ID_EVENT", effect.IdEvent);
                w.Bool("ENABLE", effect.Enable ?? false);
                break;
            case Db.ScenarioEventEffectType.GiveSpell:
                w.OptionalId("TYPE_SPELL", effect.TypeSpell);
                break;
            case Db.ScenarioEventEffectType.GiveItem:
                w.IntIfSet("GIVETO", effect.GiveTo);
                w.OptionalId("TYPE_ITEM", effect.TypeItem);
                break;
            case Db.ScenarioEventEffectType.MoveStack:
                w.OptionalId("ID_STKTEMP", effect.IdStackTemplate);
                w.OptionalId("ID_LOC", effect.IdLocation);
                w.BoolIfSet("BOOLVALUE", effect.BoolValue);
                break;
            case Db.ScenarioEventEffectType.Ally:
                w.OptionalId("ID_PLAYER1", effect.IdPlayer1);
                w.OptionalId("ID_PLAYER2", effect.IdPlayer2);
                w.Bool("PERMALLI", effect.PermanentAlliance ?? false);
                break;
            case Db.ScenarioEventEffectType.Diplomacy:
                w.OptionalId("ID_PLAYER1", effect.IdPlayer1);
                w.OptionalId("ID_PLAYER2", effect.IdPlayer2);
                w.Int("DIPLOMACY", effect.Diplomacy ?? 0);
                w.BoolIfSet("ENABLE", effect.Enable);
                break;
            case Db.ScenarioEventEffectType.Unfog:
                w.OptionalId("ID_LOC", effect.IdLocation);
                w.Count(unfogs.Count);

                foreach (Db.ScenarioEventUnfog unfog in unfogs)
                {
                    w.Id("EVENT_ID", unfog.EventId);
                    w.Id("PLAYER", unfog.Player);
                }

                // The audience belongs to the event, not the effect: a second unfog effect of the event repeats nothing.
                unfogs.Clear();
                w.Bool("ENABLE", effect.Enable ?? false);
                w.IntIfSet("NUMVALUE", effect.NumValue);
                break;
            case Db.ScenarioEventEffectType.RemoveMountain:
                w.OptionalId("ID_LOC", effect.IdLocation);
                break;
            case Db.ScenarioEventEffectType.RemoveLandmark:
                w.OptionalId("ID_LMARK", effect.IdLandmark);
                w.BoolIfSet("BOOLVALUE", effect.BoolValue);
                break;
            case Db.ScenarioEventEffectType.ChangeObjective:
                w.String("OBJECT_TXT", texts.Get(eventId, Db.TextScenario.ObjectiveTextId));
                break;
            case Db.ScenarioEventEffectType.Popup:
                w.String("POPUP_TXT", texts.Get(eventId, Db.TextScenario.PopupTextId, effect.Number));
                w.String("MUSIC", effect.Music ?? string.Empty);
                w.String("SOUND", effect.Sound ?? string.Empty);
                w.String("IMAGE", effect.Image ?? string.Empty);
                w.String("IMAGE2", effect.Image2 ?? string.Empty);
                w.BoolIfSet("LEFT_SIDE", effect.LeftSide);
                w.String("POPUP_SHOW", effect.PopupShow ?? "TRI");
                w.BoolIfSet("BOOLVALUE", effect.BoolValue);
                break;
            case Db.ScenarioEventEffectType.ChangeOrder:
                w.OptionalId("ID_STACK", effect.IdStack);
                w.OptionalId("ORDER_TARG", effect.OrderTarget);
                w.BoolIfSet("FIRST_ONLY", effect.FirstOnly);
                w.Int("ORDER", (int)(effect.Order ?? Db.OrderType.Normal));
                break;
            case Db.ScenarioEventEffectType.DestroyItem:
                w.OptionalId("TYPE_ITEM", effect.TypeItem);
                w.Bool("TRIG_ONLY", effect.TriggerOnly ?? false);
                break;
            case Db.ScenarioEventEffectType.RemoveStack:
                w.OptionalId("ID_STACK", effect.IdStack);
                w.Bool("FIRST_ONLY", effect.FirstOnly ?? false);
                break;
            case Db.ScenarioEventEffectType.ChangeLandmark:
                w.OptionalId("ID_LMARK", effect.IdLandmark);
                w.OptionalId("TYPE_LMARK", effect.TypeLandmark);
                break;
            case Db.ScenarioEventEffectType.ChangeTerrain:
                w.OptionalId("ID_LOC", effect.IdLocation);
                w.Int("LOOKUP", effect.Lookup ?? 0);
                w.Int("NUMVALUE", effect.NumValue ?? 0);
                break;
            case Db.ScenarioEventEffectType.ModifyVariable:
                w.Int("LOOKUP", effect.Lookup ?? 0);
                w.Int("NUMVALUE", effect.NumValue ?? 0);
                w.Int("NUMVALUE2", effect.NumValue2 ?? 0);
                break;
            default:
                throw new InvalidDataException($"Event effect category '{effect.Category}' has no .sg form.");
        }
    }

    private static IEnumerable<IGrouping<Db.Id, T>> GroupBy<T>(IEnumerable<T> rows, Func<T, Db.Id> key, IEnumerable<Db.Id> alwaysPresent)
    {
        List<Db.Id> order = [];
        Dictionary<Db.Id, List<T>> groups = [];

        foreach (Db.Id id in alwaysPresent)
        {
            if (groups.TryAdd(id, []))
            {
                order.Add(id);
            }
        }

        foreach (T row in rows)
        {
            Db.Id id = key(row);

            if (!groups.TryGetValue(id, out List<T>? list))
            {
                list = [];
                groups.Add(id, list);
                order.Add(id);
            }

            list.Add(row);
        }

        return order.Select(id => new Grouping<T>(id, groups[id]));
    }

    private static Encoding ChooseEncoding(ScenarioFileTables tables)
    {
        List<string> strings = [.. tables.TextScenarios.Select(text => text.Text ?? string.Empty)];
        Db.ScenarioInfo info = tables.ScenarioInfos.Single();
        strings.AddRange([info.Name, info.Description ?? string.Empty, info.Briefing, info.DebunkWin, info.DebunkLose ?? string.Empty, info.Creator]);
        strings.AddRange(tables.ScenarioVariables.Select(variable => variable.Name));

        int bestCodePage = ScenarioTextEncoding.DefaultCodePage;
        int bestLost = int.MaxValue;

        foreach (int codePage in CodePages)
        {
            int lost = CountLostCharacters(codePage, strings);

            if (lost < bestLost)
            {
                bestCodePage = codePage;
                bestLost = lost;
            }

            if (lost == 0)
            {
                break;
            }
        }

        return CodePagesEncodingProvider.Instance.GetEncoding(bestCodePage)!;
    }

    // Characters that don't survive an encode/decode round trip (no best-fit mapping: a best-fit 'e' for 'é' is lost too).
    private static int CountLostCharacters(int codePage, IEnumerable<string> strings)
    {
        Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage, new EncoderReplacementFallback("\0"), DecoderFallback.ReplacementFallback)!;
        int lost = 0;

        foreach (string value in strings)
        {
            string decoded = encoding.GetString(encoding.GetBytes(value));

            for (int index = 0; index < value.Length; index++)
            {
                if (index >= decoded.Length || decoded[index] != value[index])
                {
                    lost++;
                }
            }
        }

        return lost;
    }

    private sealed class Grouping<T>(Db.Id key, List<T> rows) : IGrouping<Db.Id, T>
    {
        public Db.Id Key => key;

        public IEnumerator<T> GetEnumerator() => rows.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Texts(IEnumerable<Db.TextScenario> rows)
    {
        private readonly Dictionary<(Db.Id ObjectId, string StringId, int Sequence), string> texts = BuildTexts(rows);

        public string Get(Db.Id objectId, string stringId, int sequence = 0)
        {
            return texts.TryGetValue((objectId, stringId, sequence), out string? text) ? text : string.Empty;
        }

        private static Dictionary<(Db.Id, string, int), string> BuildTexts(IEnumerable<Db.TextScenario> rows)
        {
            Dictionary<(Db.Id, string, int), string> result = [];

            foreach (Db.TextScenario row in rows)
            {
                result.TryAdd((row.IdObject, row.IdString, row.SeqNum), row.Text ?? string.Empty);
            }

            return result;
        }
    }

    private sealed class Writer(Encoding encoding)
    {
        private readonly MemoryStream buffer = new();

        public void CopyTo(Stream stream)
        {
            buffer.Position = 0;
            buffer.CopyTo(stream);
        }

        public void Name(string name)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(name);
            buffer.Write(bytes);
        }

        public void Fixed(string value, int length)
        {
            byte[] bytes = new byte[length];
            encoding.GetBytes(value, bytes);
            buffer.Write(bytes);
        }

        public void Int32(int value)
        {
            Span<byte> bytes = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            buffer.Write(bytes);
        }

        public void Bytes(byte[] bytes)
        {
            buffer.Write(bytes);
        }

        public void Count(int count)
        {
            Name("QTY_OBJS\0\0");
            Int32(count);
        }

        public void Int(string name, int value)
        {
            Name(name);
            Int32(value);
        }

        public void IntIfSet(string name, int? value)
        {
            if (value is { } set)
            {
                Int(name, set);
            }
        }

        public void Bool(string name, bool value)
        {
            Name(name);
            buffer.WriteByte(value ? (byte)1 : (byte)0);
        }

        public void BoolIfSet(string name, bool? value)
        {
            if (value is { } set)
            {
                Bool(name, set);
            }
        }

        public void String(string name, string value)
        {
            byte[] bytes = encoding.GetBytes(value);
            Name(name);
            Int32(bytes.Length + 1);
            buffer.Write(bytes);
            buffer.WriteByte(0);
        }

        // A string preceded by its own length field (script conditions: CODE_LEN + CODE); the length counts the
        // terminating zero like the string's own length prefix.
        public void StringWithLength(string lengthName, string name, string value)
        {
            Int(lengthName, encoding.GetByteCount(value) + 1);
            String(name, value);
        }

        public void Id(string name, Db.Id id)
        {
            String(name, id.Value);
        }

        public void OptionalId(string name, Db.Id? id)
        {
            String(name, id?.Value ?? EmptyId);
        }

        public void OptionalIdIfSet(string name, Db.Id? id)
        {
            if (id is not null)
            {
                OptionalId(name, id);
            }
        }

        public void Bank(string name, Db.ResourceSet bank)
        {
            String(name, $"g{bank.Gold:D4}:r{bank.InfernalMana:D4}:y{bank.LifeMana:D4}:e{bank.DeathMana:D4}:w{bank.RuneMana:D4}:b{bank.GroveMana:D4}");
        }

        public void Position(int x, int y)
        {
            Int("POS_X", x);
            Int("POS_Y", y);
        }
    }
}

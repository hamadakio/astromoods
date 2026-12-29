using AstroInventory.Core.Models;
using AstroInventory.Core.Services;

namespace AstroInventory.Core.Tests;

public sealed class ItemCatalogServiceTests
{
    [Fact]
    public void Catalog_LoadsAtLeast40Items_AndSupportsSearchAndCategoryFilter()
    {
        var catalog = new ItemCatalogService();
        Assert.True(catalog.GetAll().Count >= 40);

        var compostos = catalog.Search("composto", ItemCategory.NaturalResource);
        Assert.Contains(compostos, i => i.Id == "compound");

        var byEn = catalog.Search("hydrazine");
        Assert.Contains(byEn, i => i.Id == "hydrazine");

        var byPath = catalog.FindByAssetPath("/Game/Items/ItemTypes/Intermediates/Fuel.Fuel_C");
        Assert.NotNull(byPath);
        Assert.Equal("hydrazine", byPath.Id);

        var organicByPath = catalog.FindByAssetPath("/Game/Items/ItemTypes/Minables/Organic.Organic_C");
        Assert.NotNull(organicByPath);
        Assert.Equal("organic", organicByPath.Id);

        var rtgByPath = catalog.FindByAssetPath("/Game/Items/ItemTypes/Components/RTG_T1_IT.RTG_T1_IT_C");
        Assert.NotNull(rtgByPath);
        Assert.Equal("qt_rtg", rtgByPath.Id);

        // Verify Tier 2-4 printed items exist
        Assert.NotNull(catalog.GetById("rtg_t2"));
        Assert.NotNull(catalog.GetById("medium_battery"));
        Assert.NotNull(catalog.GetById("smelter"));
        Assert.NotNull(catalog.GetById("large_rover"));
        Assert.NotNull(catalog.GetById("large_shuttle"));
        Assert.True(catalog.GetAll().Count(i => i.Tier >= 2) >= 50);
    }
}

public sealed class JsonPresetRepositoryTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"astro_presets_{Guid.NewGuid():N}");

    [Fact]
    public async Task Repository_LoadsBuiltIn_SavesCustom_AndProtectsBuiltIn()
    {
        Directory.CreateDirectory(_tempDir);
        var userPath = Path.Combine(_tempDir, "presets.json");
        var repo = new JsonPresetRepository(userPath: userPath);

        var initial = await repo.GetAllAsync();
        Assert.True(initial.Count >= 4);
        Assert.All(initial, p => Assert.True(p.IsBuiltIn));

        var cannotDelete = await repo.DeleteAsync("kit-exploration");
        Assert.False(cannotDelete);

        var saved = await repo.SaveAsync(new KitPreset
        {
            Name = "Meu Kit Teste",
            Description = "Kit customizado",
            Entries = [new KitSlotEntry { SlotId = "main_0", ItemId = "compound", Amount = 500 }]
        });

        Assert.False(saved.IsBuiltIn);
        Assert.True(File.Exists(userPath));

        var reloadedRepo = new JsonPresetRepository(userPath: userPath);
        var reloaded = await reloadedRepo.GetByIdAsync(saved.Id);
        Assert.NotNull(reloaded);
        Assert.Equal("Meu Kit Teste", reloaded.Name);

        Assert.True(await reloadedRepo.DeleteAsync(saved.Id));
        Assert.Null(await reloadedRepo.GetByIdAsync(saved.Id));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}

public sealed class MockInventoryProviderTests
{
    [Fact]
    public async Task MockProvider_SupportsSpawn_Amount_Remove_Clear_AndUtilities()
    {
        var catalog = new ItemCatalogService();
        var provider = new MockInventoryProvider(catalog);

        var init = await provider.GetStateAsync();
        Assert.Equal(13, init.Slots.Count);

        var spawn = await provider.SpawnItemAsync(new SpawnItemRequest
        {
            ItemId = "diamond",
            Target = SpawnTarget.BackpackSlot,
            SlotId = "main_7",
            Amount = 75
        });
        Assert.True(spawn.Success);

        var afterSpawn = await provider.GetStateAsync();
        var slot7 = afterSpawn.Slots.Single(s => s.SlotId == "main_7");
        Assert.True(slot7.Occupied);
        Assert.Equal("diamond", slot7.ItemId);
        Assert.Equal(75, slot7.Amount);

        var amt = await provider.SetItemAmountAsync(new SetAmountRequest { SlotId = "main_7", Amount = 40 });
        Assert.True(amt.Success);
        Assert.Equal(40, (await provider.GetStateAsync()).Slots.Single(s => s.SlotId == "main_7").Amount);

        var bytes = await provider.ExecuteUtilityAsync(new UtilityActionRequest
        {
            Action = UtilityActionType.SetBytes,
            NumericValue = 99999
        });
        Assert.True(bytes.Success);
        Assert.Equal(99999, (await provider.GetStateAsync()).Vitals.ResearchBytes);

        var addBytes = await provider.ExecuteUtilityAsync(new UtilityActionRequest
        {
            Action = UtilityActionType.AddBytes,
            NumericValue = 1001
        });
        Assert.True(addBytes.Success);
        Assert.Equal(101000, (await provider.GetStateAsync()).Vitals.ResearchBytes);

        Assert.True((await provider.RemoveSlotItemAsync("main_7")).Success);
        Assert.False((await provider.GetStateAsync()).Slots.Single(s => s.SlotId == "main_7").Occupied);

        Assert.True((await provider.ClearBackpackAsync(new ClearBackpackRequest { IncludeAux = true, IncludeTerrainTool = false })).Success);
        var afterClear = await provider.GetStateAsync();
        Assert.All(afterClear.Slots.Where(s => s.Group != SlotGroup.TerrainTool), s => Assert.False(s.Occupied));

        var spawnLarge = await provider.SpawnItemAsync(new SpawnItemRequest { ItemId = "large_rover", Target = SpawnTarget.FirstFreeSlot });
        Assert.True(spawnLarge.Success);
        Assert.Contains("próximo ao jogador", spawnLarge.Message);
        Assert.All((await provider.GetStateAsync()).Slots.Where(s => s.Group != SlotGroup.TerrainTool), s => Assert.False(s.Occupied));

        var missions = await provider.GetMissionsAsync();
        Assert.True(missions.ActiveCount >= 1);
        var activeId = missions.Missions.First(m => m.Status == MissionStatus.Active).MissionId;
        Assert.True((await provider.CompleteMissionAsync(activeId)).Success);
        Assert.Equal(MissionStatus.Completed, (await provider.GetMissionsAsync()).Missions.Single(m => m.MissionId == activeId).Status);
    }
}

public sealed class JsonAssemblyRepositoryTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"astro_asm_{Guid.NewGuid():N}");

    [Fact]
    public async Task Repository_ValidatesBuiltInCatalogRefs_AndPersistsCustom()
    {
        Directory.CreateDirectory(_tempDir);
        var userPath = Path.Combine(_tempDir, "assemblies.json");
        var catalog = new ItemCatalogService();
        var repo = new JsonAssemblyRepository(userPath: userPath);

        var builtIns = await repo.GetAllAsync();
        Assert.True(builtIns.Count >= 6);
        foreach (var asm in builtIns)
        {
            Assert.NotNull(catalog.GetById(asm.Root.ItemId));
            foreach (var ch in asm.Root.Children)
            {
                Assert.NotNull(catalog.GetById(ch.ItemId));
                if (!string.IsNullOrEmpty(ch.FillAllSubslotsWithItemId))
                    Assert.NotNull(catalog.GetById(ch.FillAllSubslotsWithItemId));
            }
        }

        Assert.False(await repo.DeleteAsync("assembly-hydrazine-platform"));

        var saved = await repo.SaveAsync(new AssemblyBlueprint
        {
            Name = "Custom Test",
            Root = new AssemblyNode
            {
                ItemId = "platform_large_b",
                Children = [new AssemblyNode { ItemId = "medium_storage", FillAllSubslotsWithItemId = "compound" }]
            }
        });
        Assert.False(saved.IsBuiltIn);
        Assert.NotNull(await new JsonAssemblyRepository(userPath: userPath).GetByIdAsync(saved.Id));
        Assert.True(await repo.DeleteAsync(saved.Id));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}

public sealed class MissionCatalogServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"astro_mcat_{Guid.NewGuid():N}");

    [Fact]
    public void MissionCatalog_ClassifiesChains_OrdersTopologically_ResolvesItems_AndPersistsCache()
    {
        Directory.CreateDirectory(_tempDir);
        var cachePath = Path.Combine(_tempDir, "missions-cache.json");
        var itemCatalog = new ItemCatalogService();
        var service = new MissionCatalogService(itemCatalog, cachePath);

        var liveDoc = new MissionCatalogDocument
        {
            Source = "UnitTest",
            Missions =
            [
                new MissionCatalogEntry
                {
                    MissionId = "Trailhead01_Step3",
                    Title = "Etapa 3: Combustível",
                    Description = "Produza Hidrazina.",
                    LogPriority = 3,
                    ByteReward = 2000,
                    PrerequisiteIds = ["Trailhead01_Step2"],
                    NextMissionIds = [],
                    Objectives =
                    [
                        new MissionObjectiveInfo
                        {
                            Description = "Criar Hidrazina",
                            Goal = 1,
                            ObjectiveType = "CreateItem",
                            Planet = "Terran",
                            TargetItems =
                            [
                                new MissionItemRef
                                {
                                    AssetPath = "/Game/Items/ItemTypes/Intermediates/Fuel.Fuel_C",
                                    DisplayName = "Fuel"
                                }
                            ]
                        }
                    ],
                    RewardItems =
                    [
                        new MissionItemRef
                        {
                            AssetPath = "/Game/Items/ItemTypes/Components/RTG_T1_IT.RTG_T1_IT_C",
                            DisplayName = "RTG_T1",
                            Quantity = 2
                        }
                    ],
                    ResearchRewards =
                    [
                        new MissionItemRef
                        {
                            AssetPath = "/Game/Components_Small/SmallCanister.SmallCanister_C",
                            DisplayName = "Small Canister"
                        }
                    ]
                },
                new MissionCatalogEntry
                {
                    MissionId = "Trailhead01_Step1",
                    Title = "Etapa 1: Início",
                    Description = "Chegue em Sylva.",
                    LogPriority = 1,
                    ByteReward = 500,
                    PrerequisiteIds = [],
                    NextMissionIds = ["Trailhead01_Step2"]
                },
                new MissionCatalogEntry
                {
                    MissionId = "Trailhead01_Step2",
                    Title = "Etapa 2: Energia",
                    Description = "Conecte à energia.",
                    LogPriority = 2,
                    ByteReward = 1000,
                    PrerequisiteIds = ["Trailhead01_Step1"],
                    NextMissionIds = ["Trailhead01_Step3"]
                },
                new MissionCatalogEntry
                {
                    MissionId = "Snails001",
                    Title = "Aventura de Caracol",
                    Description = "Encontre o primeiro Galastropode.",
                    LogPriority = 1,
                    ByteReward = 750
                },
                new MissionCatalogEntry
                {
                    MissionId = "Rails001",
                    Title = "Trilhos de Sylva",
                    Description = "Conecte postes ferroviários.",
                    LogPriority = 1,
                    ByteReward = 800
                },
                new MissionCatalogEntry
                {
                    MissionId = "Vehicle10",
                    Title = "Comboio Pesado",
                    Description = "Use um rover grande.",
                    LogPriority = 2
                },
                new MissionCatalogEntry
                {
                    MissionId = "Vehicle2",
                    Title = "Primeiro Buggy",
                    Description = "Imprima um buggy.",
                    LogPriority = 1
                }
            ]
        };

        service.UpdateFromLiveCatalog(liveDoc);
        Assert.True(service.HasLiveGameCatalog);
        Assert.True(File.Exists(cachePath));

        // Verify reload from cache
        var reloaded = new MissionCatalogService(itemCatalog, cachePath);
        Assert.True(reloaded.HasLiveGameCatalog);

        var raw = new MissionsSnapshot
        {
            Mode = OperationMode.Realtime,
            Missions =
            [
                new MissionInfo { MissionId = "Trailhead01_Step1", Status = MissionStatus.Completed },
                new MissionInfo { MissionId = "Trailhead01_Step2", Status = MissionStatus.Active }
            ]
        };

        var enriched = reloaded.EnrichSnapshot(raw, includeCatalogAvailable: true);
        Assert.True(enriched.CatalogLoaded);
        Assert.Equal(1, enriched.CompletedCount);
        Assert.Equal(1, enriched.ActiveCount);
        Assert.True(enriched.AvailableCount >= 5);

        var step1 = enriched.Missions.Single(m => m.MissionId == "Trailhead01_Step1");
        var step2 = enriched.Missions.Single(m => m.MissionId == "Trailhead01_Step2");
        var step3 = enriched.Missions.Single(m => m.MissionId == "Trailhead01_Step3");

        Assert.Equal("Linha Principal", step1.ChainName);
        Assert.True(step1.ChainOrder < step2.ChainOrder);
        Assert.True(step2.ChainOrder < step3.ChainOrder);
        Assert.True(step2.PrerequisitesMet); // Step1 is Completed
        Assert.False(step3.PrerequisitesMet); // Step2 is only Active

        // Verify item resolution through IItemCatalogService
        Assert.Equal("Hidrazina", step3.Objectives[0].TargetItems[0].DisplayName);
        Assert.Equal("hydrazine", step3.Objectives[0].TargetItems[0].ItemId);
        Assert.Equal("Criar", step3.Objectives[0].ObjectiveType);
        Assert.Equal("Sylva", step3.Objectives[0].Planet);
        Assert.Equal("QT-RTG", step3.RewardItems[0].DisplayName);
        Assert.Equal(2, step3.RewardItems[0].Quantity);

        // Verify chain classifications
        Assert.Equal("Galastropodes (Caracóis)", enriched.Missions.Single(m => m.MissionId == "Snails001").ChainName);
        Assert.Equal("Ferrovia (Trens)", enriched.Missions.Single(m => m.MissionId == "Rails001").ChainName);
        var v2 = enriched.Missions.Single(m => m.MissionId == "Vehicle2");
        var v10 = enriched.Missions.Single(m => m.MissionId == "Vehicle10");
        Assert.Equal("Veículos & Rovers", v2.ChainName);
        Assert.True(v2.ChainOrder < v10.ChainOrder);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}

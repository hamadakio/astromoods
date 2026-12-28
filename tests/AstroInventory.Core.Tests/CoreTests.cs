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
    }
}

using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IMissionCatalogService
{
    int Count { get; }
    bool HasLiveGameCatalog { get; }
    MissionCatalogEntry? GetById(string missionId);
    IReadOnlyList<MissionCatalogEntry> GetAll();
    void UpdateFromLiveCatalog(MissionCatalogDocument doc);
    MissionsSnapshot EnrichSnapshot(MissionsSnapshot rawSnapshot, bool includeCatalogAvailable = true);
}

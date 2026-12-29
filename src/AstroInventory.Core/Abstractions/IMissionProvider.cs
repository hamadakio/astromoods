using AstroInventory.Core.Models;

namespace AstroInventory.Core.Abstractions;

public interface IMissionProvider
{
    Task<MissionsSnapshot> GetMissionsAsync(CancellationToken ct = default);
    Task<CommandResult> CompleteMissionAsync(string missionId, CancellationToken ct = default);
    Task<CommandResult> ActivateMissionAsync(string missionId, CancellationToken ct = default);
    Task<CommandResult> ClaimMissionRewardAsync(string missionId, CancellationToken ct = default);
    Task<CommandResult> CompleteAllMissionsAsync(CancellationToken ct = default);
}

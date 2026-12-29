using AstroInventory.Core.Models;
using AstroInventory.WebApi.Services;

namespace AstroInventory.WebApi.Endpoints;

public static class ApiEndpoints
{
    public sealed record SetModeBody(OperationMode Mode);
    public sealed record SavePresetFromCurrentBody(string Name, string? Description, string? Icon, bool ClearBeforeApply);
    public sealed record LoadSaveBody(string FilePath);
    public sealed record CreateBackupBody(string? FilePath, string? Summary);
    public sealed record RestoreBackupBody(string SavePath, string BackupPath);

    public static void MapAstroInventoryEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        // --- Session & Real-time SSE fallback ---
        api.MapGet("/session", async (InventorySessionService session, CancellationToken ct) =>
            Results.Ok(await session.GetSessionStatusAsync(ct)));

        api.MapPost("/session/mode", async (SetModeBody body, InventorySessionService session, CancellationToken ct) =>
            Results.Ok(await session.SetModeAsync(body.Mode, ct)));

        api.MapGet("/events", async (HttpContext ctx, InventorySessionService session) =>
        {
            ctx.Response.Headers.Append("Content-Type", "text/event-stream");
            ctx.Response.Headers.Append("Cache-Control", "no-cache");
            ctx.Response.Headers.Append("Connection", "keep-alive");

            var (id, reader) = session.SubscribeSse();
            try
            {
                var init = await session.GetSessionStatusAsync(ctx.RequestAborted);
                var initJson = System.Text.Json.JsonSerializer.Serialize(init, new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                    Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
                });
                await ctx.Response.WriteAsync($"event: SessionInit\ndata: {initJson}\n\n", ctx.RequestAborted);
                await ctx.Response.Body.FlushAsync(ctx.RequestAborted);

                await foreach (var ev in reader.ReadAllAsync(ctx.RequestAborted))
                {
                    await ctx.Response.WriteAsync($"event: {ev.EventName}\ndata: {ev.JsonPayload}\n\n", ctx.RequestAborted);
                    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                }
            }
            catch (OperationCanceledException)
            {
                // Client disconnected normally
            }
            finally
            {
                session.UnsubscribeSse(id);
            }
        });

        // --- Inventory ---
        api.MapGet("/inventory", async (InventorySessionService session, CancellationToken ct) =>
            Results.Ok(await session.ActiveProvider.GetStateAsync(ct)));

        api.MapPost("/inventory/refresh", async (InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveMode == OperationMode.Realtime)
            {
                await session.RealtimeProvider.RefreshHeartbeatFromDiskAsync(ct);
                await session.RealtimeProvider.RefreshStateFromDiskAsync(ct);
                _ = await session.RealtimeProvider.RequestRefreshAsync(ct);
            }
            return Results.Ok(await session.ActiveProvider.GetStateAsync(ct));
        });

        api.MapPost("/inventory/spawn", async (SpawnItemRequest req, InventorySessionService session, CancellationToken ct) =>
        {
            var res = await session.ActiveProvider.SpawnItemAsync(req, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        api.MapDelete("/inventory/slots/{slotId}", async (string slotId, InventorySessionService session, CancellationToken ct) =>
        {
            var res = await session.ActiveProvider.RemoveSlotItemAsync(slotId, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        api.MapPost("/inventory/clear", async (ClearBackpackRequest req, InventorySessionService session, CancellationToken ct) =>
        {
            var res = await session.ActiveProvider.ClearBackpackAsync(req, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        api.MapPost("/inventory/slots/{slotId}/amount", async (string slotId, SetAmountRequest req, InventorySessionService session, CancellationToken ct) =>
        {
            req.SlotId = slotId;
            var res = await session.ActiveProvider.SetItemAmountAsync(req, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        api.MapPost("/inventory/utility", async (UtilityActionRequest req, InventorySessionService session, CancellationToken ct) =>
        {
            var res = await session.ActiveProvider.ExecuteUtilityAsync(req, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        api.MapPost("/inventory/apply-kit/{presetId}", async (
            string presetId,
            AstroInventory.Core.Abstractions.IPresetRepository presets,
            InventorySessionService session,
            CancellationToken ct) =>
        {
            var preset = await presets.GetByIdAsync(presetId, ct);
            if (preset is null)
            {
                return Results.NotFound(new { message = $"Kit '{presetId}' não encontrado." });
            }

            var res = await session.ActiveProvider.ApplyKitAsync(preset, ct);
            session.NotifyCommandExecuted(res);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result = res, state });
        });

        // --- Catalog ---
        api.MapGet("/catalog", (string? q, ItemCategory? category, AstroInventory.Core.Abstractions.IItemCatalogService catalog) =>
            Results.Ok(new
            {
                gameVersion = catalog.GameVersion,
                items = catalog.Search(q, category)
            }));

        // --- Presets ---
        api.MapGet("/presets", async (AstroInventory.Core.Abstractions.IPresetRepository presets, CancellationToken ct) =>
            Results.Ok(await presets.GetAllAsync(ct)));

        api.MapPost("/presets", async (KitPreset preset, AstroInventory.Core.Abstractions.IPresetRepository presets, CancellationToken ct) =>
        {
            var saved = await presets.SaveAsync(preset, ct);
            return Results.Ok(saved);
        });

        api.MapPost("/presets/from-current", async (
            SavePresetFromCurrentBody body,
            AstroInventory.Core.Abstractions.IPresetRepository presets,
            InventorySessionService session,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name))
            {
                return Results.BadRequest(new { message = "Informe um nome para o kit." });
            }

            var state = await session.ActiveProvider.GetStateAsync(ct);
            var entries = state.Slots
                .Where(s => s.Occupied && !string.IsNullOrWhiteSpace(s.ItemId))
                .Select(s => new KitSlotEntry
                {
                    SlotId = s.SlotId,
                    ItemId = s.ItemId!,
                    Amount = s.Amount > 0 ? s.Amount : null
                })
                .ToList();

            if (entries.Count == 0)
            {
                return Results.BadRequest(new { message = "A mochila está vazia. Adicione itens antes de salvar como kit." });
            }

            var saved = await presets.SaveAsync(new KitPreset
            {
                Name = body.Name,
                Description = body.Description ?? $"Kit salvo com {entries.Count} item(ns).",
                Icon = body.Icon ?? "kit",
                ClearBeforeApply = body.ClearBeforeApply,
                Entries = entries
            }, ct);

            return Results.Ok(saved);
        });

        api.MapDelete("/presets/{id}", async (string id, AstroInventory.Core.Abstractions.IPresetRepository presets, CancellationToken ct) =>
        {
            var deleted = await presets.DeleteAsync(id, ct);
            return deleted
                ? Results.Ok(new { deleted = true })
                : Results.BadRequest(new { deleted = false, message = "Não é possível remover kits padrão ou kit não encontrado." });
        });

        // --- Offline Saves & Mandatory Backups ---
        api.MapGet("/saves", (AstroInventory.SaveEditor.Discovery.SaveDiscoveryService discovery) =>
            Results.Ok(new
            {
                steamDirectory = AstroInventory.SaveEditor.Discovery.SteamSaveLocator.GetDefaultDirectory(),
                saves = discovery.DiscoverAll()
            }));

        api.MapPost("/saves/load", async (LoadSaveBody body, InventorySessionService session, CancellationToken ct) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(body.FilePath) || !File.Exists(body.FilePath))
                {
                    return Results.BadRequest(new { message = "Arquivo .savegame não encontrado." });
                }

                var state = await session.OfflineProvider.LoadSaveAsync(body.FilePath, ct);
                var status = await session.SetModeAsync(OperationMode.Offline, ct);
                var backups = await session.OfflineProvider.ListBackupsAsync(body.FilePath, ct);
                return Results.Ok(new { state, session = status, backups });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { message = $"Erro ao carregar save: {ex.Message}" });
            }
        });

        api.MapPost("/saves/save", async (CreateBackupBody? body, InventorySessionService session, CancellationToken ct) =>
        {
            try
            {
                var (result, backup) = await session.OfflineProvider.SaveChangesAsync(body?.Summary, ct);
                session.NotifyCommandExecuted(result);
                var state = await session.OfflineProvider.GetStateAsync(ct);
                var backups = await session.OfflineProvider.ListBackupsAsync(null, ct);
                return Results.Ok(new { result, backup, state, backups });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { message = $"Erro ao gravar save: {ex.Message}" });
            }
        });

        api.MapGet("/saves/backups", async (string? filePath, InventorySessionService session, CancellationToken ct) =>
            Results.Ok(await session.OfflineProvider.ListBackupsAsync(filePath, ct)));

        api.MapPost("/saves/backups", async (CreateBackupBody? body, InventorySessionService session, CancellationToken ct) =>
        {
            try
            {
                var backup = await session.OfflineProvider.CreateManualBackupAsync(body?.FilePath, body?.Summary, ct);
                var backups = await session.OfflineProvider.ListBackupsAsync(body?.FilePath, ct);
                return Results.Ok(new { backup, backups, message = $"Backup criado: {backup.BackupFileName}" });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { message = $"Erro ao criar backup: {ex.Message}" });
            }
        });

        api.MapPost("/saves/restore", async (RestoreBackupBody body, InventorySessionService session, CancellationToken ct) =>
        {
            try
            {
                var safetyBackup = await session.OfflineProvider.RestoreBackupAsync(body.SavePath, body.BackupPath, ct);
                var backups = await session.OfflineProvider.ListBackupsAsync(body.SavePath, ct);
                var state = await session.OfflineProvider.GetStateAsync(ct);
                return Results.Ok(new
                {
                    message = $"Backup restaurado! Estado anterior salvo em {safetyBackup.BackupFileName}.",
                    safetyBackup,
                    backups,
                    state
                });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { message = $"Erro ao restaurar backup: {ex.Message}" });
            }
        });

        // --- Missions (Realtime + Offline v53 + Demo) ---
        api.MapGet("/missions", async (InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveProvider is AstroInventory.Core.Abstractions.IMissionProvider mp)
                return Results.Ok(await mp.GetMissionsAsync(ct));

            return Results.Ok(new MissionsSnapshot
            {
                Mode = session.ActiveMode,
                DiagnosticNote = "Provedor atual não suporta missões."
            });
        });

        api.MapPost("/missions/{missionId}/complete", async (string missionId, InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveProvider is not AstroInventory.Core.Abstractions.IMissionProvider mp)
                return Results.BadRequest(new { message = "Modo atual não suporta missões." });

            var result = await mp.CompleteMissionAsync(missionId, ct);
            session.NotifyCommandExecuted(result);
            var missions = await mp.GetMissionsAsync(ct);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result, missions, state });
        });

        api.MapPost("/missions/{missionId}/activate", async (string missionId, InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveProvider is not AstroInventory.Core.Abstractions.IMissionProvider mp)
                return Results.BadRequest(new { message = "Modo atual não suporta missões." });

            var result = await mp.ActivateMissionAsync(missionId, ct);
            session.NotifyCommandExecuted(result);
            var missions = await mp.GetMissionsAsync(ct);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result, missions, state });
        });

        api.MapPost("/missions/{missionId}/claim", async (string missionId, InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveProvider is not AstroInventory.Core.Abstractions.IMissionProvider mp)
                return Results.BadRequest(new { message = "Modo atual não suporta missões." });

            var result = await mp.ClaimMissionRewardAsync(missionId, ct);
            session.NotifyCommandExecuted(result);
            var missions = await mp.GetMissionsAsync(ct);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result, missions, state });
        });

        api.MapPost("/missions/complete-all", async (InventorySessionService session, CancellationToken ct) =>
        {
            if (session.ActiveProvider is not AstroInventory.Core.Abstractions.IMissionProvider mp)
                return Results.BadRequest(new { message = "Modo atual não suporta missões." });

            var result = await mp.CompleteAllMissionsAsync(ct);
            session.NotifyCommandExecuted(result);
            var missions = await mp.GetMissionsAsync(ct);
            var state = await session.ActiveProvider.GetStateAsync(ct);
            return Results.Ok(new { result, missions, state });
        });

        // --- Assemblies (Recursive multi-layer structures) ---
        api.MapGet("/assemblies", async (AstroInventory.Core.Abstractions.IAssemblyRepository repo, CancellationToken ct) =>
            Results.Ok(await repo.GetAllAsync(ct)));

        api.MapPost("/assemblies", async (AssemblyBlueprint blueprint, AstroInventory.Core.Abstractions.IAssemblyRepository repo, CancellationToken ct) =>
        {
            try
            {
                var saved = await repo.SaveAsync(blueprint, ct);
                return Results.Ok(saved);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        api.MapDelete("/assemblies/{id}", async (string id, AstroInventory.Core.Abstractions.IAssemblyRepository repo, CancellationToken ct) =>
        {
            var deleted = await repo.DeleteAsync(id, ct);
            return deleted
                ? Results.Ok(new { deleted = true })
                : Results.BadRequest(new { deleted = false, message = "Não é possível remover montagens padrão." });
        });

        api.MapPost("/assemblies/{id}/spawn", async (
            string id,
            AstroInventory.Core.Abstractions.IAssemblyRepository repo,
            InventorySessionService session,
            CancellationToken ct) =>
        {
            var asm = await repo.GetByIdAsync(id, ct);
            if (asm is null)
                return Results.NotFound(new { message = $"Montagem '{id}' não encontrada." });

            if (session.ActiveMode == OperationMode.Realtime)
            {
                var res = await session.RealtimeProvider.SpawnAssemblyAsync(asm, ct);
                session.NotifyCommandExecuted(res);
                return Results.Ok(new { result = res });
            }

            if (session.ActiveMode == OperationMode.Demo)
            {
                var childCount = asm.Root.Children?.Count ?? 0;
                var res = new CommandResult(Guid.NewGuid().ToString(), true, $"[Demo] Montagem '{asm.Name}' simulada ({childCount} módulo(s) acoplado(s)).");
                session.NotifyCommandExecuted(res);
                return Results.Ok(new { result = res });
            }

            return Results.Ok(new
            {
                result = new CommandResult(
                    Guid.NewGuid().ToString(),
                    false,
                    "Instanciar objetos montados requer o Modo Tempo Real (UE4SS).",
                    "REALTIME_ONLY")
            });
        });

        api.MapPost("/assemblies/spawn-custom", async (
            AssemblyBlueprint blueprint,
            InventorySessionService session,
            CancellationToken ct) =>
        {
            if (session.ActiveMode == OperationMode.Realtime)
            {
                var res = await session.RealtimeProvider.SpawnAssemblyAsync(blueprint, ct);
                session.NotifyCommandExecuted(res);
                return Results.Ok(new { result = res });
            }

            if (session.ActiveMode == OperationMode.Demo)
            {
                var childCount = blueprint.Root.Children?.Count ?? 0;
                var res = new CommandResult(Guid.NewGuid().ToString(), true, $"[Demo] Montagem personalizada '{blueprint.Name}' simulada ({childCount} módulo(s)).");
                session.NotifyCommandExecuted(res);
                return Results.Ok(new { result = res });
            }

            return Results.Ok(new
            {
                result = new CommandResult(
                    Guid.NewGuid().ToString(),
                    false,
                    "Instanciar objetos montados requer o Modo Tempo Real (UE4SS).",
                    "REALTIME_ONLY")
            });
        });
    }
}

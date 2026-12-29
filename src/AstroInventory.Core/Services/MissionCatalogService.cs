using System.Text.Json;
using System.Text.RegularExpressions;
using AstroInventory.Core.Abstractions;
using AstroInventory.Core.Models;

namespace AstroInventory.Core.Services;

public sealed partial class MissionCatalogService : IMissionCatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private static readonly Dictionary<string, string> ObjectiveTypeLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0"] = "Coletar",
        ["HarvestResource"] = "Coletar",
        ["1"] = "Imprimir",
        ["PrintItem"] = "Imprimir",
        ["2"] = "Acoplar",
        ["SlotItem"] = "Acoplar",
        ["3"] = "Criar",
        ["CreateItem"] = "Criar",
        ["4"] = "Energizar",
        ["PowerItem"] = "Energizar",
        ["5"] = "Carregar",
        ["FullyChargeItem"] = "Carregar",
        ["6"] = "Encher",
        ["FillItem"] = "Encher",
        ["7"] = "Pousar",
        ["PlanetFall"] = "Pousar",
        ["8"] = "Encontrar Portal",
        ["FindGateChamber"] = "Encontrar Portal",
        ["9"] = "Ativar Portal",
        ["ActivateGateChamber"] = "Ativar Portal",
        ["10"] = "Encontrar Núcleo",
        ["FindGateEngine"] = "Encontrar Núcleo",
        ["11"] = "Ativar Núcleo",
        ["ActivateGateEngine"] = "Ativar Núcleo",
        ["12"] = "Objetivo",
        ["Custom"] = "Objetivo",
        ["13"] = "Conectar Energia",
        ["ConnectToPower"] = "Conectar Energia",
        ["14"] = "Braço Automático",
        ["SlottedByAutoArm"] = "Braço Automático",
        ["15"] = "Posicionar",
        ["ItemPlaced"] = "Posicionar",
        ["16"] = "Enigma",
        ["PuzzleSolved"] = "Enigma",
        ["17"] = "Desbloquear",
        ["CatalogUnlock"] = "Desbloquear",
        ["18"] = "Bytes",
        ["BytesReached"] = "Bytes",
        ["19"] = "Pesquisar",
        ["ResearchCompleted"] = "Pesquisar",
        ["20"] = "Usar",
        ["ItemUsed"] = "Usar",
        ["21"] = "Possuir",
        ["ItemExists"] = "Possuir",
        ["22"] = "Conectar O₂",
        ["ConnectToOxygen"] = "Conectar O₂",
        ["23"] = "Acoplar na Ferramenta",
        ["SlotInDeformTool"] = "Acoplar na Ferramenta",
        ["24"] = "Explodir",
        ["ExplodeItem"] = "Explodir",
        ["25"] = "Drenar",
        ["DrainItem"] = "Drenar",
        ["26"] = "Consumir",
        ["ConsumeItem"] = "Consumir",
        ["27"] = "Pegar",
        ["ItemPickedUp"] = "Pegar",
        ["28"] = "Remover",
        ["ItemDoesntExist"] = "Remover",
        ["29"] = "Conectar Trilho",
        ["RailPostConnection"] = "Conectar Trilho",
        ["30"] = "Evento LTE",
        ["BeginLTE"] = "Evento LTE",
        ["31"] = "Enviar",
        ["SendEvent"] = "Enviar",
        ["32"] = "Ativar",
        ["ItemActivated"] = "Ativar"
    };

    private static readonly Dictionary<string, string> PlanetLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0"] = "",
        ["None"] = "",
        ["1"] = "Sylva",
        ["Terran"] = "Sylva",
        ["Sylva"] = "Sylva",
        ["2"] = "Desolo",
        ["TerranMoon"] = "Desolo",
        ["Desolo"] = "Desolo",
        ["3"] = "Calidor",
        ["Arid"] = "Calidor",
        ["Calidor"] = "Calidor",
        ["4"] = "Vesania",
        ["Exotic"] = "Vesania",
        ["Vesania"] = "Vesania",
        ["5"] = "Novus",
        ["ExoticMoon"] = "Novus",
        ["Novus"] = "Novus",
        ["6"] = "Glacio",
        ["Tundra"] = "Glacio",
        ["Glacio"] = "Glacio",
        ["7"] = "Atrox",
        ["Radiated"] = "Atrox",
        ["Atrox"] = "Atrox",
        ["8"] = "Aeoluz",
        ["Aeoluz"] = "Aeoluz"
    };

    private static readonly Dictionary<string, string> DeliveryTypeLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0"] = "Entrega via Plataforma",
        ["SupplyDrop"] = "Entrega via Plataforma",
        ["1"] = "Entrega via Fenda",
        ["Rift"] = "Entrega via Fenda"
    };

    private sealed record ChainMetadata(string ChainId, string ChainName, int DisplayOrder, int OrderInChain, int TotalInChain);

    private readonly object _lock = new();
    private readonly IItemCatalogService _itemCatalog;
    private readonly string _cacheFilePath;
    private readonly Dictionary<string, MissionCatalogEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ChainMetadata> _chainMeta = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasLiveGameCatalog;

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    public bool HasLiveGameCatalog
    {
        get { lock (_lock) return _hasLiveGameCatalog; }
    }

    public MissionCatalogService(IItemCatalogService itemCatalog, string? cacheFilePathOverride = null)
    {
        _itemCatalog = itemCatalog;
        var hasOverride = !string.IsNullOrWhiteSpace(cacheFilePathOverride);
        _cacheFilePath = hasOverride
            ? Path.GetFullPath(cacheFilePathOverride!)
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AstroInventory",
                "missions-catalog-cache.json");

        LoadBaseline();
        LoadCacheFile(_cacheFilePath);

        if (!hasOverride)
        {
            var ipcCatalogPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AstroInventory",
                "ipc",
                "missions-catalog.json");
            if (File.Exists(ipcCatalogPath))
            {
                TryLoadLiveFile(ipcCatalogPath);
            }
        }

        lock (_lock)
        {
            RebuildChainIndex();
        }
    }

    public MissionCatalogEntry? GetById(string missionId)
    {
        if (string.IsNullOrWhiteSpace(missionId)) return null;
        lock (_lock)
        {
            return _entries.TryGetValue(missionId, out var entry) ? CloneEntry(entry) : null;
        }
    }

    public IReadOnlyList<MissionCatalogEntry> GetAll()
    {
        lock (_lock)
        {
            return _entries.Values
                .OrderBy(e => _chainMeta.TryGetValue(e.MissionId, out var m) ? m.DisplayOrder : 99)
                .ThenBy(e => _chainMeta.TryGetValue(e.MissionId, out var m) ? m.OrderInChain : 9999)
                .ThenBy(e => e.MissionId, NaturalStringComparer.Instance)
                .Select(CloneEntry)
                .ToList();
        }
    }

    public void UpdateFromLiveCatalog(MissionCatalogDocument doc)
    {
        if (doc?.Missions is null || doc.Missions.Count == 0) return;

        var normalizedList = new List<MissionCatalogEntry>(doc.Missions.Count);
        foreach (var raw in doc.Missions)
        {
            if (string.IsNullOrWhiteSpace(raw.MissionId)) continue;
            normalizedList.Add(NormalizeEntry(raw));
        }

        if (normalizedList.Count == 0) return;

        MissionCatalogDocument cacheDoc;
        lock (_lock)
        {
            foreach (var entry in normalizedList)
            {
                _entries[entry.MissionId] = entry;
            }
            _hasLiveGameCatalog = true;
            RebuildChainIndex();

            cacheDoc = new MissionCatalogDocument
            {
                SchemaVersion = 1,
                CapturedAtUtc = doc.CapturedAtUtc == default ? DateTimeOffset.UtcNow : doc.CapturedAtUtc,
                Source = string.IsNullOrWhiteSpace(doc.Source) ? "UE4SS_LiveGame" : doc.Source,
                Missions = _entries.Values
                    .Where(e => !IsDemoOnly(e))
                    .Select(CloneEntry)
                    .ToList()
            };
        }

        SaveCacheAtomic(cacheDoc);
    }

    public MissionsSnapshot EnrichSnapshot(MissionsSnapshot rawSnapshot, bool includeCatalogAvailable = true)
    {
        var isDemo = rawSnapshot.Mode == OperationMode.Demo;
        var completedIds = new HashSet<string>(
            rawSnapshot.Missions
                .Where(m => m.Status == MissionStatus.Completed && !string.IsNullOrWhiteSpace(m.MissionId))
                .Select(m => m.MissionId),
            StringComparer.OrdinalIgnoreCase);

        List<MissionInfo> enriched;
        bool catalogLoaded;
        int catalogCount;
        List<MissionChainSummary> chains;

        lock (_lock)
        {
            catalogLoaded = _hasLiveGameCatalog;
            catalogCount = _entries.Values.Count(e => isDemo || !IsDemoOnly(e));

            var byId = new Dictionary<string, MissionInfo>(StringComparer.OrdinalIgnoreCase);

            // 1) Enrich existing snapshot missions
            foreach (var raw in rawSnapshot.Missions)
            {
                if (string.IsNullOrWhiteSpace(raw.MissionId)) continue;
                var info = BuildEnrichedMission(raw, completedIds);
                byId[info.MissionId] = info;
            }

            // 2) Add missing catalog entries as Available
            if (includeCatalogAvailable)
            {
                foreach (var entry in _entries.Values)
                {
                    if (!isDemo && IsDemoOnly(entry)) continue;
                    if (byId.ContainsKey(entry.MissionId)) continue;

                    var pseudoRaw = new MissionInfo
                    {
                        MissionId = entry.MissionId,
                        Title = entry.Title,
                        Status = MissionStatus.Available,
                        ByteReward = entry.ByteReward,
                        ThemeName = entry.ThemeName
                    };
                    byId[entry.MissionId] = BuildEnrichedMission(pseudoRaw, completedIds);
                }
            }

            // Ensure chain totals reflect the visible snapshot when needed
            enriched = byId.Values
                .OrderBy(m => GetChainDisplayOrder(m.ChainId))
                .ThenBy(m => m.ChainOrder > 0 ? m.ChainOrder : int.MaxValue)
                .ThenBy(m => m.MissionId, NaturalStringComparer.Instance)
                .ToList();

            chains = enriched
                .GroupBy(m => m.ChainId, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var sample = g.First();
                    return new MissionChainSummary
                    {
                        ChainId = sample.ChainId,
                        ChainName = sample.ChainName,
                        DisplayOrder = GetChainDisplayOrder(sample.ChainId),
                        TotalCount = g.Count(),
                        ActiveCount = g.Count(x => x.Status == MissionStatus.Active),
                        CompletedCount = g.Count(x => x.Status == MissionStatus.Completed),
                        AvailableCount = g.Count(x => x.Status == MissionStatus.Available)
                    };
                })
                .OrderBy(c => c.DisplayOrder)
                .ThenBy(c => c.ChainName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var note = rawSnapshot.DiagnosticNote;
        if (!isDemo && !catalogLoaded && string.IsNullOrWhiteSpace(note))
        {
            note = "Entre em um save no Astroneer (Modo Tempo Real) uma vez para importar títulos, descrições e recompensas reais.";
        }

        return new MissionsSnapshot
        {
            Mode = rawSnapshot.Mode,
            Missions = enriched,
            ActiveCount = enriched.Count(m => m.Status == MissionStatus.Active),
            CompletedCount = enriched.Count(m => m.Status == MissionStatus.Completed),
            AvailableCount = enriched.Count(m => m.Status == MissionStatus.Available),
            TotalCount = enriched.Count,
            CatalogLoaded = catalogLoaded,
            CatalogMissionCount = catalogCount,
            Chains = chains,
            DiagnosticNote = note
        };
    }

    private MissionInfo BuildEnrichedMission(MissionInfo raw, HashSet<string> completedIds)
    {
        _entries.TryGetValue(raw.MissionId, out var cat);
        var (fallbackChainId, fallbackChainName, _) = ClassifyChain(cat, raw.MissionId);

        _chainMeta.TryGetValue(raw.MissionId, out var cm);
        var chainId = cm?.ChainId ?? fallbackChainId;
        var chainName = cm?.ChainName ?? fallbackChainName;
        var chainOrder = cm?.OrderInChain ?? 0;
        var chainTotal = cm?.TotalInChain ?? 0;

        var title = ChooseBestTitle(raw.Title, raw.MissionId, cat?.Title);
        var description = !string.IsNullOrWhiteSpace(raw.Description) ? raw.Description : cat?.Description;
        var deliveryType = !string.IsNullOrWhiteSpace(raw.DeliveryType)
            ? MapDeliveryType(raw.DeliveryType)
            : MapDeliveryType(cat?.DeliveryType);

        var objectives = MergeObjectives(raw.Objectives, cat?.Objectives, raw.Status);

        var prereqs = new List<MissionLinkRef>();
        if (raw.Prerequisites.Count > 0)
        {
            prereqs.AddRange(raw.Prerequisites);
        }
        else if (cat is not null)
        {
            foreach (var pid in cat.PrerequisiteIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                prereqs.Add(BuildLinkRef(pid));
            }
        }

        var nextList = new List<MissionLinkRef>();
        if (raw.NextMissions.Count > 0)
        {
            nextList.AddRange(raw.NextMissions);
        }
        else if (cat is not null)
        {
            foreach (var nid in cat.NextMissionIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                nextList.Add(BuildLinkRef(nid));
            }
        }

        var prereqsMet = prereqs.Count == 0 || prereqs.All(p => completedIds.Contains(p.MissionId));

        var keyItem = raw.KeyItem is not null
            ? ResolveItemRef(raw.KeyItem, "KeyItem")
            : cat?.KeyItem is not null
                ? ResolveItemRef(cat.KeyItem, "KeyItem")
                : null;

        var rewardItems = raw.RewardItems.Count > 0
            ? raw.RewardItems.Select(r => ResolveItemRef(r, "Item")).ToList()
            : (cat?.RewardItems ?? new()).Select(r => ResolveItemRef(r, "Item")).ToList();

        var researchRewards = raw.ResearchRewards.Count > 0
            ? raw.ResearchRewards.Select(r => ResolveItemRef(r, "Research")).ToList()
            : (cat?.ResearchRewards ?? new()).Select(r => ResolveItemRef(r, "Research")).ToList();

        var cosmetics = raw.CosmeticRewards.Count > 0
            ? new List<string>(raw.CosmeticRewards)
            : new List<string>(cat?.CosmeticRewards ?? new());

        return new MissionInfo
        {
            MissionId = raw.MissionId,
            Title = title,
            Status = raw.Status,
            Description = description,
            Category = !string.IsNullOrWhiteSpace(raw.Category) ? raw.Category : cat?.Category,
            ChainId = chainId,
            ChainName = chainName,
            ChainOrder = chainOrder,
            ChainTotal = chainTotal,
            IsEventMission = raw.IsEventMission || (cat?.IsEventMission ?? false),
            EventName = raw.EventName,
            ThemeName = !string.IsNullOrWhiteSpace(raw.ThemeName) ? raw.ThemeName : cat?.ThemeName,
            DeliveryType = deliveryType,
            ReclaimableReward = raw.ReclaimableReward || (cat?.ReclaimableReward ?? false),
            HasPendingReward = raw.HasPendingReward,
            ByteReward = raw.ByteReward > 0 ? raw.ByteReward : (cat?.ByteReward ?? 0),
            KeyItem = keyItem,
            Objectives = objectives,
            RewardItems = rewardItems,
            ResearchRewards = researchRewards,
            CosmeticRewards = cosmetics,
            Prerequisites = prereqs,
            NextMissions = nextList,
            PrerequisitesMet = prereqsMet
        };
    }

    private MissionLinkRef BuildLinkRef(string missionId)
    {
        _entries.TryGetValue(missionId, out var linked);
        _chainMeta.TryGetValue(missionId, out var cm);
        return new MissionLinkRef
        {
            MissionId = missionId,
            Title = ChooseBestTitle(null, missionId, linked?.Title),
            ChainOrder = cm?.OrderInChain ?? 0
        };
    }

    private List<MissionObjectiveInfo> MergeObjectives(
        List<MissionObjectiveInfo> liveObjs,
        List<MissionObjectiveInfo>? catObjs,
        MissionStatus status)
    {
        var hasLive = liveObjs is { Count: > 0 };
        var hasCat = catObjs is { Count: > 0 };

        if (hasLive)
        {
            var merged = new List<MissionObjectiveInfo>(liveObjs.Count);
            for (var i = 0; i < liveObjs.Count; i++)
            {
                var l = liveObjs[i];
                var c = hasCat && i < catObjs!.Count ? catObjs[i] : null;
                var liveDescGeneric = string.IsNullOrWhiteSpace(l.Description) ||
                                      string.Equals(l.Description, "Objetivo", StringComparison.OrdinalIgnoreCase);

                var desc = !liveDescGeneric
                    ? l.Description
                    : (!string.IsNullOrWhiteSpace(c?.Description) ? c.Description : l.Description);

                var targetItems = l.TargetItems.Count > 0
                    ? l.TargetItems.Select(t => ResolveItemRef(t, "Target")).ToList()
                    : (c?.TargetItems ?? new()).Select(t => ResolveItemRef(t, "Target")).ToList();

                var goal = l.Goal > 0 ? l.Goal : (c?.Goal > 0 ? c.Goal : 1.0);
                var isComplete = l.IsComplete || status == MissionStatus.Completed || l.Progress >= goal;

                merged.Add(new MissionObjectiveInfo
                {
                    Description = string.IsNullOrWhiteSpace(desc) ? "Objetivo" : desc,
                    Progress = status == MissionStatus.Completed ? goal : l.Progress,
                    Goal = goal,
                    IsComplete = isComplete,
                    ObjectiveType = MapObjectiveType(l.ObjectiveType ?? c?.ObjectiveType),
                    TargetItems = targetItems,
                    Planet = MapPlanet(l.Planet ?? c?.Planet),
                    IsOptional = l.IsOptional || (c?.IsOptional ?? false),
                    IsHidden = l.IsHidden || (c?.IsHidden ?? false)
                });
            }
            return merged;
        }

        if (hasCat)
        {
            return catObjs!.Select(c =>
            {
                var goal = c.Goal > 0 ? c.Goal : 1.0;
                return new MissionObjectiveInfo
                {
                    Description = string.IsNullOrWhiteSpace(c.Description) ? "Objetivo" : c.Description,
                    Progress = status == MissionStatus.Completed ? goal : 0,
                    Goal = goal,
                    IsComplete = status == MissionStatus.Completed,
                    ObjectiveType = MapObjectiveType(c.ObjectiveType),
                    TargetItems = c.TargetItems.Select(t => ResolveItemRef(t, "Target")).ToList(),
                    Planet = MapPlanet(c.Planet),
                    IsOptional = c.IsOptional,
                    IsHidden = c.IsHidden
                };
            }).ToList();
        }

        return new List<MissionObjectiveInfo>();
    }

    private void RebuildChainIndex()
    {
        _chainMeta.Clear();

        var groups = _entries.Values
            .GroupBy(e => ClassifyChain(e, e.MissionId).ChainId, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var members = group.ToList();
            if (members.Count == 0) continue;

            var (chainId, chainName, displayOrder) = ClassifyChain(members[0], members[0].MissionId);
            var memberSet = new HashSet<string>(members.Select(m => m.MissionId), StringComparer.OrdinalIgnoreCase);
            var memberById = members.ToDictionary(m => m.MissionId, StringComparer.OrdinalIgnoreCase);

            // Build prerequisite adjacency list (prereq -> list of dependents, and dependent -> list of prereqs)
            var prereqsMap = members.ToDictionary(
                m => m.MissionId,
                _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);

            foreach (var m in members)
            {
                foreach (var p in m.PrerequisiteIds)
                {
                    if (memberSet.Contains(p) && !string.Equals(p, m.MissionId, StringComparison.OrdinalIgnoreCase))
                        prereqsMap[m.MissionId].Add(p);
                }
                foreach (var n in m.NextMissionIds)
                {
                    if (memberSet.Contains(n) && !string.Equals(n, m.MissionId, StringComparison.OrdinalIgnoreCase))
                        prereqsMap[n].Add(m.MissionId);
                }
            }

            // Compute topological depth with cycle protection
            var depthCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int GetDepth(string id)
            {
                if (depthCache.TryGetValue(id, out var cached)) return cached;
                if (!visiting.Add(id)) return 0; // cycle guard

                var maxP = -1;
                foreach (var p in prereqsMap[id])
                {
                    if (memberById.ContainsKey(p))
                    {
                        var d = GetDepth(p);
                        if (d > maxP) maxP = d;
                    }
                }

                visiting.Remove(id);
                var result = maxP + 1;
                depthCache[id] = result;
                return result;
            }

            foreach (var m in members)
            {
                GetDepth(m.MissionId);
            }

            var ordered = members
                .OrderBy(m => depthCache.GetValueOrDefault(m.MissionId, 0))
                .ThenBy(m => m.LogPriority)
                .ThenBy(m => m.MissionId, NaturalStringComparer.Instance)
                .ToList();

            var total = ordered.Count;
            for (var i = 0; i < total; i++)
            {
                _chainMeta[ordered[i].MissionId] = new ChainMetadata(chainId, chainName, displayOrder, i + 1, total);
            }
        }
    }

    private MissionCatalogEntry NormalizeEntry(MissionCatalogEntry raw)
    {
        return new MissionCatalogEntry
        {
            MissionId = raw.MissionId.Trim(),
            Title = raw.Title?.Trim() ?? string.Empty,
            Description = raw.Description?.Trim() ?? string.Empty,
            Category = NormalizeOptional(raw.Category),
            ThemeName = NormalizeOptional(raw.ThemeName),
            IsEventMission = raw.IsEventMission,
            LogPriority = raw.LogPriority,
            ByteReward = Math.Max(0, raw.ByteReward),
            DeliveryType = MapDeliveryType(raw.DeliveryType),
            ReclaimableReward = raw.ReclaimableReward,
            KeyItem = raw.KeyItem is not null ? ResolveItemRef(raw.KeyItem, "KeyItem") : null,
            Objectives = (raw.Objectives ?? new())
                .Select(o => new MissionObjectiveInfo
                {
                    Description = o.Description?.Trim() ?? string.Empty,
                    Progress = o.Progress,
                    Goal = o.Goal > 0 ? o.Goal : 1.0,
                    IsComplete = o.IsComplete,
                    ObjectiveType = MapObjectiveType(o.ObjectiveType),
                    TargetItems = (o.TargetItems ?? new())
                        .Select(t => ResolveItemRef(t, "Target"))
                        .Where(t => !string.IsNullOrWhiteSpace(t.DisplayName))
                        .ToList(),
                    Planet = MapPlanet(o.Planet),
                    IsOptional = o.IsOptional,
                    IsHidden = o.IsHidden
                })
                .ToList(),
            RewardItems = (raw.RewardItems ?? new())
                .Select(r => ResolveItemRef(r, "Item"))
                .Where(r => !string.IsNullOrWhiteSpace(r.DisplayName))
                .ToList(),
            ResearchRewards = (raw.ResearchRewards ?? new())
                .Select(r => ResolveItemRef(r, "Research"))
                .Where(r => !string.IsNullOrWhiteSpace(r.DisplayName))
                .ToList(),
            CosmeticRewards = (raw.CosmeticRewards ?? new())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            PrerequisiteIds = (raw.PrerequisiteIds ?? new())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            NextMissionIds = (raw.NextMissionIds ?? new())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private MissionItemRef ResolveItemRef(MissionItemRef raw, string defaultKind)
    {
        var cleanPath = CleanAssetPath(raw.AssetPath);
        CatalogItem? catItem = null;

        if (!string.IsNullOrWhiteSpace(raw.ItemId))
        {
            catItem = _itemCatalog.GetById(raw.ItemId);
        }
        if (catItem is null && !string.IsNullOrWhiteSpace(cleanPath))
        {
            catItem = _itemCatalog.FindByAssetPath(cleanPath);
        }

        var display = catItem?.NamePt
            ?? (!string.IsNullOrWhiteSpace(raw.DisplayName) ? raw.DisplayName.Trim() : null)
            ?? (!string.IsNullOrWhiteSpace(cleanPath) ? ExtractShortAssetName(cleanPath) : string.Empty);

        return new MissionItemRef
        {
            ItemId = catItem?.Id ?? raw.ItemId,
            AssetPath = cleanPath ?? catItem?.ItemTypePath ?? catItem?.BlueprintPath,
            DisplayName = display,
            Quantity = Math.Max(1, raw.Quantity),
            RewardKind = !string.IsNullOrWhiteSpace(raw.RewardKind) ? raw.RewardKind : defaultKind
        };
    }

    public static (string ChainId, string ChainName, int DisplayOrder) ClassifyChain(MissionCatalogEntry? entry, string missionId)
    {
        var id = missionId ?? string.Empty;

        if (id.StartsWith("Trailhead01", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("Sylva_", StringComparison.OrdinalIgnoreCase))
        {
            return ("main", "Linha Principal", 1);
        }

        if (id.StartsWith("Mission_2", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("Desolo_", StringComparison.OrdinalIgnoreCase))
        {
            return ("secondary_2", "Exploração & Tecnologia (Série 2)", 2);
        }

        if (id.StartsWith("Mission_3", StringComparison.OrdinalIgnoreCase))
        {
            return ("secondary_3", "Automação & Energia (Série 3)", 3);
        }

        if (id.StartsWith("Vehicle", StringComparison.OrdinalIgnoreCase))
        {
            return ("vehicles", "Veículos & Rovers", 4);
        }

        if (id.StartsWith("Snails", StringComparison.OrdinalIgnoreCase))
        {
            return ("snails", "Galastropodes (Caracóis)", 5);
        }

        if (id.StartsWith("Rails", StringComparison.OrdinalIgnoreCase))
        {
            return ("rails", "Ferrovia (Trens)", 6);
        }

        if (id.StartsWith("Hack", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("Glitch", StringComparison.OrdinalIgnoreCase))
        {
            return ("glitchwalkers", "Mistério / Glitchwalkers", 7);
        }

        if (id.StartsWith("ThankYouExpansion", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("Megatech", StringComparison.OrdinalIgnoreCase))
        {
            return ("megatech", "Megatech & Expansões", 8);
        }

        if ((entry?.IsEventMission == true) ||
            id.StartsWith("Event", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith("LTE", StringComparison.OrdinalIgnoreCase))
        {
            return ("events", "Eventos EXO", 9);
        }

        if (!string.IsNullOrWhiteSpace(entry?.Category) && !IsGenericLabel(entry.Category))
        {
            var catSlug = SlugRegex().Replace(entry.Category.Trim().ToLowerInvariant(), "_").Trim('_');
            return ($"cat_{catSlug}", entry.Category.Trim(), 10);
        }

        if (!string.IsNullOrWhiteSpace(entry?.ThemeName) && !IsGenericLabel(entry.ThemeName) &&
            !string.Equals(entry.ThemeName, "Demo", StringComparison.OrdinalIgnoreCase))
        {
            var slug = SlugRegex().Replace(entry.ThemeName.Trim().ToLowerInvariant(), "_").Trim('_');
            return ($"theme_{slug}", entry.ThemeName.Trim(), 10);
        }

        return ("other", "Outras Missões", 11);
    }

    private static int GetChainDisplayOrder(string chainId) => chainId switch
    {
        "main" => 1,
        "secondary_2" => 2,
        "secondary_3" => 3,
        "vehicles" => 4,
        "snails" => 5,
        "rails" => 6,
        "glitchwalkers" => 7,
        "megatech" => 8,
        "events" => 9,
        _ when chainId.StartsWith("cat_", StringComparison.OrdinalIgnoreCase) ||
               chainId.StartsWith("theme_", StringComparison.OrdinalIgnoreCase) => 10,
        _ => 11
    };

    private static string? MapObjectiveType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim();
        var colIdx = clean.LastIndexOf("::", StringComparison.Ordinal);
        if (colIdx >= 0 && colIdx + 2 < clean.Length)
            clean = clean[(colIdx + 2)..];

        if (ObjectiveTypeLabels.TryGetValue(clean, out var label))
            return label;

        return IsGenericLabel(clean) ? null : clean;
    }

    private static string? MapPlanet(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim();
        var colIdx = clean.LastIndexOf("::", StringComparison.Ordinal);
        if (colIdx >= 0 && colIdx + 2 < clean.Length)
            clean = clean[(colIdx + 2)..];

        if (PlanetLabels.TryGetValue(clean, out var label))
            return string.IsNullOrEmpty(label) ? null : label;

        return IsGenericLabel(clean) ? null : clean;
    }

    private static string? MapDeliveryType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim();
        var colIdx = clean.LastIndexOf("::", StringComparison.Ordinal);
        if (colIdx >= 0 && colIdx + 2 < clean.Length)
            clean = clean[(colIdx + 2)..];

        if (DeliveryTypeLabels.TryGetValue(clean, out var label))
            return label;

        return null;
    }

    private static string ChooseBestTitle(string? rawTitle, string missionId, string? catalogTitle)
    {
        var formattedId = missionId.Replace('_', ' ');
        var rawIsFallback = string.IsNullOrWhiteSpace(rawTitle) ||
                            string.Equals(rawTitle.Trim(), missionId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(rawTitle.Trim(), formattedId, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(catalogTitle))
            return catalogTitle.Trim();

        if (!rawIsFallback && !string.IsNullOrWhiteSpace(rawTitle))
            return rawTitle.Trim();

        return formattedId;
    }

    private static bool IsDemoOnly(MissionCatalogEntry entry) =>
        string.Equals(entry.ThemeName, "Demo", StringComparison.OrdinalIgnoreCase);

    private static bool IsGenericLabel(string value) =>
        string.Equals(value, "None", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "0", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "Default", StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeOptional(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return IsGenericLabel(v) ? null : v;
    }

    private static string? CleanAssetPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var s = path.Trim();
        foreach (var prefix in new[] { "BlueprintGeneratedClass ", "Class ", "Object " })
        {
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                s = s[prefix.Length..].Trim();
            }
        }
        return string.IsNullOrWhiteSpace(s) || string.Equals(s, "None", StringComparison.OrdinalIgnoreCase) ? null : s;
    }

    private static string ExtractShortAssetName(string path)
    {
        var dot = path.LastIndexOf('.');
        var shortName = dot >= 0 && dot < path.Length - 1 ? path[(dot + 1)..] : path;
        if (shortName.EndsWith("_C", StringComparison.OrdinalIgnoreCase))
            shortName = shortName[..^2];
        if (shortName.EndsWith("_IT", StringComparison.OrdinalIgnoreCase))
            shortName = shortName[..^3];
        if (shortName.EndsWith("_BP", StringComparison.OrdinalIgnoreCase))
            shortName = shortName[..^3];
        return shortName.Replace('_', ' ');
    }

    private void LoadBaseline()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "missions-catalog.json");
        if (!File.Exists(path)) return;

        try
        {
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<MissionCatalogDocument>(json, JsonOptions);
            if (doc?.Missions is null) return;

            lock (_lock)
            {
                foreach (var m in doc.Missions)
                {
                    if (string.IsNullOrWhiteSpace(m.MissionId)) continue;
                    _entries[m.MissionId] = NormalizeEntry(m);
                }
            }
        }
        catch
        {
            // Ignore malformed baseline
        }
    }

    private void LoadCacheFile(string path)
    {
        if (!File.Exists(path)) return;
        TryLoadLiveFile(path);
    }

    private void TryLoadLiveFile(string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<MissionCatalogDocument>(json, JsonOptions);
            if (doc?.Missions is null || doc.Missions.Count == 0) return;

            lock (_lock)
            {
                foreach (var m in doc.Missions)
                {
                    if (string.IsNullOrWhiteSpace(m.MissionId)) continue;
                    _entries[m.MissionId] = NormalizeEntry(m);
                }
                _hasLiveGameCatalog = true;
            }
        }
        catch
        {
            // Ignore corrupt or in-flight cache file
        }
    }

    private void SaveCacheAtomic(MissionCatalogDocument doc)
    {
        try
        {
            var dir = Path.GetDirectoryName(_cacheFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tmp = $"{_cacheFilePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(doc, JsonOptions));
            File.Move(tmp, _cacheFilePath, overwrite: true);
        }
        catch
        {
            // Non-fatal: cache write failure should never break live session
        }
    }

    private static MissionCatalogEntry CloneEntry(MissionCatalogEntry e) => new()
    {
        MissionId = e.MissionId,
        Title = e.Title,
        Description = e.Description,
        Category = e.Category,
        ThemeName = e.ThemeName,
        IsEventMission = e.IsEventMission,
        LogPriority = e.LogPriority,
        ByteReward = e.ByteReward,
        DeliveryType = e.DeliveryType,
        ReclaimableReward = e.ReclaimableReward,
        KeyItem = e.KeyItem is null ? null : new MissionItemRef
        {
            ItemId = e.KeyItem.ItemId,
            AssetPath = e.KeyItem.AssetPath,
            DisplayName = e.KeyItem.DisplayName,
            Quantity = e.KeyItem.Quantity,
            RewardKind = e.KeyItem.RewardKind
        },
        Objectives = e.Objectives.Select(o => new MissionObjectiveInfo
        {
            Description = o.Description,
            Progress = o.Progress,
            Goal = o.Goal,
            IsComplete = o.IsComplete,
            ObjectiveType = o.ObjectiveType,
            TargetItems = o.TargetItems.Select(t => new MissionItemRef
            {
                ItemId = t.ItemId,
                AssetPath = t.AssetPath,
                DisplayName = t.DisplayName,
                Quantity = t.Quantity,
                RewardKind = t.RewardKind
            }).ToList(),
            Planet = o.Planet,
            IsOptional = o.IsOptional,
            IsHidden = o.IsHidden
        }).ToList(),
        RewardItems = e.RewardItems.Select(r => new MissionItemRef
        {
            ItemId = r.ItemId,
            AssetPath = r.AssetPath,
            DisplayName = r.DisplayName,
            Quantity = r.Quantity,
            RewardKind = r.RewardKind
        }).ToList(),
        ResearchRewards = e.ResearchRewards.Select(r => new MissionItemRef
        {
            ItemId = r.ItemId,
            AssetPath = r.AssetPath,
            DisplayName = r.DisplayName,
            Quantity = r.Quantity,
            RewardKind = r.RewardKind
        }).ToList(),
        CosmeticRewards = new List<string>(e.CosmeticRewards),
        PrerequisiteIds = new List<string>(e.PrerequisiteIds),
        NextMissionIds = new List<string>(e.NextMissionIds)
    };

    private sealed class NaturalStringComparer : IComparer<string>
    {
        public static readonly NaturalStringComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;

            int ix = 0, iy = 0;
            while (ix < x.Length && iy < y.Length)
            {
                if (char.IsDigit(x[ix]) && char.IsDigit(y[iy]))
                {
                    var nx = ix;
                    var ny = iy;
                    while (nx < x.Length && char.IsDigit(x[nx])) nx++;
                    while (ny < y.Length && char.IsDigit(y[ny])) ny++;

                    var sx = x.AsSpan(ix, nx - ix).TrimStart('0');
                    var sy = y.AsSpan(iy, ny - iy).TrimStart('0');
                    if (sx.Length != sy.Length) return sx.Length.CompareTo(sy.Length);
                    var numCmp = sx.CompareTo(sy, StringComparison.Ordinal);
                    if (numCmp != 0) return numCmp;

                    ix = nx;
                    iy = ny;
                }
                else
                {
                    var c = char.ToUpperInvariant(x[ix]).CompareTo(char.ToUpperInvariant(y[iy]));
                    if (c != 0) return c;
                    ix++;
                    iy++;
                }
            }

            return x.Length.CompareTo(y.Length);
        }
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex SlugRegex();
}

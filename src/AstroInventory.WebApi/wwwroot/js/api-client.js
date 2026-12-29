async function requestJson(url, options = {}) {
  const res = await fetch(url, {
    headers: { "Content-Type": "application/json", ...(options.headers || {}) },
    ...options
  });
  const text = await res.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = { message: text }; }
  }
  if (!res.ok) {
    const err = new Error(data?.message || `HTTP ${res.status}`);
    err.status = res.status;
    err.data = data;
    throw err;
  }
  return data;
}

export const api = {
  getSession: () => requestJson("/api/session"),
  setMode: (mode) => requestJson("/api/session/mode", { method: "POST", body: JSON.stringify({ mode }) }),

  getInventory: () => requestJson("/api/inventory"),
  refreshInventory: () => requestJson("/api/inventory/refresh", { method: "POST" }),
  spawnItem: (payload) => requestJson("/api/inventory/spawn", { method: "POST", body: JSON.stringify(payload) }),
  removeSlotItem: (slotId) => requestJson(`/api/inventory/slots/${encodeURIComponent(slotId)}`, { method: "DELETE" }),
  clearBackpack: (includeAux = true, includeTerrainTool = false) =>
    requestJson("/api/inventory/clear", { method: "POST", body: JSON.stringify({ includeAux, includeTerrainTool }) }),
  setItemAmount: (slotId, payload) =>
    requestJson(`/api/inventory/slots/${encodeURIComponent(slotId)}/amount`, { method: "POST", body: JSON.stringify(payload) }),
  utility: (action, numericValue = null) =>
    requestJson("/api/inventory/utility", { method: "POST", body: JSON.stringify({ action, numericValue }) }),
  applyKit: (presetId) =>
    requestJson(`/api/inventory/apply-kit/${encodeURIComponent(presetId)}`, { method: "POST" }),

  getCatalog: (q = "", category = "") => {
    const params = new URLSearchParams();
    if (q) params.set("q", q);
    if (category && category !== "ALL") params.set("category", category);
    const qs = params.toString();
    return requestJson(`/api/catalog${qs ? `?${qs}` : ""}`);
  },

  getPresets: () => requestJson("/api/presets"),
  createPresetFromCurrent: (body) => requestJson("/api/presets/from-current", { method: "POST", body: JSON.stringify(body) }),
  deletePreset: (id) => requestJson(`/api/presets/${encodeURIComponent(id)}`, { method: "DELETE" }),

  discoverSaves: () => requestJson("/api/saves"),
  loadSave: (filePath) => requestJson("/api/saves/load", { method: "POST", body: JSON.stringify({ filePath }) }),
  saveChanges: (summary = null) => requestJson("/api/saves/save", { method: "POST", body: JSON.stringify({ summary }) }),
  listBackups: (filePath = "") => requestJson(`/api/saves/backups${filePath ? `?filePath=${encodeURIComponent(filePath)}` : ""}`),
  createBackup: (filePath = null, summary = null) =>
    requestJson("/api/saves/backups", { method: "POST", body: JSON.stringify({ filePath, summary }) }),
  restoreBackup: (savePath, backupPath) =>
    requestJson("/api/saves/restore", { method: "POST", body: JSON.stringify({ savePath, backupPath }) }),

  getMissions: () => requestJson("/api/missions"),
  completeMission: (missionId) => requestJson(`/api/missions/${encodeURIComponent(missionId)}/complete`, { method: "POST" }),
  activateMission: (missionId) => requestJson(`/api/missions/${encodeURIComponent(missionId)}/activate`, { method: "POST" }),
  claimMissionReward: (missionId) => requestJson(`/api/missions/${encodeURIComponent(missionId)}/claim`, { method: "POST" }),
  completeAllMissions: () => requestJson("/api/missions/complete-all", { method: "POST" }),

  getAssemblies: () => requestJson("/api/assemblies"),
  saveAssembly: (blueprint) => requestJson("/api/assemblies", { method: "POST", body: JSON.stringify(blueprint) }),
  deleteAssembly: (id) => requestJson(`/api/assemblies/${encodeURIComponent(id)}`, { method: "DELETE" }),
  spawnAssembly: (id) => requestJson(`/api/assemblies/${encodeURIComponent(id)}/spawn`, { method: "POST" }),
  spawnCustomAssembly: (blueprint) => requestJson("/api/assemblies/spawn-custom", { method: "POST", body: JSON.stringify(blueprint) })
};

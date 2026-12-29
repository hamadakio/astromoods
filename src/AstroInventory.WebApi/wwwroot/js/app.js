import { api } from "./api-client.js";
import { connectLiveUpdates } from "./hub-client.js";
import { renderHudBar } from "./components/hud-bar.js";
import { renderBackpackView } from "./components/backpack-view.js";
import { initCatalogPanel } from "./components/catalog-panel.js";
import { initMissionsPanel } from "./components/missions-panel.js";
import { initAssembliesPanel } from "./components/assemblies-panel.js";
import { renderPresetsPanel } from "./components/presets-panel.js";
import { openSlotInspector } from "./components/slot-inspector-modal.js";
import { renderSaveManagerModal } from "./components/save-manager-modal.js";

const store = {
  activeMode: "Demo",
  state: null,
  realtimeHealth: null,
  loadedSavePath: null,
  hasUnsavedChanges: false,
  catalogItems: [],
  catalogById: new Map(),
  presets: [],
  missions: null,
  assemblies: [],
  selectedSlotId: null,
  lastAnimatedSlotId: null
};

const hudEl = document.getElementById("hud-bar");
const bannerEl = document.getElementById("context-banner");
const backpackEl = document.getElementById("backpack-view");
const catalogEl = document.getElementById("catalog-panel");
const missionsEl = document.getElementById("missions-panel");
const assembliesEl = document.getElementById("assemblies-panel");
const presetsEl = document.getElementById("presets-grid");
const toastContainer = document.getElementById("toast-container");
const spawnNearCheck = document.getElementById("chk-spawn-near");

let missionsView = null;
let assembliesView = null;
let lastMissionsRefreshMs = 0;

function showToast(message, type = "info") {
  const el = document.createElement("div");
  el.className = `toast ${type}`;
  el.textContent = message;
  toastContainer.appendChild(el);
  setTimeout(() => {
    el.style.opacity = "0";
    el.style.transition = "opacity 200ms ease";
    setTimeout(() => el.remove(), 220);
  }, 3400);
}

function renderBanner() {
  const note = store.state?.diagnosticNote;
  if (!note) {
    bannerEl.classList.add("hidden");
    return;
  }
  bannerEl.classList.remove("hidden");
  bannerEl.classList.toggle("warning", store.activeMode === "Realtime" && store.realtimeHealth?.health !== "Connected");
  bannerEl.textContent = note;
}

function renderAll() {
  renderHudBar(hudEl, {
    activeMode: store.activeMode,
    state: store.state,
    realtimeHealth: store.realtimeHealth,
    loadedSavePath: store.loadedSavePath,
    hasUnsavedChanges: store.hasUnsavedChanges,
    onModeChange: switchMode,
    onEditBytes: openBytesModal,
    onSaveOffline: saveOfflineChanges,
    onOpenSaveManager: openSaveManager
  });

  renderBanner();

  renderBackpackView(backpackEl, {
    state: store.state,
    catalogById: store.catalogById,
    selectedSlotId: store.selectedSlotId,
    lastAnimatedSlotId: store.lastAnimatedSlotId,
    onSlotClick: handleSlotClick,
    onDropItem: (slotId, itemId) => spawnItem(itemId, "BackpackSlot", slotId),
    onUtility: runUtility
  });

  renderPresetsPanel(presetsEl, store.presets, {
    onApply: applyKit,
    onDelete: deletePreset
  });

  const subtitle = document.getElementById("backpack-subtitle");
  if (subtitle) {
    const occupied = (store.state?.slots || []).filter((s) => s.occupied).length;
    subtitle.textContent = store.selectedSlotId
      ? `${occupied}/13 ocupados • Slot alvo: ${store.selectedSlotId} (clique em + Equipar)`
      : `${occupied}/13 ocupados • Arraste ou clique para inspecionar`;
  }

  const nearWrap = document.getElementById("spawn-near-wrapper");
  if (nearWrap) {
    nearWrap.style.opacity = store.activeMode === "Realtime" ? "1" : "0.55";
  }

  store.lastAnimatedSlotId = null;
}

function applySession(session) {
  store.activeMode = session.activeMode;
  store.state = session.state;
  store.realtimeHealth = session.realtimeHealth;
  store.loadedSavePath = session.loadedSavePath;
  store.hasUnsavedChanges = session.hasUnsavedChanges;
  renderAll();
  refreshMissions().catch(() => {});
}

async function refreshMissions() {
  try {
    store.missions = await api.getMissions();
    missionsView?.refresh();
  } catch {
    // ignore transient error
  }
}

async function switchMode(mode) {
  try {
    const session = await api.setMode(mode);
    applySession(session);
    showToast(`Modo alterado para ${mode === "Realtime" ? "Tempo Real" : mode === "Offline" ? "Offline" : "Demo"}.`, "success");
  } catch (err) {
    showToast(err.message, "error");
  }
}

async function spawnItem(itemId, target = "FirstFreeSlot", slotId = null, amount = null) {
  try {
    const res = await api.spawnItem({
      itemId,
      target,
      slotId,
      fallbackSpawnNearPlayer: true,
      amount
    });
    store.state = res.state;
    store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
    if (slotId) store.lastAnimatedSlotId = slotId;
    renderAll();
    showToast(res.result?.message || "Ação concluída.", res.result?.success ? "success" : "error");
  } catch (err) {
    showToast(err.message, "error");
  }
}

function handleSlotClick(slot) {
  if (slot.occupied) {
    const catalogItem = slot.itemId ? store.catalogById.get(slot.itemId) : null;
    openSlotInspector(slot, catalogItem, {
      onSetAmount: async (slotId, payload) => {
        const res = await api.setItemAmount(slotId, payload);
        store.state = res.state;
        store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
        store.lastAnimatedSlotId = slotId;
        renderAll();
        showToast(res.result?.message || "Carga atualizada.", res.result?.success ? "success" : "error");
      },
      onDuplicate: (itemId, amount) => spawnItem(itemId, "FirstFreeSlot", null, amount),
      onRemove: async (slotId) => {
        const res = await api.removeSlotItem(slotId);
        store.state = res.state;
        store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
        renderAll();
        showToast(res.result?.message || "Slot limpo.", res.result?.success ? "success" : "error");
      }
    });
  } else {
    store.selectedSlotId = store.selectedSlotId === slot.slotId ? null : slot.slotId;
    renderAll();
  }
}

async function runUtility(action, numericValue = null) {
  try {
    const res = await api.utility(action, numericValue);
    store.state = res.state;
    store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
    renderAll();
    showToast(res.result?.message || "Executado.", res.result?.success ? "success" : "error");
  } catch (err) {
    showToast(err.message, "error");
  }
}

async function applyKit(preset) {
  try {
    const res = await api.applyKit(preset.id);
    store.state = res.state;
    store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
    renderAll();
    showToast(res.result?.message || `Kit '${preset.name}' aplicado.`, res.result?.success ? "success" : "error");
  } catch (err) {
    showToast(err.message, "error");
  }
}

async function deletePreset(preset) {
  try {
    await api.deletePreset(preset.id);
    store.presets = await api.getPresets();
    renderAll();
    showToast(`Kit '${preset.name}' removido.`, "success");
  } catch (err) {
    showToast(err.message, "error");
  }
}

async function saveOfflineChanges() {
  try {
    const res = await api.saveChanges("Backup automático antes de gravar alterações");
    store.state = res.state;
    store.hasUnsavedChanges = false;
    renderAll();
    showToast(res.result?.message || "Save gravado com backup!", "success");
  } catch (err) {
    showToast(err.message, "error");
  }
}

async function openSaveManager() {
  const dialog = document.getElementById("save-manager-dialog");
  const body = document.getElementById("save-manager-body");
  dialog.showModal();
  await renderSaveManagerModal(body, {
    api,
    loadedSavePath: store.loadedSavePath,
    onLoadSave: async (filePath) => {
      try {
        const res = await api.loadSave(filePath);
        applySession(res.session);
        showToast(`Save carregado: ${filePath.split(/[\\/]/).pop()}`, "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onSaveOffline: saveOfflineChanges,
    onCreateBackup: async (filePath) => {
      try {
        const res = await api.createBackup(filePath, "Backup rápido manual");
        showToast(res.message || "Backup criado!", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onRestoreBackup: async (savePath, backupPath) => {
      try {
        const res = await api.restoreBackup(savePath, backupPath);
        store.state = res.state;
        store.hasUnsavedChanges = false;
        renderAll();
        showToast(res.message || "Backup restaurado!", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    }
  });
}

function openBytesModal() {
  const dialog = document.getElementById("bytes-dialog");
  const input = document.getElementById("bytes-input");
  const currentLbl = document.getElementById("bytes-current-label");
  const current = store.state?.vitals?.researchBytes ?? 0;
  if (currentLbl) {
    currentLbl.textContent = `Saldo atual: ${current.toLocaleString("pt-BR")} B`;
  }
  input.value = "10000";
  dialog.showModal();
}

function bindStaticEvents() {
  document.getElementById("btn-refresh").addEventListener("click", async () => {
    try {
      store.state = await api.refreshInventory();
      renderAll();
      showToast("Estado atualizado.", "success");
    } catch (err) {
      showToast(err.message, "error");
    }
  });

  document.getElementById("btn-clear-backpack").addEventListener("click", async () => {
    try {
      const res = await api.clearBackpack(true, false);
      store.state = res.state;
      store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
      store.selectedSlotId = null;
      renderAll();
      showToast(res.result?.message || "Mochila limpa.", res.result?.success ? "success" : "error");
    } catch (err) {
      showToast(err.message, "error");
    }
  });

  // Right column 3-tab switcher (Catálogo / Missões / Montagens)
  document.querySelectorAll("[data-right-tab]").forEach((btn) => {
    btn.addEventListener("click", () => {
      const target = btn.getAttribute("data-right-tab");
      document.querySelectorAll("[data-right-tab]").forEach((b) => {
        const active = b.getAttribute("data-right-tab") === target;
        b.classList.toggle("active", active);
        b.setAttribute("aria-selected", String(active));
      });
      document.getElementById("right-pane-catalog").classList.toggle("hidden", target !== "catalog");
      document.getElementById("right-pane-missions").classList.toggle("hidden", target !== "missions");
      document.getElementById("right-pane-assemblies").classList.toggle("hidden", target !== "assemblies");
      if (target === "missions") refreshMissions();
      if (target === "assemblies") assembliesView?.refresh();
    });
  });

  document.getElementById("btn-complete-all-missions").addEventListener("click", async () => {
    try {
      const res = await api.completeAllMissions();
      store.missions = res.missions;
      store.state = res.state;
      store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
      missionsView?.refresh();
      renderAll();
      showToast(res.result?.message || "Missões concluídas!", res.result?.success ? "success" : "error");
    } catch (err) {
      showToast(err.message, "error");
    }
  });

  // Save manager dialog close
  document.getElementById("btn-close-save-modal").addEventListener("click", () => {
    document.getElementById("save-manager-dialog").close();
  });

  // Preset creation dialog
  const presetDialog = document.getElementById("preset-create-dialog");
  document.getElementById("btn-save-kit").addEventListener("click", () => presetDialog.showModal());
  document.getElementById("btn-close-preset-modal").addEventListener("click", () => presetDialog.close());
  document.getElementById("btn-cancel-preset-modal").addEventListener("click", () => presetDialog.close());
  document.getElementById("preset-create-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    try {
      const name = document.getElementById("preset-name-input").value.trim();
      const description = document.getElementById("preset-desc-input").value.trim();
      const clearBeforeApply = document.getElementById("preset-clear-check").checked;
      await api.createPresetFromCurrent({ name, description, icon: "kit", clearBeforeApply });
      store.presets = await api.getPresets();
      presetDialog.close();
      e.target.reset();
      renderAll();
      showToast(`Kit '${name}' salvo!`, "success");
    } catch (err) {
      showToast(err.message, "error");
    }
  });

  // Bytes dialog
  const bytesDialog = document.getElementById("bytes-dialog");
  const bytesInput = document.getElementById("bytes-input");
  document.getElementById("btn-close-bytes-modal").addEventListener("click", () => bytesDialog.close());
  document.getElementById("btn-cancel-bytes-modal").addEventListener("click", () => bytesDialog.close());
  document.querySelectorAll("[data-add-bytes]").forEach((btn) => {
    btn.addEventListener("click", async () => {
      const delta = Number(btn.getAttribute("data-add-bytes"));
      bytesDialog.close();
      await runUtility("AddBytes", Number.isFinite(delta) ? delta : 0);
    });
  });
  document.getElementById("btn-set-bytes-total").addEventListener("click", async () => {
    const val = Number(bytesInput.value);
    bytesDialog.close();
    await runUtility("SetBytes", Number.isFinite(val) ? val : 0);
  });
  document.getElementById("bytes-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    const val = Number(bytesInput.value);
    bytesDialog.close();
    await runUtility("AddBytes", Number.isFinite(val) ? val : 0);
  });
}

async function bootstrap() {
  bindStaticEvents();

  const [session, catalog, presets, missions, assemblies] = await Promise.all([
    api.getSession(),
    api.getCatalog(),
    api.getPresets(),
    api.getMissions(),
    api.getAssemblies()
  ]);

  store.catalogItems = catalog.items || [];
  store.catalogById = new Map(store.catalogItems.map((i) => [i.id, i]));
  store.presets = presets || [];
  store.missions = missions;
  store.assemblies = assemblies || [];

  initCatalogPanel(catalogEl, {
    getItems: () => store.catalogItems,
    onSpawnWorld: (item) => spawnItem(item.id, "NearPlayer"),
    onQuickAdd: (item) => {
      if (store.activeMode === "Realtime" && spawnNearCheck.checked) {
        spawnItem(item.id, "NearPlayer");
      } else if (store.selectedSlotId) {
        spawnItem(item.id, "BackpackSlot", store.selectedSlotId);
      } else {
        spawnItem(item.id, "FirstFreeSlot");
      }
    }
  });

  missionsView = initMissionsPanel(missionsEl, {
    getSnapshot: () => store.missions,
    onComplete: async (missionId) => {
      try {
        const res = await api.completeMission(missionId);
        store.missions = res.missions;
        store.state = res.state;
        store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
        missionsView.refresh();
        renderAll();
        showToast(res.result?.message || "Missão concluída!", res.result?.success ? "success" : "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onActivate: async (missionId) => {
      try {
        const res = await api.activateMission(missionId);
        store.missions = res.missions;
        missionsView.refresh();
        showToast(res.result?.message || "Missão ativada!", res.result?.success ? "success" : "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onClaim: async (missionId) => {
      try {
        const res = await api.claimMissionReward(missionId);
        store.missions = res.missions;
        store.state = res.state;
        store.hasUnsavedChanges = Boolean(res.state?.hasUnsavedChanges);
        missionsView.refresh();
        renderAll();
        showToast(res.result?.message || "Recompensa resgatada!", res.result?.success ? "success" : "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    }
  });

  assembliesView = initAssembliesPanel(assembliesEl, {
    getAssemblies: () => store.assemblies,
    getCatalogItems: () => store.catalogItems,
    getCatalogById: () => store.catalogById,
    onSpawn: async (asm) => {
      try {
        const res = await api.spawnAssembly(asm.id);
        showToast(res.result?.message || "Montagem iniciada!", res.result?.success ? "success" : "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onSpawnCustom: async (bp) => {
      try {
        const res = await api.spawnCustomAssembly(bp);
        showToast(res.result?.message || "Montagem iniciada!", res.result?.success ? "success" : "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onSave: async (bp) => {
      try {
        await api.saveAssembly(bp);
        store.assemblies = await api.getAssemblies();
        assembliesView.refresh();
        showToast(`Montagem '${bp.name}' salva!`, "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    },
    onDelete: async (asm) => {
      try {
        await api.deleteAssembly(asm.id);
        store.assemblies = await api.getAssemblies();
        assembliesView.refresh();
        showToast(`Montagem '${asm.name}' excluída.`, "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    }
  });
  assembliesView.refresh();

  applySession(session);

  connectLiveUpdates({
    onSessionInit: (s) => applySession(s),
    onModeChanged: (s) => applySession(s),
    onStateUpdated: (state) => {
      if (state.mode === store.activeMode) {
        store.state = state;
        store.hasUnsavedChanges = Boolean(state.hasUnsavedChanges);
        renderAll();
        if (store.activeMode === "Realtime") {
          const missionsVisible = !document.getElementById("right-pane-missions")?.classList.contains("hidden");
          const nowMs = Date.now();
          if (missionsVisible || nowMs - lastMissionsRefreshMs > 2500) {
            lastMissionsRefreshMs = nowMs;
            refreshMissions().catch(() => {});
          }
        }
      }
    },
    onHeartbeatUpdated: (health) => {
      store.realtimeHealth = health;
      if (store.activeMode === "Realtime") {
        renderAll();
      }
    }
  });
}

bootstrap().catch((err) => {
  showToast(`Erro ao inicializar: ${err.message}`, "error");
});

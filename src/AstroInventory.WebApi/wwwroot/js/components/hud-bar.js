import { createIconSvg } from "../icons.js";

function clear(el) {
  el.replaceChildren();
}

export function renderHudBar(container, ctx) {
  clear(container);

  // Brand
  const brand = document.createElement("div");
  brand.className = "hud-brand";
  const badge = document.createElement("div");
  badge.className = "brand-badge";
  badge.appendChild(createIconSvg("rocket", "#00D4FF", 24));
  const brandText = document.createElement("div");
  const title = document.createElement("div");
  title.className = "brand-title";
  title.textContent = "AstroInventory";
  const sub = document.createElement("div");
  sub.className = "brand-sub";
  sub.textContent = "EXO Dynamics Console";
  brandText.append(title, sub);
  brand.append(badge, brandText);

  // Mode Switcher
  const switcher = document.createElement("div");
  switcher.className = "mode-switcher";
  switcher.setAttribute("role", "tablist");
  switcher.setAttribute("aria-label", "Modo de operação");

  const modes = [
    { id: "Realtime", label: "Tempo Real" },
    { id: "Offline", label: "Offline (.savegame)" },
    { id: "Demo", label: "Demo" }
  ];

  for (const m of modes) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = `mode-btn${ctx.activeMode === m.id ? " active" : ""}`;
    btn.setAttribute("role", "tab");
    btn.setAttribute("aria-selected", String(ctx.activeMode === m.id));
    btn.textContent = m.label;
    btn.addEventListener("click", () => ctx.onModeChange(m.id));
    switcher.appendChild(btn);
  }

  // Right metrics & actions
  const metrics = document.createElement("div");
  metrics.className = "hud-metrics";

  // Status Pill
  const pill = document.createElement("div");
  const dot = document.createElement("span");
  dot.className = "status-dot";
  const pillText = document.createElement("span");

  if (ctx.activeMode === "Realtime") {
    const h = ctx.realtimeHealth?.health || "Disconnected";
    const inGame = Boolean(ctx.state?.world?.inGameplay || ctx.realtimeHealth?.inGameplay);
    if (h === "Connected" && inGame) {
      pill.className = "status-pill connected";
      pillText.textContent = "UE4SS • Pronto (Em Jogo)";
    } else if (h === "Connected" && !inGame) {
      pill.className = "status-pill stale";
      pillText.textContent = "UE4SS • Carregando / Menu";
    } else if (h === "Stale") {
      pill.className = "status-pill stale";
      pillText.textContent = "UE4SS Instável";
    } else {
      pill.className = "status-pill disconnected";
      pillText.textContent = "UE4SS Offline";
    }
    pill.title = ctx.realtimeHealth?.message || "";
  } else if (ctx.activeMode === "Offline") {
    const loaded = ctx.loadedSavePath ? ctx.loadedSavePath.split(/[\\/]/).pop() : null;
    pill.className = `status-pill ${loaded ? (ctx.hasUnsavedChanges ? "stale" : "connected") : "disconnected"}`;
    pillText.textContent = loaded
      ? `${loaded}${ctx.hasUnsavedChanges ? " *" : ""}`
      : "Nenhum save";
  } else {
    pill.className = "status-pill demo";
    pillText.textContent = "Modo Demo";
  }
  pill.append(dot, pillText);
  metrics.appendChild(pill);

  // Bytes badge (clickable to edit)
  const bytesBtn = document.createElement("button");
  bytesBtn.type = "button";
  bytesBtn.className = "bytes-badge";
  bytesBtn.title = "Clique para ajustar Bytes de Pesquisa";
  bytesBtn.appendChild(createIconSvg("energy", "#FFD166", 15));
  const bytesText = document.createElement("span");
  bytesText.textContent = `${(ctx.state?.vitals?.researchBytes ?? 0).toLocaleString("pt-BR")} B`;
  bytesBtn.appendChild(bytesText);
  bytesBtn.addEventListener("click", () => ctx.onEditBytes());
  metrics.appendChild(bytesBtn);

  // Offline Save / Quick Backup buttons
  if (ctx.activeMode === "Offline" && ctx.loadedSavePath) {
    const saveBtn = document.createElement("button");
    saveBtn.type = "button";
    saveBtn.className = ctx.hasUnsavedChanges ? "btn btn-primary btn-sm" : "btn btn-success btn-sm";
    saveBtn.textContent = ctx.hasUnsavedChanges ? "Salvar Save *" : "Save Salvo";
    saveBtn.addEventListener("click", () => ctx.onSaveOffline());
    metrics.appendChild(saveBtn);
  }

  const savesBtn = document.createElement("button");
  savesBtn.type = "button";
  savesBtn.className = "btn btn-ghost btn-sm";
  savesBtn.textContent = ctx.activeMode === "Offline" ? "Gerenciar Saves" : "Backup / Saves";
  savesBtn.addEventListener("click", () => ctx.onOpenSaveManager());
  metrics.appendChild(savesBtn);

  container.append(brand, switcher, metrics);
}

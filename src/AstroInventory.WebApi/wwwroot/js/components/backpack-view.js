import { createIconSvg } from "../icons.js";

export function renderBackpackView(container, ctx) {
  container.replaceChildren();
  const state = ctx.state;
  const slots = state?.slots || [];
  const byId = new Map(slots.map((s) => [s.slotId, s]));

  // Vitals bars (O2 & Power)
  const vitalsRow = document.createElement("div");
  vitalsRow.className = "vitals-bars";

  const makeMeter = (label, ratio, cls, onRefill) => {
    const box = document.createElement("div");
    box.className = "vital-meter";
    const head = document.createElement("div");
    head.className = "vital-head";
    const lbl = document.createElement("span");
    const pct = Math.round((ratio ?? 0) * 100);
    lbl.textContent = `${label} ${pct}%`;
    const btn = document.createElement("button");
    btn.type = "button";
    btn.textContent = "Recarregar";
    btn.addEventListener("click", onRefill);
    head.append(lbl, btn);

    const track = document.createElement("div");
    track.className = "meter-track";
    const fill = document.createElement("div");
    fill.className = `meter-fill ${cls}`;
    fill.style.width = `${Math.max(0, Math.min(100, pct))}%`;
    track.appendChild(fill);
    box.append(head, track);
    return box;
  };

  vitalsRow.append(
    makeMeter("Oxigênio (O₂)", state?.vitals?.oxygenRatio ?? 1, "oxygen", () => ctx.onUtility("RefillOxygen")),
    makeMeter("Energia", state?.vitals?.powerRatio ?? 1, "power", () => ctx.onUtility("RefillPower"))
  );
  container.appendChild(vitalsRow);

  // Backpack Chassis
  const chassis = document.createElement("div");
  chassis.className = "backpack-chassis";

  const createSlotEl = (slotId, fallbackLabel, compact = false) => {
    const slot = byId.get(slotId) || { slotId, occupied: false, amount: 0, maxAmount: 1 };
    const catalogItem = slot.itemId ? ctx.catalogById.get(slot.itemId) : null;

    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = `bp-slot${compact ? " compact" : ""}${slot.occupied ? " occupied" : ""}${ctx.selectedSlotId === slotId ? " selected" : ""}${ctx.lastAnimatedSlotId === slotId ? " snap-anim" : ""}`;
    btn.dataset.slotId = slotId;
    btn.setAttribute("aria-label", slot.occupied ? `${fallbackLabel}: ${slot.displayName}` : `${fallbackLabel}: vazio`);

    const tag = document.createElement("span");
    tag.className = "slot-index-tag";
    tag.textContent = fallbackLabel;
    btn.appendChild(tag);

    if (slot.occupied) {
      const orb = document.createElement("div");
      orb.className = "slot-icon-orb";
      const accent = catalogItem?.accentColor || "#00D4FF";
      orb.style.borderColor = `${accent}66`;
      orb.style.background = `${accent}18`;
      orb.appendChild(createIconSvg(catalogItem?.icon || "default", accent, compact ? 18 : 22));
      btn.appendChild(orb);

      const meta = document.createElement("div");
      meta.className = "slot-meta";
      const name = document.createElement("div");
      name.className = "slot-name";
      name.textContent = slot.displayName || slot.itemId || "Item";
      meta.appendChild(name);

      if (slot.canisterFillRatio != null || slot.isStackableOrPartial) {
        const amt = document.createElement("div");
        amt.className = "slot-amount";
        const pct = slot.canisterFillRatio != null
          ? Math.round(slot.canisterFillRatio * 100)
          : (slot.maxAmount > 0 ? Math.round((slot.amount / slot.maxAmount) * 100) : 100);
        amt.textContent = `${Math.max(0, Math.min(100, pct))}%`;
        meta.appendChild(amt);
      }
      btn.appendChild(meta);
    } else {
      const empty = document.createElement("span");
      empty.className = "slot-empty-label";
      empty.textContent = ctx.selectedSlotId === slotId ? "Alvo ativo" : "Vazio";
      btn.appendChild(empty);
    }

    // Click handler
    btn.addEventListener("click", () => ctx.onSlotClick(slot));

    // Drag-and-drop drop target
    btn.addEventListener("dragover", (e) => {
      e.preventDefault();
      e.dataTransfer.dropEffect = "copy";
      btn.classList.add("drag-over");
    });
    btn.addEventListener("dragleave", () => btn.classList.remove("drag-over"));
    btn.addEventListener("drop", (e) => {
      e.preventDefault();
      btn.classList.remove("drag-over");
      const itemId = e.dataTransfer.getData("text/plain");
      if (itemId) {
        ctx.onDropItem(slotId, itemId);
      }
    });

    return btn;
  };

  // Aux Shoulder Slots
  const auxWrap = document.createElement("div");
  const auxLbl = document.createElement("div");
  auxLbl.className = "slot-group-label";
  auxLbl.innerHTML = "<span>Slots Auxiliares (Ombros)</span><span>2 slots</span>";
  const auxRow = document.createElement("div");
  auxRow.className = "aux-row";
  auxRow.append(createSlotEl("aux_left", "ESQ"), createSlotEl("aux_right", "DIR"));
  auxWrap.append(auxLbl, auxRow);

  // Main 2x4 Grid
  const mainWrap = document.createElement("div");
  const mainLbl = document.createElement("div");
  mainLbl.className = "slot-group-label";
  mainLbl.innerHTML = "<span>Mochila Principal (2×4)</span><span>8 slots</span>";
  const mainGrid = document.createElement("div");
  mainGrid.className = "main-grid";
  for (let i = 0; i < 8; i++) {
    mainGrid.appendChild(createSlotEl(`main_${i}`, `#${i + 1}`));
  }
  mainWrap.append(mainLbl, mainGrid);

  // Terrain Tool Slots
  const toolWrap = document.createElement("div");
  const toolLbl = document.createElement("div");
  toolLbl.className = "slot-group-label";
  toolLbl.innerHTML = "<span>Terrain Tool (Augments)</span><span>3 slots</span>";
  const toolRow = document.createElement("div");
  toolRow.className = "tool-row";
  for (let i = 0; i < 3; i++) {
    toolRow.appendChild(createSlotEl(`tool_${i}`, `T${i + 1}`, true));
  }
  toolWrap.append(toolLbl, toolRow);

  chassis.append(auxWrap, mainWrap, toolWrap);
  container.appendChild(chassis);
}

import { createIconSvg } from "../icons.js";

export function openSlotInspector(slot, catalogItem, ctx) {
  const dialog = document.getElementById("slot-inspector-dialog");
  const title = document.getElementById("inspector-title");
  const body = document.getElementById("inspector-body");
  const footer = document.getElementById("inspector-footer");

  title.textContent = `Slot ${slot.slotId}`;
  body.replaceChildren();
  footer.replaceChildren();

  const hero = document.createElement("div");
  hero.className = "inspector-hero";
  const orb = document.createElement("div");
  orb.className = "slot-icon-orb";
  const accent = catalogItem?.accentColor || "#00D4FF";
  orb.style.borderColor = `${accent}66`;
  orb.style.background = `${accent}1A`;
  orb.appendChild(createIconSvg(catalogItem?.icon || "default", accent, 24));
  const info = document.createElement("div");
  const name = document.createElement("div");
  name.style.fontFamily = "var(--font-display)";
  name.style.fontWeight = "700";
  name.style.fontSize = "1.02rem";
  name.textContent = slot.displayName || slot.itemId;
  const bp = document.createElement("div");
  bp.style.fontSize = "0.72rem";
  bp.style.color = "var(--text-secondary)";
  bp.style.wordBreak = "break-all";
  bp.textContent = slot.blueprintPath || slot.itemTypePath || "Item do inventário";
  info.append(name, bp);
  hero.append(orb, info);
  body.appendChild(hero);

  let currentAmount = slot.amount;
  const max = Math.max(1, slot.maxAmount || 1);

  if (slot.isStackableOrPartial || max > 1) {
    const label = document.createElement("label");
    label.className = "field-label";
    label.textContent = slot.canisterFillRatio != null ? "Nível do Recipiente / Carga" : "Quantidade";

    const rangeRow = document.createElement("div");
    rangeRow.className = "range-row";
    const slider = document.createElement("input");
    slider.type = "range";
    slider.min = "0";
    slider.max = String(max);
    slider.value = String(currentAmount);

    const numLabel = document.createElement("span");
    numLabel.style.fontFamily = "var(--font-display)";
    numLabel.style.fontWeight = "700";
    numLabel.style.minWidth = "72px";
    numLabel.style.textAlign = "right";
    numLabel.textContent = slot.canisterFillRatio != null
      ? `${Math.round((currentAmount / max) * 100)}%`
      : `${currentAmount}/${max}`;

    slider.addEventListener("input", () => {
      currentAmount = Number(slider.value);
      numLabel.textContent = slot.canisterFillRatio != null
        ? `${Math.round((currentAmount / max) * 100)}%`
        : `${currentAmount}/${max}`;
    });

    rangeRow.append(slider, numLabel);
    label.appendChild(rangeRow);
    body.appendChild(label);

    const applyAmtBtn = document.createElement("button");
    applyAmtBtn.type = "button";
    applyAmtBtn.className = "btn btn-primary";
    applyAmtBtn.textContent = "Atualizar Carga";
    applyAmtBtn.addEventListener("click", async () => {
      await ctx.onSetAmount(slot.slotId, slot.canisterFillRatio != null
        ? { fillRatio: currentAmount / max }
        : { amount: currentAmount });
      dialog.close();
    });
    footer.appendChild(applyAmtBtn);
  }

  if (slot.itemId) {
    const dupBtn = document.createElement("button");
    dupBtn.type = "button";
    dupBtn.className = "btn btn-ghost";
    dupBtn.textContent = "Duplicar";
    dupBtn.addEventListener("click", async () => {
      await ctx.onDuplicate(slot.itemId, currentAmount);
      dialog.close();
    });
    footer.appendChild(dupBtn);
  }

  const removeBtn = document.createElement("button");
  removeBtn.type = "button";
  removeBtn.className = "btn btn-danger";
  removeBtn.textContent = "Remover";
  removeBtn.addEventListener("click", async () => {
    await ctx.onRemove(slot.slotId);
    dialog.close();
  });

  const closeBtn = document.createElement("button");
  closeBtn.type = "submit";
  closeBtn.value = "cancel";
  closeBtn.className = "btn btn-ghost";
  closeBtn.textContent = "Fechar";

  footer.prepend(removeBtn);
  footer.appendChild(closeBtn);
  dialog.showModal();
}

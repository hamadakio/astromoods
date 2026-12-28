import { createIconSvg } from "../icons.js";

export function renderPresetsPanel(container, presets, ctx) {
  container.replaceChildren();

  if (!presets || presets.length === 0) {
    const empty = document.createElement("div");
    empty.style.color = "var(--text-secondary)";
    empty.textContent = "Nenhum kit cadastrado.";
    container.appendChild(empty);
    return;
  }

  for (const preset of presets) {
    const card = document.createElement("div");
    card.className = "preset-card";

    const top = document.createElement("div");
    const title = document.createElement("div");
    title.className = "preset-title";
    title.appendChild(createIconSvg(preset.icon || "kit", preset.isBuiltIn ? "#FFD166" : "#00D4FF", 18));
    const titleText = document.createElement("span");
    titleText.textContent = preset.name;
    title.appendChild(titleText);

    const desc = document.createElement("p");
    desc.className = "preset-desc";
    desc.textContent = preset.description || `${preset.entries?.length || 0} itens`;
    top.append(title, desc);

    const footer = document.createElement("div");
    footer.className = "preset-footer";
    const count = document.createElement("span");
    count.className = "cat-tag";
    count.textContent = `${preset.entries?.length || 0} item(ns)${preset.isBuiltIn ? "" : " • Custom"}`;

    const actions = document.createElement("div");
    actions.style.display = "flex";
    actions.style.gap = "0.35rem";

    if (!preset.isBuiltIn) {
      const delBtn = document.createElement("button");
      delBtn.type = "button";
      delBtn.className = "btn btn-danger-ghost btn-sm";
      delBtn.textContent = "Excluir";
      delBtn.addEventListener("click", () => ctx.onDelete(preset));
      actions.appendChild(delBtn);
    }

    const applyBtn = document.createElement("button");
    applyBtn.type = "button";
    applyBtn.className = "btn btn-primary btn-sm";
    applyBtn.textContent = "Aplicar";
    applyBtn.addEventListener("click", () => ctx.onApply(preset));
    actions.appendChild(applyBtn);

    footer.append(count, actions);
    card.append(top, footer);
    container.appendChild(card);
  }
}

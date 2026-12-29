import { createIconSvg } from "../icons.js";

function summarizeNode(node, catalogById) {
  const item = catalogById.get(node.itemId);
  const label = item?.namePt || node.itemId;
  if (!node.children || node.children.length === 0) {
    if (node.fillAllSubslotsWithItemId) {
      const fillItem = catalogById.get(node.fillAllSubslotsWithItemId);
      return `${label} (cheio de ${fillItem?.namePt || node.fillAllSubslotsWithItemId})`;
    }
    return label;
  }

  const grouped = new Map();
  for (const ch of node.children) {
    const key = summarizeNode(ch, catalogById);
    grouped.set(key, (grouped.get(key) || 0) + 1);
  }
  const parts = Array.from(grouped.entries()).map(([k, cnt]) => (cnt > 1 ? `${cnt}× ${k}` : k));
  return `${label} → ${parts.join(" + ")}`;
}

export function initAssembliesPanel(container, ctx) {
  const listWrap = document.createElement("div");
  listWrap.className = "assemblies-list";

  // Custom builder section
  const builder = document.createElement("div");
  builder.className = "assembly-builder";
  const builderTitle = document.createElement("h4");
  builderTitle.textContent = "Construtor de Montagem Personalizada";
  builderTitle.style.marginBottom = "0.65rem";

  const nameRow = document.createElement("div");
  nameRow.className = "builder-row";
  const nameInput = document.createElement("input");
  nameInput.type = "text";
  nameInput.className = "exo-input";
  nameInput.placeholder = "Nome (ex.: Base de Hidrazina Custom)";

  const rootSelect = document.createElement("select");
  rootSelect.className = "exo-input";

  const childrenRowsWrap = document.createElement("div");
  childrenRowsWrap.className = "builder-children";

  let childSpecs = [
    { itemId: "medium_storage", fillItemId: "hydrazine" },
    { itemId: "medium_storage", fillItemId: "hydrazine" }
  ];

  const fillRootSelect = () => {
    const prev = rootSelect.value;
    rootSelect.replaceChildren();
    const bases = ctx.getCatalogItems().filter((i) => (i.tier || 1) >= 2 && ["PrinterBase", "Storage", "Vehicle"].includes(i.category));
    for (const b of bases) {
      const opt = document.createElement("option");
      opt.value = b.id;
      opt.textContent = `[T${b.tier}] ${b.namePt}`;
      rootSelect.appendChild(opt);
    }
    if (prev && bases.some((b) => b.id === prev)) {
      rootSelect.value = prev;
    } else if (bases.some((b) => b.id === "platform_large_b")) {
      rootSelect.value = "platform_large_b";
    }
  };

  const renderChildRows = () => {
    childrenRowsWrap.replaceChildren();
    const items = ctx.getCatalogItems();
    const modules = items.filter((i) => (i.tier || 1) >= 2 || i.category === "WidgetModule" || i.category === "Canister");
    const fillers = items.filter((i) => (i.tier || 1) <= 1 && i.category !== "Augment");

    childSpecs.forEach((spec, idx) => {
      const row = document.createElement("div");
      row.className = "builder-child-row";

      const modSel = document.createElement("select");
      modSel.className = "exo-input";
      for (const m of modules) {
        const opt = document.createElement("option");
        opt.value = m.id;
        opt.textContent = `${m.tier >= 2 ? `[T${m.tier}] ` : ""}${m.namePt}`;
        modSel.appendChild(opt);
      }
      modSel.value = spec.itemId;
      modSel.addEventListener("change", () => { spec.itemId = modSel.value; });

      const fillSel = document.createElement("select");
      fillSel.className = "exo-input";
      const noneOpt = document.createElement("option");
      noneOpt.value = "";
      noneOpt.textContent = "Não preencher sub-slots";
      fillSel.appendChild(noneOpt);
      for (const f of fillers) {
        const opt = document.createElement("option");
        opt.value = f.id;
        opt.textContent = `Encher com: ${f.namePt}`;
        fillSel.appendChild(opt);
      }
      fillSel.value = spec.fillItemId || "";
      fillSel.addEventListener("change", () => { spec.fillItemId = fillSel.value; });

      const delBtn = document.createElement("button");
      delBtn.type = "button";
      delBtn.className = "btn btn-danger-ghost btn-sm";
      delBtn.textContent = "✕";
      delBtn.title = "Remover módulo";
      delBtn.addEventListener("click", () => {
        childSpecs.splice(idx, 1);
        renderChildRows();
      });

      row.append(modSel, fillSel, delBtn);
      childrenRowsWrap.appendChild(row);
    });
  };

  const addChildBtn = document.createElement("button");
  addChildBtn.type = "button";
  addChildBtn.className = "btn btn-ghost btn-sm";
  addChildBtn.textContent = "+ Adicionar Módulo";
  addChildBtn.addEventListener("click", () => {
    if (childSpecs.length >= 8) return;
    childSpecs.push({ itemId: "medium_storage", fillItemId: "" });
    renderChildRows();
  });

  const buildPayload = () => ({
    name: nameInput.value.trim() || "Montagem Personalizada",
    description: `${childSpecs.length} módulo(s) acoplado(s)`,
    icon: "platform",
    root: {
      itemId: rootSelect.value,
      children: childSpecs.map((s) => ({
        itemId: s.itemId,
        fillAllSubslotsWithItemId: s.fillItemId || null,
        children: []
      }))
    }
  });

  const builderActions = document.createElement("div");
  builderActions.className = "builder-actions";

  const spawnCustomBtn = document.createElement("button");
  spawnCustomBtn.type = "button";
  spawnCustomBtn.className = "btn btn-accent btn-sm";
  spawnCustomBtn.textContent = "Spawnar Agora";
  spawnCustomBtn.addEventListener("click", () => ctx.onSpawnCustom(buildPayload()));

  const saveCustomBtn = document.createElement("button");
  saveCustomBtn.type = "button";
  saveCustomBtn.className = "btn btn-primary btn-sm";
  saveCustomBtn.textContent = "Salvar Montagem";
  saveCustomBtn.addEventListener("click", async () => {
    if (!nameInput.value.trim()) {
      nameInput.focus();
      return;
    }
    await ctx.onSave(buildPayload());
    nameInput.value = "";
  });

  builderActions.append(addChildBtn, saveCustomBtn, spawnCustomBtn);

  nameRow.append(nameInput, rootSelect);
  builder.append(builderTitle, nameRow, childrenRowsWrap, builderActions);

  const renderList = () => {
    listWrap.replaceChildren();
    const list = ctx.getAssemblies() || [];
    const byId = ctx.getCatalogById();

    for (const asm of list) {
      const card = document.createElement("article");
      card.className = "assembly-card";

      const top = document.createElement("div");
      top.className = "catalog-card-top";
      const orb = document.createElement("div");
      orb.className = "slot-icon-orb";
      orb.style.borderColor = asm.isBuiltIn ? "rgba(255,209,102,0.5)" : "rgba(0,212,255,0.5)";
      orb.style.background = asm.isBuiltIn ? "rgba(255,209,102,0.12)" : "rgba(0,212,255,0.12)";
      orb.appendChild(createIconSvg(asm.icon || "platform", asm.isBuiltIn ? "#FFD166" : "#00D4FF", 20));

      const meta = document.createElement("div");
      meta.className = "slot-meta";
      const title = document.createElement("div");
      title.className = "mission-title";
      title.textContent = asm.name;
      const tree = document.createElement("div");
      tree.className = "assembly-tree-preview";
      tree.textContent = summarizeNode(asm.root, byId);
      meta.append(title, tree);
      top.append(orb, meta);

      const footer = document.createElement("div");
      footer.className = "preset-footer";
      const tag = document.createElement("span");
      tag.className = "cat-tag";
      tag.textContent = asm.isBuiltIn ? "Padrão" : "Custom";

      const btns = document.createElement("div");
      btns.style.display = "flex";
      btns.style.gap = "0.35rem";
      if (!asm.isBuiltIn) {
        const delBtn = document.createElement("button");
        delBtn.type = "button";
        delBtn.className = "btn btn-danger-ghost btn-sm";
        delBtn.textContent = "Excluir";
        delBtn.addEventListener("click", () => ctx.onDelete(asm));
        btns.appendChild(delBtn);
      }

      const spawnBtn = document.createElement("button");
      spawnBtn.type = "button";
      spawnBtn.className = "btn btn-accent btn-sm";
      spawnBtn.textContent = "+ Spawnar Montagem";
      spawnBtn.addEventListener("click", () => ctx.onSpawn(asm));
      btns.appendChild(spawnBtn);

      footer.append(tag, btns);
      card.append(top, footer);
      listWrap.appendChild(card);
    }
  };

  container.replaceChildren(listWrap, builder);

  return {
    refresh: () => {
      fillRootSelect();
      renderChildRows();
      renderList();
    }
  };
}

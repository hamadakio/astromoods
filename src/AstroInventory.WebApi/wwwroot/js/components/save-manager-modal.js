function formatBytes(bytes) {
  if (!bytes || bytes < 1024) return `${bytes || 0} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

function formatDate(iso) {
  if (!iso) return "";
  try {
    return new Date(iso).toLocaleString("pt-BR");
  } catch {
    return iso;
  }
}

export async function renderSaveManagerModal(body, ctx) {
  body.replaceChildren();

  const loading = document.createElement("p");
  loading.style.color = "var(--text-secondary)";
  loading.textContent = "Procurando saves locais (Steam e Xbox/MS Store)...";
  body.appendChild(loading);

  const data = await ctx.api.discoverSaves();
  const backups = ctx.loadedSavePath ? await ctx.api.listBackups(ctx.loadedSavePath) : [];

  body.replaceChildren();

  // Manual path loader
  const manualLabel = document.createElement("label");
  manualLabel.className = "field-label";
  manualLabel.textContent = "Abrir arquivo .savegame manualmente";
  const manualRow = document.createElement("div");
  manualRow.className = "manual-load-row";
  const pathInput = document.createElement("input");
  pathInput.type = "text";
  pathInput.className = "exo-input";
  pathInput.placeholder = `${data.steamDirectory}\\MEU_SAVE.savegame`;
  pathInput.value = ctx.loadedSavePath || "";
  const loadManualBtn = document.createElement("button");
  loadManualBtn.type = "button";
  loadManualBtn.className = "btn btn-primary";
  loadManualBtn.textContent = "Carregar";
  loadManualBtn.addEventListener("click", async () => {
    if (!pathInput.value.trim()) return;
    await ctx.onLoadSave(pathInput.value.trim());
    await renderSaveManagerModal(body, ctx);
  });
  manualRow.append(pathInput, loadManualBtn);
  manualLabel.appendChild(manualRow);
  body.appendChild(manualLabel);

  // Loaded save actions
  if (ctx.loadedSavePath) {
    const actionsRow = document.createElement("div");
    actionsRow.style.display = "flex";
    actionsRow.style.flexWrap = "wrap";
    actionsRow.style.gap = "0.5rem";
    actionsRow.style.marginTop = "0.85rem";

    const saveBtn = document.createElement("button");
    saveBtn.type = "button";
    saveBtn.className = "btn btn-success";
    saveBtn.textContent = "Gravar Alterações (com Backup Auto)";
    saveBtn.addEventListener("click", async () => {
      await ctx.onSaveOffline();
      await renderSaveManagerModal(body, ctx);
    });

    const bakBtn = document.createElement("button");
    bakBtn.type = "button";
    bakBtn.className = "btn btn-accent";
    bakBtn.textContent = "Backup Rápido Agora";
    bakBtn.addEventListener("click", async () => {
      await ctx.onCreateBackup(ctx.loadedSavePath);
      await renderSaveManagerModal(body, ctx);
    });

    actionsRow.append(saveBtn, bakBtn);
    body.appendChild(actionsRow);
  }

  // Discovered saves list
  const hr1 = document.createElement("hr");
  hr1.className = "section-divider";
  body.appendChild(hr1);

  const savesHeading = document.createElement("h4");
  savesHeading.textContent = `Saves Detectados (${data.saves?.length || 0})`;
  body.appendChild(savesHeading);

  const saveList = document.createElement("div");
  saveList.className = "save-list";

  if (!data.saves || data.saves.length === 0) {
    const empty = document.createElement("p");
    empty.style.color = "var(--text-secondary)";
    empty.style.fontSize = "0.82rem";
    empty.textContent = `Nenhum save encontrado em ${data.steamDirectory}. Use o campo acima para indicar qualquer .savegame.`;
    saveList.appendChild(empty);
  } else {
    for (const save of data.saves) {
      const row = document.createElement("div");
      row.className = "save-item";
      const meta = document.createElement("div");
      meta.className = "save-item-meta";
      const name = document.createElement("div");
      name.className = "save-item-name";
      const badge = document.createElement("span");
      badge.className = `platform-badge ${save.platform === "XboxWgs" ? "xbox" : save.platform === "Manual" ? "manual" : ""}`;
      badge.textContent = save.platform;
      name.append(badge, document.createTextNode(save.fileName));

      const sub = document.createElement("div");
      sub.className = "save-item-sub";
      sub.textContent = `${formatBytes(save.sizeBytes)} • ${formatDate(save.lastModifiedUtc)}${save.note ? ` • ${save.note}` : ""}`;
      meta.append(name, sub);

      row.appendChild(meta);
      if (save.isEditableDirectly) {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "btn btn-primary btn-sm";
        btn.textContent = "Abrir";
        btn.addEventListener("click", async () => {
          await ctx.onLoadSave(save.fullPath);
          await renderSaveManagerModal(body, ctx);
        });
        row.appendChild(btn);
      }
      saveList.appendChild(row);
    }
  }
  body.appendChild(saveList);

  // Backups section
  const hr2 = document.createElement("hr");
  hr2.className = "section-divider";
  body.appendChild(hr2);

  const bakHeading = document.createElement("h4");
  bakHeading.textContent = `Backups do Save Atual (${backups.length})`;
  body.appendChild(bakHeading);

  const bakList = document.createElement("div");
  bakList.className = "save-list";

  if (backups.length === 0) {
    const empty = document.createElement("p");
    empty.style.color = "var(--text-secondary)";
    empty.style.fontSize = "0.82rem";
    empty.textContent = ctx.loadedSavePath
      ? "Nenhum backup criado ainda para este save."
      : "Carregue um save para visualizar ou restaurar seus backups.";
    bakList.appendChild(empty);
  } else {
    for (const bak of backups) {
      const row = document.createElement("div");
      row.className = "save-item";
      const meta = document.createElement("div");
      meta.className = "save-item-meta";
      const name = document.createElement("div");
      name.className = "save-item-name";
      name.textContent = bak.backupFileName;
      const sub = document.createElement("div");
      sub.className = "save-item-sub";
      sub.textContent = `${formatDate(bak.createdAtUtc)} • ${formatBytes(bak.sizeBytes)} • ${bak.summary || "Backup"}`;
      meta.append(name, sub);

      const restoreBtn = document.createElement("button");
      restoreBtn.type = "button";
      restoreBtn.className = "btn btn-accent btn-sm";
      restoreBtn.textContent = "Restaurar";
      restoreBtn.addEventListener("click", async () => {
        await ctx.onRestoreBackup(ctx.loadedSavePath, bak.fullPath);
        await renderSaveManagerModal(body, ctx);
      });

      row.append(meta, restoreBtn);
      bakList.appendChild(row);
    }
  }
  body.appendChild(bakList);
}

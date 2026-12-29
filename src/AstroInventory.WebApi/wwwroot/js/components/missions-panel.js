export function initMissionsPanel(container, ctx) {
  const controls = document.createElement("div");
  controls.className = "catalog-controls";

  const searchInput = document.createElement("input");
  searchInput.type = "search";
  searchInput.className = "exo-input";
  searchInput.placeholder = "Buscar por título, descrição, item, planeta, recompensa ou linha...";

  const pills = document.createElement("div");
  pills.className = "category-pills";

  const filtersRow = document.createElement("div");
  filtersRow.className = "mission-filters-row";

  const chainSelect = document.createElement("select");
  chainSelect.className = "exo-input mission-chain-select";
  chainSelect.setAttribute("aria-label", "Filtrar por linha de missão");

  const groupLabel = document.createElement("label");
  groupLabel.className = "toggle-chip";
  const groupCheck = document.createElement("input");
  groupCheck.type = "checkbox";
  groupCheck.checked = true;
  const groupText = document.createElement("span");
  groupText.textContent = "Agrupar por Linha";
  groupLabel.append(groupCheck, groupText);

  const unlockedLabel = document.createElement("label");
  unlockedLabel.className = "toggle-chip";
  const unlockedCheck = document.createElement("input");
  unlockedCheck.type = "checkbox";
  unlockedCheck.checked = false;
  const unlockedText = document.createElement("span");
  unlockedText.textContent = "Só desbloqueadas";
  unlockedLabel.append(unlockedCheck, unlockedText);

  filtersRow.append(chainSelect, groupLabel, unlockedLabel);

  const listEl = document.createElement("div");
  listEl.className = "missions-list";

  let activeFilter = "ALL"; // ALL | Active | Available | Completed
  let selectedChainId = "ALL";
  const collapsedChains = new Set();

  const matchesSearch = (m, term) => {
    if (!term) return true;
    const fields = [
      m.missionId,
      m.title,
      m.description,
      m.chainName,
      m.category,
      m.themeName,
      m.keyItem?.displayName
    ];

    if (Array.isArray(m.objectives)) {
      for (const o of m.objectives) {
        fields.push(o.description, o.objectiveType, o.planet);
        if (Array.isArray(o.targetItems)) {
          for (const t of o.targetItems) fields.push(t.displayName);
        }
      }
    }
    if (Array.isArray(m.rewardItems)) {
      for (const r of m.rewardItems) fields.push(r.displayName);
    }
    if (Array.isArray(m.researchRewards)) {
      for (const r of m.researchRewards) fields.push(r.displayName);
    }
    if (Array.isArray(m.cosmeticRewards)) {
      for (const c of m.cosmeticRewards) fields.push(c);
    }

    return fields.some((f) => typeof f === "string" && f.toLowerCase().includes(term));
  };

  const renderPills = (snap) => {
    const counts = {
      ALL: snap?.totalCount ?? (snap?.missions?.length || 0),
      Active: snap?.activeCount ?? 0,
      Available: snap?.availableCount ?? 0,
      Completed: snap?.completedCount ?? 0
    };

    const filters = [
      { id: "ALL", label: `Todas (${counts.ALL})` },
      { id: "Active", label: `Ativas (${counts.Active})` },
      { id: "Available", label: `Disponíveis (${counts.Available})` },
      { id: "Completed", label: `Concluídas (${counts.Completed})` }
    ];

    pills.replaceChildren();
    for (const f of filters) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `cat-pill${activeFilter === f.id ? " active" : ""}`;
      btn.textContent = f.label;
      btn.addEventListener("click", () => {
        activeFilter = f.id;
        renderList();
      });
      pills.appendChild(btn);
    }
  };

  const renderChainOptions = (snap) => {
    const chains = snap?.chains || [];
    const prev = selectedChainId;
    chainSelect.replaceChildren();

    const optAll = document.createElement("option");
    optAll.value = "ALL";
    optAll.textContent = `Todas as Linhas (${chains.length})`;
    chainSelect.appendChild(optAll);

    let prevStillExists = prev === "ALL";
    for (const ch of chains) {
      const opt = document.createElement("option");
      opt.value = ch.chainId;
      opt.textContent = `${ch.chainName} (${ch.completedCount}/${ch.totalCount})`;
      if (ch.chainId === prev) prevStillExists = true;
      chainSelect.appendChild(opt);
    }

    selectedChainId = prevStillExists ? prev : "ALL";
    chainSelect.value = selectedChainId;
  };

  const jumpToMission = (missionId) => {
    const snap = ctx.getSnapshot();
    const target = (snap?.missions || []).find((x) => x.missionId.toLowerCase() === missionId.toLowerCase());
    if (!target) return;

    if (activeFilter !== "ALL" && target.status !== activeFilter) activeFilter = "ALL";
    if (selectedChainId !== "ALL" && target.chainId !== selectedChainId) selectedChainId = "ALL";
    if (searchInput.value.trim()) searchInput.value = "";
    if (unlockedCheck.checked && target.status === "Available" && !target.prerequisitesMet) unlockedCheck.checked = false;
    collapsedChains.delete(target.chainId);

    renderList();

    requestAnimationFrame(() => {
      const safeId = CSS.escape(target.missionId);
      const card = listEl.querySelector(`[data-mission-id="${safeId}"]`);
      if (card) {
        card.scrollIntoView({ behavior: "smooth", block: "center" });
        card.classList.remove("highlight-jump");
        void card.offsetWidth;
        card.classList.add("highlight-jump");
        setTimeout(() => card.classList.remove("highlight-jump"), 1800);
      }
    });
  };

  const buildMissionCard = (m) => {
    const statusLower = (m.status || "Active").toLowerCase();
    const card = document.createElement("article");
    card.className = `mission-card status-${statusLower}`;
    card.setAttribute("data-mission-id", m.missionId);

    // Header
    const top = document.createElement("div");
    top.className = "mission-card-top";

    const left = document.createElement("div");
    left.className = "mission-card-heading";

    const chainPill = document.createElement("div");
    chainPill.className = "mission-chain-pill";
    const stepText = m.chainOrder > 0
      ? ` • #${m.chainOrder}${m.chainTotal > 0 ? `/${m.chainTotal}` : ""}`
      : "";
    chainPill.textContent = `${m.chainName || "Outras Missões"}${stepText}`;
    left.appendChild(chainPill);

    const title = document.createElement("div");
    title.className = "mission-title";
    title.textContent = m.title || m.missionId;

    const meta = document.createElement("div");
    meta.className = "mission-sub";
    const metaParts = [m.missionId];
    if (m.category && m.category !== m.chainName) metaParts.push(m.category);
    if (m.isEventMission) metaParts.push("Evento");
    meta.textContent = metaParts.join(" • ");

    left.append(title, meta);

    const badges = document.createElement("div");
    badges.className = "mission-badges";
    const st = document.createElement("span");
    if (m.status === "Completed") {
      st.className = "mission-badge completed";
      st.textContent = "Concluída";
    } else if (m.status === "Active") {
      st.className = "mission-badge active";
      st.textContent = "Ativa";
    } else if (!m.prerequisitesMet) {
      st.className = "mission-badge locked";
      st.textContent = "🔒 Bloqueada";
    } else {
      st.className = "mission-badge available";
      st.textContent = "Disponível";
    }
    badges.appendChild(st);

    if (m.byteReward > 0) {
      const b = document.createElement("span");
      b.className = "cat-tag";
      b.style.color = "var(--accent-exo)";
      b.textContent = `+${m.byteReward.toLocaleString("pt-BR")} B`;
      badges.appendChild(b);
    }
    if (m.hasPendingReward) {
      const pr = document.createElement("span");
      pr.className = "cat-tag";
      pr.style.color = "var(--accent-success)";
      pr.textContent = "Recompensa pendente!";
      badges.appendChild(pr);
    }

    top.append(left, badges);
    card.appendChild(top);

    // Description
    if (m.description && m.description.trim().length > 0) {
      const desc = document.createElement("p");
      desc.className = "mission-desc";
      desc.textContent = m.description;
      card.appendChild(desc);
    }

    // Key Item
    if (m.keyItem && m.keyItem.displayName) {
      const keyRow = document.createElement("div");
      keyRow.className = "mission-chips-row";
      const chip = document.createElement("span");
      chip.className = "mission-chip key-item";
      chip.textContent = `🔑 Item-chave: ${m.keyItem.displayName}`;
      keyRow.appendChild(chip);
      card.appendChild(keyRow);
    }

    // Objectives ("O que fazer / entregar")
    const visibleObjs = (m.objectives || []).filter((o) => !o.isHidden || o.progress > 0 || o.isComplete);
    if (visibleObjs.length > 0) {
      const block = document.createElement("div");
      block.className = "mission-section-block";
      const label = document.createElement("div");
      label.className = "mission-section-label";
      label.textContent = "O que fazer / entregar";
      block.appendChild(label);

      const objs = document.createElement("div");
      objs.className = "mission-objectives";
      for (const o of visibleObjs) {
        const row = document.createElement("div");
        row.className = `mission-obj-item${o.isComplete ? " complete" : ""}`;

        const mainLine = document.createElement("div");
        mainLine.className = "mission-obj-row";

        const icon = document.createElement("span");
        icon.className = "mission-obj-check";
        icon.textContent = o.isComplete ? "✓" : "○";
        mainLine.appendChild(icon);

        if (o.objectiveType) {
          const act = document.createElement("span");
          act.className = "mission-obj-action";
          act.textContent = o.objectiveType;
          mainLine.appendChild(act);
        }

        const txt = document.createElement("span");
        txt.className = "mission-obj-text";
        txt.textContent = o.description || "Objetivo";
        mainLine.appendChild(txt);

        const prog = document.createElement("span");
        prog.className = "mission-obj-progress";
        const pVal = Number.isInteger(o.progress) ? o.progress : Number(o.progress).toFixed(1);
        const gVal = Number.isInteger(o.goal) ? o.goal : Number(o.goal).toFixed(1);
        prog.textContent = `${pVal}/${gVal}`;
        mainLine.appendChild(prog);

        row.appendChild(mainLine);

        const extras = document.createElement("div");
        extras.className = "mission-chips-row";
        if (o.planet) {
          const pChip = document.createElement("span");
          pChip.className = "mission-chip planet";
          pChip.textContent = `🪐 ${o.planet}`;
          extras.appendChild(pChip);
        }
        if (o.isOptional) {
          const optChip = document.createElement("span");
          optChip.className = "mission-chip";
          optChip.textContent = "Opcional";
          extras.appendChild(optChip);
        }
        if (Array.isArray(o.targetItems)) {
          for (const t of o.targetItems) {
            const ic = document.createElement("span");
            ic.className = "mission-chip item";
            ic.textContent = t.quantity > 1 ? `${t.quantity}× ${t.displayName}` : t.displayName;
            extras.appendChild(ic);
          }
        }
        if (extras.children.length > 0) {
          row.appendChild(extras);
        }

        if (o.goal > 1) {
          const bar = document.createElement("div");
          bar.className = "mission-obj-bar";
          const fill = document.createElement("div");
          fill.className = "mission-obj-bar-fill";
          const pct = Math.max(0, Math.min(100, (o.progress / o.goal) * 100));
          fill.style.width = `${pct}%`;
          bar.appendChild(fill);
          row.appendChild(bar);
        }

        objs.appendChild(row);
      }
      block.appendChild(objs);
      card.appendChild(block);
    }

    // Rewards ("Recompensas")
    const hasRewards =
      m.byteReward > 0 ||
      (m.rewardItems && m.rewardItems.length > 0) ||
      (m.researchRewards && m.researchRewards.length > 0) ||
      (m.cosmeticRewards && m.cosmeticRewards.length > 0);

    if (hasRewards) {
      const rBlock = document.createElement("div");
      rBlock.className = "mission-section-block";
      const rLabel = document.createElement("div");
      rLabel.className = "mission-section-label";
      const notes = [];
      if (m.deliveryType) notes.push(m.deliveryType);
      if (m.reclaimableReward) notes.push("♻️ Recuperável");
      rLabel.textContent = notes.length > 0 ? `Recompensas (${notes.join(" • ")})` : "Recompensas";
      rBlock.appendChild(rLabel);

      const chips = document.createElement("div");
      chips.className = "mission-chips-row";

      if (m.byteReward > 0) {
        const bc = document.createElement("span");
        bc.className = "mission-chip reward";
        bc.textContent = `⚡ +${m.byteReward.toLocaleString("pt-BR")} Bytes`;
        chips.appendChild(bc);
      }
      if (Array.isArray(m.rewardItems)) {
        for (const r of m.rewardItems) {
          const rc = document.createElement("span");
          rc.className = "mission-chip reward";
          rc.textContent = `📦 ${r.quantity > 1 ? `${r.quantity}× ` : ""}${r.displayName}`;
          chips.appendChild(rc);
        }
      }
      if (Array.isArray(m.researchRewards)) {
        for (const r of m.researchRewards) {
          const rc = document.createElement("span");
          rc.className = "mission-chip research";
          rc.textContent = `📘 Esquema: ${r.displayName}`;
          chips.appendChild(rc);
        }
      }
      if (Array.isArray(m.cosmeticRewards)) {
        for (const c of m.cosmeticRewards) {
          const cc = document.createElement("span");
          cc.className = "mission-chip cosmetic";
          cc.textContent = `🎨 ${c}`;
          chips.appendChild(cc);
        }
      }

      rBlock.appendChild(chips);
      card.appendChild(rBlock);
    }

    // Chain Sequence Links
    const hasPrereqs = m.prerequisites && m.prerequisites.length > 0;
    const hasNext = m.nextMissions && m.nextMissions.length > 0;
    if (hasPrereqs || hasNext) {
      const lBlock = document.createElement("div");
      lBlock.className = "mission-section-block mission-links-block";
      const lRow = document.createElement("div");
      lRow.className = "mission-chips-row";

      if (hasPrereqs) {
        for (const p of m.prerequisites) {
          const btn = document.createElement("button");
          btn.type = "button";
          btn.className = "mission-chip link";
          btn.textContent = `← Anterior: ${p.chainOrder > 0 ? `#${p.chainOrder} ` : ""}${p.title || p.missionId}`;
          btn.addEventListener("click", () => jumpToMission(p.missionId));
          lRow.appendChild(btn);
        }
      }
      if (hasNext) {
        for (const n of m.nextMissions) {
          const btn = document.createElement("button");
          btn.type = "button";
          btn.className = "mission-chip link";
          btn.textContent = `Próxima: ${n.chainOrder > 0 ? `#${n.chainOrder} ` : ""}${n.title || n.missionId} →`;
          btn.addEventListener("click", () => jumpToMission(n.missionId));
          lRow.appendChild(btn);
        }
      }

      lBlock.appendChild(lRow);
      card.appendChild(lBlock);
    }

    // Actions
    const actions = document.createElement("div");
    actions.className = "mission-actions";
    if (m.status !== "Completed") {
      const compBtn = document.createElement("button");
      compBtn.type = "button";
      compBtn.className = "btn btn-success btn-sm";
      compBtn.textContent = "Marcar Concluída";
      compBtn.addEventListener("click", () => ctx.onComplete(m.missionId));
      actions.appendChild(compBtn);
    }
    if (m.status === "Available") {
      const actBtn = document.createElement("button");
      actBtn.type = "button";
      actBtn.className = "btn btn-ghost btn-sm";
      actBtn.textContent = "Ativar";
      actBtn.addEventListener("click", () => ctx.onActivate(m.missionId));
      actions.appendChild(actBtn);
    }
    if (m.hasPendingReward) {
      const claimBtn = document.createElement("button");
      claimBtn.type = "button";
      claimBtn.className = "btn btn-accent btn-sm";
      claimBtn.textContent = "Resgatar Recompensa";
      claimBtn.addEventListener("click", () => ctx.onClaim(m.missionId));
      actions.appendChild(claimBtn);
    }

    if (actions.children.length > 0) {
      card.appendChild(actions);
    }

    return card;
  };

  const renderList = () => {
    const snap = ctx.getSnapshot();
    renderPills(snap);
    renderChainOptions(snap);

    listEl.replaceChildren();
    const subtitle = document.getElementById("missions-subtitle");
    if (subtitle) {
      const avail = snap?.availableCount ?? 0;
      const catalogHint = snap?.catalogLoaded
        ? ` • Catálogo oficial (${snap.catalogMissionCount})`
        : "";
      subtitle.textContent = snap
        ? `${snap.activeCount || 0} ativa(s) • ${avail} disponível(is) • ${snap.completedCount || 0} concluída(s)${catalogHint}${snap.diagnosticNote ? ` — ${snap.diagnosticNote}` : ""}`
        : "Sem dados de missões.";
    }

    const term = searchInput.value.trim().toLowerCase();
    const all = snap?.missions || [];
    const filtered = all.filter((m) => {
      if (activeFilter !== "ALL" && m.status !== activeFilter) return false;
      if (selectedChainId !== "ALL" && m.chainId !== selectedChainId) return false;
      if (unlockedCheck.checked && m.status === "Available" && !m.prerequisitesMet) return false;
      return matchesSearch(m, term);
    });

    if (filtered.length === 0) {
      const empty = document.createElement("div");
      empty.style.color = "var(--text-secondary)";
      empty.style.padding = "1.25rem";
      empty.textContent = all.length === 0
        ? "Nenhuma missão carregada ainda. Entre em um mundo no Modo Tempo Real ou abra um save v53 no Modo Offline."
        : "Nenhuma missão corresponde aos filtros aplicados.";
      listEl.appendChild(empty);
      return;
    }

    const shouldGroup = groupCheck.checked && selectedChainId === "ALL";
    if (!shouldGroup) {
      for (const m of filtered) {
        listEl.appendChild(buildMissionCard(m));
      }
      return;
    }

    // Group filtered missions by chainId preserving order from backend
    const groups = [];
    const byChain = new Map();
    for (const m of filtered) {
      if (!byChain.has(m.chainId)) {
        const g = { chainId: m.chainId, chainName: m.chainName || "Outras Missões", items: [] };
        byChain.set(m.chainId, g);
        groups.push(g);
      }
      byChain.get(m.chainId).items.push(m);
    }

    const chainSummaryMap = new Map((snap?.chains || []).map((c) => [c.chainId, c]));

    for (const g of groups) {
      const summary = chainSummaryMap.get(g.chainId);
      const completed = summary ? summary.CompletedCount ?? summary.completedCount ?? 0 : g.items.filter((i) => i.status === "Completed").length;
      const total = summary ? summary.TotalCount ?? summary.totalCount ?? g.items.length : g.items.length;
      const pct = total > 0 ? Math.round((completed / total) * 100) : 0;
      const isCollapsed = collapsedChains.has(g.chainId) && !term;

      const section = document.createElement("section");
      section.className = "mission-chain-group";

      const header = document.createElement("button");
      header.type = "button";
      header.className = "mission-chain-header";
      header.setAttribute("aria-expanded", String(!isCollapsed));

      const leftH = document.createElement("div");
      leftH.className = "mission-chain-header-left";
      const chevron = document.createElement("span");
      chevron.className = "mission-chain-chevron";
      chevron.textContent = isCollapsed ? "▸" : "▾";
      const hTitle = document.createElement("span");
      hTitle.className = "mission-chain-title";
      hTitle.textContent = g.chainName;
      const hShown = document.createElement("span");
      hShown.className = "mission-chain-count";
      hShown.textContent = `${g.items.length} exibida(s)`;
      leftH.append(chevron, hTitle, hShown);

      const rightH = document.createElement("div");
      rightH.className = "mission-chain-header-right";
      const hProg = document.createElement("span");
      hProg.className = "mission-chain-prog-label";
      hProg.textContent = `${completed}/${total} concluídas (${pct}%)`;
      const bar = document.createElement("div");
      bar.className = "mission-chain-bar";
      const fill = document.createElement("div");
      fill.className = "mission-chain-bar-fill";
      fill.style.width = `${pct}%`;
      bar.appendChild(fill);
      rightH.append(hProg, bar);

      header.append(leftH, rightH);
      header.addEventListener("click", () => {
        if (collapsedChains.has(g.chainId)) collapsedChains.delete(g.chainId);
        else collapsedChains.add(g.chainId);
        renderList();
      });

      section.appendChild(header);

      if (!isCollapsed) {
        const body = document.createElement("div");
        body.className = "mission-chain-body";
        for (const m of g.items) {
          body.appendChild(buildMissionCard(m));
        }
        section.appendChild(body);
      }

      listEl.appendChild(section);
    }
  };

  searchInput.addEventListener("input", renderList);
  chainSelect.addEventListener("change", () => {
    selectedChainId = chainSelect.value;
    renderList();
  });
  groupCheck.addEventListener("change", renderList);
  unlockedCheck.addEventListener("change", renderList);

  controls.append(searchInput, pills, filtersRow);
  container.replaceChildren(controls, listEl);
  renderList();

  return { refresh: renderList };
}

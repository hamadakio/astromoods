import { CATEGORY_LABELS, createIconSvg } from "../icons.js";

const SMALL_CATEGORIES = [
  "ALL",
  "NaturalResource",
  "RefinedResource",
  "AtmosphericResource",
  "CompositeResource",
  "Tool",
  "Augment",
  "WidgetModule",
  "Canister"
];

const LARGE_CATEGORIES = [
  "ALL",
  "PowerModule",
  "Machine",
  "PrinterBase",
  "Storage",
  "Vehicle"
];

const TIER_LABELS = {
  2: "T2 Médio",
  3: "T3 Grande",
  4: "T4 XL"
};

export function initCatalogPanel(container, ctx) {
  const tabsBar = document.createElement("div");
  tabsBar.className = "catalog-tabs";
  tabsBar.setAttribute("role", "tablist");

  const controls = document.createElement("div");
  controls.className = "catalog-controls";

  const searchWrap = document.createElement("div");
  searchWrap.className = "search-wrap";
  const searchIcon = document.createElement("span");
  searchIcon.className = "search-icon";
  searchIcon.textContent = "⌕";
  const searchInput = document.createElement("input");
  searchInput.type = "search";
  searchInput.className = "exo-input";
  searchInput.placeholder = "Buscar item (ex.: composto, gtr, bateria grande, fornalha, rover)...";
  searchInput.setAttribute("aria-label", "Buscar item no catálogo");
  searchWrap.append(searchIcon, searchInput);

  const pills = document.createElement("div");
  pills.className = "category-pills";

  const grid = document.createElement("div");
  grid.className = "catalog-grid";

  let activeTab = "small"; // "small" | "large"
  let activeCategory = "ALL";

  const isInTab = (item, tab) => (tab === "large" ? (item.tier || 1) >= 2 : (item.tier || 1) <= 1);

  const matchesTerm = (item, term) => {
    if (!term) return true;
    return (
      item.name.toLowerCase().includes(term) ||
      item.namePt.toLowerCase().includes(term) ||
      item.id.toLowerCase().includes(term) ||
      (item.tags || []).some((t) => t.toLowerCase().includes(term))
    );
  };

  const renderTabs = () => {
    tabsBar.replaceChildren();
    const all = ctx.getItems();
    const smallCount = all.filter((i) => isInTab(i, "small")).length;
    const largeCount = all.filter((i) => isInTab(i, "large")).length;

    const defs = [
      { id: "small", label: `Mochila & Recursos (${smallCount})` },
      { id: "large", label: `Impressos & Grandes (${largeCount})` }
    ];

    for (const def of defs) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `catalog-tab-btn${activeTab === def.id ? " active" : ""}`;
      btn.setAttribute("role", "tab");
      btn.setAttribute("aria-selected", String(activeTab === def.id));
      btn.textContent = def.label;
      btn.addEventListener("click", () => {
        activeTab = def.id;
        activeCategory = "ALL";
        renderTabs();
        renderPills();
        renderCards();
      });
      tabsBar.appendChild(btn);
    }
  };

  const renderPills = () => {
    pills.replaceChildren();
    const list = activeTab === "large" ? LARGE_CATEGORIES : SMALL_CATEGORIES;
    for (const cat of list) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `cat-pill${activeCategory === cat ? " active" : ""}`;
      btn.textContent = CATEGORY_LABELS[cat] || cat;
      btn.addEventListener("click", () => {
        activeCategory = cat;
        renderPills();
        renderCards();
      });
      pills.appendChild(btn);
    }
  };

  const renderCards = () => {
    grid.replaceChildren();
    const term = searchInput.value.trim().toLowerCase();
    const all = ctx.getItems();
    const tabItems = all.filter((item) => isInTab(item, activeTab));
    const filtered = tabItems.filter((item) => {
      if (activeCategory !== "ALL" && item.category !== activeCategory) return false;
      return matchesTerm(item, term);
    });

    const subtitle = document.getElementById("catalog-subtitle");
    if (subtitle) {
      subtitle.textContent = activeTab === "large"
        ? `${filtered.length} de ${tabItems.length} itens impressos • Spawna direto no chão à sua frente`
        : `${filtered.length} de ${tabItems.length} itens • Arraste para um slot ou clique +`;
    }

    if (filtered.length === 0) {
      const empty = document.createElement("div");
      empty.style.color = "var(--text-secondary)";
      empty.style.padding = "1.2rem";
      empty.style.gridColumn = "1 / -1";
      const otherTab = activeTab === "large" ? "small" : "large";
      const otherMatches = term ? all.filter((i) => isInTab(i, otherTab) && matchesTerm(i, term)).length : 0;
      empty.textContent = otherMatches > 0
        ? `Nenhum item nesta aba — mas encontramos ${otherMatches} resultado(s) na outra aba.`
        : "Nenhum item encontrado para esse filtro.";
      if (otherMatches > 0) {
        const jumpBtn = document.createElement("button");
        jumpBtn.type = "button";
        jumpBtn.className = "btn btn-primary btn-sm";
        jumpBtn.style.marginLeft = "0.65rem";
        jumpBtn.textContent = otherTab === "large" ? "Ir para Impressos & Grandes" : "Ir para Mochila & Recursos";
        jumpBtn.addEventListener("click", () => {
          activeTab = otherTab;
          activeCategory = "ALL";
          renderTabs();
          renderPills();
          renderCards();
        });
        empty.appendChild(jumpBtn);
      }
      grid.appendChild(empty);
      return;
    }

    for (const item of filtered) {
      const isLarge = (item.tier || 1) >= 2;
      const card = document.createElement("article");
      card.className = `catalog-card${isLarge ? " catalog-card-large" : ""}`;
      card.draggable = !isLarge;
      if (!isLarge) {
        card.addEventListener("dragstart", (e) => {
          e.dataTransfer.setData("text/plain", item.id);
          e.dataTransfer.effectAllowed = "copy";
        });
      }

      const top = document.createElement("div");
      top.className = "catalog-card-top";
      const orb = document.createElement("div");
      orb.className = "slot-icon-orb";
      orb.style.borderColor = `${item.accentColor}66`;
      orb.style.background = `${item.accentColor}1A`;
      orb.appendChild(createIconSvg(item.icon, item.accentColor, 20));

      const nameWrap = document.createElement("div");
      nameWrap.className = "slot-meta";
      const namePt = document.createElement("div");
      namePt.className = "catalog-card-name";
      namePt.textContent = item.namePt;
      const nameEn = document.createElement("div");
      nameEn.className = "catalog-card-sub";
      nameEn.textContent = item.name;
      nameWrap.append(namePt, nameEn);
      top.append(orb, nameWrap);

      const bottom = document.createElement("div");
      bottom.className = "catalog-card-actions";
      const tag = document.createElement("span");
      if (isLarge) {
        tag.className = `tier-badge tier-${item.tier}`;
        tag.textContent = TIER_LABELS[item.tier] || `T${item.tier}`;
      } else {
        tag.className = "cat-tag";
        tag.textContent = CATEGORY_LABELS[item.category] || item.category;
      }

      const addBtn = document.createElement("button");
      addBtn.type = "button";
      addBtn.className = isLarge ? "quick-add-btn quick-spawn-btn" : "quick-add-btn";
      addBtn.textContent = isLarge ? "+ Spawnar" : "+ Equipar";
      addBtn.addEventListener("click", () => {
        if (isLarge) {
          ctx.onSpawnWorld(item);
        } else {
          ctx.onQuickAdd(item);
        }
      });

      bottom.append(tag, addBtn);
      card.append(top, bottom);
      grid.appendChild(card);
    }
  };

  searchInput.addEventListener("input", renderCards);
  controls.append(searchWrap, pills);
  container.replaceChildren(tabsBar, controls, grid);
  renderTabs();
  renderPills();
  renderCards();

  return { refresh: () => { renderTabs(); renderCards(); } };
}

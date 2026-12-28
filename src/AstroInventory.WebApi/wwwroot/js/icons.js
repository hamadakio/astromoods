// Lightweight flat SVG icons tailored to Astroneer categories & UI
const ICON_PATHS = {
  compound: '<circle cx="8" cy="9" r="3.5"/><circle cx="16" cy="9" r="3.5"/><circle cx="12" cy="16" r="3.5"/>',
  resin: '<path d="M12 3l6 4v10l-6 4-6-4V7l6-4z"/>',
  organic: '<path d="M5 19c2-8 6-13 14-14-1 8-6 12-14 14z"/><path d="M5 19l6-6"/>',
  clay: '<rect x="4" y="9" width="16" height="8" rx="3"/><path d="M7 9l2-3h6l2 3"/>',
  quartz: '<path d="M12 2l5 7-5 13L7 9l5-7z"/><path d="M7 9h10"/>',
  ammonium: '<circle cx="12" cy="12" r="3"/><circle cx="6" cy="7" r="2"/><circle cx="18" cy="7" r="2"/><circle cx="12" cy="19" r="2"/>',
  graphite: '<polygon points="12,3 20,7.5 20,16.5 12,21 4,16.5 4,7.5"/>',
  laterite: '<path d="M4 16l4-8 4 4 4-6 4 10H4z"/>',
  sphalerite: '<polygon points="12,3 19,12 12,21 5,12"/>',
  malachite: '<path d="M4 14c2-6 14-6 16 0l-3 5H7l-3-5z"/>',
  hematite: '<path d="M6 18l3-10 6-2 3 12H6z"/>',
  wolframite: '<path d="M5 6h14l-2 12H7L5 6z"/><path d="M9 6v12M15 6v12"/>',
  titanite: '<path d="M12 3l8 6-3 11H7L4 9l8-6z"/>',
  astronium: '<polygon points="12,2 15,9 22,9 16,14 18,21 12,17 6,21 8,14 2,9 9,9"/>',
  carbon: '<rect x="5" y="5" width="14" height="14" rx="3"/>',
  ceramic: '<path d="M7 4h10l1 6c0 4-3 10-6 10s-6-6-6-10l1-6z"/>',
  glass: '<polygon points="6,4 18,4 20,20 4,20"/>',
  aluminum: '<path d="M4 16l4-9h8l4 9H4z"/>',
  zinc: '<rect x="4" y="7" width="16" height="10" rx="2"/>',
  copper: '<circle cx="12" cy="12" r="7"/><circle cx="12" cy="12" r="2.5"/>',
  iron: '<path d="M5 8h14v8H5z"/><path d="M8 8v8M16 8v8"/>',
  tungsten: '<polygon points="12,3 20,12 12,21 4,12"/>',
  titanium: '<path d="M12 3l7 4v10l-7 4-7-4V7z"/>',
  gas: '<path d="M7 18a4 4 0 0 1 0-8 5 5 0 0 1 9.5-1.5A3.5 3.5 0 0 1 17 18H7z"/>',
  composite: '<rect x="4" y="4" width="7" height="7" rx="2"/><rect x="13" y="4" width="7" height="7" rx="2"/><rect x="4" y="13" width="7" height="7" rx="2"/><rect x="13" y="13" width="7" height="7" rx="2"/>',
  diamond: '<path d="M6 4h12l4 6-10 11L2 10l4-6z"/><path d="M2 10h20"/>',
  hydrazine: '<path d="M9 3h6v4l3 7v5a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2v-5l3-7V3z"/><path d="M7 14h10"/>',
  tether: '<circle cx="12" cy="7" r="3"/><path d="M12 10v10M8 20h8M6 12h12"/>',
  light: '<circle cx="12" cy="11" r="5"/><path d="M9 19h6M12 2v2"/>',
  oxygen: '<circle cx="12" cy="12" r="8"/><text x="12" y="15" text-anchor="middle" font-size="8" font-family="sans-serif" fill="currentColor" stroke="none">O₂</text>',
  box: '<path d="M12 3l8 4.5v9L12 21l-8-4.5v-9L12 3z"/><path d="M12 12l8-4.5M12 12v9M12 12L4 7.5"/>',
  alert: '<path d="M12 3l9 16H3L12 3z"/><path d="M12 9v4M12 16h.01"/>',
  rocket: '<path d="M12 2c4 3 5 7 5 11l-5 4-5-4c0-4 1-8 5-11z"/><path d="M7 13l-3 3 3 1M17 13l3 3-3 1M10 19l2 3 2-3"/>',
  energy: '<polygon points="13,2 4,14 11,14 10,22 20,10 13,10"/>',
  battery: '<rect x="5" y="7" width="14" height="12" rx="2"/><path d="M9 4h6v3H9zM9 13h6"/>',
  beacon: '<circle cx="12" cy="12" r="3"/><path d="M5 12a7 7 0 0 1 14 0M12 15v6M8 21h8"/>',
  canister: '<rect x="6" y="4" width="12" height="16" rx="4"/><path d="M6 10h12M6 15h12"/>',
  augment: '<circle cx="12" cy="12" r="7"/><circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3"/>',
  drill: '<path d="M5 6h14l-7 15L5 6z"/><path d="M7 10h10M9 14h6"/>',
  kit: '<rect x="4" y="7" width="16" height="13" rx="3"/><path d="M9 7V5a2 2 0 0 1 2-2h2a2 2 0 0 1 2 2v2M4 12h16"/>',
  lithium: '<polygon points="12,3 19,8 19,16 12,21 5,16 5,8"/><circle cx="12" cy="12" r="2.5"/>',
  machine: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09a1.65 1.65 0 0 0-1-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.51-1 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33h.09a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82v.09a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/>',
  printer: '<path d="M6 9V3h12v6"/><rect x="4" y="9" width="16" height="8" rx="2"/><path d="M7 17h10v4H7z"/>',
  platform: '<path d="M3 14l9-5 9 5-9 5-9-5z"/><path d="M6 16v3M18 16v3M12 19v2"/>',
  storage: '<rect x="4" y="4" width="16" height="16" rx="2"/><path d="M4 10h16M4 15h16M10 4v16"/>',
  vehicle: '<rect x="3" y="10" width="18" height="6" rx="2"/><circle cx="7.5" cy="17.5" r="2.2"/><circle cx="16.5" cy="17.5" r="2.2"/><path d="M6 10l2-4h8l2 4"/>',
  shredder: '<path d="M4 6h16l-2 9H6L4 6z"/><path d="M8 15v5M12 15v5M16 15v5"/>',
  default: '<circle cx="12" cy="12" r="7"/>'
};

export function createIconSvg(name, color = "#00D4FF", size = 22) {
  const ns = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(ns, "svg");
  svg.setAttribute("viewBox", "0 0 24 24");
  svg.setAttribute("width", String(size));
  svg.setAttribute("height", String(size));
  svg.setAttribute("fill", "none");
  svg.setAttribute("stroke", color);
  svg.setAttribute("stroke-width", "1.9");
  svg.setAttribute("stroke-linecap", "round");
  svg.setAttribute("stroke-linejoin", "round");
  svg.setAttribute("aria-hidden", "true");
  svg.innerHTML = ICON_PATHS[name] || ICON_PATHS.default;
  return svg;
}

export const CATEGORY_LABELS = {
  ALL: "Todos",
  NaturalResource: "Naturais",
  RefinedResource: "Refinados",
  AtmosphericResource: "Atmosféricos",
  CompositeResource: "Compostos",
  Tool: "Ferramentas",
  Augment: "Augments",
  WidgetModule: "Módulos",
  Canister: "Canisters",
  PowerModule: "Energia",
  Machine: "Máquinas",
  PrinterBase: "Impressoras & Base",
  Storage: "Armazenamento",
  Vehicle: "Veículos & Foguetes"
};

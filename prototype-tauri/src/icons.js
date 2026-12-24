const ICONS = {
  home: '<path d="M9 18V6l10-2v12"/><circle cx="7" cy="18" r="2.2"/><circle cx="17" cy="16" r="2.2"/>',
  lyrics: '<path d="M4 12h2.2l1.8-5.4 2.6 10.8 2.4-7.2 1.8 3.6H20"/>',
  history: '<circle cx="12" cy="12" r="8"/><path d="M12 8v4.2l2.8 1.8"/>',
  notices: '<path d="M6.2 9.2a5.8 5.8 0 1 1 11.6 0c0 3.8 1.4 5.3 1.4 5.3H4.8s1.4-1.5 1.4-5.3"/><path d="M10 18.2a2 2 0 0 0 4 0"/>',
  palette: '<path d="M12 3.6c-4.7 0-8.4 3.4-8.4 7.9 0 4.7 3.8 8.7 8.5 8.7 1.4 0 2.2-.9 2.2-2 0-.8-.5-1.3-.5-2.1 0-.9.7-1.5 1.7-1.5h1.6c2.2 0 3.3-1.4 3.3-3.3 0-4.3-3.6-7.7-8.4-7.7Z"/><circle cx="8.2" cy="9.2" r="1.05"/><circle cx="12" cy="7.5" r="1.05"/><circle cx="15.6" cy="9.3" r="1.05"/><circle cx="8.6" cy="13.3" r="1.05"/>',
  status: '<path d="M3.8 12h3.1l1.8-4.8 2.8 9.6 2.1-4.8H20.2"/>',
  more: '<circle cx="6" cy="12" r="1.5"/><circle cx="12" cy="12" r="1.5"/><circle cx="18" cy="12" r="1.5"/>',
  projects: '<path d="M3.8 8.2h6.1l1.8 1.8H20.2v8.4H3.8z"/><path d="M3.8 8.2V6.2h5.1l1.8 2"/>',
  tools: '<path d="M14.2 6.4 17.6 9.8 9.4 18H6v-3.4z"/><path d="M12.8 7.8 16.2 11.2"/><path d="M4.6 19.4h6.2"/>',
  developer: '<path d="M12 3.2 19.4 6.4v5.4c0 4-3.1 6.6-7.4 8-4.3-1.4-7.4-4-7.4-8V6.4z"/><path d="M9.2 12.1 11.1 14l3.8-4.1"/>',
  settings: '<circle cx="12" cy="12" r="3"/><path d="M12 3.8v2.1M12 18.1v2.1M3.8 12h2.1M18.1 12h2.1M6.1 6.1l1.5 1.5M16.4 16.4l1.5 1.5M17.9 6.1 16.4 7.6M7.6 16.4 6.1 17.9"/>',
  play: '<path d="M8 6.2 18 12 8 17.8z"/>',
  copy: '<rect x="8.2" y="8.2" width="10.2" height="10.2" rx="1.6"/><path d="M5.6 15.2V5.6h9.6"/>',
  mini: '<rect x="3.6" y="6.2" width="16.8" height="11.6" rx="2.2"/><path d="M7 14.6h6.4"/>',
  float: '<rect x="4" y="7.2" width="16" height="9.6" rx="4.8"/><path d="M8 12h8"/>',
  share: '<circle cx="7.2" cy="12" r="2.1"/><circle cx="16.6" cy="7.2" r="2.1"/><circle cx="16.6" cy="16.8" r="2.1"/><path d="M9.1 11.1 14.6 8.1M9.1 12.9l5.5 3"/>',
  search: '<circle cx="11" cy="11" r="5.4"/><path d="M15.2 15.2 19.2 19.2"/>',
  download: '<path d="M12 4.4v10.2"/><path d="M8.2 11.2 12 15l3.8-3.8"/><path d="M5.2 18.6h13.6"/>',
  refresh: '<path d="M19.2 8.2h2v-3"/><path d="M21.2 8.2A8 8 0 0 0 6.4 6.6"/><path d="M4.8 15.8h-2v3"/><path d="M2.8 15.8A8 8 0 0 0 17.6 17.4"/>',
  folder: '<path d="M3.6 7.2h5.4l1.8 1.8h9.6v8.8H3.6z"/>',
  discord: '<path d="M7.2 7.4c-2.6.2-3.8 2.6-3.8 6.4 0 1.8 1.2 2.8 2.6 1.6L8 13.6h8l2.2 1.8c1.4 1.2 2.6.2 2.6-1.6 0-3.8-1.2-6.2-3.8-6.4"/><circle cx="9.4" cy="11.4" r="0.9"/><circle cx="14.6" cy="11.4" r="0.9"/>',
  spark: '<path d="M12 3.2 13.7 8.4 19 10.1 13.7 11.8 12 17 10.3 11.8 5 10.1 10.3 8.4z"/><path d="M18.4 15.4 19 17.2 20.8 17.8 19 18.4 18.4 20.2 17.8 18.4 16 17.8 17.8 17.2z"/>',
  qr: '<rect x="4" y="4" width="6.2" height="6.2" rx="1"/><rect x="13.8" y="4" width="6.2" height="6.2" rx="1"/><rect x="4" y="13.8" width="6.2" height="6.2" rx="1"/><path d="M13.8 13.8h2.4v2.4h-2.4zM17.6 13.8H20v6.2h-2.4M13.8 17.6H16V20"/>',
  code: '<path d="M9 8 4.8 12 9 16"/><path d="M15 8 19.2 12 15 16"/><path d="M13.4 5.4 10.6 18.6"/>',
  text: '<path d="M5 7.2h14"/><path d="M8.2 7.2v10.4"/><path d="M15.8 7.2v10.4"/><path d="M5 17.6h14"/>',
  bell: '<path d="M6.2 9.2a5.8 5.8 0 1 1 11.6 0c0 3.8 1.4 5.3 1.4 5.3H4.8s1.4-1.5 1.4-5.3"/><path d="M10 18.2a2 2 0 0 0 4 0"/>',
  user: '<circle cx="12" cy="8.4" r="3.1"/><path d="M5.4 18.6c1.2-3 3.4-4.5 6.6-4.5s5.4 1.5 6.6 4.5"/>',
  link: '<path d="M9.2 8.2H7.4A3.4 3.4 0 0 0 7.4 15h1.8"/><path d="M14.8 8.2h1.8A3.4 3.4 0 0 1 16.6 15h-1.8"/><path d="M8.6 12h6.8"/>',
  info: '<circle cx="12" cy="12" r="8"/><path d="M12 11.2v4.4"/><path d="M12 8.1h.01"/>',
  update: '<path d="M12 4.2v9.4"/><path d="M8.4 10.2 12 13.8l3.6-3.6"/><path d="M5.4 17.8h13.2"/>',
  shield: '<path d="M12 3.2 19.4 6.4v5.4c0 4-3.1 6.6-7.4 8-4.3-1.4-7.4-4-7.4-8V6.4z"/>',
  terminal: '<rect x="3.6" y="5.2" width="16.8" height="13.6" rx="2"/><path d="M7.2 10.2 10 12.2 7.2 14.2"/><path d="M12.4 14.4h4.4"/>',
  close: '<path d="M7 7 17 17M17 7 7 17"/>',
};

export function iconMarkup(name) {
  const body = ICONS[name];
  if (!body) return "";
  return `<svg class="icon" viewBox="0 0 24 24" aria-hidden="true">${body}</svg>`;
}

export function paintIcons(root = document) {
  const nodes = [];
  if (root instanceof Element && root.matches("[data-icon]")) nodes.push(root);
  nodes.push(...root.querySelectorAll("[data-icon]"));
  for (const node of nodes) {
    if (node.querySelector(":scope > .icon, :scope > .rail-icon, :scope > .heading-icon")) continue;
    const markup = iconMarkup(node.dataset.icon);
    if (!markup) continue;
    if (node.classList.contains("rail-btn")) {
      node.insertAdjacentHTML("afterbegin", `<span class="rail-icon">${markup}</span>`);
    } else if (node.matches("h2, h3")) {
      node.insertAdjacentHTML("afterbegin", `<span class="heading-icon">${markup}</span>`);
    } else {
      node.insertAdjacentHTML("afterbegin", markup);
    }
  }
}

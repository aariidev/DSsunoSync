export const THEMES = [
  { id: "rose", name: "Rosa noche", accent: "#b56c91", strong: "#d985a6", second: "#855aa5", a: "#ff647d", b: "#c183ff" },
  { id: "lavender", name: "Lavanda", accent: "#8d78d6", strong: "#b49cff", second: "#6d5bb8", a: "#b49cff", b: "#7d8cff" },
  { id: "ocean", name: "Océano", accent: "#2aa8b0", strong: "#32d4d8", second: "#2d6f9f", a: "#32d4d8", b: "#4f8dff" },
  { id: "sunset", name: "Atardecer", accent: "#d4784a", strong: "#ff9a62", second: "#b85a6a", a: "#ff9a62", b: "#ff6b8a" },
  { id: "forest", name: "Bosque", accent: "#2f9d74", strong: "#4bd69f", second: "#1f6d54", a: "#4bd69f", b: "#7ad7b0" },
  { id: "midnight", name: "Medianoche", accent: "#4d74d6", strong: "#6e9bff", second: "#314e9c", a: "#6e9bff", b: "#8eb0ff" },
  { id: "aurora", name: "Aurora", accent: "#2bb8a4", strong: "#44f0d1", second: "#1d7f86", a: "#44f0d1", b: "#7af0ff" },
  { id: "cyber", name: "Cyberpunk", accent: "#1fb8d4", strong: "#35e7ff", second: "#d14bff", a: "#35e7ff", b: "#ff4fd8" },
  { id: "ember", name: "Brasas", accent: "#d46a32", strong: "#ff8a4c", second: "#8a3d22", a: "#ff8a4c", b: "#ffb347" },
  { id: "neon", name: "Neón Tokio", accent: "#14b7cc", strong: "#22e6ff", second: "#ff4fd8", a: "#22e6ff", b: "#ff4fd8" },
  { id: "synthwave", name: "Synthwave", accent: "#d24aa8", strong: "#ff5cc8", second: "#6c63ff", a: "#ff5cc8", b: "#6c63ff" },
  { id: "frost", name: "Escarcha", accent: "#5aa8c4", strong: "#9ee7f2", second: "#6d86b8", a: "#9ee7f2", b: "#c5d4ff" },
  { id: "gold", name: "Oro", accent: "#c49a3c", strong: "#f0c56e", second: "#a56b2a", a: "#f0c56e", b: "#ffd9a0" },
  { id: "wine", name: "Vino", accent: "#b24d6a", strong: "#e08aa0", second: "#7a3458", a: "#e08aa0", b: "#c46b8a" },
  { id: "mint", name: "Menta", accent: "#3cb89a", strong: "#7eebc4", second: "#2f8f86", a: "#7eebc4", b: "#b6f3df" },
  { id: "moon", name: "Luna", accent: "#8ea0c4", strong: "#d5def0", second: "#6d7ea8", a: "#d5def0", b: "#9eb0d8" },
  { id: "copper", name: "Cobre", accent: "#c47848", strong: "#e8a06a", second: "#8a4e32", a: "#e8a06a", b: "#f0c2a0" },
  { id: "corsair-rgb", name: "Lucecitas to guapas", accent: "#ff244c", strong: "#ff5a78", second: "#a64cff", a: "#ff244c", b: "#2edee6", exclusive: true },
];

export function themeById(themeId) {
  return THEMES.find((entry) => entry.id === themeId) ?? THEMES[0];
}

export function applyThemeVars(root, themeId) {
  const theme = themeById(themeId);
  root.dataset.theme = theme.id;
  root.style.setProperty("--accent", theme.accent);
  root.style.setProperty("--accent-strong", theme.strong);
  root.style.setProperty("--accent-2", theme.second);
  root.style.setProperty("--progress-a", theme.a);
  root.style.setProperty("--progress-b", theme.b);
  return theme;
}

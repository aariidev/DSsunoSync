import { applyThemeVars } from "./themes.js";
import { isRgbTheme, startRgbCycle, stopRgbCycle } from "./rgb.js";

const els = {
  app: document.querySelector(".float-app"),
  mode: document.querySelector("#float-mode"),
  line: document.querySelector("#float-line"),
  next: document.querySelector("#float-next"),
};

function invoke(command, args) {
  return window.__TAURI__?.core?.invoke(command, args);
}

let currentTheme = "";

function applySnapshot(snapshot) {
  const theme = snapshot.theme === "corsair-rgb" && (!snapshot.developerAuthorized || snapshot.userPreview)
    ? "rose"
    : snapshot.theme || "rose";
  if (theme !== currentTheme) {
    currentTheme = theme;
    applyThemeVars(els.app, theme);
    stopRgbCycle(els.app);
    if (isRgbTheme(theme)) startRgbCycle(els.app);
  }
  const mode = snapshot.floatingLyricsMode || "island";
  els.app.dataset.mode = mode;
  els.mode.textContent = mode === "bar" ? "Barra" : mode === "card" ? "Tarjeta" : "Isla";
  const privateMode = snapshot.privateMode && snapshot.hasTrack;
  const line = snapshot.currentLyric
    || (snapshot.hasTrack ? "♪" : "")
    || snapshot.lyricsStatus
    || "La letra aparecerá aquí";
  els.line.textContent = privateMode ? "Canción de Suno" : line;
  els.next.textContent = mode === "bar" || privateMode ? "" : snapshot.nextLyric || "";
}

document.querySelector("#float-shape").addEventListener("click", () => invoke("cycle_float_mode"));
document.querySelector("#float-close").addEventListener("click", () => invoke("close_float"));

async function connectLive() {
  const api = window.__TAURI__;
  if (!api?.core?.invoke) return;
  try {
    applySnapshot(await api.core.invoke("get_snapshot"));
  } catch {
    els.line.textContent = "No se pudo leer la letra";
  }
  if (api.event?.listen) {
    await api.event.listen("playback", (event) => applySnapshot(event.payload));
  }
}

connectLive();

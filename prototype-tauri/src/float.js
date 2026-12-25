import { applyThemeVars } from "./themes.js";
import { isRgbTheme, startRgbCycle, stopRgbCycle } from "./rgb.js";
import { activeWordForLine, applyRhythmVars, createRhythm, lineForPosition, updateRhythm } from "./rhythm.js";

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
const state = {
  snapshot: null,
  receivedAt: performance.now(),
  rhythm: createRhythm(),
};
const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

function applySnapshot(snapshot) {
  state.snapshot = snapshot;
  state.receivedAt = performance.now();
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

function renderRhythm() {
  const snap = state.snapshot;
  if (!snap) return;
  const playing = Boolean(snap.hasTrack && snap.playing);
  const elapsed = playing ? (performance.now() - state.receivedAt) / 1000 : 0;
  const duration = snap.duration || 0;
  let position = (snap.position || 0) + elapsed;
  if (duration > 0) position = Math.min(position, duration);
  const lyricPosition = position + (snap.lyricsOffsetMs || 0) / 1000;
  const active = lineForPosition(snap.lines, lyricPosition);
  const activeWord = active ? activeWordForLine(active.line, lyricPosition) : { index: -1 };
  updateRhythm(state.rhythm, {
    now: performance.now(),
    position: lyricPosition,
    playing,
    line: active?.line ?? null,
    lineKey: active ? `${active.index}:${active.line.start}:${active.line.text}` : "",
    wordIndex: activeWord.index,
  });
  applyRhythmVars(els.app, state.rhythm, reduceMotion.matches);
  els.app.classList.toggle("is-playing", playing);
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
requestAnimationFrame(function tick() {
  renderRhythm();
  requestAnimationFrame(tick);
});

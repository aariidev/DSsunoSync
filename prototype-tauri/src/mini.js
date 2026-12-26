import { applyThemeVars } from "./themes.js";
import { isRgbTheme, startRgbCycle, stopRgbCycle } from "./rgb.js";
import { activeWordForLine, applyRhythmVars, createRhythm, lineForPosition, updateRhythm } from "./rhythm.js";

const state = {
  snapshot: null,
  receivedAt: performance.now(),
  theme: "",
  rhythm: createRhythm(),
};
const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

const els = {
  app: document.querySelector(".mini-app"),
  cover: document.querySelector("#mini-cover"),
  title: document.querySelector("#mini-title"),
  artist: document.querySelector("#mini-artist"),
  lyric: document.querySelector("#mini-lyric"),
  progress: document.querySelector("#mini-progress"),
  time: document.querySelector("#mini-time"),
};

function invoke(command, args) {
  return window.__TAURI__?.core?.invoke(command, args);
}

function formatTime(totalSeconds) {
  const clamped = Math.max(0, Math.floor(totalSeconds || 0));
  const minutes = String(Math.floor(clamped / 60)).padStart(2, "0");
  const seconds = String(clamped % 60).padStart(2, "0");
  return `${minutes}:${seconds}`;
}

function currentPosition() {
  const snap = state.snapshot;
  if (!snap) return 0;
  if (!snap.playing) return snap.position || 0;
  const elapsed = (performance.now() - state.receivedAt) / 1000;
  const duration = snap.duration || 0;
  const position = (snap.position || 0) + elapsed;
  return duration > 0 ? Math.min(position, duration) : position;
}

function applySnapshot(snapshot) {
  state.snapshot = snapshot;
  state.receivedAt = performance.now();
  const theme = snapshot.theme === "corsair-rgb" && (!snapshot.developerAuthorized || snapshot.userPreview)
    ? "rose"
    : snapshot.theme || "rose";
  if (theme !== state.theme) {
    state.theme = theme;
    applyThemeVars(els.app, theme);
    stopRgbCycle(els.app);
    if (isRgbTheme(theme)) startRgbCycle(els.app);
  }
  els.app.dataset.shape = snapshot.miniPlayerShape || "card";
  const privateMode = snapshot.privateMode && snapshot.hasTrack;
  els.title.textContent = snapshot.hasTrack ? (privateMode ? "Canción de Suno" : snapshot.title) : "Esperando una canción";
  els.artist.textContent = snapshot.hasTrack ? (privateMode ? "SunoSync" : snapshot.artist) : "SunoSync";
  els.lyric.textContent = snapshot.miniPlayerShape === "cover"
    ? ""
    : snapshot.currentLyric || (snapshot.hasTrack ? "♪" : "");
  els.cover.src = snapshot.coverUrl || "/sunosync.png";
  els.app.classList.toggle("is-playing", Boolean(snapshot.hasTrack && snapshot.playing));
  renderClock();
}

function renderClock() {
  const snap = state.snapshot;
  const position = currentPosition();
  const duration = snap?.duration || 0;
  const progress = duration > 0 ? Math.min(1, position / duration) : 0;
  els.progress.style.transform = `scaleX(${progress})`;
  els.time.textContent = formatTime(position);
  renderRhythm(snap, position);
}

function renderRhythm(snap, position) {
  const playing = Boolean(snap?.hasTrack && snap.playing);
  const lyricPosition = position + (snap?.lyricsOffsetMs || 0) / 1000;
  const active = lineForPosition(snap?.lines, lyricPosition);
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
}

function bindUi() {
  document.querySelector("#mini-shape").addEventListener("click", () => invoke("cycle_mini_shape"));
  document.querySelector("#mini-close").addEventListener("click", () => invoke("close_mini"));
  document.querySelector("#mini-open").addEventListener("click", () => invoke("show_main"));
  document.querySelector("#mini-copy").addEventListener("click", async () => {
    const url = state.snapshot?.pageUrl;
    if (!url) return;
    try {
      await navigator.clipboard.writeText(url);
    } catch {
      // The link stays uncopied if the clipboard is unavailable.
    }
  });
  els.cover.addEventListener("click", () => invoke("open_song"));
}

async function connectLive() {
  const api = window.__TAURI__;
  if (!api?.core?.invoke) return;
  try {
    applySnapshot(await api.core.invoke("get_snapshot"));
  } catch {
    els.title.textContent = "No se pudo leer el estado";
  }
  if (api.event?.listen) {
    await api.event.listen("playback", (event) => applySnapshot(event.payload));
  }
}

bindUi();
connectLive();
requestAnimationFrame(function tick() {
  renderClock();
  requestAnimationFrame(tick);
});

"use strict";

const LOCAL_HEALTH_URL = "http://127.0.0.1:47831/health";
const extensionVersion = chrome.runtime.getManifest().version;
const connectButton = document.getElementById("connect");
const statusBox = document.getElementById("status");
const appRow = document.getElementById("app-row");
const appStateText = document.getElementById("app-state");
const permissionRow = document.getElementById("permission-row");
const permissionStateText = document.getElementById("permission-state");
const bridgeRow = document.getElementById("bridge-row");
const bridgeStateText = document.getElementById("bridge-state");
const sunoRow = document.getElementById("suno-row");
const sunoStateText = document.getElementById("suno-state");
const connectionSummary = document.getElementById("connection-summary");
const trackCard = document.getElementById("track-card");
const cover = document.getElementById("cover");
const coverPlaceholder = document.getElementById("cover-placeholder");
const trackTitle = document.getElementById("track-title");
const trackArtist = document.getElementById("track-artist");
const trackState = document.getElementById("track-state");
const trackTimeline = document.getElementById("track-timeline");
const trackProgressFill = document.getElementById("track-progress-fill");
const trackPosition = document.getElementById("track-position");
const trackDuration = document.getElementById("track-duration");
const versionWarning = document.getElementById("version-warning");
const themeLabel = document.getElementById("theme-label");
const themeStatus = document.getElementById("theme-status");
const openTrackButton = document.getElementById("open-track");
const themeNames = {
  rose: "Rosa noche",
  lavender: "Lavanda",
  ocean: "Océano",
  sunset: "Atardecer",
  forest: "Bosque",
  midnight: "Medianoche",
  aurora: "Aurora",
  cyber: "Cyber",
  ember: "Brasas",
  neon: "Neón",
  synthwave: "Synthwave",
  frost: "Escarcha",
  gold: "Oro",
  wine: "Vino",
  mint: "Menta",
  moon: "Luna",
  copper: "Cobre",
  "corsair-rgb": "Corsair RGB"
};

let permissionState = "unknown";
let appStatus = { connected: false, error: "", version: "" };
let latestSnapshot = null;
let latestTrackUrl = "";
let themeCheckInFlight = false;

document.getElementById("version").textContent = `EXT ${extensionVersion}`;

function applyAppTheme(theme) {
  const requestedTheme = String(theme || "").toLowerCase();
  const hasTheme = Object.hasOwn(themeNames, requestedTheme);
  const selectedTheme = hasTheme ? requestedTheme : "rose";
  document.body.dataset.theme = selectedTheme;
  themeLabel.textContent = themeNames[selectedTheme];
  themeStatus.textContent = hasTheme ? "Sincronizado" : "Tema no disponible";
  themeStatus.dataset.connected = String(hasTheme);
}

function setThemeWaiting(message) {
  themeStatus.textContent = message;
  themeStatus.dataset.connected = "false";
}

function showStatus(message, kind = "") {
  statusBox.textContent = message;
  statusBox.className = kind;
  void statusBox.offsetWidth;
  statusBox.classList.add("message-enter");
}

function setRow(row, valueElement, state, value) {
  row.dataset.state = state;
  valueElement.textContent = value;
}

function formatTime(seconds) {
  const totalSeconds = Math.max(0, Math.floor(Number(seconds) || 0));
  const minutes = Math.floor(totalSeconds / 60);
  const secondsPart = String(totalSeconds % 60).padStart(2, "0");
  if (totalSeconds >= 3600) {
    return `${String(Math.floor(totalSeconds / 3600)).padStart(2, "0")}:${String(minutes % 60).padStart(2, "0")}:${secondsPart}`;
  }
  return `${String(minutes).padStart(2, "0")}:${secondsPart}`;
}

function safeSongUrl(value) {
  if (typeof value !== "string" || value.length > 2048) return "";
  try {
    const url = new URL(value);
    return url.protocol === "https:"
      && !url.username && !url.password
      && /(^|\.)suno\.com$/i.test(url.hostname)
      && /^\/song\/[^/?#]+/i.test(url.pathname)
      ? `${url.origin}${url.pathname.match(/^\/song\/[^/?#]+/i)[0]}`
      : "";
  } catch {
    return "";
  }
}

async function readLoopbackPermission() {
  try {
    if (!navigator.permissions?.query) return "no disponible";
    const permission = await navigator.permissions.query({ name: "loopback-network" });
    return permission.state;
  } catch {
    return "no expuesto por el navegador";
  }
}

async function sendWorkerMessage(message) {
  return chrome.runtime.sendMessage(message);
}

async function reportBridgeStatus(connected, error = "") {
  try {
    await sendWorkerMessage({ type: "ARIDEEV_SET_BRIDGE_STATUS", connected, error });
  } catch { /* The popup can still report the app health if its worker is restarting. */ }
}

function renderTrack(snapshot) {
  const report = snapshot?.latestReport;
  const ageMs = report ? Math.max(0, Date.now() - report.lastSeenAt) : Number.POSITIVE_INFINITY;
  const fresh = !!snapshot?.hasRecentSuno && ageMs <= 10000;

  if (!fresh) {
    setRow(sunoRow, sunoStateText, "wait", report ? "Sin señal reciente" : "Abre o recarga Suno");
  } else if (report.hasTrack) {
    setRow(sunoRow, sunoStateText, "ok", report.isPlaying ? "Reproduciendo" : "Canción en pausa");
  } else {
    setRow(sunoRow, sunoStateText, "wait", "Pestaña conectada · esperando canción");
  }

  if (!report?.hasTrack) {
    latestTrackUrl = "";
    openTrackButton.disabled = true;
    trackCard.hidden = true;
    return;
  }

  latestTrackUrl = safeSongUrl(report.pageUrl);
  openTrackButton.disabled = !latestTrackUrl;
  trackCard.hidden = false;
  trackTitle.textContent = report.title || "Canción desconocida";
  trackArtist.textContent = report.artist || "Artista desconocido";
  trackState.textContent = fresh
    ? (report.isPlaying ? "Reproduciendo ahora" : "En pausa")
    : `Última señal hace ${Math.max(1, Math.floor(ageMs / 1000))} s`;
  trackState.style.color = fresh && report.isPlaying ? "#65d8a6" : "#e4b85c";
  const duration = Math.max(0, Number(report.durationSeconds) || 0);
  const position = Math.min(duration || Number.POSITIVE_INFINITY, Math.max(0, Number(report.positionSeconds) || 0));
  const progress = duration > 0 ? Math.min(100, (position / duration) * 100) : 0;
  trackProgressFill.style.width = `${progress}%`;
  trackTimeline.setAttribute("aria-valuemax", String(Math.floor(duration)));
  trackTimeline.setAttribute("aria-valuenow", String(Math.floor(position)));
  trackPosition.textContent = formatTime(position);
  trackDuration.textContent = duration > 0 ? formatTime(duration) : "--:--";

  const nextCover = report.coverUrl || "";
  if (cover.dataset.src !== nextCover) {
    cover.dataset.src = nextCover;
    cover.onerror = () => {
      cover.style.display = "none";
      coverPlaceholder.style.display = "block";
    };
    if (nextCover) {
      cover.src = nextCover;
      cover.style.display = "block";
      coverPlaceholder.style.display = "none";
    } else {
      cover.removeAttribute("src");
      cover.style.display = "none";
      coverPlaceholder.style.display = "block";
    }
  }
}

function renderSnapshot(snapshot) {
  if (!snapshot?.ok) return;
  latestSnapshot = snapshot;
  const now = Date.now();
  const bridge = snapshot.bridgeStatus;
  const bridgeFresh = bridge && now - bridge.updatedAt <= 20000;

  setRow(appRow, appStateText, appStatus.connected ? "ok" : (appStatus.error ? "bad" : "wait"),
    appStatus.connected ? `Conectada · v${appStatus.version || "?"}` : (appStatus.error ? "No responde" : "Sin comprobar"));
  const bridgeConnected = !!bridge?.connected && bridgeFresh;
  connectionSummary.textContent = appStatus.connected
    ? (bridgeConnected ? "CONECTADO" : "APP ACTIVA")
    : (appStatus.error ? "SIN CONEXIÓN" : "ESPERANDO");
  connectionSummary.dataset.state = appStatus.connected ? (bridgeConnected ? "ok" : "wait") : "bad";

  const permissionLabel = permissionState === "granted" ? "Concedido"
    : permissionState === "denied" ? "Bloqueado"
    : permissionState === "prompt" ? "Pendiente de permiso"
    : permissionState;
  setRow(permissionRow, permissionStateText,
    permissionState === "granted" ? "ok" : permissionState === "denied" ? "bad" : "wait",
    permissionLabel);

  if (snapshot.retryPending) {
    setRow(bridgeRow, bridgeStateText, "wait", "Reintentando envío");
  } else if (bridge?.connected && bridgeFresh) {
    setRow(bridgeRow, bridgeStateText, "ok", "Comunicando con la app");
  } else if (bridge?.connected) {
    setRow(bridgeRow, bridgeStateText, "wait", "Esperando datos recientes");
  } else if (bridge?.error) {
    setRow(bridgeRow, bridgeStateText, "bad", "Sin conexión local");
  } else {
    setRow(bridgeRow, bridgeStateText, "wait", "Aún sin una canción enviada");
  }

  const appVersion = appStatus.version;
  if (appStatus.connected && appVersion && appVersion !== extensionVersion) {
    versionWarning.style.display = "block";
    versionWarning.textContent = `Ari, la app está en ${appVersion} y la extensión en ${extensionVersion}. Actualiza SunoSync y la extensión desde la tienda del navegador o recárgala en brave://extensions, chrome://extensions o edge://extensions.`;
  } else {
    versionWarning.style.display = "none";
    versionWarning.textContent = "";
  }

  renderTrack(snapshot);
}

async function refreshSnapshot() {
  try {
    const snapshot = await sendWorkerMessage({ type: "ARIDEEV_GET_STATUS" });
    renderSnapshot(snapshot);
  } catch {
    setRow(bridgeRow, bridgeStateText, "wait", "Reiniciando el conector…");
  }
}

async function checkAppHealth({ testWorker = false, silent = false } = {}) {
  if (!silent) {
    connectButton.disabled = true;
    showStatus("Ari, comprobando el puente y el permiso local…");
  }

  let healthReached = false;
  try {
    // Keep the first loopback request directly inside the popup click handler so
    // Chromium can show its local-network permission prompt when needed.
    const response = await fetch(LOCAL_HEALTH_URL, {
      method: "GET",
      mode: "cors",
      cache: "no-store",
      targetAddressSpace: "loopback"
    });
    if (!response.ok) {
      if (response.status === 401)
        throw new Error("Recarga SunoSync Connector desde la página de extensiones del navegador.");
      throw new Error(`SunoSync respondió HTTP ${response.status}.`);
    }
    const health = await response.json();
    if (!health?.ok) throw new Error("La app respondió, pero no confirmó que el puente esté activo.");

    healthReached = true;
    appStatus = { connected: true, error: "", version: String(health.version || "") };
    applyAppTheme(health.theme);
    permissionState = await readLoopbackPermission();

    if (testWorker) {
      const workerTest = await sendWorkerMessage({ type: "ARIDEEV_TEST_BRIDGE" });
      if (!workerTest?.ok)
        throw new Error(`La página llega a SunoSync, pero el service worker no: ${workerTest?.error || "sin respuesta"}`);
    }

    showStatus(silent
      ? `Ari, SunoSync está conectado · v${appStatus.version || "?"}.`
      : "¡Conexión comprobada, Ari! Vuelve a Suno y reproduce una canción.", "ok");
    await refreshSnapshot();
  } catch (error) {
    const message = String(error?.message || error).slice(0, 200);
    permissionState = await readLoopbackPermission();
    if (!healthReached) appStatus = { connected: false, error: message, version: "" };
    if (!healthReached) setThemeWaiting("App no conectada");
    await reportBridgeStatus(false, message);
    showStatus(healthReached
      ? `Ari, la app responde, pero falló el envío de la extensión. Detalle: ${message}`
      : `Ari, no pude conectar con SunoSync. Comprueba que esté abierto y permite el acceso local si el navegador lo pregunta. Detalle: ${message}`, "bad");
  } finally {
    if (!silent) connectButton.disabled = false;
    renderSnapshot(latestSnapshot);
  }
}

async function syncThemeFromApp() {
  if (permissionState !== "granted" || themeCheckInFlight) return;
  themeCheckInFlight = true;
  const controller = new AbortController();
  const timeoutId = window.setTimeout(() => controller.abort(), 2200);
  try {
    const response = await fetch(LOCAL_HEALTH_URL, {
      method: "GET",
      mode: "cors",
      cache: "no-store",
      targetAddressSpace: "loopback",
      signal: controller.signal
    });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    const health = await response.json();
    if (!health?.ok) throw new Error("Respuesta de SunoSync no válida");
    appStatus = { connected: true, error: "", version: String(health.version || "") };
    applyAppTheme(health.theme);
    renderSnapshot(latestSnapshot);
  } catch {
    if (appStatus.connected) {
      appStatus = { connected: false, error: "", version: "" };
      setThemeWaiting("App no conectada");
      renderSnapshot(latestSnapshot);
    }
  } finally {
    window.clearTimeout(timeoutId);
    themeCheckInFlight = false;
  }
}

function renderPermissionPrompt() {
  permissionState = permissionState || "unknown";
  if (permissionState === "denied") {
    showStatus("Ari, el navegador bloqueó la red local. Permite el acceso de esta extensión a la red local / loopback.", "bad");
  } else if (permissionState !== "granted") {
    showStatus("Ari, pulsa Conectar para autorizar y comprobar la conexión local.");
  }
}

connectButton.addEventListener("click", async () => {
  // The fetch is the first awaited operation, preserving the extension popup's user gesture.
  await checkAppHealth({ testWorker: true });
});

document.getElementById("open-suno").addEventListener("click", () => {
  chrome.tabs.create({ url: "https://suno.com" });
});

openTrackButton.addEventListener("click", () => {
  if (latestTrackUrl) chrome.tabs.create({ url: latestTrackUrl });
});

document.getElementById("copy-diagnosis").addEventListener("click", async event => {
  const report = latestSnapshot?.latestReport;
  const bridge = latestSnapshot?.bridgeStatus;
  const diagnosis = {
    extensionVersion,
    appVersion: appStatus.version || null,
    appConnected: appStatus.connected,
    loopbackPermission: permissionState,
    extensionToAppConnected: !!bridge?.connected,
    retryPending: !!latestSnapshot?.retryPending,
    sunoPageRecent: !!latestSnapshot?.hasRecentSuno,
    playerDetected: !!report?.hasTrack,
    playerState: report?.hasTrack ? (report.isPlaying ? "playing" : "paused") : "idle",
    mediaDiagnostics: report?.diagnosticMessage || "",
    lastBridgeError: bridge?.error || appStatus.error || "",
    generatedAt: new Date().toISOString()
  };
  try {
    await navigator.clipboard.writeText(JSON.stringify(diagnosis, null, 2));
    showStatus("Diagnóstico copiado, Ari. No incluye el título ni el artista.", "ok");
  } catch (error) {
    showStatus(`Ari, no pude copiar el diagnóstico: ${String(error?.message || error)}`, "bad");
  }
});

(async () => {
  permissionState = await readLoopbackPermission();
  setThemeWaiting(permissionState === "granted" ? "Consultando app…" : "Conecta SunoSync");
  await refreshSnapshot();
  if (permissionState === "granted") await checkAppHealth({ silent: true });
  else renderPermissionPrompt();
  renderSnapshot(latestSnapshot);
  window.setInterval(refreshSnapshot, 1800);
  window.setInterval(syncThemeFromApp, 5000);
})();

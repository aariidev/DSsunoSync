"use strict";

const LOCAL_TRACK_URL = "http://127.0.0.1:47831/track";
const LOCAL_LYRICS_URL = "http://127.0.0.1:47831/lyrics";
const LOCAL_HEALTH_URL = "http://127.0.0.1:47831/health";
const LOCAL_COMMAND_URL = "http://127.0.0.1:47831/command";
const LOCAL_PAIR_URL = "http://127.0.0.1:47831/pair";
const BRIDGE_TOKEN_PLACEHOLDER = "__SUNOSYNC_BRIDGE_TOKEN__";
const BRIDGE_AUTH_TOKEN = "__SUNOSYNC_BRIDGE_TOKEN__";
// La copia local que extrae la app lleva el token incrustado. La versión de
// tienda conserva el marcador y pide el token al puente al arrancar.
const HAS_EMBEDDED_TOKEN = BRIDGE_AUTH_TOKEN !== BRIDGE_TOKEN_PLACEHOLDER;
const STORAGE_TOKEN_KEY = "sunosyncBridgeToken";
let runtimeBridgeToken = HAS_EMBEDDED_TOKEN ? BRIDGE_AUTH_TOKEN : "";
let pairingInFlight = null;
const RETRY_ALARM = "ARIDEEV_RETRY_LATEST_TRACK";
const APP_UPDATE_ALARM = "ARIDEEV_CHECK_APP_UPDATE";
const APP_UPDATE_CHECK_INTERVAL_MINUTES = 5;
const SESSION_KEYS = {
  bridge: "bridgeStatus",
  reports: "sunoReportsByTab",
  retry: "latestRetryPayload"
};

let trackQueue = Promise.resolve();
let pendingTrackJob = null;
let trackPump = null;
const supersededTrackReplies = [];
let appUpdateCheckInFlight = false;
let reportsCache = null;
let reportsPersistedAt = 0;
let retryState;
let retryLoaded = false;
let retryPersistedAt = 0;
let lastBridgeStatusKey = "";
let lastBridgeStatusPersistedAt = 0;
let lastDeliveryAttemptAt = 0;

const REPORTS_PERSIST_INTERVAL_MS = 1000;
const BRIDGE_STATUS_PERSIST_INTERVAL_MS = 4000;
const OFFLINE_RETRY_INTERVAL_MS = 1200;

function compareVersions(left, right) {
  const parse = value => {
    const match = /^(\d+)\.(\d+)\.(\d+)$/.exec(String(value || ""));
    return match ? match.slice(1).map(Number) : null;
  };
  const leftParts = parse(left);
  const rightParts = parse(right);
  if (!leftParts || !rightParts) return 0;

  for (let index = 0; index < leftParts.length; index++) {
    if (leftParts[index] !== rightParts[index])
      return leftParts[index] > rightParts[index] ? 1 : -1;
  }
  return 0;
}

async function ensureAppUpdateAlarm() {
  const existingAlarm = await chrome.alarms.get(APP_UPDATE_ALARM);
  if (existingAlarm?.periodInMinutes === APP_UPDATE_CHECK_INTERVAL_MINUTES) return;
  if (existingAlarm) await chrome.alarms.clear(APP_UPDATE_ALARM);
  await chrome.alarms.create(APP_UPDATE_ALARM, {
    delayInMinutes: APP_UPDATE_CHECK_INTERVAL_MINUTES,
    periodInMinutes: APP_UPDATE_CHECK_INTERVAL_MINUTES
  });
}

async function checkForAppUpdate() {
  // Solo la copia local (extraída por la app) puede recargarse para adoptar
  // archivos nuevos. La versión de tienda se actualiza desde el navegador.
  if (!HAS_EMBEDDED_TOKEN) return;
  if (appUpdateCheckInFlight) return;
  appUpdateCheckInFlight = true;
  try {
    const response = await fetch(LOCAL_HEALTH_URL, {
      method: "GET",
      mode: "cors",
      cache: "no-store",
      targetAddressSpace: "loopback"
    });
    if (!response.ok) return;

    const health = await response.json();
    const extensionVersion = chrome.runtime.getManifest().version;
    if (health?.ok && compareVersions(health.version, extensionVersion) > 0) {
      console.info(`[SunoSync] La app v${health.version} está lista; recargando la extensión v${extensionVersion}.`);
      chrome.runtime.reload();
    }
  } catch (error) {
    console.debug("[SunoSync] No se pudo comprobar si hay una actualización de la extensión:", error);
  } finally {
    appUpdateCheckInFlight = false;
  }
}

function scheduleAppUpdateCheck() {
  if (!HAS_EMBEDDED_TOKEN) return;
  ensureAppUpdateAlarm().catch(error =>
    console.error("[SunoSync] No se pudo programar la comprobación de actualizaciones:", error));
}

chrome.runtime.onInstalled.addListener(scheduleAppUpdateCheck);
chrome.runtime.onStartup.addListener(scheduleAppUpdateCheck);
scheduleAppUpdateCheck();

async function getBridgeToken({ forceRepair = false } = {}) {
  if (HAS_EMBEDDED_TOKEN) return BRIDGE_AUTH_TOKEN;
  if (!forceRepair && runtimeBridgeToken) return runtimeBridgeToken;
  if (!forceRepair) {
    const stored = await chrome.storage.local.get(STORAGE_TOKEN_KEY);
    if (stored?.[STORAGE_TOKEN_KEY]) {
      runtimeBridgeToken = String(stored[STORAGE_TOKEN_KEY]);
      return runtimeBridgeToken;
    }
  }
  if (!pairingInFlight) {
    pairingInFlight = (async () => {
      const response = await fetch(LOCAL_PAIR_URL, {
        method: "POST",
        mode: "cors",
        cache: "no-store",
        targetAddressSpace: "loopback"
      });
      if (!response.ok) {
        throw new Error(`No se pudo emparejar con SunoSync (HTTP ${response.status})`);
      }
      const data = await response.json();
      const token = String(data?.token || "").trim();
      if (!token) throw new Error("SunoSync no devolvió un token válido.");
      runtimeBridgeToken = token;
      await chrome.storage.local.set({ [STORAGE_TOKEN_KEY]: token });
      return token;
    })().finally(() => {
      pairingInFlight = null;
    });
  }
  return pairingInFlight;
}

async function fetchBridgeWithToken(url, options = {}) {
  let token = await getBridgeToken();
  const buildHeaders = currentToken => ({
    ...(options.headers || {}),
    "X-SunoSync-Token": currentToken
  });
  let response = await fetch(url, {
    ...options,
    headers: buildHeaders(token),
    mode: "cors",
    cache: "no-store",
    targetAddressSpace: "loopback"
  });
  if (response.status === 401 && !HAS_EMBEDDED_TOKEN) {
    token = await getBridgeToken({ forceRepair: true });
    response = await fetch(url, {
      ...options,
      headers: buildHeaders(token),
      mode: "cors",
      cache: "no-store",
      targetAddressSpace: "loopback"
    });
  }
  return response;
}

async function postLyricsToDesktop(payload) {
  const response = await fetchBridgeWithToken(LOCAL_LYRICS_URL, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload)
  });
  if (!response.ok) {
    const body = await response.text().catch(() => "");
    throw new Error(`Puente local HTTP ${response.status}${body ? `: ${body.slice(0, 160)}` : ""}`);
  }
}

async function postToDesktop(payload) {
  const response = await fetchBridgeWithToken(LOCAL_TRACK_URL, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload)
  });

  if (!response.ok) {
    const body = await response.text().catch(() => "");
    throw new Error(`Puente local HTTP ${response.status}${body ? `: ${body.slice(0, 160)}` : ""}`);
  }
  const result = await response.json().catch(() => ({ ok: true }));
  if (result?.command) void handleBridgeCommand(result.command);
  return result;
}

async function handleBridgeCommand(command) {
  const cmd = String(command || "").trim();
  if (!cmd) return;
  if (cmd === "reload") {
    console.info("[SunoSync] Recargando extensión por solicitud de la app.");
    chrome.runtime.reload();
    return;
  }
  if (!["toggle-play", "next", "prev"].includes(cmd)) return;
  try {
    const reports = await loadReportsCache();
    const list = Object.values(reports || {});
    const target = list
      .filter(report => report.hasTrack && report.isPlaying)
      .sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0]
      || list.sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0];
    let tabId = target?.tabId;
    if (!Number.isInteger(tabId)) {
      const tabs = await chrome.tabs.query({ url: ["https://suno.com/*", "https://*.suno.com/*"] });
      tabId = tabs?.[0]?.id;
    }
    if (Number.isInteger(tabId)) {
      await chrome.tabs.sendMessage(tabId, { type: "ARIDEEV_MEDIA_COMMAND", command: cmd });
    }
  } catch (error) {
    console.debug("[SunoSync] No se pudo enviar el control remoto a Suno:", error);
  }
}

async function pollBridgeCommand() {
  try {
    const response = await fetchBridgeWithToken(LOCAL_COMMAND_URL, { method: "GET" });
    if (!response.ok) return;
    const data = await response.json().catch(() => null);
    if (data?.command) await handleBridgeCommand(data.command);
  } catch { /* App offline or idle; next heartbeat retries. */ }
}

async function setBridgeStatus(connected, error = "") {
  const now = Date.now();
  const normalizedError = String(error || "").slice(0, 180);
  const bridgeStatus = {
    connected: !!connected,
    error: normalizedError,
    updatedAt: now
  };
  const statusKey = connected ? "1|" : `0|${normalizedError}`;
  if (statusKey === lastBridgeStatusKey && now - lastBridgeStatusPersistedAt < BRIDGE_STATUS_PERSIST_INTERVAL_MS)
    return bridgeStatus;

  lastBridgeStatusKey = statusKey;
  lastBridgeStatusPersistedAt = now;
  await chrome.storage.session.set({ [SESSION_KEYS.bridge]: bridgeStatus });
  try {
    await chrome.action.setBadgeText({ text: connected ? "✓" : "!" });
    await chrome.action.setBadgeBackgroundColor({ color: connected ? "#28b987" : "#e15a73" });
  } catch { /* The popup keeps the full connection state if badges are unavailable. */ }
  return bridgeStatus;
}

function safeCoverUrl(value) {
  if (typeof value !== "string" || value.length > 2048) return "";
  try {
    const url = new URL(value);
    return url.protocol === "https:" && !url.username && !url.password ? url.href : "";
  } catch {
    return "";
  }
}

function safeSongUrl(value) {
  if (typeof value !== "string" || value.length > 2048) return "";
  try {
    const url = new URL(value);
    const songPath = url.pathname.match(/^\/song\/[^/?#]+/i);
    return url.protocol === "https:"
      && !url.username && !url.password
      && /(^|\.)suno\.com$/i.test(url.hostname)
      && songPath
      ? `${url.origin}${songPath[0]}`
      : "";
  } catch {
    return "";
  }
}

async function loadReportsCache() {
  if (reportsCache) return reportsCache;
  const stored = await chrome.storage.session.get(SESSION_KEYS.reports);
  reportsCache = stored[SESSION_KEYS.reports] || {};
  reportsPersistedAt = Date.now();
  return reportsCache;
}

async function persistReports() {
  if (!reportsCache) return;
  const entries = Object.entries(reportsCache).sort((a, b) => b[1].lastSeenAt - a[1].lastSeenAt);
  for (const [oldTabId] of entries.slice(12)) delete reportsCache[oldTabId];
  reportsPersistedAt = Date.now();
  await chrome.storage.session.set({ [SESSION_KEYS.reports]: reportsCache });
}

async function cacheSunoReport(tabId, payload) {
  const reports = await loadReportsCache();
  const now = Date.now();
  const key = String(tabId);
  const previous = reports[key];
  const report = {
    tabId,
    hasTrack: !!payload.hasTrack,
    title: String(payload.title || "Canción desconocida").slice(0, 120),
    artist: String(payload.artist || "Artista desconocido").slice(0, 100),
    coverUrl: safeCoverUrl(payload.coverUrl),
    pageUrl: safeSongUrl(payload.pageUrl),
    durationSeconds: Math.max(0, Number(payload.durationSeconds) || 0),
    positionSeconds: Math.max(0, Number(payload.positionSeconds) || 0),
    isPlaying: !!payload.isPlaying,
    diagnosticMessage: String(payload.diagnosticMessage || "").slice(0, 180),
    extensionVersion: String(payload.extensionVersion || "").slice(0, 24),
    lastSeenAt: now
  };
  reports[key] = report;

  // Position changes arrive ~11 times per second. Keep the freshest value in
  // memory and only flush to session storage periodically or on real changes.
  const importantChange = !previous
    || previous.hasTrack !== report.hasTrack
    || previous.title !== report.title
    || previous.artist !== report.artist
    || previous.isPlaying !== report.isPlaying
    || previous.coverUrl !== report.coverUrl
    || previous.pageUrl !== report.pageUrl
    || previous.durationSeconds !== report.durationSeconds
    || previous.extensionVersion !== report.extensionVersion;
  if (importantChange || now - reportsPersistedAt >= REPORTS_PERSIST_INTERVAL_MS)
    await persistReports();
}

async function getRetryState() {
  if (!retryLoaded) {
    const stored = await chrome.storage.session.get(SESSION_KEYS.retry);
    retryState = stored[SESSION_KEYS.retry] || null;
    retryLoaded = true;
  }
  return retryState || null;
}

async function storeRetryState(value, { persist = true } = {}) {
  retryState = value;
  retryLoaded = true;
  if (persist) {
    retryPersistedAt = Date.now();
    if (value) await chrome.storage.session.set({ [SESSION_KEYS.retry]: value });
    else await chrome.storage.session.remove(SESSION_KEYS.retry);
  }
}

async function getStatusSnapshot() {
  const stored = await chrome.storage.session.get([
    SESSION_KEYS.bridge,
    SESSION_KEYS.reports,
    SESSION_KEYS.retry
  ]);
  const now = Date.now();
  const reportsSource = reportsCache || stored[SESSION_KEYS.reports] || {};
  const reports = Object.values(reportsSource);
  const recent = reports.filter(report => now - report.lastSeenAt <= 10000);
  const active = recent
    .filter(report => report.hasTrack && report.isPlaying)
    .sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0];
  const latest = active || reports.sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0] || null;
  const retry = retryLoaded ? retryState : stored[SESSION_KEYS.retry];

  return {
    ok: true,
    extensionVersion: chrome.runtime.getManifest().version,
    bridgeStatus: stored[SESSION_KEYS.bridge] || null,
    hasRecentSuno: recent.length > 0,
    latestReport: latest,
    retryPending: !!retry
  };
}

async function scheduleRetry(attempt) {
  const delayInMinutes = Math.min(5, 0.5 * (2 ** Math.min(attempt, 4)));
  await chrome.alarms.create(RETRY_ALARM, { delayInMinutes });
}

async function saveRetry(payload, attempt = 0) {
  await storeRetryState({ payload, attempt, updatedAt: Date.now() });
  await scheduleRetry(attempt);
}

async function updatePendingPayload(payload) {
  const current = await getRetryState();
  if (!current) return false;
  const updated = { ...current, payload, updatedAt: Date.now() };
  const now = Date.now();
  const shouldPersist = now - retryPersistedAt >= REPORTS_PERSIST_INTERVAL_MS;
  await storeRetryState(updated, { persist: shouldPersist });
  return true;
}

async function clearRetry() {
  if (!(await getRetryState())) return;
  await storeRetryState(null);
  await chrome.alarms.clear(RETRY_ALARM);
}

async function deliverTrack(payload) {
  lastDeliveryAttemptAt = Date.now();
  try {
    await postToDesktop(payload);
    await setBridgeStatus(true);
    await clearRetry();
    return true;
  } catch (error) {
    const message = String(error?.message || error);
    await setBridgeStatus(false, message);
    const pending = await getRetryState();
    if (pending) {
      const updated = { ...pending, payload, updatedAt: Date.now() };
      await storeRetryState(updated, {
        persist: Date.now() - retryPersistedAt >= REPORTS_PERSIST_INTERVAL_MS
      });
      if (!await chrome.alarms.get(RETRY_ALARM)) await scheduleRetry(pending.attempt || 0);
    } else {
      await saveRetry(payload);
    }
    return false;
  }
}

async function processTrack(sender, payload) {
  const tabId = sender.tab?.id;
  if (!Number.isInteger(tabId)) return { ok: false, error: "No se pudo identificar la pestaña de Suno." };
  const tabUrl = sender.tab?.url || "";
  if (!/^https:\/\/(?:[^/]+\.)?suno\.com\//i.test(tabUrl))
    return { ok: false, error: "Origen no permitido: abre Suno en una pestaña normal." };

  const forwarded = { ...payload, sourceId: String(tabId) };
  await cacheSunoReport(tabId, forwarded);

  const pending = await getRetryState();
  if (pending && Date.now() - lastDeliveryAttemptAt < OFFLINE_RETRY_INTERVAL_MS) {
    await updatePendingPayload(forwarded);
    return { ok: true, queued: true };
  }

  if (await deliverTrack(forwarded)) return { ok: true };
  return { ok: true, queued: true };
}

async function flushPendingTrack() {
  const pending = await getRetryState();
  if (!pending) return true;

  lastDeliveryAttemptAt = Date.now();
  try {
    await postToDesktop(pending.payload);
    await setBridgeStatus(true);
    await clearRetry();
    return true;
  } catch (error) {
    const attempt = (pending.attempt || 0) + 1;
    await setBridgeStatus(false, String(error?.message || error));
    await storeRetryState({ ...pending, attempt, updatedAt: Date.now() });
    await scheduleRetry(attempt);
    return false;
  }
}

chrome.alarms.onAlarm.addListener(alarm => {
  if (alarm.name === APP_UPDATE_ALARM) {
    void checkForAppUpdate();
    return;
  }
  if (alarm.name !== RETRY_ALARM) return;
  trackQueue = trackQueue.then(flushPendingTrack).catch(error => {
    console.error("[Arideev Suno Presence] Falló el reintento local:", String(error));
  });
});

chrome.tabs.onRemoved.addListener(tabId => {
  trackQueue = trackQueue.then(async () => {
    const reports = await loadReportsCache();
    const key = String(tabId);
    if (key in reports) {
      delete reports[key];
      await persistReports();
    }
    const pending = await getRetryState();
    if (pending?.payload?.sourceId === key) await clearRetry();
  }).catch(error => console.error("[Arideev Suno Presence] No pude limpiar el estado de una pestaña:", String(error)));
});

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  const ownExtensionPrefix = chrome.runtime.getURL("");
  const fromExtensionPage = sender.url?.startsWith(ownExtensionPrefix);

  if (message?.type === "ARIDEEV_GET_STATUS") {
    if (!fromExtensionPage) {
      sendResponse({ ok: false, error: "La consulta solo puede iniciarse desde SunoSync Connector." });
      return false;
    }
    void pollBridgeCommand();
    getStatusSnapshot().then(sendResponse).catch(error => sendResponse({ ok: false, error: String(error) }));
    return true;
  }

  if (message?.type === "ARIDEEV_SET_BRIDGE_STATUS") {
    if (!fromExtensionPage) {
      sendResponse({ ok: false, error: "La consulta solo puede iniciarse desde SunoSync Connector." });
      return false;
    }
    setBridgeStatus(message.connected, message.error)
      .then(async status => {
        if (status.connected) await flushPendingTrack();
        sendResponse({ ok: true, bridgeStatus: status });
      })
      .catch(error => sendResponse({ ok: false, error: String(error) }));
    return true;
  }

  if (message?.type === "ARIDEEV_TEST_BRIDGE") {
    if (!fromExtensionPage) {
      sendResponse({ ok: false, error: "La prueba solo puede iniciarse desde el popup de Arideev." });
      return false;
    }

    (async () => {
      const snapshot = await getStatusSnapshot();
      const freshTrack = snapshot.hasRecentSuno && snapshot.latestReport?.hasTrack
        ? { ...snapshot.latestReport, source: "suno", sourceId: String(snapshot.latestReport.tabId) }
        : {
            hasTrack: false,
            source: "extension-test",
            sourceId: "extension-connection-test",
            extensionVersion: chrome.runtime.getManifest().version,
            diagnosticMessage: "Popup y service worker conectados correctamente con la aplicación de escritorio.",
            mediaSessionState: "test"
          };
      await postToDesktop(freshTrack);
      await setBridgeStatus(true);
      await flushPendingTrack();
      sendResponse({ ok: true });
    })().catch(async error => {
      const messageText = String(error?.message || error);
      await setBridgeStatus(false, messageText);
      console.error("[Arideev Suno Presence] La prueba del service worker falló:", error);
      sendResponse({ ok: false, error: messageText });
    });
    return true;
  }

  if (message?.type === "ARIDEEV_LYRICS" && message.payload) {
    const tabUrl = sender.tab?.url || "";
    if (!/^https:\/\/(?:[^/]+\.)?suno\.com\//i.test(tabUrl)) {
      sendResponse({ ok: false, error: "Origen no permitido: abre Suno en una pestaña normal." });
      return false;
    }
    postLyricsToDesktop(message.payload)
      .then(() => sendResponse({ ok: true }))
      .catch(error => sendResponse({ ok: false, error: String(error?.message || error) }));
    return true;
  }

  if (message?.type !== "ARIDEEV_TRACK" || !message.payload) return false;

  const tabUrl = sender.tab?.url || "";
  if (!/^https:\/\/(?:[^/]+\.)?suno\.com\//i.test(tabUrl)) {
    sendResponse({ ok: false, error: "Origen no permitido: abre Suno en una pestaña normal." });
    return false;
  }

  // Solo se entrega la muestra más reciente. Las anteriores se responden al momento
  // para que una cola de posiciones viejas no retrase la letra.
  if (pendingTrackJob) supersededTrackReplies.push(pendingTrackJob.sendResponse);
  pendingTrackJob = { sender, payload: message.payload, sendResponse };
  if (!trackPump) trackPump = pumpLatestTrack();
  return true;
});

async function pumpLatestTrack() {
  try {
    while (pendingTrackJob) {
      const job = pendingTrackJob;
      pendingTrackJob = null;
      while (supersededTrackReplies.length)
        supersededTrackReplies.shift()({ ok: true, superseded: true });
      try {
        const result = await processTrack(job.sender, job.payload);
        job.sendResponse(result);
      } catch (error) {
        const errorText = String(error?.message || error);
        console.error("[Arideev Suno Presence] Error procesando el estado de Suno:", error);
        job.sendResponse({ ok: false, error: errorText });
      }
    }
  } finally {
    trackPump = null;
    if (pendingTrackJob) trackPump = pumpLatestTrack();
  }
}

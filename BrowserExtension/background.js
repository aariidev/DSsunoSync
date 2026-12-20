"use strict";

const LOCAL_TRACK_URL = "http://127.0.0.1:47831/track";
const LOCAL_HEALTH_URL = "http://127.0.0.1:47831/health";
const BRIDGE_AUTH_TOKEN = "__SUNOSYNC_BRIDGE_TOKEN__";
const RETRY_ALARM = "ARIDEEV_RETRY_LATEST_TRACK";
const APP_UPDATE_ALARM = "ARIDEEV_CHECK_APP_UPDATE";
const APP_UPDATE_CHECK_INTERVAL_MINUTES = 5;
const SESSION_KEYS = {
  bridge: "bridgeStatus",
  reports: "sunoReportsByTab",
  retry: "latestRetryPayload"
};

let trackQueue = Promise.resolve();
let appUpdateCheckInFlight = false;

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
  ensureAppUpdateAlarm().catch(error =>
    console.error("[SunoSync] No se pudo programar la comprobación de actualizaciones:", error));
}

chrome.runtime.onInstalled.addListener(scheduleAppUpdateCheck);
chrome.runtime.onStartup.addListener(scheduleAppUpdateCheck);
scheduleAppUpdateCheck();

async function postToDesktop(payload) {
  const response = await fetch(LOCAL_TRACK_URL, {
    method: "POST",
    mode: "cors",
    headers: {
      "Content-Type": "application/json",
      "X-SunoSync-Token": BRIDGE_AUTH_TOKEN
    },
    body: JSON.stringify(payload),
    cache: "no-store",
    targetAddressSpace: "loopback"
  });

  if (!response.ok) {
    const body = await response.text().catch(() => "");
    throw new Error(`Puente local HTTP ${response.status}${body ? `: ${body.slice(0, 160)}` : ""}`);
  }
  return response.json().catch(() => ({ ok: true }));
}

async function setBridgeStatus(connected, error = "") {
  const bridgeStatus = {
    connected: !!connected,
    error: String(error || "").slice(0, 180),
    updatedAt: Date.now()
  };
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

async function cacheSunoReport(tabId, payload) {
  const stored = await chrome.storage.session.get(SESSION_KEYS.reports);
  const reports = stored[SESSION_KEYS.reports] || {};
  reports[String(tabId)] = {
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
    lastSeenAt: Date.now()
  };

  const entries = Object.entries(reports).sort((a, b) => b[1].lastSeenAt - a[1].lastSeenAt);
  for (const [oldTabId] of entries.slice(12)) delete reports[oldTabId];
  await chrome.storage.session.set({ [SESSION_KEYS.reports]: reports });
}

async function getStatusSnapshot() {
  const stored = await chrome.storage.session.get([
    SESSION_KEYS.bridge,
    SESSION_KEYS.reports,
    SESSION_KEYS.retry
  ]);
  const now = Date.now();
  const reports = Object.values(stored[SESSION_KEYS.reports] || {});
  const recent = reports.filter(report => now - report.lastSeenAt <= 10000);
  const active = recent
    .filter(report => report.hasTrack && report.isPlaying)
    .sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0];
  const latest = active || reports.sort((a, b) => b.lastSeenAt - a.lastSeenAt)[0] || null;

  return {
    ok: true,
    extensionVersion: chrome.runtime.getManifest().version,
    bridgeStatus: stored[SESSION_KEYS.bridge] || null,
    hasRecentSuno: recent.length > 0,
    latestReport: latest,
    retryPending: !!stored[SESSION_KEYS.retry]
  };
}

async function scheduleRetry(attempt) {
  const delayInMinutes = Math.min(5, 0.5 * (2 ** Math.min(attempt, 4)));
  await chrome.alarms.create(RETRY_ALARM, { delayInMinutes });
}

async function saveRetry(payload, attempt = 0) {
  await chrome.storage.session.set({
    [SESSION_KEYS.retry]: { payload, attempt, updatedAt: Date.now() }
  });
  await scheduleRetry(attempt);
}

async function updatePendingPayload(payload) {
  const stored = await chrome.storage.session.get(SESSION_KEYS.retry);
  const current = stored[SESSION_KEYS.retry];
  if (!current) return false;
  await chrome.storage.session.set({
    [SESSION_KEYS.retry]: { ...current, payload, updatedAt: Date.now() }
  });
  if (!await chrome.alarms.get(RETRY_ALARM)) await scheduleRetry(current.attempt || 0);
  return true;
}

async function clearRetry() {
  await chrome.storage.session.remove(SESSION_KEYS.retry);
  await chrome.alarms.clear(RETRY_ALARM);
}

async function deliverTrack(payload) {
  try {
    await postToDesktop(payload);
    await setBridgeStatus(true);
    await clearRetry();
    return true;
  } catch (error) {
    const message = String(error?.message || error);
    await setBridgeStatus(false, message);
    await saveRetry(payload);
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

  if (await updatePendingPayload(forwarded))
    return { ok: true, queued: true };

  if (await deliverTrack(forwarded)) return { ok: true };
  return { ok: true, queued: true };
}

async function flushPendingTrack() {
  const stored = await chrome.storage.session.get(SESSION_KEYS.retry);
  const pending = stored[SESSION_KEYS.retry];
  if (!pending) return true;

  try {
    await postToDesktop(pending.payload);
    await setBridgeStatus(true);
    await clearRetry();
    return true;
  } catch (error) {
    const attempt = (pending.attempt || 0) + 1;
    await setBridgeStatus(false, String(error?.message || error));
    await chrome.storage.session.set({
      [SESSION_KEYS.retry]: { ...pending, attempt, updatedAt: Date.now() }
    });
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
    const stored = await chrome.storage.session.get([SESSION_KEYS.reports, SESSION_KEYS.retry]);
    const reports = stored[SESSION_KEYS.reports] || {};
    delete reports[String(tabId)];
    await chrome.storage.session.set({ [SESSION_KEYS.reports]: reports });
    const pending = stored[SESSION_KEYS.retry];
    if (pending?.payload?.sourceId === String(tabId)) await clearRetry();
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

  if (message?.type !== "ARIDEEV_TRACK" || !message.payload) return false;

  const tabUrl = sender.tab?.url || "";
  if (!/^https:\/\/(?:[^/]+\.)?suno\.com\//i.test(tabUrl)) {
    sendResponse({ ok: false, error: "Origen no permitido: abre Suno en una pestaña normal." });
    return false;
  }

  trackQueue = trackQueue
    .then(() => processTrack(sender, message.payload))
    .then(sendResponse)
    .catch(error => {
      const errorText = String(error?.message || error);
      console.error("[Arideev Suno Presence] Error procesando el estado de Suno:", error);
      sendResponse({ ok: false, error: errorText });
    });
  return true;
});

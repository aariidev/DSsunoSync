(() => {
  "use strict";
  const SOURCE = "ARIDEEV_SUNO_PRESENCE_V3";
  const PLAYING_REPORT_INTERVAL_MS = 70;
  const PAUSED_HEARTBEAT_INTERVAL_MS = 1500;
  const SEEK_THRESHOLD_SECONDS = 0.25;
  let lastSignature = "";
  let lastSentAt = 0;
  let lastSentPosition = 0;
  let lastSentCapturedAt = 0;
  let lastSentPlaying = false;
  let lastBridgeWarningAt = 0;

  const sendToApp = payload => {
    chrome.runtime.sendMessage({ type: "ARIDEEV_TRACK", payload })
      .then(response => {
        if (!response?.ok && Date.now() - lastBridgeWarningAt > 15000) {
          lastBridgeWarningAt = Date.now();
          console.warn("[Arideev Suno Presence] Puente local rechazó el envío:", response?.error || "sin respuesta");
        }
      })
      .catch(error => {
        if (Date.now() - lastBridgeWarningAt <= 15000) return;
        lastBridgeWarningAt = Date.now();
        console.warn("[Arideev Suno Presence] No se pudo contactar con la aplicación:", String(error));
      });
  };

  chrome.runtime.onMessage.addListener(message => {
    if (message?.type !== "ARIDEEV_MEDIA_COMMAND") return;
    const command = String(message.command || "");
    if (!["toggle-play", "next", "prev"].includes(command)) return;
    window.postMessage({ source: SOURCE + "_CMD", command }, location.origin);
  });

  window.addEventListener("message", event => {
    if (event.source !== window || event.origin !== location.origin || !event.data) return;

    if (event.data.source === SOURCE + "_ERROR") {
      sendToApp({
        hasTrack: false,
        source: "suno",
        diagnosticMessage: "Error en el detector de página: " + String(event.data.message || "error desconocido").slice(0, 180),
        pageUrl: location.href
      });
      return;
    }

    if (event.data.source === SOURCE + "_LYRICS") {
      const songId = String(event.data.songId || "").slice(0, 128);
      const status = String(event.data.status || "ok").slice(0, 16);
      const payload = event.data.payload && typeof event.data.payload === "object" ? event.data.payload : {};
      if (!songId) return;
      chrome.runtime.sendMessage({
        type: "ARIDEEV_LYRICS",
        payload: {
          audioId: songId,
          status,
          payload: {
            aligned_lyrics: Array.isArray(payload.aligned_lyrics) ? payload.aligned_lyrics.slice(0, 400) : [],
            aligned_words: Array.isArray(payload.aligned_words) ? payload.aligned_words.slice(0, 4000) : []
          }
        }
      }).catch(() => {});
      return;
    }

    if (event.data.source !== SOURCE) return;
    const payload = event.data.payload;
    if (!payload || typeof payload !== "object") return;

    let songPageUrl = location.href;
    try {
      const candidate = new URL(String(payload.pageUrl || location.href), location.href);
      if (candidate.protocol === "https:" && /(^|\.)suno\.com$/i.test(candidate.hostname))
        songPageUrl = candidate.href;
    } catch { /* Keep the current Suno tab URL. */ }

    const capturedAtValue = Number(payload.capturedAtUnixMs);
    const capturedAtUnixMs = Number.isFinite(capturedAtValue) && capturedAtValue > 0
      ? capturedAtValue
      : Date.now();
    const safe = {
      hasTrack: !!payload.hasTrack,
      title: String(payload.title || "Canción desconocida").slice(0, 120),
      artist: String(payload.artist || "Artista desconocido").slice(0, 100),
      album: String(payload.album || "").slice(0, 100),
      style: String(payload.style || "").slice(0, 100),
      isSample: !!payload.isSample,
      artistHandle: String(payload.artistHandle || "").slice(0, 64),
      coverUrl: typeof payload.coverUrl === "string" ? payload.coverUrl.slice(0, 2048) : null,
      trackId: String(payload.trackId || "").slice(0, 300),
      pageUrl: songPageUrl,
      audioId: String(payload.audioId || "").slice(0, 128),
      taskId: String(payload.taskId || "").slice(0, 128),
      durationSeconds: Number(payload.durationSeconds) || 0,
      positionSeconds: Number(payload.positionSeconds) || 0,
      capturedAtUnixMs,
      isPlaying: !!payload.isPlaying,
      source: "suno",
      mediaSessionAvailable: !!payload.mediaSessionAvailable,
      mediaSessionHasMetadata: !!payload.mediaSessionHasMetadata,
      mediaSessionState: String(payload.mediaSessionState || "unknown").slice(0, 24),
      audioElementCount: Number(payload.audioElementCount) || 0,
      videoElementCount: Number(payload.videoElementCount) || 0,
      playingMediaCount: Number(payload.playingMediaCount) || 0,
      diagnosticMessage: String(payload.diagnosticMessage || "").slice(0, 240),
      extensionVersion: chrome.runtime.getManifest().version
    };

    // Keep reporting a lightweight heartbeat while Suno is open so the desktop app
    // can distinguish "extension is alive but player isn't exposed" from "no bridge".
    // While playing, send fresh position samples every ~70 ms for tightly synced lyrics.
    const signature = JSON.stringify({
      ...safe,
      positionSeconds: safe.isPlaying ? 0 : Math.round(safe.positionSeconds * 4),
      capturedAtUnixMs: 0
    });
    const now = Date.now();
    const stateChanged = signature !== lastSignature;
    let seekDetected = false;
    if (safe.isPlaying && lastSentPlaying && lastSentCapturedAt > 0) {
      const elapsed = Math.max(0, safe.capturedAtUnixMs - lastSentCapturedAt) / 1000;
      const expectedPosition = lastSentPosition + elapsed;
      seekDetected = Math.abs(safe.positionSeconds - expectedPosition) >= SEEK_THRESHOLD_SECONDS;
    }
    const reportInterval = safe.isPlaying ? PLAYING_REPORT_INTERVAL_MS : PAUSED_HEARTBEAT_INTERVAL_MS;
    if (!stateChanged && !seekDetected && now - lastSentAt < reportInterval) return;
    lastSignature = signature;
    lastSentAt = now;
    lastSentPosition = safe.positionSeconds;
    lastSentCapturedAt = safe.capturedAtUnixMs;
    lastSentPlaying = safe.isPlaying;
    sendToApp(safe);
  });
})();

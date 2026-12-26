(() => {
  "use strict";
  if (window.__arideevSunoBridgeV3) return;
  window.__arideevSunoBridgeV3 = true;

  const SOURCE = "ARIDEEV_SUNO_PRESENCE_V3";
  const clean = value => String(value ?? "").replace(/\s+/g, " ").trim();

  const first = (selectors, root = document) => {
    for (const selector of selectors) {
      const node = root.querySelector?.(selector);
      if (!node) continue;
      const value = clean(
        node.getAttribute?.("content")
        || node.getAttribute?.("aria-label")
        || node.innerText
        || node.textContent
      );
      if (value) return value;
    }
    return "";
  };

  const cleanAlbum = value => clean(value)
    .replace(/^(?:view\s+all\s+albums?|ver\s+(?:todos?\s+los?\s+)?[áa]lbum(?:es)?)\s*/i, "")
    .replace(/\s*\d+\s+song(?:s)?\s*$/i, "")
    .trim();

  const normalizeTrackText = value => clean(value)
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLocaleLowerCase()
    .replace(/[^\p{L}\p{N}]+/gu, " ")
    .trim();

  const getSongUrl = value => {
    try {
      const url = new URL(value, location.origin);
      if (url.protocol !== "https:" || !/(^|\.)suno\.com$/i.test(url.hostname)) return null;
      const match = url.pathname.match(/^\/song\/[^/?#]+/i);
      return match ? `${url.origin}${match[0]}` : null;
    } catch {
      return null;
    }
  };

  const getAudioId = songUrl => {
    try {
      const match = new URL(songUrl).pathname.match(/^\/song\/([A-Za-z0-9_-]{8,128})$/i);
      return match?.[1] || "";
    } catch {
      return "";
    }
  };

  const isValidTaskId = value => /^[A-Za-z0-9_-]{6,128}$/.test(clean(value));

  const findTaskId = songUrl => {
    const songPage = getSongUrl(location.href) === songUrl;
    if (songPage) {
      const pageUrl = new URL(location.href);
      for (const key of ["taskId", "task_id", "task-id"]) {
        const value = pageUrl.searchParams.get(key);
        if (isValidTaskId(value)) return clean(value);
      }
    }

    const songAnchor = songUrl
      ? [...document.querySelectorAll('a[href*="/song/"]')]
        .find(anchor => getSongUrl(anchor.href) === songUrl)
      : null;
    const attributeNames = [
      "data-task-id", "data-taskid", "data-task_id", "data-generation-task-id",
      "task-id", "taskid", "task_id"
    ];
    let node = songAnchor;
    for (let depth = 0; node && depth < 10; depth++, node = node.parentElement) {
      for (const name of attributeNames) {
        const value = node.getAttribute?.(name);
        if (isValidTaskId(value)) return clean(value);
      }
    }

    if (!songPage) return "";
    const pageRoot = document.querySelector("main") || document.body;
    const audioId = getAudioId(songUrl);
    for (const element of pageRoot.querySelectorAll?.("[data-audio-id], [data-song-id]") || []) {
      if (element.getAttribute("data-audio-id") !== audioId
        && element.getAttribute("data-song-id") !== audioId) continue;
      for (let relatedNode = element, depth = 0;
        relatedNode && depth < 10;
        depth++, relatedNode = relatedNode.parentElement) {
        for (const name of attributeNames) {
          const value = relatedNode.getAttribute?.(name);
          if (isValidTaskId(value)) return clean(value);
        }
      }
    }

    for (const name of attributeNames) {
      const value = pageRoot.getAttribute?.(name) || document.body?.getAttribute?.(name);
      if (isValidTaskId(value)) return clean(value);
    }
    return "";
  };

  const findSongUrl = (playerRoot, title, artist) => {
    const titleText = normalizeTrackText(title);
    if (titleText.length < 3) return "https://suno.com";
    const artistText = normalizeTrackText(artist);
    const roots = playerRoot === document ? [document] : [playerRoot, document];
    const candidates = new Map();

    for (const root of roots) {
      for (const anchor of root.querySelectorAll?.('a[href*="/song/"]') || []) {
        const url = getSongUrl(anchor.href);
        if (!url) continue;

        const anchorText = normalizeTrackText([
          anchor.innerText,
          anchor.getAttribute("aria-label"),
          anchor.getAttribute("title")
        ].filter(Boolean).join(" "));
        if (!anchorText.includes(titleText)) continue;

        const score = (root === playerRoot ? 2 : 0)
          + (anchorText === titleText ? 2 : 0)
          + (artistText && anchorText.includes(artistText) ? 1 : 0);
        const previous = candidates.get(url);
        if (!previous || score > previous.score)
          candidates.set(url, { url, score });
      }
    }

    const ranked = [...candidates.values()].sort((a, b) => b.score - a.score);
    if (ranked.length && (ranked.length === 1 || ranked[0].score > ranked[1].score))
      return ranked[0].url;

    const currentPageUrl = getSongUrl(location.href);
    const pageTitle = normalizeTrackText(
      document.querySelector('meta[property="og:title"]')?.content
      || document.title.replace(/\s*[|·-]\s*Suno.*$/i, "")
    );
    if (currentPageUrl && pageTitle.length >= 3 && pageTitle.includes(titleText))
      return currentPageUrl;
    return "https://suno.com";
  };

  // Suno has changed its internal player markup several times. Search ordinary DOM
  // and open shadow roots rather than depending on one CSS class or test ID.
  const REPORT_INTERVAL_MS = 90;
  const MEDIA_SCAN_INTERVAL_MS = 450;
  const META_REFRESH_INTERVAL_MS = 750;
  const MUTATION_REPORT_DELAY_MS = 220;

  let mediaCacheElements = [];
  let mediaCacheScannedAt = -Infinity;
  const invalidateMediaCache = () => {
    mediaCacheScannedAt = -Infinity;
  };

  const collectMediaElements = () => {
    const scannedAt = performance.now();
    if (scannedAt - mediaCacheScannedAt < MEDIA_SCAN_INTERVAL_MS) return mediaCacheElements;
    const found = [];
    const visited = new Set();
    const roots = [document];
    while (roots.length) {
      const root = roots.pop();
      if (!root || visited.has(root)) continue;
      visited.add(root);
      try {
        found.push(...root.querySelectorAll("audio,video"));
        for (const element of root.querySelectorAll("*")) {
          if (element.shadowRoot) roots.push(element.shadowRoot);
        }
      } catch { /* An inaccessible/closed shadow root is simply skipped. */ }
    }
    mediaCacheElements = [...new Set(found)];
    mediaCacheScannedAt = scannedAt;
    return mediaCacheElements;
  };

  let lastActiveMedia = null;
  let cachedMetadata = null;
  let cachedMetadataKey = "";
  let cachedMetadataAt = -Infinity;
  let metadataDirty = true;
  let sampleSongId = "";
  let sampleKnown = false;
  let sampleInFlight = false;

  const sampleLabel = value => /^(sound|sounds|sample|samples|sfx)$/i.test(clean(value));

  const clipLooksLikeSample = data => {
    const metadata = data?.metadata || {};
    if (metadata.sound_configs || metadata.soundConfigs || data?.sound_configs) return true;
    if (sampleLabel(metadata.type) || sampleLabel(metadata.task) || sampleLabel(data?.type)) return true;
    const badges = Array.isArray(metadata.secondary_badges) ? metadata.secondary_badges : [];
    return badges.some(badge => sampleLabel(badge?.display_name));
  };

  const pageLooksLikeSample = playerRoot => {
    if (/\/(sound|sounds|sample|samples)\//i.test(location.pathname)) return true;
    const roots = playerRoot && playerRoot !== document ? [playerRoot, document] : [document];
    for (const root of roots) {
      const nodes = root.querySelectorAll?.("[data-testid='sound'], [data-testid='sample'], [data-testid*='sound-badge'], [data-testid*='sample-badge'], [aria-label='Sound' i], [aria-label='Sample' i], [aria-label='Sounds' i]") || [];
      if (nodes.length) return true;
    }
    return false;
  };

  const requestSampleKind = songId => {
    if (!songId || sampleInFlight) return;
    if (songId === sampleSongId && sampleKnown) return;
    if (songId !== sampleSongId) {
      sampleSongId = songId;
      sampleKnown = false;
    }
    sampleInFlight = true;
    (async () => {
      try {
        const headers = await sunoAuthHeaders();
        const controller = new AbortController();
        const timer = window.setTimeout(() => controller.abort(), 8000);
        const response = await fetch(
          "https://studio-api.prod.suno.com/api/clip/" + encodeURIComponent(songId),
          { method: "GET", credentials: "include", headers, signal: controller.signal }
        );
        window.clearTimeout(timer);
        if (!response.ok || sampleSongId !== songId) return;
        const data = await response.json();
        if (sampleSongId !== songId) return;
        sampleKnown = true;
        if (cachedMetadata && cachedMetadata.audioId === songId) {
          cachedMetadata.isSample = clipLooksLikeSample(data);
          metadataDirty = true;
          reportSoon();
        }
      } catch {
        /* El clip puede no estar disponible todavía. */
      } finally {
        sampleInFlight = false;
      }
    })();
  };
  const invalidateMetadata = () => {
    metadataDirty = true;
  };

  const readMediaSession = () => {
    try {
      const session = navigator.mediaSession;
      const metadata = session?.metadata || null;
      return {
        available: !!session,
        metadata,
        state: String(session?.playbackState || "none"),
        hasMetadata: !!(metadata?.title || metadata?.artist || metadata?.album)
      };
    } catch {
      return { available: false, metadata: null, state: "unavailable", hasMetadata: false };
    }
  };

  const getArtwork = (metadata, playerRoot) => {
    const artwork = metadata?.artwork;
    if (Array.isArray(artwork) && artwork.length) {
      const sorted = [...artwork].sort((a, b) => {
        const size = value => {
          const match = String(value || "").match(/(\d+)\s*x\s*(\d+)/i);
          return match ? Number(match[1]) * Number(match[2]) : 0;
        };
        return size(b.sizes) - size(a.sizes);
      });
      if (sorted[0]?.src) return sorted[0].src;
    }
    const roots = playerRoot && playerRoot !== document ? [playerRoot, document] : [document];
    for (const root of roots) {
      const image = root.querySelector?.(
        'img[src], img[data-src], img[alt*="cover" i], img[alt*="artwork" i], img[alt*="song" i]'
      );
      const candidate = image?.currentSrc || image?.src || image?.getAttribute?.("data-src");
      if (candidate) return candidate;
    }
    return document.querySelector('meta[property="og:image"]')?.content || null;
  };

  const getPlayerRoot = media => {
    let node = media;
    for (let i = 0; i < 8 && node?.parentElement; i++) {
      node = node.parentElement;
      if (node.querySelectorAll?.("img").length && node.querySelectorAll?.("button").length)
        return node;
    }
    return document;
  };

  const findCreator = root => {
    const anchors = [...(root.querySelectorAll?.('a[href*="/@"], a[href*="/profile/"]') || [])];
    const anchor = anchors.find(item => clean(item.innerText || item.getAttribute("aria-label")) || item.getAttribute("href"));
    const href = anchor?.getAttribute("href") || "";
    const fromHref = href.match(/\/@([^/?#]+)/)?.[1] || "";
    return clean(anchor?.innerText || anchor?.getAttribute("aria-label") || fromHref);
  };

  const findCreatorHandle = root => {
    const anchors = [...(root.querySelectorAll?.('a[href*="/@"]') || [])];
    for (const anchor of anchors) {
      const handle = (anchor.getAttribute("href") || "").match(/\/@([^/?#]+)/)?.[1] || "";
      if (handle) return clean(handle).slice(0, 64);
    }
    return "";
  };

  const findStyle = root => {
    const nodes = [...(root.querySelectorAll?.('a[href*="/style/"], [data-testid*="tag"], [class*="style-tag"], [class*="StyleTag"]') || [])];
    const tags = [];
    for (const node of nodes) {
      const text = clean(node.textContent);
      if (!text || text.length > 40 || tags.includes(text)) continue;
      tags.push(text);
      if (tags.length >= 6) break;
    }
    return tags.join(", ").slice(0, 100);
  };

  const extract = () => {
    const session = readMediaSession();
    const mediaElements = collectMediaElements();
    const audioElements = mediaElements.filter(item => item instanceof HTMLAudioElement);
    const videoElements = mediaElements.filter(item => item instanceof HTMLVideoElement);
    const playingMedia = mediaElements.filter(item => !item.paused && !item.ended);
    if (playingMedia.length) lastActiveMedia = playingMedia[0];

    const progressedMedia = mediaElements
      .filter(item => !item.ended && Number(item.currentTime) > 0.12 && (item.currentSrc || item.src))
      .sort((a, b) => Number(b.currentTime) - Number(a.currentTime))[0] || null;

    let activeMedia = playingMedia[0] || null;
    if (!activeMedia && lastActiveMedia && mediaElements.includes(lastActiveMedia)
      && !lastActiveMedia.ended && (lastActiveMedia.currentSrc || lastActiveMedia.src)) {
      activeMedia = lastActiveMedia;
    }
    if (!activeMedia && progressedMedia) {
      activeMedia = progressedMedia;
      lastActiveMedia = progressedMedia;
    }
    if (!activeMedia && session.hasMetadata && session.state === "paused") {
      activeMedia = mediaElements.find(item => !item.ended && (item.currentSrc || item.src)) || null;
    }

    // El DOM se consulta para metadatos, pero la posición y su marca de tiempo se
    // leen juntas justo antes de devolver el reporte para no añadir latencia.
    const playerRoot = getPlayerRoot(activeMedia);

    const knownPausedMedia = !!(
      activeMedia && activeMedia.paused && !activeMedia.ended
      && (activeMedia.currentSrc || activeMedia.src)
      && (activeMedia.currentTime > 0.1 || session.state === "paused" || lastActiveMedia === activeMedia)
    );
    const sessionTrack = session.hasMetadata && (session.state === "playing" || session.state === "paused");
    const hasTrack = playingMedia.length > 0 || sessionTrack || knownPausedMedia;

    const mediaSource = String(activeMedia?.currentSrc || activeMedia?.src || "");
    const metadataKey = [
      location.href,
      mediaSource,
      clean(session.metadata?.title),
      clean(session.metadata?.artist),
      clean(session.metadata?.album)
    ].join("|");
    const nowPerf = performance.now();
    if (metadataDirty || !cachedMetadata || metadataKey !== cachedMetadataKey
      || nowPerf - cachedMetadataAt >= META_REFRESH_INTERVAL_MS) {
      const titleSelectors = [
        '[data-testid="song-title"]', '[data-testid="track-title"]',
        '[data-testid*="song-title"]', '[data-testid*="track-title"]',
        '[class*="song-title"]', '[class*="track-title"]',
        '[class*="SongTitle"]', '[class*="TrackTitle"]'
      ];

      const domTitle = first(titleSelectors, playerRoot)
        || (activeMedia ? first(["main h1", "main h2"]) : "");
      const pageTitle = clean(document.querySelector('meta[property="og:title"]')?.content)
        || clean(document.title.replace(/\s*[|·-]\s*Suno.*$/i, ""));
      const rawTitle = clean(session.metadata?.title) || domTitle || pageTitle;
      const bareTitle = rawTitle.replace(/\s*[|·-]\s*Suno.*$/i, "").trim();
      const titleLooksGeneric = !bareTitle || /^(suno|suno ai|create|home|discover|library|studio|canción desconocida|esperando una canción)$/i.test(bareTitle);

      const artistSelectors = [
        '[data-testid*="artist"]', '[data-testid*="creator"]',
        '[class*="artist-name"]', '[class*="creator-name"]',
        '[class*="ArtistName"]', '[class*="CreatorName"]'
      ];
      const creator = findCreator(playerRoot) || findCreator(document);
      const artist = clean(session.metadata?.artist)
        || first(artistSelectors, playerRoot)
        || creator
        || first(['meta[name="author"]'])
        || "Artista desconocido";
      const album = cleanAlbum(
        session.metadata?.album
        || first(['[data-testid*="album"]', '[class*="album-name"]', '[class*="AlbumName"]'], playerRoot)
      );

      const songUrl = findSongUrl(playerRoot, rawTitle, artist);
      const audioId = getAudioId(songUrl);
      const taskId = findTaskId(songUrl);
      const cover = getArtwork(session.metadata, playerRoot);
      const style = findStyle(playerRoot) || findStyle(document);
      const artistHandle = findCreatorHandle(playerRoot) || findCreatorHandle(document);
      const isSample = sampleKnown && audioId && audioId === sampleSongId
        ? !!cachedMetadata?.isSample
        : pageLooksLikeSample(playerRoot);
      const trackId = [
        clean(session.metadata?.title),
        clean(session.metadata?.artist),
        clean(activeMedia?.currentSrc || activeMedia?.src || ""),
        songUrl
      ].join("|");

      cachedMetadata = { rawTitle, titleLooksGeneric, artist, album, songUrl, audioId, taskId, cover, trackId, style, artistHandle, isSample };
      cachedMetadataKey = metadataKey;
      cachedMetadataAt = nowPerf;
      metadataDirty = false;
    }

    const meta = cachedMetadata;
    const trackTitle = hasTrack && !meta.titleLooksGeneric
      ? meta.rawTitle.replace(/\s*[|·-]\s*Suno.*$/i, "").trim() || meta.rawTitle
      : (hasTrack ? "Canción desconocida" : "Esperando una canción");
    const duration = Number(activeMedia?.duration);
    const position = Number(activeMedia?.currentTime);
    const capturedAtUnixMs = Date.now();

    return {
      hasTrack,
      title: trackTitle,
      artist: hasTrack ? meta.artist : "Suno",
      album: hasTrack ? meta.album : "",
      style: hasTrack ? meta.style : "",
      isSample: hasTrack ? !!meta.isSample : false,
      artistHandle: hasTrack ? meta.artistHandle : "",
      coverUrl: hasTrack ? meta.cover : null,
      trackId: hasTrack ? meta.trackId : "",
      pageUrl: meta.songUrl,
      audioId: hasTrack ? meta.audioId : "",
      taskId: hasTrack ? meta.taskId : "",
      durationSeconds: Number.isFinite(duration) && duration > 0 ? Math.ceil(duration) : 0,
      positionSeconds: Number.isFinite(position) && position > 0 ? position : 0,
      capturedAtUnixMs,
      isPlaying: hasTrack && (playingMedia.length > 0 || session.state === "playing"),
      source: "suno",
      mediaSessionAvailable: session.available,
      mediaSessionHasMetadata: session.hasMetadata,
      mediaSessionState: session.state,
      audioElementCount: audioElements.length,
      videoElementCount: videoElements.length,
      playingMediaCount: playingMedia.length,
      diagnosticMessage: `MediaSession=${session.available ? session.state : "no disponible"}; metadata=${session.hasMetadata ? "sí" : "no"}; audio=${audioElements.length}; vídeo=${videoElements.length}; reproduciendo=${playingMedia.length}`
    };
  };

  const lastCookie = name => {
    const parts = String(document.cookie || "").split("; ");
    let value = "";
    for (const part of parts) {
      if (part.startsWith(name + "=")) value = part.slice(name.length + 1);
    }
    return value;
  };

  const sunoAuthHeaders = async () => {
    let token = "";
    try {
      const pending = window.Clerk?.session?.getToken?.();
      if (pending) {
        token = await Promise.race([
          pending,
          new Promise(resolve => setTimeout(() => resolve(""), 1500))
        ]) || "";
      }
    } catch { /* La sesión de Clerk puede no estar lista todavía. */ }
    if (!token) token = lastCookie("__session");
    const headers = {
      Accept: "application/json",
      "Content-Type": "application/json",
      "browser-token": JSON.stringify({ token: btoa(JSON.stringify({ timestamp: Date.now() })) })
    };
    if (token) headers.Authorization = "Bearer " + token;
    const deviceId = lastCookie("suno_device_id");
    if (deviceId) headers["device-id"] = deviceId;
    return headers;
  };

  let alignedSongId = "";
  let alignedAttempts = 0;
  let alignedInFlight = false;
  let alignedRetryTimer = 0;
  const requestAlignedLyrics = songId => {
    if (!songId || alignedInFlight) return;
    if (songId !== alignedSongId) {
      alignedSongId = songId;
      alignedAttempts = 0;
      if (alignedRetryTimer) {
        window.clearTimeout(alignedRetryTimer);
        alignedRetryTimer = 0;
      }
    }
    if (alignedAttempts >= 4) {
      window.postMessage({ source: SOURCE + "_LYRICS", songId, status: "missing" }, location.origin);
      if (!alignedRetryTimer) {
        alignedRetryTimer = window.setTimeout(() => {
          alignedRetryTimer = 0;
          if (alignedSongId !== songId) return;
          alignedAttempts = 0;
          requestAlignedLyrics(songId);
        }, 8000);
      }
      return;
    }
    alignedInFlight = true;
    alignedAttempts += 1;
    (async () => {
      try {
        const headers = await sunoAuthHeaders();
        const controller = new AbortController();
        const timer = window.setTimeout(() => controller.abort(), 8000);
        const response = await fetch(
          "https://studio-api.prod.suno.com/api/gen/" + encodeURIComponent(songId) + "/aligned_lyrics/v2/",
          { method: "GET", credentials: "include", headers, signal: controller.signal }
        );
        window.clearTimeout(timer);
        if (!response.ok) {
          if (response.status === 401 || response.status === 403)
            window.postMessage({ source: SOURCE + "_LYRICS", songId, status: "login" }, location.origin);
          if (alignedSongId === songId && alignedAttempts < 4)
            window.setTimeout(() => requestAlignedLyrics(songId), 1200 * alignedAttempts);
          return;
        }
        const data = await response.json();
        if (alignedSongId !== songId) return;
        const payload = {
          aligned_lyrics: Array.isArray(data?.aligned_lyrics) ? data.aligned_lyrics : [],
          aligned_words: Array.isArray(data?.aligned_words) ? data.aligned_words : []
        };
        if (payload.aligned_lyrics.length === 0 && payload.aligned_words.length === 0) return;
        alignedAttempts = 4;
        window.postMessage({ source: SOURCE + "_LYRICS", songId, payload }, location.origin);
      } catch {
        if (alignedSongId === songId && alignedAttempts < 4)
          window.setTimeout(() => requestAlignedLyrics(songId), 1200 * alignedAttempts);
      } finally {
        alignedInFlight = false;
      }
    })();
  };

  let lastPayload = "";
  let lastPostAt = 0;
  let reportScheduled = false;
  const report = () => {
    try {
      const payload = extract();
      if (payload.hasTrack && payload.audioId) {
        requestAlignedLyrics(payload.audioId);
        requestSampleKind(payload.audioId);
      }
      // Ignore the capture timestamp when deciding whether anything changed.
      const serialized = JSON.stringify({ ...payload, capturedAtUnixMs: 0 });
      const now = Date.now();
      if (serialized !== lastPayload || now - lastPostAt >= 1800) {
        lastPayload = serialized;
        lastPostAt = now;
        window.postMessage({ source: SOURCE, payload }, location.origin);
      }
    } catch (error) {
      window.postMessage({
        source: SOURCE + "_ERROR",
        message: String(error)
      }, location.origin);
    }
  };

  const reportSoon = () => {
    if (reportScheduled) return;
    reportScheduled = true;
    window.setTimeout(() => {
      reportScheduled = false;
      report();
    }, 20);
  };
  document.addEventListener("play", event => {
    if (event.target instanceof HTMLMediaElement) lastActiveMedia = event.target;
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("playing", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("pause", reportSoon, true);
  document.addEventListener("ended", event => {
    if (event.target === lastActiveMedia) lastActiveMedia = null;
    invalidateMediaCache();
    reportSoon();
  }, true);
  document.addEventListener("emptied", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("loadstart", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("loadeddata", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("loadedmetadata", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  }, true);
  document.addEventListener("durationchange", () => {
    invalidateMediaCache();
    reportSoon();
  }, true);
  document.addEventListener("seeked", reportSoon, true);
  window.addEventListener("popstate", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  });
  window.addEventListener("hashchange", () => {
    invalidateMediaCache();
    invalidateMetadata();
    reportSoon();
  });
  const clickButtonByHints = (patterns, root = document) => {
    const buttons = [...(root.querySelectorAll?.('button, [role="button"]') || [])];
    for (const button of buttons) {
      if (button.disabled || button.offsetParent === null) continue;
      const hint = clean([
        button.getAttribute?.("aria-label"),
        button.getAttribute?.("title"),
        button.getAttribute?.("data-testid")
      ].filter(Boolean).join(" ")).toLowerCase();
      if (!hint) continue;
      if (patterns.some(pattern => pattern.test(hint))) {
        button.click();
        return true;
      }
    }
    return false;
  };

  const handleMediaCommand = command => {
    const mediaElements = collectMediaElements();
    const active = mediaElements.find(item => !item.paused && !item.ended)
      || (lastActiveMedia && mediaElements.includes(lastActiveMedia) ? lastActiveMedia : null)
      || mediaElements.find(item => item.currentSrc || item.src)
      || null;
    const playerRoot = getPlayerRoot(active);

    if (command === "toggle-play") {
      if (active) {
        if (active.paused) void active.play().catch(() => {});
        else active.pause();
        reportSoon();
        return;
      }
      if (clickButtonByHints([/\bpause\b|\bpausar\b/, /\bplay\b|\breproducir\b/, /play[-_]?pause/], playerRoot)
        || clickButtonByHints([/\bpause\b|\bpausar\b/, /\bplay\b|\breproducir\b/, /play[-_]?pause/], document)) {
        reportSoon();
      }
      return;
    }

    if (command === "next") {
      if (clickButtonByHints([/\bnext\b/, /\bsiguiente\b/, /skip[-_\s]?forward/, /next[-_\s]?song|next[-_\s]?track/], playerRoot)
        || clickButtonByHints([/\bnext\b/, /\bsiguiente\b/, /skip[-_\s]?forward/, /next[-_\s]?song|next[-_\s]?track/], document)) {
        reportSoon();
      }
      return;
    }

    if (command === "prev") {
      if (active && active.currentTime > 4) {
        active.currentTime = 0;
        reportSoon();
        return;
      }
      if (clickButtonByHints([/\bprevious\b|\bprev\b/, /\banterior\b/, /skip[-_\s]?back/, /prev[-_\s]?song|prev[-_\s]?track/], playerRoot)
        || clickButtonByHints([/\bprevious\b|\bprev\b/, /\banterior\b/, /skip[-_\s]?back/, /prev[-_\s]?song|prev[-_\s]?track/], document)) {
        reportSoon();
      } else if (active) {
        active.currentTime = 0;
        reportSoon();
      }
    }
  };

  window.addEventListener("message", event => {
    if (event.source !== window || event.origin !== location.origin || !event.data) return;
    if (event.data.source === SOURCE + "_CMD") {
      handleMediaCommand(String(event.data.command || ""));
    }
  });

  window.setInterval(report, REPORT_INTERVAL_MS);
  let mutationReportTimer = 0;
  new MutationObserver(() => {
    if (mutationReportTimer) return;
    mutationReportTimer = window.setTimeout(() => {
      mutationReportTimer = 0;
      report();
    }, MUTATION_REPORT_DELAY_MS);
  }).observe(document.documentElement, {
    subtree: true, childList: true, characterData: true, attributes: true,
    attributeFilter: ["src", "data-src", "aria-label", "class"]
  });
  report();
})();

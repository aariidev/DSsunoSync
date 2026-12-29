import { THEMES, applyThemeVars } from "./themes.js";
import { setAtmosphere, setAtmospherePulse } from "./atmosphere.js";
import { activeWordForLine, applyRhythmVars, createRhythm, updateRhythm } from "./rhythm.js";
import { convertText, createCodeTemplate, describeText, drawQr, makeCodeIdentifier } from "./tools.js";
import { isRgbTheme, startRgbCycle, stopRgbCycle } from "./rgb.js";
import { iconMarkup, paintIcons } from "./icons.js";
import { formatNoticeTime, formatReleaseDate, noticeKindLabel, renderReleaseBody } from "./changelog.js";

const APP_VERSION = "1.6.1.1";
const LYRICS_VERSION = "v1.6.0-L";
const VIEWS = ["home", "player", "history", "notices", "themes", "status", "more", "projects", "tools", "developer", "settings"];
const reduceMotionQuery = window.matchMedia("(prefers-reduced-motion: reduce)");
const rhythm = createRhythm();

const COMMANDS = [
  { id: "home", label: "Inicio", run: () => setView("home", true) },
  { id: "lyrics", label: "Letra sincronizada", run: () => setView("player", true) },
  { id: "history", label: "Historial", run: () => setView("history", true) },
  { id: "notices", label: "Avisos", run: () => setView("notices", true) },
  { id: "themes", label: "Temas", run: () => setView("themes", true) },
  { id: "status", label: "Estado del sistema", run: () => setView("status", true) },
  { id: "more", label: "Más", run: () => setView("more", true) },
  { id: "projects", label: "Proyectos", run: () => setView("projects", true) },
  { id: "tools", label: "Caja de herramientas", run: () => setView("tools", true) },
  { id: "settings", label: "Ajustes", run: () => setView("settings", true) },
  { id: "developer", label: "Taller de Ari", run: () => setView("developer", true) },
  { id: "user-preview", label: "Ver como usuario", run: () => setUserPreview(true) },
  { id: "repair", label: "Reparar conexión", run: () => openRepairDialog() },
  { id: "ext-guide", label: "Guía de extensión", run: () => showOnboarding(1) },
  { id: "mini", label: "Mini reproductor", run: () => invoke("toggle_mini") },
  { id: "float", label: "Letras flotantes", run: () => invoke("toggle_float") },
  { id: "full", label: "Letras a pantalla completa", run: () => setFullscreen(true) },
  { id: "private", label: "Modo privado", run: () => savePatch({ privateMode: !state.snapshot?.privateMode }) },
  { id: "open", label: "Abrir en Suno", run: () => invoke("open_song") },
  { id: "copy-link", label: "Copiar enlace", run: () => copyCurrentLink() },
  { id: "share", label: "Tarjeta para compartir", run: () => openShare() },
];

const ONBOARDING_TITLES = [
  "SunoSync lo prepara por ti",
  "Conecta tu navegador",
  "Discord y letras en vivo",
  "Elige tu estilo",
];

const BROWSER_GUIDES = {
  chrome: {
    name: "Chrome",
    url: "chrome://extensions",
    steps: [
      ["Abre extensiones", "Pulsa «Abrir extensiones de Chrome» o entra en chrome://extensions."],
      ["Activa el modo desarrollador", "Enciende el interruptor «Modo de desarrollador» arriba a la derecha."],
      ["Carga la carpeta", "Pulsa «Cargar descomprimida», pega la ruta ya copiada (Ctrl+V) y acepta."],
    ],
  },
  edge: {
    name: "Edge",
    url: "edge://extensions",
    steps: [
      ["Abre extensiones", "Pulsa «Abrir extensiones de Edge» o entra en edge://extensions."],
      ["Activa el modo desarrollador", "Activa «Modo de desarrollador» en el panel izquierdo."],
      ["Carga la carpeta", "Pulsa «Cargar sin empaquetar», pega la ruta ya copiada (Ctrl+V) y acepta."],
    ],
  },
  brave: {
    name: "Brave",
    url: "brave://extensions",
    steps: [
      ["Abre extensiones", "Pulsa «Abrir extensiones de Brave» o entra en brave://extensions."],
      ["Activa el modo desarrollador", "Enciende el interruptor «Modo de desarrollador» arriba a la derecha."],
      ["Carga la carpeta", "Pulsa «Cargar descomprimida», pega la ruta ya copiada (Ctrl+V) y acepta."],
    ],
  },
};

const state = {
  view: "home",
  theme: "rose",
  lastLineIndex: -1,
  activeLine: null,
  activeLineKey: "",
  activeWordIndex: -1,
  lastWordFill: "",
  snapshot: null,
  receivedAt: performance.now(),
  historyQuery: "",
  settingsStamp: "",
  historyStamp: "",
  noticesStamp: "",
  statusStamp: "",
  statsStamp: "",
  projectsStamp: "",
  lastCoverUrl: "",
  lastTintKey: "",
  lastTrackKey: "",
  fullscreen: false,
  onboardStep: 0,
  onboardBrowser: "chrome",
  onboardCopiedStep: false,
  shareStory: false,
  paletteQuery: "",
  developerDaemon: false,
  developerAuthorized: false,
  userPreview: false,
  developerStamp: "",
  developerWatch: null,
  developerLines: [],
  projectQuery: "",
  projectFilter: "Todos",
  editingProjectId: "",
  toolTab: "text",
  noticeTab: "inbox",
  releases: [],
  releasesStamp: "",
  releasesLoading: false,
};

const els = {
  app: document.querySelector(".app"),
  headerTitle: document.querySelector("#header-title"),
  headerMeta: document.querySelector("#header-meta"),
  statusDot: document.querySelector("#status-dot"),
  statusLabel: document.querySelector("#status-label"),
  appVersion: document.querySelector("#app-version"),
  trafficLabel: document.querySelector("#traffic-label"),
  themeLabel: document.querySelector("#theme-label"),
  playbackState: document.querySelector("#playback-state"),
  liveLabel: document.querySelector("#live-label"),
  lyricsLive: document.querySelector("#lyrics-live"),
  lyricPrev: document.querySelector("#lyric-prev"),
  lyricCurrent: document.querySelector("#lyric-current"),
  lyricNext: document.querySelector("#lyric-next"),
  lyricFill: document.querySelector("#lyric-progress-fill"),
  progressBar: document.querySelector("#progress-bar"),
  progressFill: document.querySelector("#progress-fill"),
  elapsed: document.querySelector("#elapsed"),
  remaining: document.querySelector("#remaining"),
  duration: document.querySelector("#duration"),
  playerClock: document.querySelector("#player-clock"),
  lyricList: document.querySelector("#lyric-list"),
  lyricEmpty: document.querySelector("#lyric-empty"),
  toggleFloat: document.querySelector("#toggle-float"),
  openShare: document.querySelector("#open-share"),
  exportHistory: document.querySelector("#export-history"),
  noticesList: document.querySelector("#notices-list"),
  noticesEmpty: document.querySelector("#notices-empty"),
  noticesInbox: document.querySelector("#notices-inbox"),
  noticesReleases: document.querySelector("#notices-releases"),
  releasesStatus: document.querySelector("#releases-status"),
  releasesEmpty: document.querySelector("#releases-empty"),
  releaseFeed: document.querySelector("#release-feed"),
  refreshReleases: document.querySelector("#refresh-releases"),
  openReleasesFeed: document.querySelector("#open-releases-feed"),
  openChangelog: document.querySelector("#open-changelog"),
  muteNotices: document.querySelector("#mute-notices"),
  statusGrid: document.querySelector("#status-grid"),
  statusLight: document.querySelector("#status-light"),
  statsSummary: document.querySelector("#stats-summary"),
  statsWeek: document.querySelector("#stats-week"),
  statsList: document.querySelector("#stats-list"),
  updateStatus: document.querySelector("#update-status"),
  checkUpdates: document.querySelector("#check-updates"),
  installUpdate: document.querySelector("#install-update"),
  postponeUpdate: document.querySelector("#postpone-update"),
  browserDiagnosis: document.querySelector("#browser-diagnosis"),
  extensionWarning: document.querySelector("#extension-warning"),
  openSetup: document.querySelector("#open-setup"),
  openUninstall: document.querySelector("#open-uninstall"),
  openReleases: document.querySelector("#open-releases"),
  updateConsoleCard: document.querySelector("#update-console-card"),
  updateConsoleStatus: document.querySelector("#update-console-status"),
  updateConsolePercent: document.querySelector("#update-console-percent"),
  updateConsoleBar: document.querySelector("#update-console-bar"),
  updateConsole: document.querySelector("#update-console"),
  loadAbout: document.querySelector("#load-about"),
  aboutList: document.querySelector("#about-list"),
  aboutStatus: document.querySelector("#about-status"),
  replayOnboarding: document.querySelector("#replay-onboarding"),
  settingFloat: document.querySelector("#setting-float"),
  settingCompact: document.querySelector("#setting-compact"),
  settingTint: document.querySelector("#setting-tint"),
  settingStartup: document.querySelector("#setting-startup"),
  settingQuiet: document.querySelector("#setting-quiet"),
  settingAppId: document.querySelector("#setting-app-id"),
  discordIdStatus: document.querySelector("#discord-id-status"),
  saveAppId: document.querySelector("#save-app-id"),
  resetAppId: document.querySelector("#reset-app-id"),
  repairConnection: document.querySelector("#repair-connection"),
  repairConnectionSettings: document.querySelector("#repair-connection-settings"),
  repairDialog: document.querySelector("#repair-dialog"),
  repairSummary: document.querySelector("#repair-summary"),
  repairChecks: document.querySelector("#repair-checks"),
  repairFeedback: document.querySelector("#repair-feedback"),
  repairRetry: document.querySelector("#repair-retry"),
  repairLaunchDiscord: document.querySelector("#repair-launch-discord"),
  repairReloadExt: document.querySelector("#repair-reload-ext"),
  repairOpenExtensions: document.querySelector("#repair-open-extensions"),
  repairCopy: document.querySelector("#repair-copy"),
  repairClose: document.querySelector("#repair-close"),
  startup: document.querySelector("#startup"),
  startupLine: document.querySelector("#startup-line"),
  onboarding: document.querySelector("#onboarding"),
  onboardCount: document.querySelector("#onboard-count"),
  onboardTitle: document.querySelector("#onboard-title"),
  onboardStepper: document.querySelector("#onboard-stepper"),
  onboardAutoList: document.querySelector("#onboard-auto-list"),
  onboardBrowsers: document.querySelector("#onboard-browsers"),
  onboardCopyBadge: document.querySelector("#onboard-copy-badge"),
  onboardCopyPath: document.querySelector("#onboard-copy-path"),
  onboardExtPath: document.querySelector("#onboard-ext-path"),
  onboardBrowserSteps: document.querySelector("#onboard-browser-steps"),
  onboardOpenExtPage: document.querySelector("#onboard-open-ext-page"),
  onboardOpenFolder: document.querySelector("#onboard-open-folder"),
  onboardOpenSuno: document.querySelector("#onboard-open-suno"),
  onboardExtPill: document.querySelector("#onboard-ext-pill"),
  onboardExtText: document.querySelector("#onboard-ext-text"),
  onboardDiscordPill: document.querySelector("#onboard-discord-pill"),
  onboardDiscordText: document.querySelector("#onboard-discord-text"),
  onboardLaunchDiscord: document.querySelector("#onboard-launch-discord"),
  onboardTestDiscord: document.querySelector("#onboard-test-discord"),
  onboardThemes: document.querySelector("#onboard-themes"),
  onboardBack: document.querySelector("#onboard-back"),
  onboardNext: document.querySelector("#onboard-next"),
  openExtensionGuide: document.querySelector("#open-extension-guide"),
  repairOpenGuide: document.querySelector("#repair-open-guide"),
  palette: document.querySelector("#palette"),
  paletteInput: document.querySelector("#palette-input"),
  paletteList: document.querySelector("#palette-list"),
  shortcuts: document.querySelector("#shortcuts"),
  share: document.querySelector("#share"),
  shareCanvas: document.querySelector("#share-canvas"),
  themeGrid: document.querySelector("#theme-grid"),
  railDeveloper: document.querySelector("#rail-developer"),
  railProjects: document.querySelector("#rail-projects"),
  railTools: document.querySelector("#rail-tools"),
  shortcutProjects: document.querySelector("#shortcut-projects"),
  shortcutUserPreview: document.querySelector("#shortcut-user-preview"),
  developerGrid: document.querySelector("#developer-grid"),
  developerVersions: document.querySelector("#developer-versions"),
  developerVersionWarning: document.querySelector("#developer-version-warning"),
  developerHello: document.querySelector("#developer-hello"),
  developerTrack: document.querySelector("#developer-track"),
  developerTrackMeta: document.querySelector("#developer-track-meta"),
  developerTheme: document.querySelector("#developer-theme"),
  developerConsole: document.querySelector("#developer-console"),
  developerConsoleStatus: document.querySelector("#developer-console-status"),
  developerConsoleState: document.querySelector("#developer-console-state"),
  developerLyrics: document.querySelector("#developer-lyrics"),
  developerLyricLine: document.querySelector("#developer-lyric-line"),
  developerPresenceDetails: document.querySelector("#developer-presence-details"),
  developerPresenceState: document.querySelector("#developer-presence-state"),
  developerDiscordHealth: document.querySelector("#developer-discord-health"),
  developerRefetchLyrics: document.querySelector("#developer-refetch-lyrics"),
  developerDaemon: document.querySelector("#developer-daemon"),
  developerDaemonStatus: document.querySelector("#developer-daemon-status"),
  themesCurrent: document.querySelector("#themes-current"),
  cover: document.querySelector("#cover-image"),
  trackTitle: document.querySelector("#track-title"),
  trackArtist: document.querySelector("#track-artist"),
  trackAlbum: document.querySelector("#track-album"),
  trackStyle: document.querySelector("#track-style"),
  lyricsSource: document.querySelector("#lyrics-source"),
  playerSub: document.querySelector("#player-sub"),
  openSong: document.querySelector("#open-song"),
  openSunoEmpty: document.querySelector("#open-suno-empty"),
  copyTrack: document.querySelector("#copy-track"),
  copyLink: document.querySelector("#copy-link"),
  toggleMini: document.querySelector("#toggle-mini"),
  lyricsEarlier: document.querySelector("#lyrics-earlier"),
  lyricsLater: document.querySelector("#lyrics-later"),
  lyricsOffset: document.querySelector("#lyrics-offset"),
  historySearch: document.querySelector("#history-search"),
  historyList: document.querySelector("#history-list"),
  historyEmpty: document.querySelector("#history-empty"),
  historyCount: document.querySelector("#history-count"),
  settingEnabled: document.querySelector("#setting-enabled"),
  settingSecond: document.querySelector("#setting-second-button"),
  settingPrivate: document.querySelector("#setting-private"),
  settingNotice: document.querySelector("#setting-track-notice"),
  settingNativeTracks: document.querySelector("#setting-native-tracks"),
  settingMini: document.querySelector("#setting-mini"),
  shapeRow: document.querySelector("#shape-row"),
  tplPlayDetails: document.querySelector("#tpl-play-details"),
  tplPlayState: document.querySelector("#tpl-play-state"),
  tplPauseDetails: document.querySelector("#tpl-pause-details"),
  tplPauseState: document.querySelector("#tpl-pause-state"),
  tplPrivateDetails: document.querySelector("#tpl-private-details"),
  tplPrivateState: document.querySelector("#tpl-private-state"),
  discordActivityName: document.querySelector("#discord-activity-name"),
  discordHoverTemplate: document.querySelector("#discord-hover-template"),
  discordButtonLabel: document.querySelector("#discord-button-label"),
  discordSecondButtonLabel: document.querySelector("#discord-second-button-label"),
  settingDiscordCover: document.querySelector("#setting-discord-cover"),
  settingDiscordTimer: document.querySelector("#setting-discord-timer"),
  settingDiscordFirstButton: document.querySelector("#setting-discord-first-button"),
  presencePresets: document.querySelector("#presence-presets"),
  presencePreviewCover: document.querySelector("#presence-preview-cover"),
  presencePreviewActivity: document.querySelector("#presence-preview-activity"),
  presencePreviewHover: document.querySelector("#presence-preview-hover"),
  presencePreviewTimer: document.querySelector("#presence-preview-timer"),
  presencePreviewButtons: document.querySelector("#presence-preview-buttons"),
  saveTemplates: document.querySelector("#save-templates"),
  fullscreen: document.querySelector("#fullscreen"),
  fullscreenLine: document.querySelector("#fullscreen-line"),
  fullscreenMeta: document.querySelector("#fullscreen-meta"),
  fullscreenList: document.querySelector("#fullscreen-list"),
  fullscreenCover: document.querySelector("#fullscreen-cover"),
  fullscreenTitle: document.querySelector("#fullscreen-title"),
  fullscreenArtist: document.querySelector("#fullscreen-artist"),
  fullscreenStyle: document.querySelector("#fullscreen-style"),
  startupPercent: document.querySelector("#startup-percent"),
  startupBar: document.querySelector("#startup-bar"),
  startupConsole: document.querySelector("#startup-console"),
  openFullscreen: document.querySelector("#open-fullscreen"),
  closeFullscreen: document.querySelector("#close-fullscreen"),
  toastHost: document.querySelector("#toast-host"),
  snackbar: document.querySelector("#snackbar"),
  lyricsCard: document.querySelector("#lyrics-card"),
  sourcePickerWrap: document.querySelector("#source-picker-wrap"),
  sourcePicker: document.querySelector("#source-picker"),
  copyFullLyrics: document.querySelector("#copy-full-lyrics"),
  testDiscord: document.querySelector("#test-discord"),
  restartBridge: document.querySelector("#restart-bridge"),
  openExtensionFolder: document.querySelector("#open-extension-folder"),
  openBrowserExtensions: document.querySelector("#open-browser-extensions"),
  copyDiagnostics: document.querySelector("#copy-diagnostics"),
  errorLog: document.querySelector("#error-log"),
  copyErrors: document.querySelector("#copy-errors"),
  sunoFeedStatus: document.querySelector("#suno-feed-status"),
  checkSunoFeed: document.querySelector("#check-suno-feed"),
  markSunoFeed: document.querySelector("#mark-suno-feed"),
  openAarideevProfile: document.querySelector("#open-aarideev-profile"),
  sunoFeedList: document.querySelector("#suno-feed-list"),
  projectsCount: document.querySelector("#projects-count"),
  newProject: document.querySelector("#new-project"),
  projectsSearch: document.querySelector("#projects-search"),
  projectFilters: document.querySelector("#project-filters"),
  projectsEmpty: document.querySelector("#projects-empty"),
  projectsList: document.querySelector("#projects-list"),
  toolTabs: document.querySelector("#tool-tabs"),
  toolText: document.querySelector("#tool-text"),
  toolQr: document.querySelector("#tool-qr"),
  toolCode: document.querySelector("#tool-code"),
  toolInput: document.querySelector("#tool-input"),
  toolStats: document.querySelector("#tool-stats"),
  toolOperation: document.querySelector("#tool-operation"),
  toolConvert: document.querySelector("#tool-convert"),
  toolOutput: document.querySelector("#tool-output"),
  toolStatus: document.querySelector("#tool-status"),
  toolCopy: document.querySelector("#tool-copy"),
  qrInput: document.querySelector("#qr-input"),
  qrGenerate: document.querySelector("#qr-generate"),
  qrSave: document.querySelector("#qr-save"),
  qrCopy: document.querySelector("#qr-copy"),
  qrCanvas: document.querySelector("#qr-canvas"),
  qrCaption: document.querySelector("#qr-caption"),
  qrStatus: document.querySelector("#qr-status"),
  codeLanguage: document.querySelector("#code-language"),
  codeTemplate: document.querySelector("#code-template"),
  codeName: document.querySelector("#code-name"),
  customTemplateWrap: document.querySelector("#custom-template-wrap"),
  customTemplate: document.querySelector("#custom-template"),
  codeGenerate: document.querySelector("#code-generate"),
  codeOutput: document.querySelector("#code-output"),
  codeStatus: document.querySelector("#code-status"),
  codeCopy: document.querySelector("#code-copy"),
  settingUpdateNotice: document.querySelector("#setting-update-notice"),
  settingErrorNotice: document.querySelector("#setting-error-notice"),
  settingSunoNotice: document.querySelector("#setting-suno-notice"),
  toastDurationRow: document.querySelector("#toast-duration-row"),
  quietStart: document.querySelector("#quiet-start"),
  quietEnd: document.querySelector("#quiet-end"),
  saveQuietHours: document.querySelector("#save-quiet-hours"),
  presencePreviewDetails: document.querySelector("#presence-preview-details"),
  presencePreviewState: document.querySelector("#presence-preview-state"),
  discordHealth: document.querySelector("#discord-health"),
  testDiscordSettings: document.querySelector("#test-discord-settings"),
  clearPresence: document.querySelector("#clear-presence"),
  openDiscordPortal: document.querySelector("#open-discord-portal"),
  projectEditor: document.querySelector("#project-editor"),
  projectEditorTitle: document.querySelector("#project-editor-title"),
  projectName: document.querySelector("#project-name"),
  projectDescription: document.querySelector("#project-description"),
  projectNotes: document.querySelector("#project-notes"),
  projectLink: document.querySelector("#project-link"),
  projectStatus: document.querySelector("#project-status"),
  projectCancel: document.querySelector("#project-cancel"),
  projectSave: document.querySelector("#project-save"),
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

function lyricPosition() {
  return currentPosition() + (state.snapshot?.lyricsOffsetMs || 0) / 1000;
}

const MUSIC_NOTE = "♪";
const INSTRUMENTAL_GAP = 0.85;

function lyricCursor(lines, position) {
  if (!lines.length) return { index: -1, gap: true };
  if (position < lines[0].start) return { index: -1, gap: true };
  for (let index = 0; index < lines.length; index += 1) {
    const line = lines[index];
    const end = line.end > line.start ? line.end : (lines[index + 1]?.start || line.start + 4);
    if (position >= line.start && position < end) return { index, gap: false };
    const nextStart = lines[index + 1]?.start;
    if (position >= end && (nextStart == null || position < nextStart)) {
      const gap = nextStart == null ? Number.POSITIVE_INFINITY : nextStart - end;
      return { index, gap: gap >= INSTRUMENTAL_GAP };
    }
  }
  return { index: lines.length - 1, gap: true };
}

function currentLineIndex(lines, position) {
  const cursor = lyricCursor(lines, position);
  return cursor.gap ? -1 : cursor.index;
}

function applyTheme(themeId) {
  const allowed = THEMES.find((entry) => entry.id === themeId && (!entry.exclusive || privateMenuAllowed()));
  const theme = applyThemeVars(els.app, allowed?.id || "rose");
  state.theme = theme.id;
  els.themeLabel.textContent = theme.name;
  els.themesCurrent.textContent = theme.name;
  for (const card of els.themeGrid.querySelectorAll(".theme-card")) {
    const selected = card.dataset.theme === theme.id;
    card.classList.toggle("is-selected", selected);
    const hint = card.querySelector("span:last-child");
    if (hint) hint.textContent = selected ? "Tema actual" : "Aplicar ahora";
  }
  setAtmosphere(theme.id);
  stopRgbCycle(els.app);
  if (isRgbTheme(theme.id)) startRgbCycle(els.app);
}

function renderThemes() {
  const themes = THEMES.filter((theme) => !theme.exclusive || privateMenuAllowed());
  els.themeGrid.replaceChildren(
    ...themes.map((theme) => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "theme-card";
      button.dataset.theme = theme.id;
      const swatch = theme.id === "corsair-rgb"
        ? `<span class="theme-swatch is-rgb"></span>`
        : `<span class="theme-swatch" style="background:linear-gradient(135deg, ${theme.a}, ${theme.b})"></span>`;
      button.innerHTML = `${swatch}<strong>${theme.name}</strong><span>${theme.id === state.theme ? "Tema actual" : "Aplicar ahora"}</span>`;
      button.addEventListener("click", () => savePatch({ theme: theme.id }));
      return button;
    }),
  );
}

function developerSession() {
  return Boolean(state.snapshot?.developerAuthorized || state.developerAuthorized);
}

function privateMenuAllowed() {
  return developerSession() && !state.userPreview && !state.snapshot?.userPreview;
}

function visibleThemeId(snapshot) {
  if (snapshot?.theme === "corsair-rgb" && (!snapshot.developerAuthorized || snapshot.userPreview || state.userPreview)) {
    return "rose";
  }
  return snapshot?.theme || "rose";
}

function renderPrivateMenus(allowed) {
  if (els.railProjects) els.railProjects.hidden = !allowed;
  if (els.railTools) els.railTools.hidden = !allowed;
  if (els.railDeveloper) els.railDeveloper.hidden = !allowed;
  if (els.shortcutProjects) els.shortcutProjects.hidden = !allowed;
  if (els.shortcutUserPreview) els.shortcutUserPreview.hidden = !allowed;
  if (!allowed && (state.view === "projects" || state.view === "tools" || state.view === "developer")) {
    setView("home", true);
  }
}

async function setUserPreview(enabled) {
  if (!developerSession()) return;
  try {
    const snapshot = await invoke("set_user_preview", { enabled });
    state.userPreview = Boolean(enabled);
    if (snapshot) applySnapshot(snapshot);
    renderThemes();
    applyTheme(visibleThemeId(state.snapshot));
    renderPrivateMenus(privateMenuAllowed());
    showSnackbar(
      enabled
        ? "Estás viendo SunoSync como usuario. Ctrl+Shift+U vuelve al taller."
        : "Ari, volviste al taller.",
    );
  } catch (error) {
    showSnackbar(String(error || "No se pudo cambiar el modo de vista."));
  }
}

function themeName(themeId) {
  return THEMES.find((theme) => theme.id === themeId)?.name || themeId || "—";
}

function lyricsKind(snapshot) {
  const status = String(snapshot.lyricsStatus || "");
  if (!snapshot.hasTrack || status.startsWith("La letra aparecerá")) return "Sin letra";
  if (snapshot.lyricsWordSynced || status.startsWith("Letra sincronizada palabra a palabra")) {
    return "Palabra a palabra · Suno";
  }
  if (status.includes("LRCLIB")) return "LRCLIB";
  if (status.startsWith("Letra sincronizada")) return "Sincronizada por línea";
  if (status.startsWith("Buscando")) return "Buscando";
  if (snapshot.isSample || status.startsWith("Sample")) return "Sample";
  if (status.startsWith("Solo instrumental")) return "Instrumental";
  if (status.startsWith("No llegó la letra")) return "No llegó";
  return status || "Sin letra";
}

function formatClock(seconds) {
  const total = Math.max(0, Math.floor(seconds || 0));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

function fillTemplate(template, snapshot) {
  const playing = Boolean(snapshot?.playing);
  const position = snapshot?.position || 0;
  const duration = snapshot?.duration || 0;
  return String(template || "")
    .replaceAll("{cancion}", snapshot?.hasTrack ? snapshot.title : "Canción")
    .replaceAll("{artista}", snapshot?.hasTrack ? snapshot.artist : "Artista")
    .replaceAll("{album}", snapshot?.album || "")
    .replaceAll("{estilo}", snapshot?.style || "")
    .replaceAll("{linea}", snapshot?.currentLyric || "")
    .replaceAll("{tiempo}", formatClock(position))
    .replaceAll("{restante}", formatClock(Math.max(0, duration - position)))
    .replaceAll("{estado}", playing ? "Reproduciendo" : "En pausa");
}

function presenceDraft() {
  return {
    privateMode: Boolean(els.settingPrivate?.checked),
    playingDetailsTemplate: els.tplPlayDetails?.value || "{cancion}",
    playingStateTemplate: els.tplPlayState?.value || "{artista}",
    pausedDetailsTemplate: els.tplPauseDetails?.value || "{cancion}",
    pausedPresenceText: els.tplPauseState?.value || "En pausa · {artista}",
    privateDetailsTemplate: els.tplPrivateDetails?.value || "Escuchando en Suno",
    privateStateTemplate: els.tplPrivateState?.value || "Modo privado",
    discordActivityName: els.discordActivityName?.value || "Suno",
    discordHoverTemplate: els.discordHoverTemplate?.value || "",
    discordShowCover: els.settingDiscordCover ? els.settingDiscordCover.checked : true,
    discordShowTimer: els.settingDiscordTimer ? els.settingDiscordTimer.checked : true,
    discordFirstButton: els.settingDiscordFirstButton ? els.settingDiscordFirstButton.checked : true,
    discordSecondButton: els.settingSecond ? els.settingSecond.checked : true,
    discordButtonLabel: els.discordButtonLabel?.value || "Escuchar en Suno",
    discordSecondButtonLabel: els.discordSecondButtonLabel?.value || "Ver perfil",
  };
}

function fillPresenceLines(snapshot, draft = snapshot) {
  const playing = Boolean(snapshot?.playing);
  const privateMode = Boolean(draft?.privateMode);
  const detailsTemplate = privateMode
    ? draft.privateDetailsTemplate
    : playing
      ? draft.playingDetailsTemplate
      : draft.pausedDetailsTemplate;
  const stateTemplate = privateMode
    ? draft.privateStateTemplate
    : playing
      ? draft.playingStateTemplate
      : draft.pausedPresenceText;
  return {
    details: snapshot?.hasTrack
      ? fillTemplate(detailsTemplate, snapshot) || "Pon una canción para ver la primera línea."
      : "Pon una canción para ver la primera línea.",
    state: snapshot?.hasTrack
      ? fillTemplate(stateTemplate, snapshot) || "La segunda línea aparecerá aquí."
      : "La segunda línea aparecerá aquí.",
  };
}

function hoverPreview(snapshot, draft) {
  if (!snapshot?.hasTrack) return "";
  const template = String(draft?.discordHoverTemplate || "").trim();
  if (template) return fillTemplate(template, snapshot);
  if (!snapshot.playing) return "En pausa";
  if (snapshot.album && snapshot.album !== snapshot.title && snapshot.album !== snapshot.artist) {
    return snapshot.album;
  }
  return "";
}

function renderSettingsPresence(snapshot) {
  if (!snapshot || !els.presencePreviewDetails) return;
  const draft = presenceDraft();
  const presence = fillPresenceLines(snapshot, draft);
  els.presencePreviewDetails.textContent = presence.details;
  els.presencePreviewState.textContent = presence.state;
  if (els.presencePreviewActivity) {
    els.presencePreviewActivity.textContent = `Escuchando ${draft.discordActivityName.trim() || "Suno"}`;
  }
  if (els.presencePreviewCover) {
    const showCover = draft.discordShowCover && snapshot.coverUrl;
    els.presencePreviewCover.hidden = !showCover;
    if (showCover) els.presencePreviewCover.src = snapshot.coverUrl;
  }
  if (els.presencePreviewHover) {
    const hover = hoverPreview(snapshot, draft);
    els.presencePreviewHover.hidden = !hover;
    els.presencePreviewHover.textContent = hover ? `Al pasar el ratón: ${hover}` : "";
  }
  if (els.presencePreviewTimer) {
    const showTimer = draft.discordShowTimer && snapshot.hasTrack && snapshot.playing;
    els.presencePreviewTimer.hidden = !showTimer;
    els.presencePreviewTimer.textContent = showTimer
      ? `${formatClock(snapshot.position)} · queda ${formatClock(Math.max(0, (snapshot.duration || 0) - (snapshot.position || 0)))}`
      : "";
  }
  if (els.presencePreviewButtons) {
    const buttons = [];
    if (draft.discordFirstButton) buttons.push(draft.discordButtonLabel.trim() || "Escuchar en Suno");
    if (draft.discordSecondButton) buttons.push(draft.discordSecondButtonLabel.trim() || "Ver perfil");
    els.presencePreviewButtons.replaceChildren(
      ...buttons.map((label) => {
        const button = document.createElement("span");
        button.className = "btn";
        button.textContent = label;
        return button;
      }),
    );
  }
}

function renderStatusCards(target, rows) {
  if (!target) return;
  target.replaceChildren(
    ...rows.map(([label, value]) => {
      const card = document.createElement("div");
      card.className = "status-card";
      const dt = document.createElement("dt");
      const dd = document.createElement("dd");
      dt.textContent = label;
      dd.textContent = value || "—";
      card.append(dt, dd);
      return card;
    }),
  );
}

function appendDeveloperLog(line) {
  const stamp = new Date().toLocaleTimeString("es-ES", { hour12: false });
  state.developerLines.push(`[${stamp}] ${line}`);
  if (state.developerLines.length > 80) {
    state.developerLines.splice(0, state.developerLines.length - 80);
  }
  if (!els.developerConsole) return;
  els.developerConsole.textContent = state.developerLines.join("\n");
  els.developerConsole.scrollTop = els.developerConsole.scrollHeight;
}

function noteDeveloperConsole(snapshot) {
  if (!snapshot.developerAuthorized) return;
  const next = {
    bridge: snapshot.bridge || "sin dato",
    report: snapshot.lastReport && snapshot.lastReport !== "Nunca" ? "recibido" : "nunca",
    lyrics: snapshot.lyricsStatus || "sin dato",
    discord: snapshot.discord || "sin dato",
    extension: snapshot.extensionVersion || "no extraída",
    track: snapshot.hasTrack ? `${snapshot.title} · ${snapshot.artist}` : "sin canción",
    playing: snapshot.hasTrack ? (snapshot.playing ? "suena" : "en pausa") : "",
  };
  const previous = state.developerWatch;
  state.developerWatch = next;
  if (!previous) {
    appendDeveloperLog("Ari, consola del taller lista.");
    appendDeveloperLog(`puente · ${next.bridge}`);
    appendDeveloperLog(`extensión · ${next.extension} · reporte ${next.report}`);
    appendDeveloperLog(`letra · ${next.lyrics}`);
    appendDeveloperLog(`discord · ${next.discord}`);
    if (next.track !== "sin canción") appendDeveloperLog(`canción · ${next.track} · ${next.playing}`);
    return;
  }
  if (next.bridge !== previous.bridge) appendDeveloperLog(`puente · ${next.bridge}`);
  if (next.report !== previous.report) appendDeveloperLog(`reporte · ${next.report === "recibido" ? "llegó de la extensión" : "nunca"}`);
  if (next.lyrics !== previous.lyrics) appendDeveloperLog(`letra · ${next.lyrics}`);
  if (next.discord !== previous.discord) appendDeveloperLog(`discord · ${next.discord}`);
  if (next.extension !== previous.extension) appendDeveloperLog(`extensión · ${next.extension}`);
  if (next.track !== previous.track || next.playing !== previous.playing) {
    appendDeveloperLog(
      next.track === "sin canción" ? "canción · sin canción" : `canción · ${next.track} · ${next.playing}`,
    );
  }
}

function developerStamp(snapshot) {
  return [
    snapshot.bridge,
    snapshot.discord,
    snapshot.theme,
    snapshot.title,
    snapshot.artist,
    snapshot.playing,
    snapshot.hasTrack,
    snapshot.lyricsStatus,
    snapshot.lyricsOffsetMs,
    snapshot.lyricsWordSynced,
    snapshot.currentLyric,
    snapshot.lastReport,
    snapshot.extensionVersion,
    snapshot.extractedExtensionVersion,
    snapshot.extensionWarning,
    snapshot.playingDetailsTemplate,
    snapshot.playingStateTemplate,
    snapshot.pausedDetailsTemplate,
    snapshot.pausedPresenceText,
    snapshot.privateMode,
  ].join("|");
}

function renderDeveloper(snapshot) {
  const allowed = Boolean(snapshot.developerAuthorized);
  renderPrivateMenus(privateMenuAllowed());
  if (!allowed) return;
  noteDeveloperConsole(snapshot);
  const stamp = developerStamp(snapshot);
  if (stamp === state.developerStamp) return;
  state.developerStamp = stamp;

  const bridgeReady = String(snapshot.bridge || "").includes("activo");
  if (els.developerHello) {
    els.developerHello.textContent = bridgeReady
      ? "Ari, esta sesión está validada. El puente está vivo."
      : "Ari, esta sesión está validada. El puente espera a la extensión.";
  }
  if (els.developerTrack) {
    els.developerTrack.textContent = snapshot.hasTrack
      ? snapshot.privateMode
        ? "Canción de Suno"
        : snapshot.title
      : "Sin canción activa";
  }
  if (els.developerTrackMeta) {
    els.developerTrackMeta.textContent = snapshot.hasTrack
      ? `${snapshot.privateMode ? "SunoSync" : snapshot.artist} · ${snapshot.playing ? "Reproduciendo" : "En pausa"}`
      : "Abre Suno para empezar";
  }
  if (els.developerTheme) els.developerTheme.textContent = themeName(snapshot.theme);

  renderStatusCards(els.developerGrid, [
    ["Puente", snapshot.bridge],
    ["Discord", snapshot.discord],
    ["Canción", snapshot.hasTrack ? (snapshot.privateMode ? "Canción de Suno" : snapshot.title) : "Sin canción activa"],
    ["Último reporte", formatSession(snapshot.lastReport) || snapshot.lastReport || "Nunca"],
  ]);
  renderStatusCards(els.developerVersions, [
    ["App", APP_VERSION],
    ["Letra", LYRICS_VERSION],
    ["Extensión en vivo", snapshot.extensionVersion || "no extraída"],
    ["Extensión extraída", snapshot.extractedExtensionVersion || "no extraída"],
  ]);
  if (els.developerVersionWarning) {
    const extracted = snapshot.extractedExtensionVersion || "";
    const live = snapshot.extensionVersion || "";
    const mismatch = extracted && live && extracted !== "no extraída" && live !== extracted;
    els.developerVersionWarning.hidden = !snapshot.extensionWarning && !mismatch;
    els.developerVersionWarning.textContent = snapshot.extensionWarning
      || (mismatch
        ? `La extensión extraída es ${extracted} y el navegador sigue en ${live}. Recárgala desde la página de extensiones.`
        : "");
  }
  if (els.developerConsoleStatus) {
    els.developerConsoleStatus.textContent = bridgeReady
      ? "Ari, el puente responde."
      : "Ari, el puente está en espera.";
  }
  if (els.developerConsoleState) {
    els.developerConsoleState.textContent = bridgeReady ? "EN VIVO" : "EN ESPERA";
  }

  renderStatusCards(els.developerLyrics, [
    ["Estado", snapshot.lyricsStatus || "Sin letra"],
    ["Tipo", lyricsKind(snapshot)],
    ["Desfase", `${snapshot.lyricsOffsetMs || 0} ms`],
    ["Líneas", String(snapshot.lines?.length || 0)],
  ]);
  if (els.developerLyricLine) {
    els.developerLyricLine.textContent = snapshot.hasTrack
      ? snapshot.currentLyric || "Todavía no hay una línea activa."
      : "Pon una canción para ver la línea actual.";
  }
  if (els.developerRefetchLyrics) els.developerRefetchLyrics.disabled = !snapshot.hasTrack;

  const presence = fillPresenceLines(snapshot);
  if (els.developerPresenceDetails) els.developerPresenceDetails.textContent = presence.details;
  if (els.developerPresenceState) els.developerPresenceState.textContent = presence.state;
  if (els.developerDiscordHealth) {
    els.developerDiscordHealth.textContent = snapshot.discord || "Comprobando Discord…";
  }
}

function renderLyricList(lines) {
  const signature = lines.map((line) => line.text).join("\n");
  els.lyricEmpty.hidden = lines.length > 0;
  els.lyricEmpty.textContent = state.snapshot?.hasTrack
    ? state.snapshot.lyricsStatus || "Buscando letra en vivo…"
    : "Cuando suene una canción, la letra aparecerá aquí.";
  if (els.lyricList.dataset.signature === signature) return;
  els.lyricList.dataset.signature = signature;
  const makeItem = (entry, index) => {
    const item = document.createElement("li");
    item.dataset.index = String(index);
    item.style.setProperty("--line-i", String(Math.min(index, 14)));
    item.textContent = entry.text;
    return item;
  };
  els.lyricList.replaceChildren(...lines.map(makeItem));
  els.fullscreenList.replaceChildren(...lines.map(makeItem));
}

function setView(nextView, instant = false) {
  if ((nextView === "projects" || nextView === "tools" || nextView === "developer") && !privateMenuAllowed()) {
    nextView = "home";
  }
  if (nextView === state.view) return;
  const goingForward = VIEWS.indexOf(nextView) > VIEWS.indexOf(state.view);
  state.view = nextView;
  els.app.dataset.view = nextView;
  if (nextView === "notices") loadReleaseNotes();
  if (nextView === "developer" && state.snapshot) {
    state.developerStamp = "";
    renderDeveloper(state.snapshot);
  }
  for (const button of document.querySelectorAll(".rail-btn")) {
    const active = button.dataset.view === nextView;
    button.classList.toggle("is-active", active);
    button.toggleAttribute("aria-current", active);
  }
  for (const panel of document.querySelectorAll(".view")) {
    const active = panel.dataset.viewPanel === nextView;
    panel.hidden = !active;
    panel.classList.remove("is-entering", "is-entering-back", "is-active");
    if (active) {
      panel.classList.add("is-active");
      if (!instant && !window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
        panel.classList.add(goingForward ? "is-entering" : "is-entering-back");
      }
    }
  }
}

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll("\"", "&quot;")
    .replaceAll("'", "&#39;");
}

function currentLyricText() {
  const lines = state.snapshot?.lines ?? [];
  if (!lines.length) return state.snapshot?.currentLyric || "";
  const cursor = lyricCursor(lines, lyricPosition());
  if (cursor.gap) return MUSIC_NOTE;
  return lines[cursor.index]?.text ?? "";
}

function setButtonLabel(button, label) {
  if (!button) return;
  button.textContent = label;
  paintIcons(button);
}

function lyricWordMarkup(line, position) {
  const words = Array.isArray(line.words) ? line.words : [];
  const source = String(line.text || "");
  if (!words.length) return escapeHtml(source);

  let cursor = 0;
  const parts = [];
  for (const word of words) {
    const token = String(word.text || "");
    if (!token) continue;
    const index = source.indexOf(token, cursor);
    if (index < 0) return null;
    if (index > cursor) parts.push(escapeHtml(source.slice(cursor, index)));
    const sung = position >= word.end;
    const active = position >= word.start && position < word.end;
    const cls = active ? "word is-active" : sung ? "word is-sung" : "word";
    parts.push(`<span class="${cls}">${escapeHtml(token)}</span>`);
    cursor = index + token.length;
  }
  if (cursor < source.length) parts.push(escapeHtml(source.slice(cursor)));
  return parts.join("");
}

function fallbackWordMarkup(line, position) {
  const words = Array.isArray(line.words) && line.words.length
    ? line.words
    : [{ text: line.text, start: line.start, end: line.end }];
  return words
    .map((word, index) => {
      const sung = position >= word.end;
      const active = position >= word.start && position < word.end;
      const cls = active ? "word is-active" : sung ? "word is-sung" : "word";
      const gap = index === 0 ? "" : " ";
      return `${gap}<span class="${cls}">${escapeHtml(word.text)}</span>`;
    })
    .join("");
}

function setWordFill(progress) {
  const value = progress.toFixed(2);
  if (state.lastWordFill === value) return;
  state.lastWordFill = value;
  els.lyricCurrent.style.setProperty("--word-p", value);
}

function renderLyrics(position) {
  const lines = state.snapshot?.lines ?? [];
  renderLyricList(lines);
  state.activeLine = null;
  state.activeLineKey = "";
  state.activeWordIndex = -1;
  setWordFill(0);
  if (!lines.length) {
    const waiting = state.snapshot?.lyricsStatus || "La letra aparecerá aquí";
    const noteOnly = Boolean(state.snapshot?.hasTrack) && (
      state.snapshot?.isSample
      || waiting.startsWith("Sample")
      || waiting.startsWith("Solo instrumental")
    );
    const shown = noteOnly ? MUSIC_NOTE : waiting;
    els.lyricPrev.textContent = "";
    els.lyricNext.textContent = "";
    els.lyricCurrent.textContent = shown;
    els.lyricCurrent.classList.toggle("is-note", noteOnly);
    els.lyricFill.style.transform = "scaleX(0)";
    els.fullscreenLine.textContent = shown;
    els.fullscreenList.replaceChildren();
    const empty = document.createElement("li");
    empty.textContent = shown;
    els.fullscreenList.append(empty);
    return;
  }

  const cursor = lyricCursor(lines, position);
  const index = cursor.index;
  if (cursor.gap) {
    const previous = index >= 0 ? lines[index]?.text ?? "" : "";
    const upcoming = lines[index + 1]?.text ?? (index < 0 ? lines[0]?.text ?? "" : "");
    state.activeLine = lines[index] ?? lines[index + 1] ?? null;
    state.activeLineKey = `gap:${index}`;
    els.lyricPrev.textContent = previous;
    els.lyricNext.textContent = upcoming;
    els.fullscreenLine.textContent = MUSIC_NOTE;
    if (els.lyricCurrent.dataset.stamp !== MUSIC_NOTE) {
      els.lyricCurrent.textContent = MUSIC_NOTE;
      els.lyricCurrent.dataset.stamp = MUSIC_NOTE;
    }
    els.lyricCurrent.classList.add("is-note");
    els.lyricFill.style.transform = "scaleX(0)";
    for (const list of [els.lyricList, els.fullscreenList]) {
      for (const item of list.children) {
        item.classList.remove("is-active");
        item.classList.toggle("is-near", Number(item.dataset.index) === index || Number(item.dataset.index) === index + 1);
      }
    }
    if (state.lastLineIndex !== -2) {
      state.lastLineIndex = -2;
    }
    return;
  }

  const current = lines[index];
  els.lyricPrev.textContent = lines[index - 1]?.text ?? "";
  els.lyricNext.textContent = lines[index + 1]?.text ?? "";
  els.fullscreenLine.textContent = current.text;
  els.lyricCurrent.classList.remove("is-note");
  const activeWord = activeWordForLine(current, position);
  state.activeLine = current;
  state.activeLineKey = `${index}:${current.start}:${current.text}`;
  state.activeWordIndex = activeWord.index;
  setWordFill(activeWord.progress);

  const words = lyricWordMarkup(current, position) ?? fallbackWordMarkup(current, position);
  if (els.lyricCurrent.dataset.stamp !== words) {
    els.lyricCurrent.innerHTML = words;
    els.lyricCurrent.dataset.stamp = words;
  }

  const end = current.end || current.start + 4;
  const lineProgress = Math.min(1, Math.max(0, (position - current.start) / Math.max(0.2, end - current.start)));
  els.lyricFill.style.transform = `scaleX(${lineProgress})`;

  for (const list of [els.lyricList, els.fullscreenList]) {
    for (const item of list.children) {
      const itemIndex = Number(item.dataset.index);
      item.classList.toggle("is-active", itemIndex === index);
      item.classList.toggle("is-near", Math.abs(itemIndex - index) === 1);
    }
  }

  if (index !== state.lastLineIndex) {
    state.lastLineIndex = index;
    const behavior = window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
    if (state.view === "player") {
      scrollLineIntoList(els.lyricList, els.lyricList.querySelector(".is-active"), behavior);
    }
    if (state.fullscreen) {
      scrollLineIntoList(els.fullscreenList, els.fullscreenList.querySelector(".is-active"), behavior);
    }
  }
}

function scrollLineIntoList(container, item, behavior) {
  if (!container || !item) return;
  const top = item.offsetTop - container.clientHeight / 2 + item.clientHeight / 2;
  container.scrollTo({ top: Math.max(0, top), behavior });
}

function renderClock() {
  const snap = state.snapshot;
  const position = currentPosition();
  const duration = snap?.duration || 0;
  const progress = duration > 0 ? Math.min(1, position / duration) : 0;
  els.progressFill.style.transform = `scaleX(${progress})`;
  els.progressBar.setAttribute("aria-valuenow", String(Math.round(progress * 100)));
  els.elapsed.textContent = formatTime(position);
  els.remaining.textContent = duration > 0 ? `-${formatTime(duration - position)}` : "";
  els.duration.textContent = duration > 0 ? formatTime(duration) : "--:--";
  els.playerClock.textContent = formatTime(position);
  renderLyrics(lyricPosition());
  renderRhythm();
}

function renderRhythm() {
  const snap = state.snapshot;
  const playing = Boolean(snap?.hasTrack && snap.playing);
  updateRhythm(rhythm, {
    now: performance.now(),
    position: lyricPosition(),
    playing,
    line: state.activeLine,
    lineKey: state.activeLineKey,
    wordIndex: state.activeWordIndex,
  });
  const reduced = reduceMotionQuery.matches;
  applyRhythmVars(els.app, rhythm, reduced);
  setAtmospherePulse(reduced ? 0 : rhythm.pulse);
}

function formatPlayedAt(value) {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return date.toLocaleString("es-ES", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

function renderHistory() {
  const items = (state.snapshot?.history ?? []).filter((item) => {
    const query = state.historyQuery;
    if (!query) return true;
    return item.title.toLowerCase().includes(query) || item.artist.toLowerCase().includes(query);
  });
  const stamp = `${state.historyQuery}|${items.map((item) => `${item.title}|${item.artist}|${item.playedAt}|${item.isFavorite}`).join(";")}`;
  if (stamp === state.historyStamp) return;
  state.historyStamp = stamp;
  els.historyCount.textContent = `${items.length} ${items.length === 1 ? "canción" : "canciones"}`;
  els.historyEmpty.hidden = items.length > 0;
  els.historyList.replaceChildren(
    ...items.map((item) => {
      const row = document.createElement("li");
      row.className = "history-row";
      const open = document.createElement("button");
      open.type = "button";
      open.className = "history-open";
      open.innerHTML = `
        <img src="${escapeHtml(item.coverUrl || "/sunosync.png")}" alt="" />
        <span>
          <strong>${escapeHtml(item.title)}</strong>
          <small>${escapeHtml(item.artist)}${item.style ? ` · ${escapeHtml(item.style)}` : ""}</small>
        </span>
        <time>${escapeHtml(formatPlayedAt(item.playedAt))}</time>
      `;
      open.addEventListener("click", () => {
        if (item.pageUrl) invoke("open_history_song", { pageUrl: item.pageUrl });
      });
      const favorite = document.createElement("button");
      favorite.type = "button";
      favorite.className = "btn history-fav";
      favorite.textContent = item.isFavorite ? "Quitar" : "Fijar";
      favorite.addEventListener("click", async () => {
        const snapshot = await invoke("toggle_history_favorite", {
          title: item.title,
          artist: item.artist,
          pageUrl: item.pageUrl,
        });
        if (snapshot) applySnapshot(snapshot);
      });
      row.append(open, favorite);
      return row;
    }),
  );
}

function settingsStamp(snapshot) {
  return [
    snapshot.enabled,
    snapshot.privateMode,
    snapshot.discordSecondButton,
    snapshot.notifyOnTrackChanges,
    snapshot.notifyNativeTracks,
    snapshot.miniPlayerOpen,
    snapshot.miniPlayerShape,
    snapshot.floatingLyricsOpen,
    snapshot.compactMode,
    snapshot.coverTintEnabled,
    snapshot.startWithWindows,
    snapshot.quietHoursEnabled,
    snapshot.quietHoursStart,
    snapshot.quietHoursEnd,
    snapshot.notifyOnUpdates,
    snapshot.notifyOnErrors,
    snapshot.notifyOnSunoUploads,
    snapshot.toastDuration,
    snapshot.discordApplicationId,
    snapshot.discordUsingDefaultId,
    snapshot.playingDetailsTemplate,
    snapshot.playingStateTemplate,
    snapshot.pausedDetailsTemplate,
    snapshot.pausedPresenceText,
    snapshot.privateDetailsTemplate,
    snapshot.privateStateTemplate,
    snapshot.discordActivityName,
    snapshot.discordHoverTemplate,
    snapshot.discordShowCover,
    snapshot.discordShowTimer,
    snapshot.discordFirstButton,
    snapshot.discordButtonLabel,
    snapshot.discordSecondButtonLabel,
  ].join("|");
}

function renderSettings(snapshot) {
  const stamp = settingsStamp(snapshot);
  if (stamp === state.settingsStamp) return;
  state.settingsStamp = stamp;
  els.settingEnabled.checked = snapshot.enabled;
  els.settingSecond.checked = snapshot.discordSecondButton;
  els.settingPrivate.checked = snapshot.privateMode;
  els.settingNotice.checked = snapshot.notifyOnTrackChanges;
  if (els.settingNativeTracks) els.settingNativeTracks.checked = snapshot.notifyNativeTracks !== false;
  els.settingMini.checked = snapshot.miniPlayerOpen;
  els.settingFloat.checked = snapshot.floatingLyricsOpen;
  els.settingCompact.checked = snapshot.compactMode;
  els.settingTint.checked = snapshot.coverTintEnabled;
  els.settingStartup.checked = snapshot.startWithWindows;
  els.settingQuiet.checked = snapshot.quietHoursEnabled;
  els.settingUpdateNotice.checked = snapshot.notifyOnUpdates;
  els.settingErrorNotice.checked = snapshot.notifyOnErrors;
  els.settingSunoNotice.checked = snapshot.notifyOnSunoUploads;
  els.quietStart.value = String(snapshot.quietHoursStart ?? 23);
  els.quietEnd.value = String(snapshot.quietHoursEnd ?? 8);
  els.settingAppId.value = snapshot.discordApplicationId || "";
  if (els.discordIdStatus) {
    els.discordIdStatus.textContent = snapshot.discordUsingDefaultId !== false
      ? "Listo para usar: SunoSync está usando su propia Application ID integrada."
      : "Usando tu Application ID personalizada (puedes volver a la integrada cuando quieras).";
  }
  for (const button of els.toastDurationRow.querySelectorAll("[data-duration]")) {
    button.classList.toggle("is-selected", button.dataset.duration === snapshot.toastDuration);
  }
  els.tplPlayDetails.value = snapshot.playingDetailsTemplate || "{cancion}";
  els.tplPlayState.value = snapshot.playingStateTemplate || "{artista}";
  els.tplPauseDetails.value = snapshot.pausedDetailsTemplate || "{cancion}";
  els.tplPauseState.value = snapshot.pausedPresenceText || "En pausa · {artista}";
  if (els.tplPrivateDetails) els.tplPrivateDetails.value = snapshot.privateDetailsTemplate || "Escuchando en Suno";
  if (els.tplPrivateState) els.tplPrivateState.value = snapshot.privateStateTemplate || "Modo privado";
  if (els.discordActivityName) els.discordActivityName.value = snapshot.discordActivityName || "Suno";
  if (els.discordHoverTemplate) els.discordHoverTemplate.value = snapshot.discordHoverTemplate || "";
  if (els.discordButtonLabel) els.discordButtonLabel.value = snapshot.discordButtonLabel || "Escuchar en Suno";
  if (els.discordSecondButtonLabel) els.discordSecondButtonLabel.value = snapshot.discordSecondButtonLabel || "Ver perfil";
  if (els.settingDiscordCover) els.settingDiscordCover.checked = snapshot.discordShowCover !== false;
  if (els.settingDiscordTimer) els.settingDiscordTimer.checked = snapshot.discordShowTimer !== false;
  if (els.settingDiscordFirstButton) els.settingDiscordFirstButton.checked = snapshot.discordFirstButton !== false;
  renderSettingsPresence(snapshot);
  for (const button of els.shapeRow.querySelectorAll("[data-shape]")) {
    button.classList.toggle("is-selected", button.dataset.shape === snapshot.miniPlayerShape);
  }
}

function showSnackbar(text) {
  els.snackbar.hidden = false;
  els.snackbar.textContent = text;
  els.snackbar.classList.remove("is-leaving");
  els.snackbar.classList.add("is-visible");
  window.clearTimeout(showSnackbar.timer);
  showSnackbar.timer = window.setTimeout(() => {
    els.snackbar.classList.remove("is-visible");
    els.snackbar.classList.add("is-leaving");
    window.setTimeout(() => {
      els.snackbar.hidden = true;
    }, 140);
  }, 1600);
}

function toastMs() {
  const duration = state.snapshot?.toastDuration || "normal";
  const factor = duration === "short" ? 0.6 : duration === "long" ? 1.6 : 1;
  return Math.max(3000, Math.round(4200 * factor));
}

function toastActions(kind, notice) {
  if (kind === "upload") {
    return [
      ["Escuchar", () => notice.actionUrl ? invoke("open_external", { url: notice.actionUrl }) : invoke("open_external", { url: "https://suno.com/@aarideev" }), true],
      ["Ver feed", () => setView("more"), false],
    ];
  }
  if (kind === "update") {
    return [
      ["Instalar", () => invoke("install_downloaded_update"), true],
      ["Más tarde", () => invoke("postpone_update", { version: notice.version || null }), false],
    ];
  }
  if (kind === "track") return [["Abrir en Suno", () => invoke("open_song"), true]];
  return [];
}

function toastIcon(kind) {
  if (kind === "upload") return "bell";
  if (kind === "update") return "update";
  if (kind === "track") return "home";
  if (kind === "discord") return "discord";
  if (kind === "error") return "shield";
  return "info";
}

function toastShiftSnapshot() {
  return [...els.toastHost.children]
    .filter((toast) => !toast.classList.contains("is-leaving"))
    .map((toast) => [toast, toast.getBoundingClientRect().top]);
}

function playToastShift(before) {
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  for (const [toast, top] of before) {
    if (!toast.isConnected || toast.classList.contains("is-leaving")) continue;
    const delta = top - toast.getBoundingClientRect().top;
    if (Math.abs(delta) < 1) continue;
    toast.style.transition = "none";
    toast.style.transform = `translateY(${delta}px)`;
    requestAnimationFrame(() => {
      toast.style.transition = "";
      toast.style.transform = "";
    });
  }
}

function dismissToast(toast) {
  if (!toast?.isConnected || toast.classList.contains("is-leaving")) return;
  const before = toastShiftSnapshot();
  toast.classList.add("is-leaving");
  const exitMs = window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 160 : 240;
  window.setTimeout(() => {
    toast.remove();
    playToastShift(before.filter(([item]) => item !== toast));
  }, exitMs);
}

function showToast(title, body, kind = "info", notice = {}) {
  const toast = document.createElement("article");
  toast.className = notice.coverUrl ? "toast has-cover" : "toast";
  toast.dataset.kind = kind;
  const icon = document.createElement("div");
  icon.className = "toast-icon";
  if (notice.coverUrl) {
    const cover = document.createElement("img");
    cover.className = "toast-cover";
    cover.src = notice.coverUrl;
    cover.alt = "";
    icon.append(cover);
  } else if (kind === "update") {
    icon.classList.add("has-logo");
    const logo = document.createElement("img");
    logo.className = "toast-logo";
    logo.src = "/sunosync.png";
    logo.alt = "";
    icon.append(logo);
  } else {
    icon.innerHTML = iconMarkup(toastIcon(kind));
  }
  const copy = document.createElement("div");
  copy.className = "toast-copy";
  const heading = document.createElement("strong");
  heading.textContent = title;
  const text = document.createElement("p");
  text.textContent = body;
  copy.append(heading, text);
  const close = document.createElement("button");
  close.type = "button";
  close.className = "toast-close";
  close.setAttribute("aria-label", "Cerrar aviso");
  close.innerHTML = iconMarkup("close");
  close.addEventListener("click", (event) => {
    event.stopPropagation();
    dismissToast(toast);
  });
  const countdown = document.createElement("div");
  countdown.className = "toast-countdown";
  countdown.setAttribute("aria-hidden", "true");
  countdown.append(document.createElement("span"));
  toast.append(icon, copy, close, countdown);
  const actions = toastActions(kind, notice);
  if (actions.length) {
    const row = document.createElement("div");
    row.className = "toast-actions";
    for (const [label, run, primary] of actions) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = primary ? "btn btn-primary" : "btn";
      button.textContent = label;
      button.addEventListener("click", (event) => {
        event.stopPropagation();
        run();
        dismissToast(toast);
      });
      row.append(button);
    }
    copy.append(row);
    toast.classList.add("has-action");
    toast.tabIndex = 0;
    toast.addEventListener("click", () => {
      actions[0][1]();
      dismissToast(toast);
    });
  }
  if (kind === "track") {
    for (const existing of [...els.toastHost.querySelectorAll('.toast[data-kind="track"]')]) {
      dismissToast(existing);
    }
  }
  const before = toastShiftSnapshot();
  toast.classList.add("is-entering");
  els.toastHost.prepend(toast);
  playToastShift(before);
  requestAnimationFrame(() => {
    requestAnimationFrame(() => toast.classList.remove("is-entering"));
  });
  const visible = [...els.toastHost.children].filter((item) => !item.classList.contains("is-leaving"));
  while (visible.length > 3) dismissToast(visible.pop());
  const duration = state.snapshot?.toastDuration || "normal";
  const factor = duration === "short" ? 0.6 : duration === "long" ? 1.6 : 1;
  const total = kind === "track" ? Math.max(3000, Math.round(8000 * factor)) : toastMs();
  let remaining = total;
  let last = performance.now();
  let paused = false;
  const bar = toast.querySelector(".toast-countdown span");
  const tick = (now) => {
    if (!toast.isConnected || toast.classList.contains("is-leaving")) return;
    if (!paused) remaining -= now - last;
    last = now;
    if (bar) bar.style.transform = `scaleX(${Math.max(0, remaining / total)})`;
    if (remaining <= 0) {
      dismissToast(toast);
      return;
    }
    requestAnimationFrame(tick);
  };
  toast.addEventListener("mouseenter", () => {
    paused = true;
  });
  toast.addEventListener("mouseleave", () => {
    paused = false;
    last = performance.now();
  });
  requestAnimationFrame(tick);
}

async function writeClipboard(text) {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.append(area);
    area.select();
    let copied = false;
    try {
      copied = document.execCommand("copy");
    } catch {
      copied = false;
    }
    area.remove();
    return copied;
  }
}

async function copyText(text, okMessage) {
  if (await writeClipboard(text)) showSnackbar(okMessage);
  else showSnackbar("No se pudo copiar");
}

function copyCurrentTrack() {
  const snap = state.snapshot;
  if (!snap?.hasTrack) return;
  copyText(`${snap.title} — ${snap.artist}`, "Canción copiada");
}

function copyCurrentLink() {
  const url = state.snapshot?.pageUrl;
  if (!url) {
    showSnackbar("Todavía no hay un enlace de esta canción");
    return;
  }
  copyText(url, "Enlace copiado");
}

function copyCurrentLyric() {
  const line = currentLyricText();
  if (!line) return;
  copyText(line, "Línea de la letra copiada");
}

async function savePatch(patch) {
  try {
    const snapshot = await invoke("save_settings", { patch });
    if (snapshot) applySnapshot(snapshot);
  } catch (error) {
    showSnackbar(String(error || "No se pudieron guardar los ajustes"));
  }
}

function setFullscreen(open) {
  state.fullscreen = open;
  els.fullscreen.hidden = !open;
}

function applySnapshot(snapshot) {
  const previousKey = state.lastTrackKey;
  state.snapshot = snapshot;
  state.receivedAt = performance.now();
  const previewChanged = Boolean(snapshot.userPreview) !== state.userPreview;
  state.userPreview = Boolean(snapshot.userPreview);
  const resolvedTheme = visibleThemeId(snapshot);
  if (resolvedTheme && resolvedTheme !== state.theme) applyTheme(resolvedTheme);

  const privateMode = snapshot.privateMode && snapshot.hasTrack;
  els.headerTitle.textContent = snapshot.hasTrack ? (privateMode ? "Canción de Suno" : snapshot.title) : "Sin canción activa";
  els.headerMeta.textContent = snapshot.hasTrack ? (privateMode ? "SunoSync" : snapshot.artist) : "Abre Suno para empezar";
  els.trackTitle.textContent = privateMode ? "Canción de Suno" : snapshot.title;
  els.trackArtist.textContent = privateMode ? "SunoSync" : snapshot.artist;
  if (!snapshot.hasTrack) {
    els.trackAlbum.hidden = false;
    els.trackAlbum.textContent = "La canción aparecerá aquí en cuanto empiece a sonar.";
  } else if (snapshot.album && snapshot.album !== snapshot.title && snapshot.album !== snapshot.artist) {
    els.trackAlbum.hidden = false;
    els.trackAlbum.textContent = snapshot.album;
  } else {
    els.trackAlbum.hidden = true;
    els.trackAlbum.textContent = "";
  }
  const styleLabel = snapshot.isSample
    ? (snapshot.style && !/^sample$/i.test(snapshot.style) ? `Sample · ${snapshot.style}` : "Sample")
    : (snapshot.style || "");
  els.trackStyle.textContent = styleLabel;
  els.trackStyle.hidden = !styleLabel;
  els.trafficLabel.textContent = snapshot.hasTrack ? (snapshot.playing ? "Reproduciendo" : "En pausa") : "En espera";
  els.playbackState.textContent = snapshot.hasTrack ? (snapshot.playing ? "Reproduciendo" : "En pausa") : "En espera";
  els.playbackState.classList.toggle("is-waiting", !snapshot.hasTrack || !snapshot.playing);
  els.app.classList.toggle("is-playing", Boolean(snapshot.hasTrack && snapshot.playing));
  els.liveLabel.textContent = !snapshot.hasTrack
    ? "Letra en espera"
    : snapshot.isSample
      ? (snapshot.playing ? "Sample" : "Sample en pausa")
      : (snapshot.playing ? "Letra en vivo" : "Letra en pausa");
  if (els.lyricsLive) {
    const synced = String(snapshot.lyricsStatus || "").startsWith("Letra sincronizada");
    const label = [...els.lyricsLive.childNodes].find((node) => node.nodeType === Node.TEXT_NODE);
    if (label) {
      label.textContent = snapshot.isSample
        ? "Sample"
        : synced
          ? "Lyrics sincronizados"
          : snapshot.hasTrack
            ? "Letra"
            : "Lyrics sincronizados";
    }
    els.lyricsLive.classList.toggle("is-playing", Boolean(snapshot.hasTrack && snapshot.playing && !snapshot.isSample));
  }
  const lyricsStatus = snapshot.lyricsStatus || "";
  const showLyricsStatus = lyricsStatus && !lyricsStatus.startsWith("Letra sincronizada");
  els.lyricsSource.textContent = showLyricsStatus ? lyricsStatus : "";
  els.lyricsSource.hidden = !showLyricsStatus;
  const bridgeReady = String(snapshot.bridge || "").includes("activo");
  els.statusLabel.textContent = bridgeReady ? "Puente operativo" : "Puente en espera";
  els.statusDot.classList.toggle("is-waiting", !bridgeReady);
  if (els.appVersion) els.appVersion.textContent = APP_VERSION;
  els.playerSub.textContent = snapshot.discord;
  els.lyricsOffset.textContent = `Sincronía ${snapshot.lyricsOffsetMs || 0} ms`;
  setButtonLabel(els.toggleMini, snapshot.miniPlayerOpen ? "Cerrar mini reproductor" : "Mini reproductor");
  setButtonLabel(els.toggleFloat, snapshot.floatingLyricsOpen ? "Cerrar letras flotantes" : "Letras flotantes");
  if (els.openSunoEmpty) els.openSunoEmpty.hidden = snapshot.hasTrack;
  els.app.classList.toggle("is-compact", snapshot.compactMode);
  renderNotices(snapshot);
  renderStatus(snapshot);
  renderStats(snapshot);
  renderSources(snapshot);
  renderProjects(snapshot);
  renderPresencePreview(snapshot);
  if (Boolean(snapshot.developerAuthorized) !== state.developerAuthorized || previewChanged) {
    state.developerAuthorized = Boolean(snapshot.developerAuthorized);
    renderThemes();
  }
  renderPrivateMenus(privateMenuAllowed());
  renderDeveloper(snapshot);
  if (!els.onboarding.hidden) updateOnboardingLive();
  if (!snapshot.onboardingCompleted && els.onboarding.hidden) showOnboarding(0);
  els.fullscreenMeta.textContent = snapshot.hasTrack ? snapshot.title : "Letras a pantalla completa";
  els.fullscreenTitle.textContent = snapshot.hasTrack ? (privateMode ? "Canción de Suno" : snapshot.title) : "Sin canción";
  els.fullscreenArtist.textContent = snapshot.hasTrack ? (privateMode ? "SunoSync" : snapshot.artist) : "SunoSync";
  els.fullscreenStyle.textContent = styleLabel;
  els.fullscreenStyle.hidden = !styleLabel;
  els.fullscreenCover.src = snapshot.coverUrl || "/sunosync.png";
  if (snapshot.hasTrack && snapshot.coverUrl) {
    els.cover.src = snapshot.coverUrl;
    document.querySelector(".ambient-cover").style.backgroundImage = `url("${snapshot.coverUrl}")`;
    els.fullscreen.style.backgroundImage = `linear-gradient(180deg, rgba(8, 7, 12, 0.84), rgba(8, 7, 12, 0.94)), url("${snapshot.coverUrl}")`;
    const visibleTheme = visibleThemeId(snapshot);
    const tintKey = `${snapshot.coverUrl}|${snapshot.coverTintEnabled}|${visibleTheme}`;
    if (snapshot.coverUrl !== state.lastCoverUrl) {
      state.lastCoverUrl = snapshot.coverUrl;
      els.cover.classList.remove("is-fresh");
      void els.cover.offsetWidth;
      if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) els.cover.classList.add("is-fresh");
    }
    if (tintKey !== state.lastTintKey) {
      state.lastTintKey = tintKey;
      if (snapshot.coverTintEnabled && !isRgbTheme(visibleTheme)) tintFromCover(snapshot.coverUrl);
      else if (!isRgbTheme(visibleTheme || state.theme)) applyThemeVars(els.app, visibleTheme || state.theme);
    }
  } else if (state.lastCoverUrl) {
    state.lastCoverUrl = "";
    els.cover.src = "/sunosync.png";
    els.fullscreenCover.src = "/sunosync.png";
    document.querySelector(".ambient-cover").style.backgroundImage = "";
    els.fullscreen.style.backgroundImage = "";
    if (!isRgbTheme(visibleThemeId(snapshot) || state.theme)) applyThemeVars(els.app, visibleThemeId(snapshot) || state.theme);
  }
  renderSettings(snapshot);
  renderHistory();
  renderClock();

  const trackKey = snapshot.hasTrack ? `${snapshot.title}|${snapshot.artist}` : "";
  if (trackKey !== previousKey) {
    rhythm.lineKey = "";
    rhythm.wordKey = "";
  }
  state.lastTrackKey = trackKey || previousKey;
}

function formatSession(value) {
  if (!value) return "";
  const match = String(value).match(/^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/);
  if (!match) return value;
  return `${match[3]}/${match[2]}/${match[1]} · ${match[4]}:${match[5]}`;
}

function formatListen(seconds) {
  const minutes = Math.max(0, Math.round((seconds || 0) / 60));
  return minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)} h ${minutes % 60} min`;
}

function setNoticeTab(tab) {
  state.noticeTab = tab === "releases" ? "releases" : "inbox";
  for (const button of document.querySelectorAll("[data-notice-tab]")) {
    const selected = button.dataset.noticeTab === state.noticeTab;
    button.classList.toggle("is-selected", selected);
    button.setAttribute("aria-selected", selected ? "true" : "false");
  }
  if (els.noticesInbox) els.noticesInbox.hidden = state.noticeTab !== "inbox";
  if (els.noticesReleases) els.noticesReleases.hidden = state.noticeTab !== "releases";
  if (state.noticeTab === "releases") loadReleaseNotes();
}

function renderNotices(snapshot) {
  const items = snapshot.toasts ?? [];
  const stamp = `${snapshot.noticesMuted}|${items.map((item) => `${item.kind}|${item.title}|${item.at}`).join(";")}`;
  if (stamp === state.noticesStamp) return;
  state.noticesStamp = stamp;
  els.noticesEmpty.hidden = items.length > 0;
  setButtonLabel(els.muteNotices, snapshot.noticesMuted ? "Avisos silenciados" : "Silenciar 30 min");
  els.noticesList.replaceChildren(
    ...items.map((item) => {
      const row = document.createElement("li");
      row.className = "notice-card";
      row.dataset.kind = item.kind || "info";
      const icon = document.createElement("span");
      icon.className = "notice-icon";
      const noticeKind = item.kind || "info";
      if (noticeKind === "update") {
        icon.classList.add("has-logo");
        const logo = document.createElement("img");
        logo.className = "notice-logo";
        logo.src = "/sunosync.png";
        logo.alt = "";
        icon.append(logo);
      } else {
        icon.innerHTML = iconMarkup(toastIcon(noticeKind));
      }
      const copy = document.createElement("div");
      copy.className = "notice-copy";
      const meta = document.createElement("p");
      meta.className = "notice-meta";
      meta.textContent = noticeKindLabel(item.kind);
      const title = document.createElement("strong");
      title.textContent = item.title || "Aviso";
      const body = document.createElement("p");
      body.textContent = item.body || "";
      copy.append(meta, title, body);
      const time = document.createElement("time");
      time.dateTime = item.at || "";
      time.textContent = formatNoticeTime(item.at);
      row.append(icon, copy, time);
      return row;
    }),
  );
}

function renderReleaseFeed(notes) {
  if (!els.releaseFeed) return;
  const stamp = notes.map((note) => `${note.tag}|${note.name}|${note.publishedAt || ""}|${(note.body || "").length}`).join(";");
  if (stamp === state.releasesStamp) return;
  state.releasesStamp = stamp;
  state.releases = notes;
  if (els.releasesEmpty) els.releasesEmpty.hidden = notes.length > 0;
  els.releaseFeed.replaceChildren(
    ...notes.map((note, index) => {
      const item = document.createElement("li");
      item.className = "release-card";
      if (index === 0) item.classList.add("is-latest");
      const marker = document.createElement("span");
      marker.className = "release-marker";
      marker.setAttribute("aria-hidden", "true");
      const card = document.createElement("article");
      const head = document.createElement("header");
      head.className = "release-head";
      const tag = document.createElement("span");
      tag.className = "release-tag";
      tag.textContent = note.tag || "versión";
      const title = document.createElement("h3");
      title.textContent = note.name || note.tag || "Publicación";
      head.append(tag, title);
      if (index === 0) {
        const latest = document.createElement("span");
        latest.className = "release-latest";
        latest.textContent = "Última";
        head.append(latest);
      }
      const meta = document.createElement("p");
      meta.className = "release-meta";
      const published = formatReleaseDate(note.publishedAt);
      meta.textContent = published ? `Publicada el ${published}` : "Publicación de SunoSync";
      const body = renderReleaseBody(note.body);
      const actions = document.createElement("div");
      actions.className = "shape-row";
      const open = document.createElement("button");
      open.type = "button";
      open.className = "btn";
      open.textContent = "Ver publicación";
      open.addEventListener("click", () => {
        const url = note.pageUrl || "https://github.com/aariidev/DSsunoSync/releases";
        invoke("open_external", { url });
      });
      actions.append(open);
      card.append(head, meta, body, actions);
      item.append(marker, card);
      return item;
    }),
  );
}

async function loadReleaseNotes(force = false) {
  if (!els.releaseFeed || state.releasesLoading) return;
  if (!force && state.releases.length) {
    renderReleaseFeed(state.releases);
    return;
  }
  state.releasesLoading = true;
  if (els.releasesStatus) els.releasesStatus.textContent = "Cargando las novedades publicadas…";
  try {
    const notes = await invoke("load_release_notes");
    const list = Array.isArray(notes) ? notes : [];
    renderReleaseFeed(list);
    if (els.releasesStatus) {
      els.releasesStatus.textContent = list.length
        ? `${list.length} ${list.length === 1 ? "versión publicada" : "versiones publicadas"}`
        : "No hay novedades guardadas todavía.";
    }
  } catch (error) {
    if (els.releasesStatus) els.releasesStatus.textContent = String(error || "No se pudieron cargar las novedades.");
    if (els.releasesEmpty) els.releasesEmpty.hidden = false;
  } finally {
    state.releasesLoading = false;
  }
}

function renderStatus(snapshot) {
  const stamp = [
    snapshot.bridge,
    snapshot.discord,
    visibleThemeId(snapshot),
    snapshot.userPreview,
    snapshot.lyricsStatus,
    snapshot.title,
    snapshot.lastReport,
    snapshot.extensionVersion,
    snapshot.browserDiagnosis,
    snapshot.extensionWarning,
    (snapshot.errors || []).join("|"),
  ].join("::");
  if (stamp === state.statusStamp) return;
  state.statusStamp = stamp;
  const rows = [
    ["Versión", APP_VERSION],
    ["Puente local", snapshot.bridge],
    ["Discord", snapshot.discord],
    ["Tema", THEMES.find((theme) => theme.id === visibleThemeId(snapshot))?.name || visibleThemeId(snapshot)],
    ["Letra", LYRICS_VERSION],
    ["Canción", snapshot.hasTrack ? snapshot.title : "Sin canción activa"],
    ["Último reporte", formatSession(snapshot.lastReport) || snapshot.lastReport || "Nunca"],
    ["Extensión", snapshot.extensionVersion || "no extraída"],
    ["Sesión", formatSession(snapshot.sessionStarted)],
  ];
  els.errorLog.textContent = snapshot.errors?.length ? snapshot.errors.join("\n") : "Sin errores recientes.";
  if (els.browserDiagnosis) {
    els.browserDiagnosis.textContent = snapshot.browserDiagnosis || "Abre Suno, conecta la extensión y recarga la pestaña con Ctrl+R.";
  }
  if (els.extensionWarning) {
    els.extensionWarning.hidden = !snapshot.extensionWarning;
    els.extensionWarning.textContent = snapshot.extensionWarning || "";
  }
  const bridgeReady = snapshot.bridge.includes("activo");
  els.statusLight.textContent = bridgeReady ? "En marcha" : "En espera";
  els.statusLight.classList.toggle("is-waiting", !bridgeReady);
  els.statusGrid.replaceChildren(
    ...rows.map(([label, value]) => {
      const card = document.createElement("div");
      card.className = "status-card";
      const dt = document.createElement("dt");
      const dd = document.createElement("dd");
      dt.textContent = label;
      dd.textContent = value || "—";
      card.append(dt, dd);
      return card;
    }),
  );
}

function renderStats(snapshot) {
  const stats = snapshot.stats || { todaySeconds: 0, weekSeconds: 0, playCount: 0, topSongs: [], recentDays: [] };
  const stamp = `${stats.todaySeconds}|${stats.weekSeconds}|${stats.playCount}|${(stats.recentDays || []).map((day) => `${day.label}|${day.seconds}`).join(";")}|${(stats.topSongs || []).map((song) => `${song.title}|${song.seconds}`).join(";")}`;
  if (stamp === state.statsStamp) return;
  state.statsStamp = stamp;
  els.statsSummary.textContent = `Hoy ${formatListen(stats.todaySeconds)} · 7 días ${formatListen(stats.weekSeconds)} · ${stats.playCount} escuchas`;
  if (els.statsWeek) {
    els.statsWeek.replaceChildren(
      ...(stats.recentDays || []).map((day) => {
        const item = document.createElement("div");
        item.className = "stats-day";
        item.title = `${day.label}: ${formatListen(day.seconds)}`;
        const bar = document.createElement("span");
        bar.style.height = `${Math.max(8, day.barHeight || 8)}px`;
        const label = document.createElement("small");
        label.textContent = day.label;
        item.append(bar, label);
        return item;
      }),
    );
  }
  els.statsList.replaceChildren(
    ...(stats.topSongs || []).map((song) => {
      const row = document.createElement("li");
      row.className = "notice-row";
      row.innerHTML = `<strong>${escapeHtml(song.title)}</strong><small>${escapeHtml(song.artist)} · ${song.plays} veces · ${formatListen(song.seconds)}</small>`;
      return row;
    }),
  );
}

function tintFromCover(url) {
  const image = new Image();
  image.crossOrigin = "anonymous";
  image.onload = () => {
    try {
      const canvas = document.createElement("canvas");
      canvas.width = 12;
      canvas.height = 12;
      const context = canvas.getContext("2d");
      context.drawImage(image, 0, 0, 12, 12);
      const data = context.getImageData(0, 0, 12, 12).data;
      let r = 0;
      let g = 0;
      let b = 0;
      for (let i = 0; i < data.length; i += 4) {
        r += data[i];
        g += data[i + 1];
        b += data[i + 2];
      }
      const count = data.length / 4;
      els.app.style.setProperty("--accent", `rgb(${Math.round(r / count)}, ${Math.round(g / count)}, ${Math.round(b / count)})`);
    } catch {
      // The cover stays untinted if the image cannot be read.
    }
  };
  image.src = url;
}

async function copyExtensionPath(silent = false) {
  const path = state.snapshot?.extensionPath || "";
  if (!path) return false;
  const copied = await writeClipboard(path);
  if (els.onboardCopyBadge) {
    els.onboardCopyBadge.className = `onboard-pill ${copied ? "is-ok" : "is-wait"}`;
    els.onboardCopyBadge.textContent = copied ? "Ruta copiada al portapapeles" : "Copia esta ruta";
  }
  if (copied && !silent) showSnackbar("Ruta de la extensión copiada");
  return copied;
}

async function runOnboardAction(command, args, fallback) {
  try {
    await invoke(command, args);
  } catch (error) {
    showSnackbar(String(error || fallback));
  }
}

function showOnboarding(startStep = 0) {
  state.onboardStep = Math.max(0, Math.min(ONBOARDING_TITLES.length - 1, startStep));
  state.onboardCopiedStep = false;
  if (els.onboardCopyBadge) {
    els.onboardCopyBadge.className = "onboard-pill is-ok";
    els.onboardCopyBadge.textContent = "Ruta lista";
  }
  renderOnboarding();
  setOverlay(els.onboarding, true);
}

function setOnboardingPath(path) {
  if (!els.onboardExtPath) return;
  els.onboardExtPath.innerHTML = escapeHtml(String(path || "")).replaceAll("\\", "\\<wbr>");
}

function renderOnboardingBrowser() {
  const guide = BROWSER_GUIDES[state.onboardBrowser] || BROWSER_GUIDES.chrome;
  if (els.onboardBrowsers) {
    for (const tab of els.onboardBrowsers.querySelectorAll("[data-browser]")) {
      const selected = tab.dataset.browser === state.onboardBrowser;
      tab.classList.toggle("is-selected", selected);
      tab.setAttribute("aria-pressed", selected ? "true" : "false");
    }
  }
  if (els.onboardBrowserSteps) {
    els.onboardBrowserSteps.replaceChildren(
      ...guide.steps.map(([title, body], idx) => {
        const li = document.createElement("li");
        li.className = "onboard-step-item";
        const num = document.createElement("span");
        num.className = "onboard-step-num";
        num.textContent = String(idx + 1);
        const copy = document.createElement("div");
        const strong = document.createElement("strong");
        strong.textContent = title;
        const p = document.createElement("p");
        p.textContent = body;
        copy.append(strong, p);
        li.append(num, copy);
        return li;
      }),
    );
  }
  if (els.onboardOpenExtPage) {
    setButtonLabel(els.onboardOpenExtPage, `Abrir extensiones de ${guide.name}`);
  }
  const previewUrl = document.querySelector("#onboard-preview-url");
  if (previewUrl) previewUrl.textContent = guide.url;
  if (els.onboardExtPath) {
    setOnboardingPath(state.snapshot?.extensionPath || "Preparando carpeta…");
  }
}

function renderOnboardingThemes() {
  if (!els.onboardThemes) return;
  const themes = THEMES.filter((theme) => !theme.exclusive || privateMenuAllowed());
  els.onboardThemes.replaceChildren(
    ...themes.map((theme) => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "onboard-theme-btn";
      button.classList.toggle("is-selected", theme.id === state.theme);
      button.style.setProperty("--swatch-a", theme.a);
      button.style.setProperty("--swatch-b", theme.b);
      button.innerHTML = `<span class="onboard-theme-preview" aria-hidden="true"><i></i><i></i><i></i></span><span class="onboard-theme-name">${escapeHtml(theme.name)}</span>`;
      button.addEventListener("click", async () => {
        await savePatch({ theme: theme.id });
        renderOnboardingThemes();
      });
      return button;
    }),
  );
}

function updateOnboardingLive() {
  const snap = state.snapshot;
  if (!snap) return;

  if (els.onboardAutoList) {
    const bridgeOk = String(snap.bridge || "").includes("activo");
    const extExtracted = snap.extractedExtensionVersion && snap.extractedExtensionVersion !== "no extraída";
    const rows = [
      [
        "Puente local",
        bridgeOk ? "Activo en 127.0.0.1:47831" : (snap.bridge || "Iniciando…"),
        bridgeOk,
      ],
      [
        "Extensión preparada",
        extExtracted ? `Extraída automáticamente (v${snap.extractedExtensionVersion})` : "Extrayendo archivos…",
        Boolean(extExtracted),
      ],
      [
        "Discord integrado",
        "Application ID de SunoSync listo sin configurar nada",
        true,
      ],
    ];
    els.onboardAutoList.replaceChildren(
      ...rows.map(([title, detail, ok]) => {
        const li = document.createElement("li");
        li.className = "onboard-auto-item";
        const icon = document.createElement("span");
        icon.className = "notice-icon";
        icon.innerHTML = iconMarkup(ok ? "spark" : "refresh");
        const copy = document.createElement("div");
        const strong = document.createElement("strong");
        strong.textContent = title;
        const p = document.createElement("p");
        p.textContent = detail;
        copy.append(strong, p);
        const pill = document.createElement("span");
        pill.className = `onboard-pill ${ok ? "is-ok" : "is-wait"}`;
        pill.textContent = ok ? "Automático" : "En curso";
        li.append(icon, copy, pill);
        return li;
      }),
    );
  }

  if (els.onboardExtPath && snap.extensionPath) {
    setOnboardingPath(snap.extensionPath);
    if (state.onboardStep === 1 && !state.onboardCopiedStep && !els.onboarding.hidden) {
      state.onboardCopiedStep = true;
      void copyExtensionPath(true);
    }
  }

  if (els.onboardExtPill && els.onboardExtText) {
    const connected = snap.lastReport && snap.lastReport !== "Nunca";
    els.onboardExtPill.className = `onboard-pill ${connected ? "is-ok" : "is-wait"}`;
    els.onboardExtPill.textContent = connected ? "Conectada" : "Esperando";
    els.onboardExtText.textContent = connected
      ? `Extensión conectada (v${snap.extensionVersion || APP_VERSION}). ¡Ya puedes escuchar en Suno!`
      : "Cuando la cargues y abras Suno, aparecerá aquí conectada al instante.";
  }

  if (els.onboardDiscordPill && els.onboardDiscordText) {
    const discordText = String(snap.discord || "");
    const ok = discordText.includes("conectado") || discordText.includes("Publicado");
    const waiting = discordText && discordText !== "Discord en espera"
      ? discordText
      : "Deja Discord abierto en segundo plano y tu canción aparecerá sola.";
    els.onboardDiscordPill.className = `onboard-pill ${ok ? "is-ok" : "is-wait"}`;
    els.onboardDiscordPill.textContent = ok ? "Conectado" : "En espera";
    els.onboardDiscordText.textContent = ok
      ? "Discord detectado y listo para publicar lo que escuchas."
      : waiting;
  }
}

function renderOnboarding() {
  const step = state.onboardStep;
  els.onboardCount.textContent = `Paso ${step + 1} de ${ONBOARDING_TITLES.length}`;
  els.onboardTitle.textContent = ONBOARDING_TITLES[step];
  if (els.onboardStepper) {
    [...els.onboardStepper.children].forEach((bar, index) => {
      bar.classList.toggle("is-done", index < step);
      bar.classList.toggle("is-active", index === step);
    });
  }
  for (const panel of document.querySelectorAll("[data-onboard-panel]")) {
    panel.hidden = Number(panel.dataset.onboardPanel) !== step;
  }
  if (els.onboardBack) els.onboardBack.disabled = step === 0;
  if (els.onboardNext) {
    els.onboardNext.textContent = step >= ONBOARDING_TITLES.length - 1 ? "Empezar" : "Continuar";
  }
  if (step === 1) {
    renderOnboardingBrowser();
    if (!state.onboardCopiedStep && state.snapshot?.extensionPath) {
      state.onboardCopiedStep = true;
      void copyExtensionPath(true);
    }
  } else if (step === 3) {
    renderOnboardingThemes();
  }
  updateOnboardingLive();
}

async function finishOnboarding() {
  setOverlay(els.onboarding, false);
  await savePatch({ onboardingCompleted: true });
}

function setOverlay(element, open, instant = false) {
  element.hidden = !open;
  element.classList.toggle("is-open", open && !instant && !window.matchMedia("(prefers-reduced-motion: reduce)").matches);
}

function renderPalette() {
  const query = state.paletteQuery;
  const items = COMMANDS.filter((item) => {
    if ((item.id === "projects" || item.id === "tools" || item.id === "developer" || item.id === "user-preview") && !privateMenuAllowed()) return false;
    return item.label.toLowerCase().includes(query);
  });
  els.paletteList.replaceChildren(
    ...items.map((item) => {
      const row = document.createElement("li");
      const button = document.createElement("button");
      button.type = "button";
      button.className = "history-open";
      button.textContent = item.label;
      button.addEventListener("click", () => {
        setOverlay(els.palette, false);
        item.run();
      });
      row.append(button);
      return row;
    }),
  );
}

function drawShare() {
  const canvas = els.shareCanvas;
  const story = state.shareStory;
  canvas.width = story ? 540 : 540;
  canvas.height = story ? 960 : 540;
  const context = canvas.getContext("2d");
  const snap = state.snapshot;
  context.fillStyle = "#121018";
  context.fillRect(0, 0, canvas.width, canvas.height);
  context.fillStyle = "#f5f2f7";
  context.font = "700 36px Segoe UI";
  context.fillText(snap?.hasTrack ? snap.title : "SunoSync", 36, story ? 220 : 180, 460);
  context.fillStyle = "#b7b1c2";
  context.font = "500 22px Segoe UI";
  context.fillText(snap?.hasTrack ? snap.artist : "Tu música en Discord", 36, story ? 260 : 220, 460);
  const lyric = snap?.currentLyric && snap.currentLyric !== MUSIC_NOTE ? snap.currentLyric : (snap?.currentLyric || "");
  context.fillStyle = "#d985a6";
  context.font = "650 24px Segoe UI";
  wrapText(context, lyric, 36, story ? 340 : 300, 460, 32);
}

function wrapText(context, text, x, y, maxWidth, lineHeight) {
  const words = String(text).split(" ");
  let line = "";
  for (const word of words) {
    const next = line ? `${line} ${word}` : word;
    if (context.measureText(next).width > maxWidth) {
      context.fillText(line, x, y);
      line = word;
      y += lineHeight;
    } else {
      line = next;
    }
  }
  if (line) context.fillText(line, x, y);
}

function openShare() {
  drawShare();
  setOverlay(els.share, true);
}

function showRepairFeedback(message) {
  if (!els.repairFeedback) return;
  els.repairFeedback.textContent = message || "";
  els.repairFeedback.hidden = !message;
}

function renderRepairReport(report) {
  state.lastRepairReport = report || null;
  if (els.repairSummary) {
    els.repairSummary.textContent = report?.summary || "No se pudo completar el diagnóstico.";
  }
  if (!els.repairChecks) return;
  const checks = Array.isArray(report?.checks) ? report.checks : [];
  els.repairChecks.replaceChildren(
    ...checks.map((check) => {
      const row = document.createElement("li");
      row.className = "repair-row";
      row.dataset.status = check.status || "warn";
      const badge = document.createElement("span");
      badge.className = `repair-badge is-${check.status || "warn"}`;
      badge.textContent = check.status === "ok" ? "OK" : check.status === "error" ? "Error" : "Aviso";
      const copy = document.createElement("div");
      copy.className = "repair-copy";
      const label = document.createElement("strong");
      label.textContent = check.label || "";
      const detail = document.createElement("p");
      detail.textContent = check.detail || "";
      copy.append(label, detail);
      row.append(badge, copy);
      return row;
    }),
  );
}

async function runRepairAction(command) {
  if (!els.repairSummary || !els.repairChecks) return;
  els.repairSummary.textContent = command === "repair_connection"
    ? "Reintentando conexión y comprobando todo…"
    : "Comprobando Discord, puerto local y extensión…";
  if (els.repairRetry) els.repairRetry.disabled = true;
  showRepairFeedback("");
  try {
    const report = await invoke(command);
    renderRepairReport(report);
  } catch (error) {
    els.repairSummary.textContent = String(error || "No se pudo ejecutar el diagnóstico.");
  } finally {
    if (els.repairRetry) els.repairRetry.disabled = false;
  }
}

function openRepairDialog() {
  if (!els.repairDialog) return;
  setOverlay(els.repairDialog, true);
  void runRepairAction("diagnose_connection");
}

function renderSources(snapshot) {
  const sources = snapshot.sources || [];
  els.sourcePickerWrap.hidden = sources.length < 2;
  if (sources.length < 2) return;
  const current = els.sourcePicker.value;
  els.sourcePicker.replaceChildren(
    ...sources.map((source) => {
      const option = document.createElement("option");
      option.value = source.id;
      option.textContent = source.label;
      return option;
    }),
  );
  els.sourcePicker.value = snapshot.preferredSourceId || current || sources[0].id;
}

function renderPresencePreview(snapshot) {
  renderSettingsPresence(snapshot);
  els.discordHealth.textContent = snapshot.discord || "Comprobando Discord…";
}

function renderProjects(snapshot) {
  const items = (snapshot.projects || []).filter((item) => {
    if (state.projectFilter !== "Todos" && item.status !== state.projectFilter) return false;
    const query = state.projectQuery;
    if (!query) return true;
    return [item.name, item.description, item.notes, item.link].join(" ").toLowerCase().includes(query);
  });
  const stamp = `${state.projectFilter}|${state.projectQuery}|${items.map((item) => `${item.id}|${item.updatedLabel}|${item.isPinned}|${item.status}`).join(";")}`;
  if (stamp === state.projectsStamp) return;
  state.projectsStamp = stamp;
  els.projectsCount.textContent = `${items.length} ${items.length === 1 ? "proyecto" : "proyectos"}`;
  els.projectsEmpty.hidden = items.length > 0;
  els.projectsList.replaceChildren(
    ...items.map((item) => {
      const row = document.createElement("li");
      row.className = "project-card";
      row.innerHTML = `
        <h3>${escapeHtml(item.name)}</h3>
        <p class="project-meta">${item.isPinned ? "Fijado · " : ""}${escapeHtml(item.status)} · ${escapeHtml(item.updatedLabel || "")}</p>
        <p>${escapeHtml(item.description || "")}</p>
        <p class="player-sub">${escapeHtml(item.notesPreview || "")}</p>
      `;
      const actions = document.createElement("div");
      actions.className = "shape-row";
      const buttons = [
        ["Abrir enlace", () => item.link && invoke("open_project_link", { url: item.link }), !item.link],
        ["Editar", () => openProjectEditor(item), false],
        ["Eliminar", async () => applySnapshot(await invoke("delete_saved_project", { id: item.id })), false],
        [item.isPinned ? "Desfijar" : "Fijar", async () => applySnapshot(await invoke("toggle_project_pin", { id: item.id })), false],
        ["Duplicar", async () => applySnapshot(await invoke("duplicate_saved_project", { id: item.id })), false],
        ["Copiar notas", () => copyText(item.notes, "Notas copiadas"), !item.notes],
      ];
      for (const [label, run, disabled] of buttons) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "btn";
        button.textContent = label;
        button.disabled = Boolean(disabled);
        button.addEventListener("click", run);
        actions.append(button);
      }
      row.append(actions);
      return row;
    }),
  );
}

function openProjectEditor(item) {
  state.editingProjectId = item?.id || "";
  els.projectEditorTitle.textContent = item ? "Editar proyecto" : "Nuevo proyecto";
  els.projectName.value = item?.name || "";
  els.projectDescription.value = item?.description || "";
  els.projectNotes.value = item?.notes || "";
  els.projectLink.value = item?.link || "";
  els.projectStatus.value = item?.status || "Idea";
  setOverlay(els.projectEditor, true);
  els.projectName.focus();
}

function renderSunoFeed(view) {
  els.sunoFeedStatus.textContent = view?.message || view?.sourceLabel || "Perfil de @aarideev";
  els.sunoFeedList.replaceChildren(
    ...(view?.items || []).map((item) => {
      const row = document.createElement("li");
      const button = document.createElement("button");
      button.type = "button";
      button.className = "history-open";
      button.innerHTML = `
        <img src="${escapeHtml(item.imageUrl || "/sunosync.png")}" alt="" />
        <span>
          <strong>${escapeHtml(item.title)}${item.isUnread ? " · NUEVA" : ""}</strong>
          <small>${escapeHtml(item.artistLine)} · ${escapeHtml(item.metaLine)}</small>
        </span>
        <time>${escapeHtml(formatPlayedAt(item.dateText) || item.dateText)}</time>
      `;
      button.addEventListener("click", () => invoke("open_history_song", { pageUrl: item.songUrl }));
      row.append(button);
      return row;
    }),
  );
}

function setToolTab(tab) {
  state.toolTab = tab;
  for (const button of els.toolTabs.querySelectorAll("[data-tool]")) {
    button.classList.toggle("is-selected", button.dataset.tool === tab);
  }
  els.toolText.hidden = tab !== "text";
  els.toolQr.hidden = tab !== "qr";
  els.toolCode.hidden = tab !== "code";
}

async function generateQr() {
  try {
    const matrix = await invoke("make_qr", { payload: els.qrInput.value });
    const styles = getComputedStyle(els.app);
    const logo = new Image();
    logo.src = "/sunosync.png";
    await logo.decode().catch(() => {});
    drawQr(
      els.qrCanvas,
      matrix,
      styles.getPropertyValue("--accent").trim() || "#b56c91",
      styles.getPropertyValue("--accent-strong").trim() || "#d985a6",
      logo.complete ? logo : null,
    );
    els.qrSave.disabled = false;
    els.qrCopy.disabled = false;
    els.qrCaption.textContent = `Marco · ${els.themeLabel.textContent}`;
    els.qrStatus.textContent = "QR generado con el estilo de SunoSync. Puedes guardarlo o copiarlo.";
  } catch (error) {
    els.qrSave.disabled = true;
    els.qrCopy.disabled = true;
    els.qrStatus.textContent = String(error || "No se pudo generar el QR.");
  }
}

function bindUi() {
  for (const button of document.querySelectorAll(".rail-btn")) {
    button.addEventListener("click", () => setView(button.dataset.view));
  }
  const open = async () => {
    try {
      await invoke("open_song");
    } catch {
      // The song page stays closed if the native command is unavailable.
    }
  };
  els.cover.addEventListener("click", open);
  els.trackTitle.addEventListener("click", open);
  els.openSong.addEventListener("click", open);
  els.openSunoEmpty?.addEventListener("click", open);
  els.copyTrack.addEventListener("click", copyCurrentTrack);
  els.copyLink?.addEventListener("click", copyCurrentLink);
  els.toggleMini.addEventListener("click", () => invoke("toggle_mini"));
  els.toggleFloat.addEventListener("click", () => invoke("toggle_float"));
  els.openShare.addEventListener("click", openShare);
  els.exportHistory.addEventListener("click", async () => {
    try {
      const path = await invoke("export_history");
      showSnackbar(path ? "Historial exportado" : "No se pudo exportar");
    } catch {
      showSnackbar("No se pudo exportar el historial");
    }
  });
  els.muteNotices.addEventListener("click", async () => {
    const snapshot = await invoke("mute_notices", { minutes: state.snapshot?.noticesMuted ? 0 : 30 });
    if (snapshot) applySnapshot(snapshot);
  });
  for (const button of document.querySelectorAll("[data-notice-tab]")) {
    button.addEventListener("click", () => setNoticeTab(button.dataset.noticeTab));
  }
  els.refreshReleases?.addEventListener("click", () => loadReleaseNotes(true));
  els.openReleasesFeed?.addEventListener("click", () => invoke("open_external", { url: "https://github.com/aariidev/DSsunoSync/releases" }));
  els.openChangelog?.addEventListener("click", () => {
    setView("notices");
    setNoticeTab("releases");
  });
  els.settingFloat.addEventListener("change", () => invoke("toggle_float"));
  els.settingCompact.addEventListener("change", () => savePatch({ compactMode: els.settingCompact.checked }));
  els.settingTint.addEventListener("change", () => savePatch({ coverTintEnabled: els.settingTint.checked }));
  els.settingStartup.addEventListener("change", () => savePatch({ startWithWindows: els.settingStartup.checked }));
  els.settingQuiet.addEventListener("change", () => savePatch({ quietHoursEnabled: els.settingQuiet.checked }));
  els.saveAppId.addEventListener("click", () => savePatch({ discordApplicationId: els.settingAppId.value.trim() }));
  els.resetAppId?.addEventListener("click", async () => {
    els.settingAppId.value = "";
    await savePatch({ discordApplicationId: "" });
    showSnackbar("Application ID de SunoSync restaurada");
  });
  els.repairConnection?.addEventListener("click", () => openRepairDialog());
  els.repairConnectionSettings?.addEventListener("click", () => openRepairDialog());
  els.repairClose?.addEventListener("click", () => setOverlay(els.repairDialog, false));
  els.repairRetry?.addEventListener("click", () => runRepairAction("repair_connection"));
  els.repairLaunchDiscord?.addEventListener("click", async () => {
    try {
      await invoke("launch_discord");
      showRepairFeedback("Abriendo Discord… Espera unos segundos y pulsa «Reintentar».");
    } catch (error) {
      showRepairFeedback(String(error || "No se pudo abrir Discord."));
    }
  });
  els.repairReloadExt?.addEventListener("click", async () => {
    try {
      const message = await invoke("reload_extension");
      showRepairFeedback(message || "Orden de recarga enviada.");
    } catch (error) {
      showRepairFeedback(String(error || "No se pudo recargar la extensión."));
    }
  });
  els.repairOpenExtensions?.addEventListener("click", () =>
    runOnboardAction("open_browser_extensions", { browser: null }, "No se pudo abrir la página de extensiones del navegador"),
  );
  els.repairCopy?.addEventListener("click", () => {
    const text = state.lastRepairReport?.reportText || "";
    if (!text) {
      showSnackbar("Primero ejecuta el diagnóstico");
      return;
    }
    copyText(text, "Diagnóstico copiado");
  });
  els.checkUpdates.addEventListener("click", async () => {
    els.updateStatus.textContent = "Buscando…";
    els.installUpdate.hidden = true;
    els.updateConsoleCard.hidden = false;
    els.updateConsole.textContent = "";
    els.updateConsoleBar.style.transform = "scaleX(0)";
    try {
      const result = await invoke("download_update");
      els.updateStatus.textContent = result?.message || "No se pudo comprobar.";
      els.installUpdate.hidden = !result?.ready;
      els.postponeUpdate.hidden = !result?.ready;
      els.updateConsoleCard.hidden = !result?.ready;
      if (result?.ready) els.postponeUpdate.dataset.version = result.version || "";
      await loadReleaseNotes(true);
    } catch (error) {
      els.updateStatus.textContent = String(error || "No se pudo consultar GitHub.");
      els.updateConsoleCard.hidden = true;
    }
  });
  els.installUpdate.addEventListener("click", async () => {
    try {
      await invoke("install_downloaded_update");
    } catch (error) {
      showSnackbar(String(error || "No se pudo iniciar la instalación."));
    }
  });
  els.postponeUpdate.addEventListener("click", async () => {
    try {
      const message = await invoke("postpone_update", { version: els.postponeUpdate.dataset.version || null });
      els.updateStatus.textContent = message || "Actualización pospuesta.";
      els.installUpdate.hidden = true;
      els.postponeUpdate.hidden = true;
      showSnackbar(message || "Actualización pospuesta");
    } catch (error) {
      showSnackbar(String(error || "No se pudo posponer la actualización."));
    }
  });
  els.openSetup.addEventListener("click", () => invoke("open_setup"));
  document.querySelector("#developer-user-mode").addEventListener("click", () => setUserPreview(true));
  document.querySelector("#developer-refresh").addEventListener("click", () => {
    state.developerStamp = "";
    if (state.snapshot) renderDeveloper(state.snapshot);
    appendDeveloperLog("Ari, estado del taller actualizado.");
    showSnackbar("Ari, estado del taller actualizado.");
  });
  els.developerDaemon.addEventListener("click", () => {
    state.developerDaemon = !state.developerDaemon;
    els.developerDaemon.textContent = state.developerDaemon ? "Pausar supervisión" : "Activar supervisión";
    els.developerDaemonStatus.textContent = state.developerDaemon
      ? "Ari, /daemon está vigilando el puente local."
      : "Ari, /daemon está en pausa. Vigila el puente y lo reinicia si deja de responder.";
    appendDeveloperLog(state.developerDaemon ? "/daemon · vigilancia activa" : "/daemon · vigilancia pausada");
  });
  document.querySelector("#developer-diagnostics").addEventListener("click", () => {
    const snapshot = state.snapshot;
    copyText(
      [
        `SunoSync ${APP_VERSION}`,
        `Letra: ${LYRICS_VERSION}`,
        `Puente: ${snapshot?.bridge || ""}`,
        `Discord: ${snapshot?.discord || ""}`,
        `Estado de letra: ${snapshot?.lyricsStatus || ""}`,
        `Extensión en vivo: ${snapshot?.extensionVersion || ""}`,
        `Extensión extraída: ${snapshot?.extractedExtensionVersion || ""}`,
        `Navegador: ${snapshot?.browserDiagnosis || ""}`,
      ].join("\n"),
      "Diagnóstico copiado",
    );
  });
  document.querySelector("#developer-discord").addEventListener("click", async () => {
    try {
      showSnackbar(await invoke("test_discord"));
    } catch (error) {
      showSnackbar(String(error || "Discord no respondió."));
    }
  });
  document.querySelector("#developer-clear-presence").addEventListener("click", async () => {
    try {
      const message = await invoke("clear_presence");
      appendDeveloperLog(`discord · ${message}`);
      showSnackbar(message);
    } catch (error) {
      showSnackbar(String(error || "No se pudo limpiar la presencia."));
    }
  });
  document.querySelector("#developer-copy-presence").addEventListener("click", () => {
    const snapshot = state.snapshot;
    if (!snapshot) return;
    const presence = fillPresenceLines(snapshot);
    copyText(`${presence.details}\n${presence.state}`, "Presencia copiada");
  });
  document.querySelector("#developer-refetch-lyrics").addEventListener("click", async () => {
    try {
      const snapshot = await invoke("refetch_lyrics");
      if (snapshot) applySnapshot(snapshot);
      appendDeveloperLog("letra · pedida otra vez");
      showSnackbar("Ari, volví a pedir la letra de esta canción.");
    } catch (error) {
      showSnackbar(String(error || "No se pudo pedir la letra otra vez."));
    }
  });
  document.querySelector("#developer-lyrics-earlier").addEventListener("click", async () => {
    const snapshot = await invoke("nudge_lyrics", { deltaMs: 250 });
    if (snapshot) applySnapshot(snapshot);
  });
  document.querySelector("#developer-lyrics-later").addEventListener("click", async () => {
    const snapshot = await invoke("nudge_lyrics", { deltaMs: -250 });
    if (snapshot) applySnapshot(snapshot);
  });
  document.querySelector("#developer-reextract").addEventListener("click", async () => {
    try {
      const version = await invoke("reextract_extension");
      appendDeveloperLog(`extensión · extraída ${version}`);
      showSnackbar(`Ari, volví a extraer la extensión ${version}. Recárgala en el navegador.`);
      state.developerStamp = "";
      if (state.snapshot) renderDeveloper(state.snapshot);
    } catch (error) {
      showSnackbar(String(error || "No se pudo extraer la extensión."));
    }
  });
  document.querySelector("#developer-browser-extensions").addEventListener("click", () =>
    runOnboardAction("open_browser_extensions", { browser: null }, "No se pudo abrir la página de extensiones del navegador"),
  );
  document.querySelector("#developer-bridge").addEventListener("click", () => invoke("restart_bridge"));
  document.querySelector("#developer-extension").addEventListener("click", () => invoke("open_extension_folder"));
  document.querySelector("#developer-manifest").addEventListener("click", async () => {
    try {
      await invoke("open_extension_manifest");
    } catch (error) {
      showSnackbar(String(error || "No se pudo abrir el manifiesto."));
    }
  });
  document.querySelector("#developer-config").addEventListener("click", () => invoke("open_local_config"));
  document.querySelector("#developer-updates").addEventListener("click", () => invoke("open_updates_cache"));
  document.querySelector("#developer-environment").addEventListener("click", () => {
    copyText(
      `SunoSync ${APP_VERSION}\nLetra ${LYRICS_VERSION}\n${navigator.userAgent.includes("Windows") ? "Windows" : "Linux"}\nPuente: ${state.snapshot?.bridge || ""}\nExtensión en vivo: ${state.snapshot?.extensionVersion || ""}\nExtensión extraída: ${state.snapshot?.extractedExtensionVersion || ""}`,
      "Entorno copiado",
    );
  });
  document.querySelector("#developer-version").addEventListener("click", () => {
    copyText(
      `SunoSync ${APP_VERSION} · letra ${LYRICS_VERSION} · extensión ${state.snapshot?.extensionVersion || ""} · extraída ${state.snapshot?.extractedExtensionVersion || ""}`,
      "Versiones copiadas",
    );
  });
  document.querySelector("#developer-repo").addEventListener("click", () => invoke("open_external", { url: "https://github.com/aariidev/DSsunoSync" }));
  document.querySelector("#developer-changelogs").addEventListener("click", () => invoke("open_external", { url: "https://github.com/aariidev/DSsunoSync/releases" }));
  for (const button of document.querySelectorAll("[data-preview]")) {
    button.addEventListener("click", () => invoke("preview_notice", { kind: button.dataset.preview }));
  }
  els.openUninstall.addEventListener("click", () => invoke("open_uninstall"));
  els.openReleases.addEventListener("click", () => invoke("open_external", { url: "https://github.com/aariidev/DSsunoSync/releases" }));
  els.loadAbout.addEventListener("click", async () => {
    els.loadAbout.disabled = true;
    if (els.aboutStatus) {
      els.aboutStatus.hidden = false;
      els.aboutStatus.textContent = "Cargando repositorios…";
    }
    try {
      const repos = await invoke("load_about_repos");
      const items = Array.isArray(repos) ? repos : [];
      els.aboutList.replaceChildren(
        ...items.map((repo) => {
          const row = document.createElement("li");
          const button = document.createElement("button");
          button.type = "button";
          button.className = "history-open about-open";
          button.innerHTML = `<span><strong>${escapeHtml(repo.name)}</strong><small>${escapeHtml(repo.versionLabel || "")}</small></span>`;
          button.addEventListener("click", () => invoke("open_external", { url: repo.url }));
          row.append(button);
          return row;
        }),
      );
      if (els.aboutStatus) {
        els.aboutStatus.textContent = items.length
          ? `${items.length} ${items.length === 1 ? "repositorio público" : "repositorios públicos"}.`
          : "No se encontraron repositorios públicos.";
      }
    } catch {
      if (els.aboutStatus) els.aboutStatus.textContent = "No se pudieron cargar los repositorios.";
      showSnackbar("No se pudieron cargar los repositorios");
    }
    els.loadAbout.disabled = false;
  });
  els.replayOnboarding.addEventListener("click", () => showOnboarding(0));
  els.openExtensionGuide?.addEventListener("click", () => showOnboarding(1));
  els.repairOpenGuide?.addEventListener("click", () => {
    setOverlay(els.repairDialog, false);
    showOnboarding(1);
  });
  els.onboardBrowsers?.addEventListener("click", (event) => {
    const tab = event.target.closest("[data-browser]");
    if (!tab) return;
    state.onboardBrowser = tab.dataset.browser;
    renderOnboardingBrowser();
  });
  els.onboardCopyPath?.addEventListener("click", () => copyExtensionPath(false));
  els.onboardOpenExtPage?.addEventListener("click", async () => {
    await copyExtensionPath(true);
    await runOnboardAction(
      "open_browser_extensions",
      { browser: state.onboardBrowser },
      "No se pudo abrir la página de extensiones del navegador",
    );
  });
  els.onboardOpenFolder?.addEventListener("click", () =>
    runOnboardAction("open_extension_folder", undefined, "No se pudo abrir la carpeta de la extensión"),
  );
  els.onboardOpenSuno?.addEventListener("click", () =>
    runOnboardAction("open_external", { url: "https://suno.com" }, "No se pudo abrir Suno"),
  );
  els.onboardLaunchDiscord?.addEventListener("click", () =>
    runOnboardAction("launch_discord", undefined, "No se pudo abrir Discord"),
  );
  els.onboardTestDiscord?.addEventListener("click", async () => {
    try {
      showSnackbar(await invoke("test_discord"));
    } catch (error) {
      showSnackbar(String(error || "Discord no respondió"));
    }
  });
  document.querySelector("#onboard-skip").addEventListener("click", finishOnboarding);
  document.querySelector("#onboard-back").addEventListener("click", () => {
    state.onboardStep = Math.max(0, state.onboardStep - 1);
    renderOnboarding();
  });
  document.querySelector("#onboard-next").addEventListener("click", () => {
    if (state.onboardStep >= ONBOARDING_TITLES.length - 1) finishOnboarding();
    else {
      state.onboardStep += 1;
      renderOnboarding();
    }
  });
  document.querySelector("#close-shortcuts").addEventListener("click", () => setOverlay(els.shortcuts, false));
  document.querySelector("#share-close").addEventListener("click", () => setOverlay(els.share, false));
  document.querySelector("#share-square").addEventListener("click", () => {
    state.shareStory = false;
    drawShare();
  });
  document.querySelector("#share-story").addEventListener("click", () => {
    state.shareStory = true;
    drawShare();
  });
  document.querySelector("#share-save").addEventListener("click", () => {
    const link = document.createElement("a");
    link.download = "sunosync-tarjeta.png";
    link.href = els.shareCanvas.toDataURL("image/png");
    link.click();
  });
  els.paletteInput.addEventListener("input", () => {
    state.paletteQuery = els.paletteInput.value.trim().toLowerCase();
    renderPalette();
  });
  els.lyricsEarlier.addEventListener("click", async () => {
    const snapshot = await invoke("nudge_lyrics", { deltaMs: 250 });
    if (snapshot) applySnapshot(snapshot);
  });
  els.lyricsLater.addEventListener("click", async () => {
    const snapshot = await invoke("nudge_lyrics", { deltaMs: -250 });
    if (snapshot) applySnapshot(snapshot);
  });
  els.lyricsCard.addEventListener("click", (event) => {
    if (event.target.closest("button")) return;
    copyCurrentLyric();
  });
  els.historySearch.addEventListener("input", () => {
    state.historyQuery = els.historySearch.value.trim().toLowerCase();
    renderHistory();
  });
  els.settingEnabled.addEventListener("change", () => savePatch({ enabled: els.settingEnabled.checked }));
  els.settingSecond.addEventListener("change", () => {
    savePatch({ discordSecondButton: els.settingSecond.checked });
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  for (const field of [
    els.tplPlayDetails,
    els.tplPlayState,
    els.tplPauseDetails,
    els.tplPauseState,
    els.tplPrivateDetails,
    els.tplPrivateState,
    els.discordActivityName,
    els.discordHoverTemplate,
    els.discordButtonLabel,
    els.discordSecondButtonLabel,
  ]) {
    field?.addEventListener("input", () => {
      if (state.snapshot) renderSettingsPresence(state.snapshot);
    });
  }
  els.settingDiscordCover?.addEventListener("change", () => {
    savePatch({ discordShowCover: els.settingDiscordCover.checked });
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  els.settingDiscordTimer?.addEventListener("change", () => {
    savePatch({ discordShowTimer: els.settingDiscordTimer.checked });
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  els.settingDiscordFirstButton?.addEventListener("change", () => {
    savePatch({ discordFirstButton: els.settingDiscordFirstButton.checked });
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  els.presencePresets?.addEventListener("click", (event) => {
    const button = event.target.closest("[data-preset]");
    if (!button) return;
    const preset = button.dataset.preset;
    if (preset === "song-artist") {
      els.tplPlayDetails.value = "{cancion}";
      els.tplPlayState.value = "{artista}";
    } else if (preset === "artist") {
      els.tplPlayDetails.value = "{artista}";
      els.tplPlayState.value = "{cancion}";
    } else if (preset === "lyric") {
      els.tplPlayDetails.value = "{cancion}";
      els.tplPlayState.value = "{linea}";
    } else if (preset === "paused") {
      els.tplPauseDetails.value = "{cancion}";
      els.tplPauseState.value = "En pausa · {artista}";
    }
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  els.settingPrivate.addEventListener("change", () => {
    savePatch({ privateMode: els.settingPrivate.checked });
    if (state.snapshot) renderSettingsPresence(state.snapshot);
  });
  els.settingNotice.addEventListener("change", () => savePatch({ notifyOnTrackChanges: els.settingNotice.checked }));
  els.settingNativeTracks?.addEventListener("change", () => savePatch({ notifyNativeTracks: els.settingNativeTracks.checked }));
  els.settingMini.addEventListener("change", () => invoke("toggle_mini"));
  for (const button of els.shapeRow.querySelectorAll("[data-shape]")) {
    button.addEventListener("click", () => savePatch({ miniPlayerShape: button.dataset.shape }));
  }
  els.saveTemplates.addEventListener("click", () =>
    savePatch({
      playingDetailsTemplate: els.tplPlayDetails.value,
      playingStateTemplate: els.tplPlayState.value,
      pausedDetailsTemplate: els.tplPauseDetails.value,
      pausedPresenceText: els.tplPauseState.value,
      privateDetailsTemplate: els.tplPrivateDetails.value,
      privateStateTemplate: els.tplPrivateState.value,
      discordActivityName: els.discordActivityName.value,
      discordHoverTemplate: els.discordHoverTemplate.value,
      discordButtonLabel: els.discordButtonLabel.value,
      discordSecondButtonLabel: els.discordSecondButtonLabel.value,
      discordShowCover: els.settingDiscordCover.checked,
      discordShowTimer: els.settingDiscordTimer.checked,
      discordFirstButton: els.settingDiscordFirstButton.checked,
    }),
  );
  els.openFullscreen.addEventListener("click", () => setFullscreen(true));
  els.closeFullscreen.addEventListener("click", () => setFullscreen(false));
  els.copyFullLyrics.addEventListener("click", () => {
    const text = (state.snapshot?.lines || []).map((line) => line.text).join("\n");
    if (!text) {
      showSnackbar("Todavía no hay letra para copiar");
      return;
    }
    copyText(text, "Letra completa copiada");
  });
  els.sourcePicker.addEventListener("change", () => savePatch({ preferredSourceId: els.sourcePicker.value }));
  const testDiscord = async () => {
    try {
      showSnackbar(await invoke("test_discord"));
    } catch (error) {
      showSnackbar(String(error || "Discord no respondió"));
    }
  };
  els.testDiscord.addEventListener("click", testDiscord);
  els.testDiscordSettings.addEventListener("click", testDiscord);
  els.clearPresence.addEventListener("click", async () => {
    try {
      showSnackbar(await invoke("clear_presence"));
    } catch (error) {
      showSnackbar(String(error || "No se pudo limpiar la presencia"));
    }
  });
  els.openDiscordPortal.addEventListener("click", () =>
    invoke("open_external", { url: "https://discord.com/developers/applications" }),
  );
  els.restartBridge.addEventListener("click", async () => {
    try {
      await invoke("restart_bridge");
      showSnackbar("Puente local reiniciado");
    } catch (error) {
      showSnackbar(String(error || "No se pudo reiniciar el puente"));
    }
  });
  els.openExtensionFolder.addEventListener("click", () => invoke("open_extension_folder"));
  els.openBrowserExtensions.addEventListener("click", () =>
    runOnboardAction("open_browser_extensions", { browser: null }, "No se pudo abrir la página de extensiones del navegador"),
  );
  els.copyDiagnostics.addEventListener("click", () => {
    const snap = state.snapshot;
    copyText(
      [
        `Versión ${APP_VERSION}`,
        `Puente: ${snap?.bridge || ""}`,
        `Discord: ${snap?.discord || ""}`,
        `Letra: ${LYRICS_VERSION}`,
        `Canción: ${snap?.hasTrack ? snap.title : "Sin canción"}`,
        `Extensión: ${snap?.extensionVersion || ""}`,
        `Navegador: ${snap?.browserDiagnosis || ""}`,
      ].join("\n"),
      "Diagnóstico copiado",
    );
  });
  els.copyErrors.addEventListener("click", () => copyText(els.errorLog.textContent, "Errores copiados"));
  els.settingUpdateNotice.addEventListener("change", () => savePatch({ notifyOnUpdates: els.settingUpdateNotice.checked }));
  els.settingErrorNotice.addEventListener("change", () => savePatch({ notifyOnErrors: els.settingErrorNotice.checked }));
  els.settingSunoNotice.addEventListener("change", () => savePatch({ notifyOnSunoUploads: els.settingSunoNotice.checked }));
  for (const button of els.toastDurationRow.querySelectorAll("[data-duration]")) {
    button.addEventListener("click", () => savePatch({ toastDuration: button.dataset.duration }));
  }
  els.saveQuietHours.addEventListener("click", () =>
    savePatch({
      quietHoursStart: Number.parseInt(els.quietStart.value, 10) || 0,
      quietHoursEnd: Number.parseInt(els.quietEnd.value, 10) || 0,
    }),
  );
  els.checkSunoFeed.addEventListener("click", async () => {
    els.sunoFeedStatus.textContent = "Comprobando @aarideev…";
    try {
      renderSunoFeed(await invoke("check_suno_feed"));
    } catch (error) {
      els.sunoFeedStatus.textContent = String(error || "No se pudo comprobar el perfil.");
    }
  });
  els.markSunoFeed.addEventListener("click", async () => renderSunoFeed(await invoke("mark_suno_feed_read")));
  els.openAarideevProfile.addEventListener("click", () => invoke("open_external", { url: "https://suno.com/@aarideev" }));
  els.newProject.addEventListener("click", () => openProjectEditor(null));
  els.projectsSearch.addEventListener("input", () => {
    state.projectQuery = els.projectsSearch.value.trim().toLowerCase();
    renderProjects(state.snapshot || { projects: [] });
  });
  for (const button of els.projectFilters.querySelectorAll("[data-filter]")) {
    button.addEventListener("click", () => {
      state.projectFilter = button.dataset.filter;
      for (const item of els.projectFilters.querySelectorAll("[data-filter]")) {
        item.classList.toggle("is-selected", item === button);
      }
      renderProjects(state.snapshot || { projects: [] });
    });
  }
  els.projectCancel.addEventListener("click", () => setOverlay(els.projectEditor, false));
  els.projectSave.addEventListener("click", async () => {
    try {
      const snapshot = await invoke("save_project", {
        draft: {
          id: state.editingProjectId || null,
          name: els.projectName.value,
          description: els.projectDescription.value,
          notes: els.projectNotes.value,
          link: els.projectLink.value,
          status: els.projectStatus.value,
        },
      });
      if (snapshot) applySnapshot(snapshot);
      setOverlay(els.projectEditor, false);
    } catch (error) {
      showSnackbar(String(error || "No se pudo guardar el proyecto"));
    }
  });
  for (const button of els.toolTabs.querySelectorAll("[data-tool]")) {
    button.addEventListener("click", () => setToolTab(button.dataset.tool));
  }
  els.toolInput.addEventListener("input", () => {
    els.toolStats.textContent = describeText(els.toolInput.value);
  });
  els.toolConvert.addEventListener("click", async () => {
    try {
      els.toolOutput.value = await convertText(els.toolOperation.value, els.toolInput.value);
      els.toolStatus.textContent = "Listo. Este resultado no sale de la aplicación.";
    } catch (error) {
      els.toolOutput.value = "";
      els.toolStatus.textContent = error instanceof SyntaxError ? "Ese texto no es JSON válido." : String(error.message || error);
    }
  });
  els.toolCopy.addEventListener("click", () => copyText(els.toolOutput.value, "Resultado copiado"));
  els.qrGenerate.addEventListener("click", generateQr);
  els.qrSave.addEventListener("click", () => {
    const link = document.createElement("a");
    link.download = "sunosync-qr.png";
    link.href = els.qrCanvas.toDataURL("image/png");
    link.click();
  });
  els.qrCopy.addEventListener("click", async () => {
    try {
      const blob = await new Promise((resolve) => els.qrCanvas.toBlob(resolve, "image/png"));
      await navigator.clipboard.write([new ClipboardItem({ "image/png": blob })]);
      showSnackbar("QR copiado");
    } catch {
      showSnackbar("No se pudo copiar el QR");
    }
  });
  els.codeTemplate.addEventListener("change", () => {
    els.customTemplateWrap.hidden = els.codeTemplate.value !== "Personalizada";
  });
  els.codeGenerate.addEventListener("click", () => {
    const language = els.codeLanguage.value.trim();
    if (!language) {
      els.codeStatus.textContent = "Escribe el lenguaje para generar la plantilla.";
      return;
    }
    const name = makeCodeIdentifier(els.codeName.value);
    const functionName = name[0].toLowerCase() + name.slice(1);
    const generated = createCodeTemplate(language, els.codeTemplate.value, name, functionName, els.customTemplate.value);
    if (!generated) {
      els.codeOutput.value = "";
      els.codeStatus.textContent = "Para este lenguaje, elige «Personalizada» y escribe tu estructura con {name}, {language} y {function}.";
      return;
    }
    els.codeOutput.value = generated;
    els.codeStatus.textContent = "Plantilla lista para editar o copiar; no se ejecuta ni se envía.";
  });
  els.codeCopy.addEventListener("click", () => copyText(els.codeOutput.value, "Código copiado"));
  invoke("load_suno_feed")?.then?.(renderSunoFeed);

  window.addEventListener("keydown", (event) => {
    if (event.key === "Escape") {
      if (state.fullscreen) setFullscreen(false);
      setOverlay(els.palette, false);
      setOverlay(els.shortcuts, false);
      setOverlay(els.share, false);
      setOverlay(els.projectEditor, false);
      if (els.repairDialog) setOverlay(els.repairDialog, false);
      return;
    }
    if (event.ctrlKey && !event.shiftKey && event.key.toLowerCase() === "f") {
      event.preventDefault();
      if (!privateMenuAllowed()) return;
      setView("projects", true);
      els.projectsSearch.focus();
      return;
    }
    if (event.ctrlKey && !event.shiftKey && event.key.toLowerCase() === "k") {
      event.preventDefault();
      state.paletteQuery = "";
      els.paletteInput.value = "";
      renderPalette();
      setOverlay(els.palette, true, true);
      els.paletteInput.focus();
      return;
    }
    if (event.ctrlKey && event.key === "/") {
      event.preventDefault();
      setOverlay(els.shortcuts, true, true);
      return;
    }
    if (!event.ctrlKey || !event.shiftKey) return;
    const key = event.key.toLowerCase();
    if (key === "t") {
      event.preventDefault();
      setView("themes", true);
    } else if (key === "m") {
      event.preventDefault();
      invoke("toggle_mini");
    } else if (key === "c") {
      event.preventDefault();
      copyCurrentTrack();
    } else if (key === "o") {
      event.preventDefault();
      invoke("open_song");
    } else if (key === "l") {
      event.preventDefault();
      copyCurrentLyric();
    } else if (key === "h") {
      event.preventDefault();
      savePatch({ privateMode: !state.snapshot?.privateMode });
    } else if (key === "f") {
      event.preventDefault();
      setFullscreen(!state.fullscreen);
    } else if (key === "g") {
      event.preventDefault();
      invoke("toggle_float");
    } else if (key === "u") {
      event.preventDefault();
      if (!developerSession()) return;
      setUserPreview(privateMenuAllowed());
    }
  });
}

async function connectLive() {
  const api = window.__TAURI__;
  if (!api?.core?.invoke) return;
  try {
    applySnapshot(await api.core.invoke("get_snapshot"));
  } catch {
    els.statusLabel.textContent = "Puente en espera";
    els.statusDot.classList.add("is-waiting");
  }
  if (api.event?.listen) {
    await api.event.listen("playback", (event) => applySnapshot(event.payload));
    await api.event.listen("copy-track", () => copyCurrentTrack());
    await api.event.listen("toggle-fullscreen", () => setFullscreen(!state.fullscreen));
    await api.event.listen("notice", (event) => {
      const notice = event.payload || {};
      showToast(notice.title || "Aviso", notice.body || "", notice.kind || "info", notice);
    });
    await api.event.listen("suno-feed", (event) => renderSunoFeed(event.payload));
    await api.event.listen("update-status", (event) => {
      const result = event.payload || {};
      if (result.message) els.updateStatus.textContent = result.message;
      els.installUpdate.hidden = !result.ready;
      els.postponeUpdate.hidden = !result.ready;
      if (result.ready) els.postponeUpdate.dataset.version = result.version || "";
    });
    await api.event.listen("update-progress", (event) => {
      const payload = event.payload || {};
      const percent = Math.max(0, Math.min(100, payload.percent || 0));
      els.updateConsoleCard.hidden = false;
      els.updateConsolePercent.textContent = `${percent}%`;
      els.updateConsoleStatus.textContent = payload.status || "";
      els.updateConsoleBar.style.transform = `scaleX(${percent / 100})`;
      if (payload.line) {
        els.updateConsole.textContent += `${els.updateConsole.textContent ? "\n" : ""}${payload.line}`;
        els.updateConsole.scrollTop = els.updateConsole.scrollHeight;
      }
    });
  }
}

function setStartupProgress(percent, status) {
  els.startupPercent.textContent = `${percent}%`;
  els.startupLine.textContent = status;
  els.startupBar.style.transform = `scaleX(${percent / 100})`;
}

function appendStartupLog(line) {
  const stamp = new Date().toLocaleTimeString("es-ES", { hour12: false });
  els.startupConsole.textContent += `${els.startupConsole.textContent ? "\n" : ""}[${stamp}] ${line}`;
  els.startupConsole.scrollTop = els.startupConsole.scrollHeight;
}

async function playStartup() {
  els.startup.hidden = false;
  els.startupConsole.textContent = "";
  els.app?.classList.add("is-booting");
  setStartupProgress(4, "Iniciando el enlace de arranque…");
  appendStartupLog("Enlace de arranque iniciado.");
  await new Promise((resolve) => window.setTimeout(resolve, 160));
  setStartupProgress(18, "Cargando preferencias y tema…");
  appendStartupLog(`Tema activo: ${state.snapshot?.theme || "rose"}.`);
  appendStartupLog("Ajustes leídos desde el perfil local.");
  await new Promise((resolve) => window.setTimeout(resolve, 140));
  setStartupProgress(38, "Abriendo el puente local…");
  appendStartupLog(state.snapshot?.bridge || "Puente local en 127.0.0.1.");
  await new Promise((resolve) => window.setTimeout(resolve, 140));
  setStartupProgress(62, "Preparando la extensión del navegador…");
  appendStartupLog(`Extensión integrada: ${state.snapshot?.extensionVersion || "pendiente"}.`);
  await new Promise((resolve) => window.setTimeout(resolve, 140));
  setStartupProgress(82, "Conectando Discord Rich Presence…");
  appendStartupLog(state.snapshot?.discord || "Discord en espera.");
  await new Promise((resolve) => window.setTimeout(resolve, 140));
  setStartupProgress(100, "SunoSync listo.");
  appendStartupLog("Arranque completado.");
  await new Promise((resolve) => window.setTimeout(resolve, 220));
  els.startup.hidden = true;
  els.app?.classList.remove("is-booting");
}

paintIcons();
renderThemes();
applyTheme("rose");
window.setInterval(() => {
  if (!state.developerDaemon || !state.snapshot?.developerAuthorized) return;
  const ready = String(state.snapshot.bridge || "").includes("activo");
  if (ready) {
    appendDeveloperLog("/daemon · puente activo");
    if (els.developerDaemonStatus) {
      els.developerDaemonStatus.textContent = "Ari, /daemon está vigilando el puente local.";
    }
    return;
  }
  appendDeveloperLog("/daemon · el puente no responde, reiniciando");
  if (els.developerDaemonStatus) {
    els.developerDaemonStatus.textContent = "Ari, /daemon no vio el puente y lo está reiniciando.";
  }
  invoke("restart_bridge");
}, 15000);
bindUi();
connectLive().then(() => playStartup());
requestAnimationFrame(function tick() {
  renderClock();
  requestAnimationFrame(tick);
});

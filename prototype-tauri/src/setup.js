const state = {
  mode: "setup",
  busy: false,
  done: false,
  confirmUninstall: false,
};

const els = {
  title: document.querySelector("#title"),
  subtitle: document.querySelector("#subtitle"),
  headline: document.querySelector("#headline"),
  lead: document.querySelector("#lead"),
  desktopWrap: document.querySelector("#desktop-wrap"),
  desktop: document.querySelector("#desktop-shortcut"),
  logsWrap: document.querySelector("#logs-wrap"),
  removeLogs: document.querySelector("#remove-logs"),
  note: document.querySelector("#mode-note"),
  path: document.querySelector("#install-path"),
  status: document.querySelector("#status"),
  percent: document.querySelector("#percent"),
  bar: document.querySelector("#bar"),
  console: document.querySelector("#console"),
  close: document.querySelector("#close"),
  cancel: document.querySelector("#cancel"),
  primary: document.querySelector("#primary"),
  footer: document.querySelector("#footer-note"),
};

function invoke(command, args) {
  return window.__TAURI__?.core?.invoke(command, args);
}

function append(line) {
  els.console.textContent += `${els.console.textContent ? "\n" : ""}${line}`;
  els.console.scrollTop = els.console.scrollHeight;
}

function setProgress(percent, status) {
  const value = Math.max(0, Math.min(100, percent || 0));
  els.percent.textContent = `${value}%`;
  els.status.textContent = status || "";
  els.bar.style.transform = `scaleX(${value / 100})`;
}

function setBusy(busy) {
  state.busy = busy;
  els.primary.disabled = busy;
  els.cancel.disabled = busy;
  els.close.disabled = busy;
  els.desktop.disabled = busy;
  els.removeLogs.disabled = busy;
}

function applyMode(mode, info) {
  state.mode = mode || "setup";
  state.done = false;
  state.confirmUninstall = false;
  document.body.classList.toggle("is-uninstall", state.mode === "uninstall");
  document.body.classList.remove("is-error");
  els.path.textContent = info?.installDir || els.path.textContent;
  els.desktopWrap.hidden = state.mode === "uninstall";
  els.logsWrap.hidden = state.mode !== "uninstall";
  els.cancel.hidden = false;
  els.cancel.disabled = false;
  els.primary.disabled = false;
  setProgress(0, "Listo para empezar.");

  const versionLabel = `SunoSync ${info?.version || "1.6.1.1"}`;
  if (state.mode === "uninstall") {
    document.title = "SunoSync · Desinstalación";
    els.title.textContent = "Desinstalar SunoSync";
    els.subtitle.textContent = versionLabel;
    els.headline.textContent = "Quitar SunoSync de este usuario.";
    els.lead.textContent = "La consola muestra cada acceso, cada ruta y cada registro mientras se retira la aplicación.";
    els.note.textContent = "Si no marcas la casilla, se conservan los ajustes y el registro de instalación.";
    els.primary.textContent = "Desinstalar";
    els.footer.textContent = "No cierres esta ventana hasta que termine.";
    els.status.textContent = info?.installed
      ? "Listo para desinstalar."
      : "No hay una instalación de SunoSync en este usuario.";
  } else if (state.mode === "update") {
    document.title = "SunoSync · Actualizando";
    els.title.textContent = "Actualizando SunoSync";
    els.subtitle.textContent = versionLabel;
    els.headline.textContent = "Instalando la actualización.";
    els.lead.textContent = "La consola muestra cada archivo y cada ruta mientras se copia la nueva versión.";
    els.note.textContent = "Los ajustes de SunoSync se conservan.";
    els.primary.textContent = "Instalar ahora";
  } else {
    document.title = "SunoSync · Instalación";
    els.title.textContent = "Instalar SunoSync";
    els.subtitle.textContent = versionLabel;
    els.headline.textContent = info?.installed
      ? "SunoSync ya está en este equipo."
      : "Tu música, con una instalación más clara.";
    els.lead.textContent = info?.installed
      ? "Puedes reinstalar SunoSync. Tus preferencias se conservan."
      : "Se copia SunoSync a este usuario, se crean los accesos y se conserva la configuración.";
    els.note.textContent = "Los ajustes de SunoSync se conservan.";
    els.primary.textContent = "Instalar";
  }
}

async function runPrimary() {
  if (state.done) {
    if (state.mode !== "uninstall") await invoke("launch_installed");
    await invoke("close_setup");
    return;
  }
  if (state.mode === "uninstall" && !state.confirmUninstall) {
    state.confirmUninstall = true;
    els.primary.textContent = "Confirmar desinstalación";
    els.status.textContent = "Pulsa otra vez para quitar SunoSync.";
    append("[aviso] Confirma la desinstalación para continuar.");
    return;
  }
  setBusy(true);
  document.body.classList.remove("is-error");
  try {
    if (state.mode === "uninstall") {
      await invoke("start_uninstall", { removeSetupLogs: els.removeLogs.checked });
      state.done = true;
      els.headline.textContent = "SunoSync se ha quitado.";
      els.lead.textContent = "La aplicación y sus accesos ya no están. Los ajustes siguen en su sitio.";
      els.primary.textContent = "Cerrar";
      els.logsWrap.hidden = true;
    } else {
      await invoke("start_install", { desktopShortcut: els.desktop.checked });
      state.done = true;
      els.headline.textContent = "SunoSync está listo.";
      els.lead.textContent = "Ya puedes abrir SunoSync. El desinstalador queda en el menú Inicio.";
      els.primary.textContent = "Abrir SunoSync";
      if (state.mode === "update") {
        await invoke("launch_installed");
        await invoke("close_setup");
        return;
      }
    }
  } catch (error) {
    document.body.classList.add("is-error");
    setProgress(0, String(error || "No se pudo completar la operación."));
    append(String(error || "No se pudo completar la operación."));
    if (state.mode === "uninstall") {
      state.confirmUninstall = false;
      els.primary.textContent = "Desinstalar";
    }
  }
  setBusy(false);
  if (state.done) els.cancel.disabled = true;
}

async function boot() {
  const info = await invoke("setup_info");
  applyMode(info?.mode || "setup", info);
  append(`[inicio] Modo ${state.mode}.`);
  append(`[origen] ${info?.sourceExe || ""}`);
  append(`[destino] ${info?.installDir || ""}`);
  if (state.mode === "update") {
    window.setTimeout(() => els.primary.click(), 350);
  }
}

els.primary.addEventListener("click", runPrimary);
els.cancel.addEventListener("click", () => invoke("close_setup"));
els.close.addEventListener("click", () => invoke("close_setup"));

const api = window.__TAURI__;
if (api?.event?.listen) {
  api.event.listen("setup-progress", (event) => {
    const payload = event.payload || {};
    setProgress(payload.percent, payload.status);
    if (payload.line) append(payload.line);
  });
  api.event.listen("setup-mode", async (event) => {
    const info = await invoke("setup_info");
    applyMode(event.payload || info?.mode || "setup", info);
    append(`[inicio] Modo ${state.mode}.`);
  });
}

boot().catch((error) => {
  document.body.classList.add("is-error");
  setProgress(0, String(error || "No se pudo abrir el instalador."));
});

use serde::Serialize;
use std::{
    env, fs,
    path::{Path, PathBuf},
    process::Command,
    thread,
    time::Duration,
};

const APP_EXE: &str = "SunoSync.exe";
const UNINSTALL_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Uninstall\SunoSync";
const APP_VERSION: &str = "1.5.0";
const SETUP_LOG: &str = "setup.log";
const LEGACY_SETUP_LOG: &str = "rust-setup.log";

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SetupInfo {
    pub mode: String,
    pub version: String,
    pub install_dir: String,
    pub installed: bool,
    pub source_exe: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct SetupProgress {
    pub percent: u8,
    pub status: String,
    pub line: String,
}

pub fn finish_pending_uninstall() -> bool {
    if !env::args().any(|arg| arg == "--finish-uninstall") {
        return false;
    }
    if let Some(pid) = wait_pid() {
        for _ in 0..40 {
            if !process_alive(pid) {
                break;
            }
            thread::sleep(Duration::from_millis(250));
        }
    }
    thread::sleep(Duration::from_millis(400));
    let dir = install_dir();
    for _ in 0..12 {
        let _ = fs::remove_dir_all(&dir);
        if !dir.exists() {
            break;
        }
        thread::sleep(Duration::from_secs(1));
    }
    if wants_setup_logs_removed() {
        delete_setup_logs();
    }
    if let Ok(current) = env::current_exe() {
        let mut command = Command::new("cmd");
        command.args([
            "/C",
            &format!(
                "ping 127.0.0.1 -n 3 >nul & del /F /Q \"{}\"",
                current.display()
            ),
        ]);
        #[cfg(windows)]
        {
            use std::os::windows::process::CommandExt;
            const CREATE_BREAKAWAY_FROM_JOB: u32 = 0x01000000;
            const DETACHED_PROCESS: u32 = 0x00000008;
            const CREATE_NEW_PROCESS_GROUP: u32 = 0x00000200;
            const CREATE_NO_WINDOW: u32 = 0x08000000;
            command.creation_flags(
                CREATE_BREAKAWAY_FROM_JOB
                    | DETACHED_PROCESS
                    | CREATE_NEW_PROCESS_GROUP
                    | CREATE_NO_WINDOW,
            );
        }
        let _ = command.spawn();
    }
    true
}

pub fn launch_mode() -> &'static str {
    let args = env::args().collect::<Vec<_>>();
    if let Some(mode) = mode_from_args(&args) {
        return mode;
    }
    if is_setup_binary() { "setup" } else { "app" }
}

pub fn mode_from_args(args: &[String]) -> Option<&'static str> {
    if args
        .iter()
        .any(|arg| is_flag(arg, "--uninstall") || is_flag(arg, "/uninstall"))
    {
        Some("uninstall")
    } else if args.iter().any(|arg| {
        is_flag(arg, "--after-update")
            || is_flag(arg, "--afterupdate")
            || arg.eq_ignore_ascii_case("/AFTERUPDATE=1")
            || is_flag(arg, "/silent")
            || is_flag(arg, "/verysilent")
            || is_flag(arg, "--silent")
    }) {
        Some("update")
    } else if args.iter().any(|arg| is_flag(arg, "--setup")) {
        Some("setup")
    } else {
        None
    }
}

fn is_flag(arg: &str, flag: &str) -> bool {
    arg.trim_matches('"').eq_ignore_ascii_case(flag)
}

fn is_setup_binary() -> bool {
    env::current_exe()
        .ok()
        .and_then(|path| {
            path.file_name()
                .map(|name| name.to_string_lossy().into_owned())
        })
        .is_some_and(|name| name.to_ascii_lowercase().contains("setup"))
}

pub fn starts_in_background() -> bool {
    env::args().any(|arg| arg.eq_ignore_ascii_case("--background"))
}

pub fn window_title(mode: &str) -> &'static str {
    match mode {
        "uninstall" => "SunoSync · Desinstalación",
        "update" => "SunoSync · Actualizando",
        _ => "SunoSync · Instalación",
    }
}

pub fn install_dir() -> PathBuf {
    let local = env::var_os("LOCALAPPDATA").unwrap_or_default();
    PathBuf::from(local).join("Programs").join("SunoSync")
}

pub fn installed_exe() -> PathBuf {
    install_dir().join(APP_EXE)
}

pub fn setup_info() -> SetupInfo {
    let mode = launch_mode().to_string();
    SetupInfo {
        mode,
        version: APP_VERSION.into(),
        install_dir: install_dir().display().to_string(),
        installed: installed_exe().is_file(),
        source_exe: env::current_exe()
            .map(|path| path.display().to_string())
            .unwrap_or_default(),
    }
}

pub fn install(
    desktop_shortcut: bool,
    mut report: impl FnMut(SetupProgress),
) -> Result<(), String> {
    let _ = fs::remove_file(finish_uninstall_exe());
    let source = env::current_exe().map_err(|error| error.to_string())?;
    let destination = installed_exe();
    step(
        &mut report,
        4,
        "Preparando la instalación…",
        "Instalador en ejecución:",
    );
    log_path(&mut report, 6, &source);
    step(
        &mut report,
        10,
        "Cerrando SunoSync si sigue abierto…",
        "Cerrando la copia en ejecución antes de copiar los archivos.",
    );
    close_running_copies()?;
    step(
        &mut report,
        16,
        "Retirando la copia anterior de SunoSync…",
        "Cerrando la instalación anterior y conservando los ajustes.",
    );
    migrate_previous_installs();
    step(
        &mut report,
        22,
        "Creando la carpeta de instalación…",
        "Carpeta de destino:",
    );
    fs::create_dir_all(install_dir()).map_err(|error| error.to_string())?;
    log_path(&mut report, 28, &install_dir());
    step(
        &mut report,
        40,
        "Copiando la aplicación…",
        "Copiando el ejecutable a la carpeta de instalación.",
    );
    if source != destination {
        copy_with_retry(&source, &destination)?;
    }
    log_path(&mut report, 58, &destination);
    step(
        &mut report,
        68,
        "Creando accesos directos…",
        "Actualizando el menú Inicio.",
    );
    create_shortcut(&start_menu_shortcut(), &destination, false)?;
    log_path(&mut report, 74, &start_menu_shortcut());
    create_shortcut(&uninstall_shortcut(), &destination, true)?;
    log_path(&mut report, 78, &uninstall_shortcut());
    remove_legacy_shortcuts();
    if desktop_shortcut {
        create_shortcut(&desktop_shortcut_path(), &destination, false)?;
        log_path(&mut report, 82, &desktop_shortcut_path());
    }
    step(
        &mut report,
        88,
        "Registrando el desinstalador…",
        "Escribiendo la entrada de desinstalación de Windows.",
    );
    write_uninstall_entry(&destination)?;
    if settings_start_with_windows() {
        let _ = crate::startup::apply_start_with_windows_at(true, &destination);
    } else {
        let _ = crate::startup::clear_legacy_startup();
    }
    step(
        &mut report,
        100,
        "SunoSync está listo.",
        "Instalación completada.",
    );
    Ok(())
}

pub fn uninstall(
    remove_setup_logs: bool,
    mut report: impl FnMut(SetupProgress),
) -> Result<(), String> {
    step(
        &mut report,
        6,
        "Preparando la desinstalación…",
        "Desinstalador en ejecución:",
    );
    if let Ok(source) = env::current_exe() {
        log_path(&mut report, 8, &source);
    }
    step(
        &mut report,
        14,
        "Cerrando SunoSync…",
        "Cerrando la aplicación antes de quitarla.",
    );
    close_running_copies()?;
    step(
        &mut report,
        28,
        "Quitando accesos directos…",
        "Eliminando accesos del menú Inicio y del escritorio.",
    );
    remove_logged(&mut report, 32, &start_menu_shortcut());
    remove_logged(&mut report, 36, &uninstall_shortcut());
    remove_logged(&mut report, 40, &desktop_shortcut_path());
    remove_legacy_shortcuts();
    step(
        &mut report,
        50,
        "Quitando el inicio con Windows…",
        "Borrando el arranque automático de SunoSync.",
    );
    let _ = crate::startup::apply_start_with_windows(false);
    let _ = crate::startup::clear_legacy_startup();
    step(
        &mut report,
        62,
        "Quitando el registro de Windows…",
        "Borrando la entrada de desinstalación.",
    );
    remove_uninstall_entry();
    log_line(&mut report, 66, UNINSTALL_KEY);
    if remove_setup_logs {
        step(
            &mut report,
            72,
            "Quitando el registro de instalación…",
            "El registro de instalación se borrará al terminar.",
        );
    } else {
        step(
            &mut report,
            72,
            "Conservando los ajustes compartidos…",
            "Los ajustes de SunoSync se conservan.",
        );
        log_path(&mut report, 74, &crate::settings::settings_path());
    }
    step(
        &mut report,
        82,
        "Borrando la carpeta instalada…",
        "Se conservan los ajustes de SunoSync.",
    );
    let dir = install_dir();
    log_path(&mut report, 86, &dir);
    if dir.exists() {
        let current = env::current_exe().unwrap_or_default();
        if current.starts_with(&dir) {
            schedule_delete(&dir, remove_setup_logs)?;
            step(
                &mut report,
                100,
                "Desinstalación preparada.",
                "La carpeta se borrará al cerrar esta ventana.",
            );
            return Ok(());
        }
        fs::remove_dir_all(&dir).map_err(|error| error.to_string())?;
    }
    step(
        &mut report,
        100,
        "SunoSync se ha quitado.",
        "Desinstalación completada. Los ajustes se conservan.",
    );
    if remove_setup_logs {
        delete_setup_logs();
    }
    Ok(())
}

pub fn launch_installed() -> Result<(), String> {
    let exe = installed_exe();
    if !exe.is_file() {
        return Err("SunoSync todavía no está instalado.".into());
    }
    Command::new(exe)
        .spawn()
        .map_err(|error| error.to_string())?;
    Ok(())
}

pub fn launch_setup() -> Result<(), String> {
    let exe = env::current_exe().map_err(|error| error.to_string())?;
    Command::new(exe)
        .arg("--setup")
        .spawn()
        .map_err(|error| error.to_string())?;
    Ok(())
}

pub fn launch_uninstall() -> Result<(), String> {
    let exe = if installed_exe().is_file() {
        installed_exe()
    } else {
        env::current_exe().map_err(|error| error.to_string())?
    };
    Command::new(exe)
        .arg("--uninstall")
        .spawn()
        .map_err(|error| error.to_string())?;
    Ok(())
}

pub fn launch_update_installer(path: &Path) -> Result<(), String> {
    if !path.is_file() {
        return Err("No está el instalador descargado.".into());
    }
    Command::new(path)
        .arg("--after-update")
        .spawn()
        .map_err(|error| error.to_string())?;
    Ok(())
}

fn step(report: &mut impl FnMut(SetupProgress), percent: u8, status: &str, line: &str) {
    report(SetupProgress {
        percent,
        status: status.into(),
        line: stamp(line),
    });
    thread::sleep(Duration::from_millis(80));
}

fn log_path(report: &mut impl FnMut(SetupProgress), percent: u8, path: &Path) {
    log_line(report, percent, &path.display().to_string());
}

fn log_line(report: &mut impl FnMut(SetupProgress), percent: u8, line: &str) {
    report(SetupProgress {
        percent,
        status: line.into(),
        line: stamp(line),
    });
}

fn remove_logged(report: &mut impl FnMut(SetupProgress), percent: u8, path: &Path) {
    if path.exists() {
        let _ = fs::remove_file(path);
        log_line(report, percent, &format!("Eliminado: {}", path.display()));
    } else {
        log_line(report, percent, &format!("No estaba: {}", path.display()));
    }
}

fn stamp(line: &str) -> String {
    let (_, _, _, hour, minute) = crate::timeutil::local_parts();
    let (_, _, second) = crate::timeutil::local_hms();
    let stamped = format!("[{hour:02}:{minute:02}:{second:02}] {line}");
    append_log(&stamped);
    stamped
}

fn append_log(line: &str) {
    let path = crate::settings::local_data_dir().join(SETUP_LOG);
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    let _ = fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(path)
        .and_then(|mut file| {
            use std::io::Write;
            writeln!(file, "{line}")
        });
}

fn copy_with_retry(source: &Path, destination: &Path) -> Result<(), String> {
    let mut last = String::new();
    for _ in 0..8 {
        match fs::copy(source, destination) {
            Ok(_) => return Ok(()),
            Err(error) => {
                last = error.to_string();
                thread::sleep(Duration::from_millis(250));
            }
        }
    }
    Err(format!("No se pudo copiar la aplicación: {last}"))
}

fn close_running_copies() -> Result<(), String> {
    let self_pid = std::process::id();
    for image in [
        "SunoSync.exe",
        "SunoSyncRustPreview.exe",
        "ArideevSunoPresence.exe",
    ] {
        let output = Command::new("tasklist")
            .args(["/FI", &format!("IMAGENAME eq {image}"), "/FO", "CSV", "/NH"])
            .output()
            .map_err(|error| error.to_string())?;
        let text = String::from_utf8_lossy(&output.stdout);
        for line in text.lines() {
            let cols: Vec<&str> = line.split(',').map(|part| part.trim_matches('"')).collect();
            if cols.len() < 2 {
                continue;
            }
            if let Ok(pid) = cols[1].parse::<u32>() {
                if pid != self_pid {
                    let _ = Command::new("taskkill")
                        .args(["/PID", &pid.to_string(), "/F"])
                        .output();
                }
            }
        }
    }
    thread::sleep(Duration::from_millis(400));
    Ok(())
}

fn migrate_previous_installs() {
    remove_legacy_shortcuts();
    remove_legacy_preview_install();
    uninstall_msix_package();
    let _ = crate::startup::clear_legacy_startup();
}

fn remove_legacy_preview_install() {
    let local = env::var_os("LOCALAPPDATA").unwrap_or_default();
    let dir = PathBuf::from(local).join("Programs").join("SunoSyncRust");
    if let Ok(current) = env::current_exe() {
        if current.starts_with(&dir) {
            return;
        }
    }
    let _ = fs::remove_dir_all(dir);
}

fn uninstall_msix_package() {
    let _ = Command::new("powershell")
        .args([
            "-NoProfile",
            "-Command",
            "Get-AppxPackage -Name 'Arideev.SunoSync' | Remove-AppxPackage -ErrorAction SilentlyContinue",
        ])
        .status();
}

fn remove_legacy_shortcuts() {
    let appdata = env::var_os("APPDATA").unwrap_or_default();
    let programs = PathBuf::from(&appdata)
        .join("Microsoft")
        .join("Windows")
        .join("Start Menu")
        .join("Programs");
    let _ = fs::remove_file(programs.join("SunoSync Rust.lnk"));
    let _ = fs::remove_file(programs.join("Desinstalar SunoSync Rust.lnk"));
    let _ = fs::remove_file(programs.join("Desinstalar SunoSync by aarideev.lnk"));
    let _ = fs::remove_dir_all(programs.join("SunoSync by aarideev"));
    if let Some(profile) = env::var_os("USERPROFILE") {
        let desktop = PathBuf::from(profile).join("Desktop");
        let _ = fs::remove_file(desktop.join("SunoSync Rust.lnk"));
        let _ = fs::remove_file(desktop.join("SunoSync by aarideev.lnk"));
    }
    let _ = Command::new("powershell")
        .args([
            "-NoProfile",
            "-Command",
            "Remove-Item -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\SunoSyncRustPreview' -Recurse -Force -ErrorAction SilentlyContinue; Remove-Item -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\ArideevSunoSync' -Recurse -Force -ErrorAction SilentlyContinue",
        ])
        .status();
}

fn settings_start_with_windows() -> bool {
    let Ok(text) = fs::read_to_string(crate::settings::settings_path()) else {
        return false;
    };
    serde_json::from_str::<serde_json::Value>(&text)
        .ok()
        .and_then(|value| {
            value
                .get("StartWithWindows")
                .and_then(serde_json::Value::as_bool)
        })
        .unwrap_or(false)
}

fn wants_setup_logs_removed() -> bool {
    env::args().any(|arg| arg == "--remove-setup-logs" || arg == "--remove-preview-logs")
}

fn delete_setup_logs() {
    let directory = crate::settings::local_data_dir();
    let _ = fs::remove_file(directory.join(SETUP_LOG));
    let _ = fs::remove_file(directory.join(LEGACY_SETUP_LOG));
}

fn start_menu_shortcut() -> PathBuf {
    let appdata = env::var_os("APPDATA").unwrap_or_default();
    PathBuf::from(appdata)
        .join("Microsoft")
        .join("Windows")
        .join("Start Menu")
        .join("Programs")
        .join("SunoSync.lnk")
}

fn uninstall_shortcut() -> PathBuf {
    let appdata = env::var_os("APPDATA").unwrap_or_default();
    PathBuf::from(appdata)
        .join("Microsoft")
        .join("Windows")
        .join("Start Menu")
        .join("Programs")
        .join("Desinstalar SunoSync.lnk")
}

fn desktop_shortcut_path() -> PathBuf {
    let profile = env::var_os("USERPROFILE").unwrap_or_default();
    PathBuf::from(profile).join("Desktop").join("SunoSync.lnk")
}

fn create_shortcut(link: &Path, target: &Path, uninstall: bool) -> Result<(), String> {
    if let Some(directory) = link.parent() {
        fs::create_dir_all(directory).map_err(|error| error.to_string())?;
    }
    let args = if uninstall { "--uninstall" } else { "" };
    let script = format!(
        "$s = (New-Object -ComObject WScript.Shell).CreateShortcut('{}'); $s.TargetPath = '{}'; $s.Arguments = '{}'; $s.WorkingDirectory = '{}'; $s.Save()",
        link.display().to_string().replace('\'', "''"),
        target.display().to_string().replace('\'', "''"),
        args,
        target
            .parent()
            .unwrap_or(target)
            .display()
            .to_string()
            .replace('\'', "''"),
    );
    let status = Command::new("powershell")
        .args(["-NoProfile", "-Command", &script])
        .status()
        .map_err(|error| error.to_string())?;
    if status.success() {
        Ok(())
    } else {
        Err("No se pudo crear el acceso directo.".into())
    }
}

fn write_uninstall_entry(exe: &Path) -> Result<(), String> {
    let script = format!(
        "New-Item -Path 'HKCU:\\{UNINSTALL_KEY}' -Force | Out-Null; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name DisplayName -Value 'SunoSync'; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name DisplayVersion -Value '1.5.0'; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name Publisher -Value 'aarideev'; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name InstallLocation -Value '{}'; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name DisplayIcon -Value '{}'; \
         Set-ItemProperty -Path 'HKCU:\\{UNINSTALL_KEY}' -Name UninstallString -Value '\"{}\" --uninstall'",
        install_dir().display().to_string().replace('\'', "''"),
        exe.display().to_string().replace('\'', "''"),
        exe.display().to_string().replace('\'', "''"),
    );
    let status = Command::new("powershell")
        .args(["-NoProfile", "-Command", &script])
        .status()
        .map_err(|error| error.to_string())?;
    if status.success() {
        Ok(())
    } else {
        Err("No se pudo registrar el desinstalador.".into())
    }
}

fn remove_uninstall_entry() {
    let _ = Command::new("powershell")
        .args([
            "-NoProfile",
            "-Command",
            &format!("Remove-Item -Path 'HKCU:\\{UNINSTALL_KEY}' -Recurse -Force -ErrorAction SilentlyContinue"),
        ])
        .status();
}

fn finish_uninstall_exe() -> PathBuf {
    env::temp_dir().join("SunoSync-FinishUninstall.exe")
}

fn wait_pid() -> Option<u32> {
    let mut args = env::args();
    while let Some(arg) = args.next() {
        if arg == "--wait-pid" {
            return args.next().and_then(|value| value.parse().ok());
        }
    }
    None
}

fn process_alive(pid: u32) -> bool {
    let output = Command::new("tasklist")
        .args(["/FI", &format!("PID eq {pid}"), "/FO", "CSV", "/NH"])
        .output();
    match output {
        Ok(output) => String::from_utf8_lossy(&output.stdout).contains(&pid.to_string()),
        Err(_) => false,
    }
}

fn schedule_delete(dir: &Path, remove_logs: bool) -> Result<(), String> {
    let current = env::current_exe().map_err(|error| error.to_string())?;
    let helper = finish_uninstall_exe();
    fs::copy(&current, &helper).map_err(|error| error.to_string())?;
    let mut command = Command::new(&helper);
    command.arg("--finish-uninstall");
    command.arg("--wait-pid");
    command.arg(std::process::id().to_string());
    if remove_logs {
        command.arg("--remove-setup-logs");
    }
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        const CREATE_BREAKAWAY_FROM_JOB: u32 = 0x01000000;
        const DETACHED_PROCESS: u32 = 0x00000008;
        const CREATE_NEW_PROCESS_GROUP: u32 = 0x00000200;
        const CREATE_NO_WINDOW: u32 = 0x08000000;
        command.creation_flags(
            CREATE_BREAKAWAY_FROM_JOB
                | DETACHED_PROCESS
                | CREATE_NEW_PROCESS_GROUP
                | CREATE_NO_WINDOW,
        );
    }
    if command.spawn().is_err() {
        let mut fallback = Command::new(&helper);
        fallback.arg("--finish-uninstall");
        fallback.arg("--wait-pid");
        fallback.arg(std::process::id().to_string());
        if remove_logs {
            fallback.arg("--remove-setup-logs");
        }
        fallback.spawn().map_err(|error| error.to_string())?;
    }
    let _ = dir;
    Ok(())
}

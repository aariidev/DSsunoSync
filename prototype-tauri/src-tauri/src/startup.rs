#[cfg(windows)]
const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
#[cfg(windows)]
const VALUE_NAME: &str = "SunoSync";
#[cfg(windows)]
const LEGACY_VALUE_NAME: &str = "Arideev Suno Presence";

pub fn apply_start_with_windows(enabled: bool) -> Result<(), String> {
    let exe = startup_executable()?;
    apply_start_with_windows_at(enabled, &exe)
}

fn startup_executable() -> Result<std::path::PathBuf, String> {
    #[cfg(unix)]
    {
        if let Some(appimage) = std::env::var_os("APPIMAGE") {
            let path = std::path::PathBuf::from(appimage);
            if path.is_file() {
                return Ok(path);
            }
        }
    }
    std::env::current_exe().map_err(|error| error.to_string())
}

pub fn apply_start_with_windows_at(enabled: bool, exe: &std::path::Path) -> Result<(), String> {
    #[cfg(windows)]
    {
        clear_legacy_startup()?;
        set_run_value(enabled, exe)
    }
    #[cfg(unix)]
    {
        set_linux_autostart(enabled, exe)
    }
    #[cfg(all(not(windows), not(unix)))]
    {
        let _ = (enabled, exe);
        Ok(())
    }
}

#[cfg(unix)]
fn set_linux_autostart(enabled: bool, exe: &std::path::Path) -> Result<(), String> {
    let path = linux_autostart_path();
    if !enabled {
        if path.exists() {
            std::fs::remove_file(&path).map_err(|error| error.to_string())?;
        }
        return Ok(());
    }
    if let Some(directory) = path.parent() {
        std::fs::create_dir_all(directory).map_err(|error| error.to_string())?;
    }
    let desktop = format!(
        "[Desktop Entry]\nType=Application\nName=SunoSync\nExec=\"{}\" --background\nX-GNOME-Autostart-enabled=true\n",
        exe.display()
    );
    std::fs::write(path, desktop).map_err(|error| error.to_string())
}

#[cfg(unix)]
fn linux_autostart_path() -> std::path::PathBuf {
    let config = std::env::var_os("XDG_CONFIG_HOME")
        .map(std::path::PathBuf::from)
        .unwrap_or_else(|| {
            std::env::var_os("HOME")
                .map(std::path::PathBuf::from)
                .unwrap_or_else(|| std::path::PathBuf::from("."))
                .join(".config")
        });
    config.join("autostart").join("sunosync.desktop")
}

pub fn clear_legacy_startup() -> Result<(), String> {
    #[cfg(windows)]
    {
        delete_run_value(LEGACY_VALUE_NAME)
    }
    #[cfg(not(windows))]
    {
        Ok(())
    }
}

#[cfg(windows)]
fn set_run_value(enabled: bool, exe: &std::path::Path) -> Result<(), String> {
    use std::os::windows::ffi::OsStrExt;
    type Hkey = isize;
    const HKEY_CURRENT_USER: Hkey = 0x80000001u32 as isize;
    const KEY_SET_VALUE: u32 = 0x0002;
    const REG_SZ: u32 = 1;

    #[link(name = "advapi32")]
    unsafe extern "system" {
        fn RegOpenKeyExW(
            key: Hkey,
            sub: *const u16,
            options: u32,
            sam: u32,
            result: *mut Hkey,
        ) -> i32;
        fn RegSetValueExW(
            key: Hkey,
            name: *const u16,
            reserved: u32,
            kind: u32,
            data: *const u8,
            len: u32,
        ) -> i32;
        fn RegDeleteValueW(key: Hkey, name: *const u16) -> i32;
        fn RegCloseKey(key: Hkey) -> i32;
    }

    fn wide(value: &str) -> Vec<u16> {
        std::ffi::OsStr::new(value)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect()
    }

    let mut key: Hkey = 0;
    let sub = wide(RUN_KEY);
    let status =
        unsafe { RegOpenKeyExW(HKEY_CURRENT_USER, sub.as_ptr(), 0, KEY_SET_VALUE, &mut key) };
    if status != 0 {
        return Err("No se pudo abrir el inicio de Windows.".into());
    }
    let name = wide(VALUE_NAME);
    let result = if enabled {
        let command = format!("\"{}\" --background", exe.display());
        let data = wide(&command);
        let bytes =
            unsafe { std::slice::from_raw_parts(data.as_ptr() as *const u8, data.len() * 2) };
        unsafe {
            RegSetValueExW(
                key,
                name.as_ptr(),
                0,
                REG_SZ,
                bytes.as_ptr(),
                bytes.len() as u32,
            )
        }
    } else {
        unsafe { RegDeleteValueW(key, name.as_ptr()) }
    };
    unsafe { RegCloseKey(key) };
    if result == 0 || (!enabled && result == 2) {
        Ok(())
    } else {
        Err("No se pudo actualizar el inicio con Windows.".into())
    }
}

#[cfg(windows)]
fn delete_run_value(value_name: &str) -> Result<(), String> {
    use std::os::windows::ffi::OsStrExt;
    type Hkey = isize;
    const HKEY_CURRENT_USER: Hkey = 0x80000001u32 as isize;
    const KEY_SET_VALUE: u32 = 0x0002;

    #[link(name = "advapi32")]
    unsafe extern "system" {
        fn RegOpenKeyExW(
            key: Hkey,
            sub: *const u16,
            options: u32,
            sam: u32,
            result: *mut Hkey,
        ) -> i32;
        fn RegDeleteValueW(key: Hkey, name: *const u16) -> i32;
        fn RegCloseKey(key: Hkey) -> i32;
    }

    fn wide(value: &str) -> Vec<u16> {
        std::ffi::OsStr::new(value)
            .encode_wide()
            .chain(std::iter::once(0))
            .collect()
    }

    let mut key: Hkey = 0;
    let sub = wide(RUN_KEY);
    let status =
        unsafe { RegOpenKeyExW(HKEY_CURRENT_USER, sub.as_ptr(), 0, KEY_SET_VALUE, &mut key) };
    if status != 0 {
        return Err("No se pudo abrir el inicio de Windows.".into());
    }
    let name = wide(value_name);
    let result = unsafe { RegDeleteValueW(key, name.as_ptr()) };
    unsafe { RegCloseKey(key) };
    if result == 0 || result == 2 {
        Ok(())
    } else {
        Err("No se pudo actualizar el inicio con Windows.".into())
    }
}

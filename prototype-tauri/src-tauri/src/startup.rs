const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
const VALUE_NAME: &str = "SunoSync";
const LEGACY_VALUE_NAME: &str = "Arideev Suno Presence";

pub fn apply_start_with_windows(enabled: bool) -> Result<(), String> {
    let exe = std::env::current_exe().map_err(|error| error.to_string())?;
    apply_start_with_windows_at(enabled, &exe)
}

pub fn apply_start_with_windows_at(enabled: bool, exe: &std::path::Path) -> Result<(), String> {
    #[cfg(windows)]
    {
        clear_legacy_startup()?;
        set_run_value(enabled, exe)
    }
    #[cfg(not(windows))]
    {
        let _ = (enabled, exe);
        Ok(())
    }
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

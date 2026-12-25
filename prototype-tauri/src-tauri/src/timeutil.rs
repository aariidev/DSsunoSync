#[cfg(windows)]
pub fn local_parts() -> (i32, u32, u32, u32, u32) {
    #[repr(C)]
    struct SystemTime {
        year: u16,
        month: u16,
        day_of_week: u16,
        day: u16,
        hour: u16,
        minute: u16,
        second: u16,
        milliseconds: u16,
    }
    unsafe extern "system" {
        fn GetLocalTime(lp_system_time: *mut SystemTime);
    }
    let mut time = SystemTime {
        year: 1970,
        month: 1,
        day_of_week: 0,
        day: 1,
        hour: 0,
        minute: 0,
        second: 0,
        milliseconds: 0,
    };
    unsafe { GetLocalTime(&mut time) };
    (
        time.year as i32,
        time.month as u32,
        time.day as u32,
        time.hour as u32,
        time.minute as u32,
    )
}

#[cfg(unix)]
pub fn local_parts() -> (i32, u32, u32, u32, u32) {
    let (year, month, day, hour, minute, _) = unix_local_time();
    (year, month, day, hour, minute)
}

#[cfg(all(not(windows), not(unix)))]
pub fn local_parts() -> (i32, u32, u32, u32, u32) {
    (1970, 1, 1, 0, 0)
}

pub fn local_hour() -> u32 {
    local_parts().3
}

pub fn local_hms() -> (u32, u32, u32) {
    #[cfg(windows)]
    {
        #[repr(C)]
        struct SystemTime {
            year: u16,
            month: u16,
            day_of_week: u16,
            day: u16,
            hour: u16,
            minute: u16,
            second: u16,
            milliseconds: u16,
        }
        unsafe extern "system" {
            fn GetLocalTime(lp_system_time: *mut SystemTime);
        }
        let mut time = SystemTime {
            year: 1970,
            month: 1,
            day_of_week: 0,
            day: 1,
            hour: 0,
            minute: 0,
            second: 0,
            milliseconds: 0,
        };
        unsafe { GetLocalTime(&mut time) };
        (time.hour as u32, time.minute as u32, time.second as u32)
    }
    #[cfg(unix)]
    {
        let (_, _, _, hour, minute, second) = unix_local_time();
        (hour, minute, second)
    }
    #[cfg(all(not(windows), not(unix)))]
    {
        (0, 0, 0)
    }
}

#[cfg(unix)]
fn unix_local_time() -> (i32, u32, u32, u32, u32, u32) {
    unsafe {
        let now = libc::time(std::ptr::null_mut());
        let mut local = std::mem::zeroed::<libc::tm>();
        if libc::localtime_r(&now, &mut local).is_null() {
            return (1970, 1, 1, 0, 0, 0);
        }
        (
            local.tm_year + 1900,
            (local.tm_mon + 1) as u32,
            local.tm_mday as u32,
            local.tm_hour as u32,
            local.tm_min as u32,
            local.tm_sec as u32,
        )
    }
}

pub fn local_date_key() -> String {
    let (year, month, day, _, _) = local_parts();
    format!("{year:04}-{month:02}-{day:02}")
}

pub fn rfc3339_localish() -> String {
    let (year, month, day, hour, minute) = local_parts();
    format!("{year:04}-{month:02}-{day:02}T{hour:02}:{minute:02}:00")
}

pub fn local_plus_minutes(minutes: i64) -> String {
    let (year, month, day, hour, minute) = local_parts();
    let mut total = hour as i64 * 60 + minute as i64 + minutes;
    let day_shift = total.div_euclid(24 * 60);
    total = total.rem_euclid(24 * 60);
    let (year, month, day) = shift_date(year, month, day, day_shift);
    format!(
        "{year:04}-{month:02}-{day:02}T{:02}:{:02}:00",
        total / 60,
        total % 60
    )
}

fn shift_date(mut year: i32, mut month: u32, mut day: u32, mut days: i64) -> (i32, u32, u32) {
    while days > 0 {
        let dim = days_in_month(year, month);
        if day < dim {
            day += 1;
        } else {
            day = 1;
            if month == 12 {
                month = 1;
                year += 1;
            } else {
                month += 1;
            }
        }
        days -= 1;
    }
    while days < 0 {
        if day > 1 {
            day -= 1;
        } else if month == 1 {
            month = 12;
            year -= 1;
            day = days_in_month(year, month);
        } else {
            month -= 1;
            day = days_in_month(year, month);
        }
        days += 1;
    }
    (year, month, day)
}

fn days_in_month(year: i32, month: u32) -> u32 {
    match month {
        1 | 3 | 5 | 7 | 8 | 10 | 12 => 31,
        4 | 6 | 9 | 11 => 30,
        2 if year % 4 == 0 && (year % 100 != 0 || year % 400 == 0) => 29,
        2 => 28,
        _ => 30,
    }
}

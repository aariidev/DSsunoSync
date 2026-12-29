pub const APP_VERSION: &str = "1.6.1.1";
#[cfg(test)]
pub const PACKAGE_VERSION: &str = env!("CARGO_PKG_VERSION");
pub const USER_AGENT: &str = concat!(
    "SunoSync/",
    "1.6.1.1",
    " (https://github.com/aariidev/DSsunoSync)"
);

pub type Version = (u32, u32, u32, u32);

pub fn parse_version(value: &str) -> Option<Version> {
    let value = value.trim().trim_start_matches(['v', 'V']);
    let (base, build) = match value.split_once('+') {
        Some((base, build)) => (base, Some(build)),
        None => (value, None),
    };
    let mut parts = base.split('.');
    let major = parts.next()?.parse().ok()?;
    let minor = parts.next()?.parse().ok()?;
    let patch_part = parts.next().unwrap_or("0");
    let patch_digits: String = patch_part
        .chars()
        .take_while(|ch| ch.is_ascii_digit())
        .collect();
    let patch = patch_digits.parse().unwrap_or(0);
    let fourth = parts
        .next()
        .and_then(|part| {
            let digits: String = part.chars().take_while(|ch| ch.is_ascii_digit()).collect();
            (!digits.is_empty()).then(|| digits.parse().ok()).flatten()
        })
        .or_else(|| {
            build.and_then(|value| {
                let digits: String = value.chars().take_while(|ch| ch.is_ascii_digit()).collect();
                (!digits.is_empty()).then(|| digits.parse().ok()).flatten()
            })
        })
        .unwrap_or(0);
    Some((major, minor, patch, fourth))
}

pub fn format_version(version: Version) -> String {
    if version.3 > 0 {
        format!("{}.{}.{}.{}", version.0, version.1, version.2, version.3)
    } else {
        format!("{}.{}.{}", version.0, version.1, version.2)
    }
}

pub fn is_newer(remote: &str, current: &str) -> bool {
    match (parse_version(remote), parse_version(current)) {
        (Some(remote), Some(current)) => remote > current,
        _ => false,
    }
}

#[cfg(test)]
mod tests {
    use super::{APP_VERSION, PACKAGE_VERSION, format_version, is_newer, parse_version};

    #[test]
    fn parse_version_accepts_tags_and_plain_numbers() {
        assert_eq!(parse_version("v1.5.1"), Some((1, 5, 1, 0)));
        assert_eq!(parse_version("1.5.0"), Some((1, 5, 0, 0)));
        assert_eq!(parse_version("1.5"), Some((1, 5, 0, 0)));
        assert_eq!(parse_version("v1.6.1.1"), Some((1, 6, 1, 1)));
        assert_eq!(parse_version("1.6.1+1"), Some((1, 6, 1, 1)));
    }

    #[test]
    fn is_newer_only_when_remote_is_ahead() {
        assert!(is_newer("1.5.1", "1.5.0"));
        assert!(is_newer("v1.6.0", "1.5.1"));
        assert!(is_newer("v1.6.1.1", "1.6.1"));
        assert!(!is_newer("1.5.1", "1.5.1"));
        assert!(!is_newer("v1.5.0", "1.5.1"));
        assert!(!is_newer("v1.6.1.1", "1.6.1+1"));
        assert!(!is_newer("nope", "1.5.1"));
    }

    #[test]
    fn formats_four_part_versions() {
        assert_eq!(format_version((1, 6, 1, 1)), "1.6.1.1");
        assert_eq!(format_version((1, 6, 1, 0)), "1.6.1");
    }

    #[test]
    fn package_and_display_versions_match() {
        assert_eq!(parse_version(APP_VERSION), parse_version(PACKAGE_VERSION));
    }
}

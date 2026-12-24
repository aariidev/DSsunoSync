pub const APP_VERSION: &str = env!("CARGO_PKG_VERSION");
pub const USER_AGENT: &str = concat!(
    "SunoSync/",
    env!("CARGO_PKG_VERSION"),
    " (https://github.com/aariidev/DSsunoSync)"
);

pub fn parse_version(value: &str) -> Option<(u32, u32, u32)> {
    let value = value.trim().trim_start_matches(['v', 'V']);
    let mut parts = value.split('.');
    let major = parts.next()?.parse().ok()?;
    let minor = parts.next()?.parse().ok()?;
    let patch = parts
        .next()
        .unwrap_or("0")
        .chars()
        .take_while(|ch| ch.is_ascii_digit())
        .collect::<String>()
        .parse()
        .unwrap_or(0);
    Some((major, minor, patch))
}

pub fn is_newer(remote: &str, current: &str) -> bool {
    match (parse_version(remote), parse_version(current)) {
        (Some(remote), Some(current)) => remote > current,
        _ => false,
    }
}

#[cfg(test)]
mod tests {
    use super::{is_newer, parse_version};

    #[test]
    fn parse_version_accepts_tags_and_plain_numbers() {
        assert_eq!(parse_version("v1.5.1"), Some((1, 5, 1)));
        assert_eq!(parse_version("1.5.0"), Some((1, 5, 0)));
        assert_eq!(parse_version("1.5"), Some((1, 5, 0)));
    }

    #[test]
    fn is_newer_only_when_remote_is_ahead() {
        assert!(is_newer("1.5.1", "1.5.0"));
        assert!(is_newer("v1.6.0", "1.5.1"));
        assert!(!is_newer("1.5.1", "1.5.1"));
        assert!(!is_newer("v1.5.0", "1.5.1"));
        assert!(!is_newer("nope", "1.5.1"));
    }
}

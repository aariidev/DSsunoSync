use crate::settings::local_data_dir;
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::fs;

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ReleaseNote {
    pub tag: String,
    pub name: String,
    pub body: String,
    pub page_url: String,
    #[serde(default)]
    pub published_at: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateStatus {
    pub current: String,
    pub latest: String,
    pub notes: String,
    pub page_url: String,
    pub source: String,
    pub message: String,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RepoCard {
    pub name: String,
    pub version_label: String,
    pub url: String,
}

const USER_AGENT: &str = crate::version::USER_AGENT;

pub async fn check_updates() -> UpdateStatus {
    match fetch_latest().await {
        Ok((tag, notes, page, source)) => {
            let latest = tag.trim_start_matches(['v', 'V']).to_string();
            let current = crate::version::APP_VERSION;
            UpdateStatus {
                current: current.into(),
                latest: tag,
                notes,
                page_url: page,
                source,
                message: if !crate::version::is_newer(&latest, current) {
                    format!("SunoSync {current} ya es la versión publicada.")
                } else {
                    format!("La última versión publicada es {latest}. Esta copia es {current}.")
                },
            }
        }
        Err(message) => UpdateStatus {
            current: crate::version::APP_VERSION.into(),
            latest: String::new(),
            notes: String::new(),
            page_url: "https://github.com/aariidev/DSsunoSync/releases".into(),
            source: "none".into(),
            message,
        },
    }
}

pub async fn recent_notes() -> Vec<ReleaseNote> {
    if let Ok(notes) = fetch_notes_api().await {
        save_notes_cache(&notes);
        return notes;
    }
    if let Ok(notes) = fetch_notes_atom().await {
        if !notes.is_empty() {
            save_notes_cache(&notes);
            return notes;
        }
    }
    read_notes_cache()
}

pub async fn about_repos() -> Vec<RepoCard> {
    if let Ok(repos) = fetch_repos_api().await {
        if !repos.is_empty() {
            save_repo_cache(&repos);
            return repos;
        }
    }
    if let Ok(repos) = fetch_repos_page().await {
        if !repos.is_empty() {
            save_repo_cache(&repos);
            return repos;
        }
    }
    read_repo_cache()
}

async fn fetch_latest() -> Result<(String, String, String, String), String> {
    if let Ok(value) =
        get_json("https://api.github.com/repos/aariidev/DSsunoSync/releases/latest").await
    {
        let tag = value
            .get("tag_name")
            .and_then(Value::as_str)
            .unwrap_or("")
            .to_string();
        if !tag.is_empty() {
            let notes = value
                .get("body")
                .and_then(Value::as_str)
                .unwrap_or("")
                .to_string();
            let page = value
                .get("html_url")
                .and_then(Value::as_str)
                .unwrap_or("https://github.com/aariidev/DSsunoSync/releases/latest")
                .to_string();
            return Ok((tag, notes, page, "api".into()));
        }
    }
    let notes = fetch_notes_atom().await?;
    let first = notes
        .first()
        .ok_or_else(|| "No hay una versión publicada.".to_string())?;
    Ok((
        first.tag.clone(),
        first.body.clone(),
        first.page_url.clone(),
        "atom".into(),
    ))
}

async fn fetch_notes_api() -> Result<Vec<ReleaseNote>, String> {
    let value =
        get_json("https://api.github.com/repos/aariidev/DSsunoSync/releases?per_page=12").await?;
    let Some(array) = value.as_array() else {
        return Err("GitHub devolvió una lista no válida.".into());
    };
    Ok(array.iter().filter_map(release_from_api).take(12).collect())
}

async fn fetch_notes_atom() -> Result<Vec<ReleaseNote>, String> {
    let text = get_text("https://github.com/aariidev/DSsunoSync/releases.atom").await?;
    let mut notes = Vec::new();
    for entry in text.split("<entry>").skip(1) {
        let title = xml_text(entry, "title").unwrap_or_default();
        let body = xml_text(entry, "content").unwrap_or_default();
        let link = xml_attr(entry, "link", "href")
            .unwrap_or_else(|| "https://github.com/aariidev/DSsunoSync/releases".into());
        let published_at = xml_text(entry, "updated")
            .or_else(|| xml_text(entry, "published"))
            .unwrap_or_default();
        let tag = title
            .split_whitespace()
            .find(|part| {
                part.starts_with('v') || part.chars().next().is_some_and(|ch| ch.is_ascii_digit())
            })
            .unwrap_or(title.as_str())
            .to_string();
        notes.push(ReleaseNote {
            tag,
            name: title,
            body: html_to_notes(&body),
            page_url: link,
            published_at,
        });
        if notes.len() >= 12 {
            break;
        }
    }
    if notes.is_empty() {
        Err("El feed de publicaciones está vacío.".into())
    } else {
        Ok(notes)
    }
}

async fn fetch_repos_api() -> Result<Vec<RepoCard>, String> {
    let value =
        get_json("https://api.github.com/users/aariidev/repos?per_page=30&sort=updated").await?;
    let Some(array) = value.as_array() else {
        return Err("GitHub devolvió repositorios no válidos.".into());
    };
    let mut repos = Vec::new();
    for item in array {
        let name = item
            .get("name")
            .and_then(Value::as_str)
            .unwrap_or("")
            .to_string();
        if name.is_empty() {
            continue;
        }
        let url = item
            .get("html_url")
            .and_then(Value::as_str)
            .unwrap_or("https://github.com/aariidev")
            .to_string();
        repos.push(RepoCard {
            name,
            version_label: String::new(),
            url,
        });
    }
    Ok(fill_release_labels(repos).await)
}

async fn fetch_repos_page() -> Result<Vec<RepoCard>, String> {
    let text = get_text("https://github.com/aariidev?tab=repositories").await?;
    let mut repos = Vec::new();
    for name in repo_names_from_page(&text) {
        repos.push(RepoCard {
            url: format!("https://github.com/aariidev/{name}"),
            name,
            version_label: String::new(),
        });
    }
    if repos.is_empty() {
        Err("No se pudo leer la lista pública de repositorios.".into())
    } else {
        Ok(fill_release_labels(repos).await)
    }
}

fn repo_names_from_page(text: &str) -> Vec<String> {
    let mut names = Vec::new();
    for part in text.split("itemprop=\"name codeRepository\"") {
        let Some(name) = part
            .split('>')
            .nth(1)
            .and_then(|value| value.split('<').next())
        else {
            continue;
        };
        let name = name.trim().to_string();
        if !name.is_empty() && !names.iter().any(|existing| existing == &name) {
            names.push(name);
        }
    }
    if names.is_empty() {
        for part in text.split("href=\"/aariidev/") {
            let name = part
                .split(['"', '/', '?', '#'])
                .next()
                .unwrap_or("")
                .trim()
                .to_string();
            if name.is_empty()
                || name.contains('.')
                || names.iter().any(|existing| existing == &name)
            {
                continue;
            }
            names.push(name);
        }
    }
    names
}

async fn fill_release_labels(repos: Vec<RepoCard>) -> Vec<RepoCard> {
    let mut tasks = Vec::new();
    for repo in &repos {
        let name = repo.name.clone();
        tasks.push(tokio::spawn(
            async move { latest_release_label(&name).await },
        ));
    }
    let mut filled = Vec::new();
    for (repo, task) in repos.into_iter().zip(tasks) {
        let version_label = task
            .await
            .unwrap_or_else(|_| "Esta no tiene una versión publicada, jo".into());
        filled.push(RepoCard {
            version_label,
            ..repo
        });
    }
    filled
}

async fn latest_release_label(repo: &str) -> String {
    let url = format!("https://github.com/aariidev/{repo}/releases/latest");
    match get_final_url(&url).await {
        Ok(final_url) if final_url.contains("/releases/tag/") => {
            let tag = final_url.rsplit('/').next().unwrap_or("").trim();
            if tag.is_empty() {
                "Esta no tiene una versión publicada, jo".into()
            } else if tag.starts_with('v') {
                tag.to_string()
            } else {
                format!("v{tag}")
            }
        }
        _ => "Esta no tiene una versión publicada, jo".into(),
    }
}

fn release_from_api(value: &Value) -> Option<ReleaseNote> {
    let tag = value.get("tag_name")?.as_str()?.to_string();
    Some(ReleaseNote {
        name: value
            .get("name")
            .and_then(Value::as_str)
            .unwrap_or(&tag)
            .to_string(),
        body: value
            .get("body")
            .and_then(Value::as_str)
            .unwrap_or("")
            .to_string(),
        page_url: value
            .get("html_url")
            .and_then(Value::as_str)
            .unwrap_or("https://github.com/aariidev/DSsunoSync/releases")
            .to_string(),
        published_at: value
            .get("published_at")
            .and_then(Value::as_str)
            .unwrap_or("")
            .to_string(),
        tag,
    })
}

async fn get_json(url: &str) -> Result<Value, String> {
    let text = get_text(url).await?;
    serde_json::from_str(&text).map_err(|error| error.to_string())
}

fn github_client() -> Result<reqwest::Client, String> {
    reqwest::Client::builder()
        .user_agent(USER_AGENT)
        .redirect(reqwest::redirect::Policy::limited(5))
        .connect_timeout(std::time::Duration::from_secs(6))
        .timeout(std::time::Duration::from_secs(12))
        .build()
        .map_err(|error| error.to_string())
}

async fn get_text(url: &str) -> Result<String, String> {
    let response = github_client()?
        .get(url)
        .send()
        .await
        .map_err(|error| error.to_string())?;
    if response.status().as_u16() == 403 {
        return Err("GitHub limitó las consultas.".into());
    }
    if !response.status().is_success() {
        return Err(format!("GitHub respondió {}.", response.status()));
    }
    response.text().await.map_err(|error| error.to_string())
}

async fn get_final_url(url: &str) -> Result<String, String> {
    let response = github_client()?
        .get(url)
        .send()
        .await
        .map_err(|error| error.to_string())?;
    Ok(response.url().to_string())
}

fn xml_text(source: &str, tag: &str) -> Option<String> {
    let open = format!("<{tag}");
    let start = source.find(&open)?;
    let after = source[start..].find('>')? + start + 1;
    let close = format!("</{tag}>");
    let end = source[after..].find(&close)? + after;
    Some(decode_xml(&source[after..end]))
}

fn xml_attr(source: &str, tag: &str, attr: &str) -> Option<String> {
    let open = format!("<{tag}");
    let start = source.find(&open)?;
    let slice = &source[start..];
    let end = slice.find('>')?;
    let tag_text = &slice[..end];
    let key = format!("{attr}=\"");
    let attr_start = tag_text.find(&key)? + key.len();
    let attr_end = tag_text[attr_start..].find('"')? + attr_start;
    Some(tag_text[attr_start..attr_end].to_string())
}

fn decode_xml(value: &str) -> String {
    value
        .replace("&lt;", "<")
        .replace("&gt;", ">")
        .replace("&amp;", "&")
        .replace("&quot;", "\"")
}

fn html_to_notes(value: &str) -> String {
    let mut text = value.to_string();
    for (from, to) in [
        ("<br>", "\n"),
        ("<br/>", "\n"),
        ("<br />", "\n"),
        ("</p>", "\n"),
        ("</h1>", "\n"),
        ("</h2>", "\n"),
        ("</h3>", "\n"),
        ("</li>", "\n"),
        ("<li>", "\n- "),
        ("<h1>", "\n## "),
        ("<h2>", "\n## "),
        ("<h3>", "\n### "),
        ("</ul>", "\n"),
        ("</ol>", "\n"),
        ("</div>", "\n"),
    ] {
        text = text.replace(from, to);
    }
    let mut out = String::new();
    let mut inside = false;
    for ch in text.chars() {
        match ch {
            '<' => inside = true,
            '>' => inside = false,
            _ if !inside => out.push(ch),
            _ => {}
        }
    }
    let mut notes = String::new();
    let mut blank = false;
    for line in out.lines() {
        let line = line.split_whitespace().collect::<Vec<_>>().join(" ");
        if line.is_empty() {
            if !blank && !notes.is_empty() {
                notes.push('\n');
                blank = true;
            }
            continue;
        }
        if !notes.is_empty() && !notes.ends_with('\n') {
            notes.push('\n');
        }
        notes.push_str(&line);
        notes.push('\n');
        blank = false;
    }
    notes.trim().to_string()
}

#[cfg(test)]
mod tests {
    use super::html_to_notes;

    #[test]
    fn html_notes_keep_headings_and_bullets() {
        let notes = html_to_notes("<h2>Avisos</h2><ul><li>Uno</li><li>Dos</li></ul>");
        assert!(notes.contains("## Avisos"));
        assert!(notes.contains("- Uno"));
        assert!(notes.contains("- Dos"));
    }
}

fn save_notes_cache(notes: &[ReleaseNote]) {
    let path = local_data_dir().join("release-notes-cache.json");
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string(notes) {
        let _ = fs::write(path, json);
    }
}

fn read_notes_cache() -> Vec<ReleaseNote> {
    fs::read_to_string(local_data_dir().join("release-notes-cache.json"))
        .ok()
        .and_then(|text| serde_json::from_str(&text).ok())
        .unwrap_or_default()
}

fn save_repo_cache(repos: &[RepoCard]) {
    let path = local_data_dir().join("repositories-cache.json");
    if let Some(directory) = path.parent() {
        let _ = fs::create_dir_all(directory);
    }
    if let Ok(json) = serde_json::to_string(repos) {
        let _ = fs::write(path, json);
    }
}

fn read_repo_cache() -> Vec<RepoCard> {
    fs::read_to_string(local_data_dir().join("repositories-cache.json"))
        .ok()
        .and_then(|text| serde_json::from_str(&text).ok())
        .unwrap_or_default()
}

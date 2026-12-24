use crate::settings::SettingsStore;
use serde::{Deserialize, Serialize};
use serde_json::Value;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct PrivateProject {
    #[serde(default = "new_id")]
    pub id: String,
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub description: String,
    #[serde(default)]
    pub notes: String,
    #[serde(default)]
    pub link: String,
    #[serde(default = "idea_status")]
    pub status: String,
    #[serde(default)]
    pub is_pinned: bool,
    #[serde(default)]
    pub created_at: String,
    #[serde(default)]
    pub updated_at: String,
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ProjectView {
    pub id: String,
    pub name: String,
    pub description: String,
    pub notes: String,
    pub notes_preview: String,
    pub link: String,
    pub status: String,
    pub is_pinned: bool,
    pub updated_label: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ProjectDraft {
    pub id: Option<String>,
    pub name: String,
    pub description: Option<String>,
    pub notes: Option<String>,
    pub link: Option<String>,
    pub status: Option<String>,
}

fn new_id() -> String {
    format!(
        "{:x}",
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|duration| duration.as_nanos())
            .unwrap_or(0)
    )
}

fn idea_status() -> String {
    "Idea".into()
}

pub fn normalize_status(value: &str) -> String {
    match value {
        "En curso" | "Listo" => value.to_string(),
        _ => "Idea".into(),
    }
}

pub fn load_projects(store: &SettingsStore) -> Vec<PrivateProject> {
    store
        .document
        .get("Projects")
        .cloned()
        .and_then(|value| serde_json::from_value::<Vec<PrivateProject>>(value).ok())
        .unwrap_or_default()
        .into_iter()
        .map(sanitize_project)
        .collect()
}

pub fn write_projects(store: &mut SettingsStore, projects: &[PrivateProject]) {
    let value = serde_json::to_value(projects).unwrap_or(Value::Array(Vec::new()));
    store.document.insert("Projects".into(), value);
}

pub fn project_views(projects: &[PrivateProject]) -> Vec<ProjectView> {
    let mut items = projects.to_vec();
    items.sort_by(|left, right| {
        right
            .is_pinned
            .cmp(&left.is_pinned)
            .then_with(|| right.updated_at.cmp(&left.updated_at))
    });
    items.into_iter().map(to_view).collect()
}

pub fn upsert_project(
    projects: &mut Vec<PrivateProject>,
    draft: ProjectDraft,
) -> Result<(), String> {
    let name = clip(&draft.name, 80);
    if name.is_empty() {
        return Err("Escribe un nombre para el proyecto.".into());
    }
    let now = crate::timeutil::rfc3339_localish();
    let status = normalize_status(draft.status.as_deref().unwrap_or("Idea"));
    let description = clip(draft.description.as_deref().unwrap_or(""), 240);
    let notes = clip_keep_breaks(draft.notes.as_deref().unwrap_or(""), 4000);
    let link = safe_link(draft.link.as_deref().unwrap_or(""))?;
    if let Some(id) = draft.id.as_deref().filter(|value| !value.is_empty()) {
        if let Some(existing) = projects.iter_mut().find(|project| project.id == id) {
            existing.name = name;
            existing.description = description;
            existing.notes = notes;
            existing.link = link;
            existing.status = status;
            existing.updated_at = now;
            return Ok(());
        }
    }
    projects.insert(
        0,
        PrivateProject {
            id: new_id(),
            name,
            description,
            notes,
            link,
            status,
            is_pinned: false,
            created_at: now.clone(),
            updated_at: now,
        },
    );
    Ok(())
}

pub fn delete_project(projects: &mut Vec<PrivateProject>, id: &str) -> bool {
    let before = projects.len();
    projects.retain(|project| project.id != id);
    projects.len() != before
}

pub fn toggle_pin(projects: &mut [PrivateProject], id: &str) -> bool {
    if let Some(project) = projects.iter_mut().find(|project| project.id == id) {
        project.is_pinned = !project.is_pinned;
        project.updated_at = crate::timeutil::rfc3339_localish();
        true
    } else {
        false
    }
}

pub fn duplicate_project(projects: &mut Vec<PrivateProject>, id: &str) -> bool {
    let Some(source) = projects.iter().find(|project| project.id == id).cloned() else {
        return false;
    };
    let now = crate::timeutil::rfc3339_localish();
    projects.insert(
        0,
        PrivateProject {
            id: new_id(),
            name: clip(&format!("{} copia", source.name), 80),
            description: source.description,
            notes: source.notes,
            link: source.link,
            status: source.status,
            is_pinned: false,
            created_at: now.clone(),
            updated_at: now,
        },
    );
    true
}

fn sanitize_project(mut project: PrivateProject) -> PrivateProject {
    if project.id.trim().is_empty() {
        project.id = new_id();
    }
    project.name = clip(&project.name, 80);
    project.description = clip(&project.description, 240);
    project.notes = clip_keep_breaks(&project.notes, 4000);
    project.link = safe_link(&project.link).unwrap_or_default();
    project.status = normalize_status(&project.status);
    project
}

fn to_view(project: PrivateProject) -> ProjectView {
    let notes_preview = if project.notes.chars().count() <= 180 {
        project.notes.clone()
    } else {
        format!("{}…", project.notes.chars().take(177).collect::<String>())
    };
    ProjectView {
        id: project.id,
        name: project.name,
        description: project.description,
        notes: project.notes,
        notes_preview,
        link: project.link,
        status: project.status,
        is_pinned: project.is_pinned,
        updated_label: project.updated_at,
    }
}

fn clip(value: &str, max: usize) -> String {
    value
        .replace(['\r', '\n'], " ")
        .trim()
        .chars()
        .take(max)
        .collect()
}

fn clip_keep_breaks(value: &str, max: usize) -> String {
    value.trim().chars().take(max).collect()
}

fn safe_link(value: &str) -> Result<String, String> {
    let value = value.trim();
    if value.is_empty() {
        return Ok(String::new());
    }
    if value.len() > 512 {
        return Err("El enlace es demasiado largo.".into());
    }
    if value.starts_with("https://") && !value.contains('@') {
        Ok(value.to_string())
    } else {
        Err("El enlace tiene que empezar por https://.".into())
    }
}

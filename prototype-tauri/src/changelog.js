const KIND_LABEL = {
  track: "Canción",
  upload: "Publicación",
  update: "Actualización",
  discord: "Discord",
  error: "Error",
  info: "Aviso",
};

export function noticeKindLabel(kind) {
  return KIND_LABEL[kind] || KIND_LABEL.info;
}

export function formatNoticeTime(value) {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  const delta = Date.now() - date.getTime();
  if (delta < 45_000) return "Ahora";
  if (delta < 3_600_000) return `Hace ${Math.max(1, Math.round(delta / 60_000))} min`;
  if (delta < 86_400_000) return `Hace ${Math.max(1, Math.round(delta / 3_600_000))} h`;
  return date.toLocaleString("es-ES", {
    day: "2-digit",
    month: "short",
    hour: "2-digit",
    minute: "2-digit",
  });
}

export function formatReleaseDate(value) {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return date.toLocaleDateString("es-ES", {
    day: "numeric",
    month: "long",
    year: "numeric",
  });
}

function appendInline(parent, text) {
  const pattern = /(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\(https:\/\/[^)\s]+\))/g;
  let cursor = 0;
  for (const match of text.matchAll(pattern)) {
    if (match.index > cursor) parent.append(text.slice(cursor, match.index));
    const token = match[0];
    if (token.startsWith("**")) {
      const strong = document.createElement("strong");
      strong.textContent = token.slice(2, -2);
      parent.append(strong);
    } else if (token.startsWith("`")) {
      const code = document.createElement("code");
      code.textContent = token.slice(1, -1);
      parent.append(code);
    } else {
      const linkMatch = token.match(/^\[([^\]]+)\]\((https:\/\/[^)\s]+)\)$/);
      if (linkMatch) {
        const link = document.createElement("a");
        link.href = linkMatch[2];
        link.textContent = linkMatch[1];
        link.target = "_blank";
        link.rel = "noreferrer";
        parent.append(link);
      } else {
        parent.append(token);
      }
    }
    cursor = match.index + token.length;
  }
  if (cursor < text.length) parent.append(text.slice(cursor));
}

function isHeading(line) {
  if (/^#{1,3}\s+\S/.test(line)) return true;
  return line.length <= 56 && !line.startsWith("- ") && !/^\d+\.\s/.test(line) && /[\u{1F300}-\u{1FAFF}]/u.test(line);
}

export function renderReleaseBody(body) {
  const root = document.createElement("div");
  root.className = "release-body";
  const lines = String(body || "").replace(/\r/g, "").split("\n");
  let list = null;

  const flushList = () => {
    if (!list) return;
    root.append(list);
    list = null;
  };

  for (const raw of lines) {
    const line = raw.trim();
    if (!line) {
      flushList();
      continue;
    }
    const bullet = line.match(/^[-*]\s+(.+)$/);
    const numbered = line.match(/^\d+\.\s+(.+)$/);
    if (bullet || numbered) {
      if (!list) {
        list = document.createElement(numbered ? "ol" : "ul");
      }
      const item = document.createElement("li");
      appendInline(item, (bullet || numbered)[1]);
      list.append(item);
      continue;
    }
    flushList();
    if (isHeading(line)) {
      const heading = document.createElement("h3");
      appendInline(heading, line.replace(/^#{1,3}\s+/, ""));
      root.append(heading);
      continue;
    }
    const paragraph = document.createElement("p");
    appendInline(paragraph, line);
    root.append(paragraph);
  }
  flushList();
  if (!root.childElementCount) {
    const empty = document.createElement("p");
    empty.textContent = "Esta versión no incluye notas.";
    root.append(empty);
  }
  return root;
}

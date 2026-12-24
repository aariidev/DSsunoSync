export function describeText(input) {
  const characters = input.length;
  const withoutSpaces = [...input].filter((character) => !/\s/.test(character)).length;
  const words = input.trim() ? input.trim().split(/\s+/).length : 0;
  const lines = input.length === 0 ? 0 : input.replaceAll("\r\n", "\n").split("\n").length;
  return `${characters} caracteres · ${withoutSpaces} sin espacios · ${words} palabras · ${lines} líneas`;
}

export async function convertText(operation, input) {
  if (["Formatear JSON", "Codificar Base64", "Decodificar Base64", "Hash SHA-256"].includes(operation) && !input) {
    throw new Error("Escribe o pega texto antes de convertir.");
  }
  switch (operation) {
    case "MAYÚSCULAS":
      return input.toUpperCase();
    case "minúsculas":
      return input.toLowerCase();
    case "Tipo título":
      return input.toLowerCase().replace(/(^|\s)\S/g, (letter) => letter.toUpperCase());
    case "Limpiar espacios":
      return input
        .replaceAll("\r\n", "\n")
        .split("\n")
        .map((line) => line.split(/\s+/).filter(Boolean).join(" "))
        .join("\n");
    case "Ordenar líneas":
      return input
        .replaceAll("\r\n", "\n")
        .split("\n")
        .sort((left, right) => left.localeCompare(right, "es", { sensitivity: "base" }))
        .join("\n");
    case "Convertir a slug":
      return input
        .normalize("NFD")
        .replace(/\p{M}/gu, "")
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, "-")
        .replace(/^-|-$/g, "");
    case "Formatear JSON":
      return JSON.stringify(JSON.parse(input), null, 2);
    case "Codificar Base64":
      return btoa(unescape(encodeURIComponent(input)));
    case "Decodificar Base64":
      return decodeURIComponent(escape(atob(input.replace(/\s+/g, ""))));
    case "Contar texto":
      return describeText(input).replaceAll(" · ", "\n");
    case "Hash SHA-256": {
      const bytes = new TextEncoder().encode(input);
      const hash = await crypto.subtle.digest("SHA-256", bytes);
      return [...new Uint8Array(hash)].map((byte) => byte.toString(16).padStart(2, "0")).join("");
    }
    default:
      return input;
  }
}

export function makeCodeIdentifier(value) {
  const identifier = String(value || "")
    .trim()
    .replace(/[^\p{L}\p{N}_]/gu, "");
  if (!identifier) return "MyProject";
  return /^\d/.test(identifier) ? `_${identifier}` : identifier;
}

export function createCodeTemplate(language, template, name, functionName, customTemplate) {
  if (template === "Personalizada") {
    const custom = String(customTemplate || "").trim();
    if (!custom) return null;
    return custom.replaceAll("{name}", name).replaceAll("{language}", language).replaceAll("{function}", functionName);
  }
  const normalized = language.trim().toLowerCase().replaceAll(" ", "");
  const kind = template === "Función" ? 1 : template === "Clase" ? 2 : 0;
  const templates = {
    csharp: [
      `using System;\n\ninternal static class ${name}\n{\n    private static void Main()\n    {\n        Console.WriteLine("Hello, world!");\n    }\n}`,
      `static string ${functionName}(string name) => $"Hello, {name}!";`,
      `public sealed class ${name}\n{\n}`,
    ],
    javascript: [
      `function main() {\n  console.log("Hello, world!");\n}\n\nmain();`,
      `function ${functionName}(name) {\n  return \`Hello, \${name}!\`;\n}`,
      `class ${name} {\n}`,
    ],
    python: [
      `def main():\n    print("Hello, world!")\n\nif __name__ == "__main__":\n    main()`,
      `def ${functionName}(name: str) -> str:\n    return f"Hello, {name}!"`,
      `class ${name}:\n    pass`,
    ],
    java: [
      `public class ${name} {\n    public static void main(String[] args) {\n        System.out.println("Hello, world!");\n    }\n}`,
      `static String ${functionName}(String name) {\n    return "Hello, " + name + "!";\n}`,
      `public class ${name} {\n}`,
    ],
    go: [
      `package main\n\nimport "fmt"\n\nfunc main() {\n    fmt.Println("Hello, world!")\n}`,
      `func ${functionName}(name string) string {\n    return "Hello, " + name + "!"\n}`,
      `type ${name} struct {\n}`,
    ],
    rust: [
      `fn main() {\n    println!("Hello, world!");\n}`,
      `fn ${functionName}(name: &str) -> String {\n    format!("Hello, {}!", name)\n}`,
      `struct ${name} {\n}`,
    ],
    cpp: [
      `#include <iostream>\n\nint main() {\n    std::cout << "Hello, world!" << std::endl;\n    return 0;\n}`,
      `std::string ${functionName}(const std::string& name) {\n    return "Hello, " + name + "!";\n}`,
      `class ${name} {\n};`,
    ],
    html: [
      `<!doctype html>\n<html lang="en">\n<head>\n  <meta charset="utf-8">\n  <meta name="viewport" content="width=device-width, initial-scale=1">\n  <title>New page</title>\n</head>\n<body>\n</body>\n</html>`,
      `<script>\n  function greet(name) {\n    return \`Hello, \${name}!\`;\n  }\n</script>`,
      `<section class="${name}">\n  <!-- Content -->\n</section>`,
    ],
    css: [
      `/* Styles */\n:root {\n  color-scheme: light dark;\n}\n\nbody {\n  margin: 0;\n}`,
      `@mixin ${functionName} {\n  /* styles */\n}`,
      `.${name.toLowerCase()} {\n  /* styles */\n}`,
    ],
    sql: [
      `SELECT 'Hello, world!' AS message;`,
      `CREATE FUNCTION ${functionName}()\nRETURNS TEXT\nLANGUAGE SQL\nAS $$\n    SELECT 'Hello, world!';\n$$;`,
      `CREATE TABLE ${name} (\n    id INTEGER PRIMARY KEY\n);`,
    ],
    powershell: [
      `Write-Output 'Hello, world!'`,
      `function ${functionName} {\n    param([string]$Name)\n    "Hello, $Name!"\n}`,
      `class ${name} {\n}`,
    ],
    bash: [
      `#!/usr/bin/env bash\nset -euo pipefail\n\nprintf '%s\\n' 'Hello, world!'`,
      `${functionName}() {\n  printf 'Hello, %s!\\n' "$1"\n}`,
      `# ${name}\n`,
    ],
  };
  const aliases = {
    "c#": "csharp",
    csharp: "csharp",
    javascript: "javascript",
    js: "javascript",
    typescript: "javascript",
    ts: "javascript",
    python: "python",
    py: "python",
    java: "java",
    go: "go",
    golang: "go",
    rust: "rust",
    rs: "rust",
    "c++": "cpp",
    cpp: "cpp",
    html: "html",
    css: "css",
    sql: "sql",
    powershell: "powershell",
    ps: "powershell",
    bash: "bash",
    shell: "bash",
  };
  const key = aliases[normalized];
  return key ? templates[key][kind] : null;
}

function parseColor(value) {
  const text = String(value || "").trim();
  const rgb = text.match(/rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/i);
  if (rgb) return [Number(rgb[1]), Number(rgb[2]), Number(rgb[3])];
  const hex = text.replace("#", "");
  if (/^[0-9a-f]{6}$/i.test(hex)) {
    return [0, 2, 4].map((index) => Number.parseInt(hex.slice(index, index + 2), 16));
  }
  return [90, 42, 68];
}

function darken(color, amount) {
  return parseColor(color).map((channel) => Math.round(channel * (1 - amount)));
}

function isFinder(x, y, size) {
  const inTopLeft = x < 7 && y < 7;
  const inTopRight = x >= size - 7 && y < 7;
  const inBottomLeft = x < 7 && y >= size - 7;
  return inTopLeft || inTopRight || inBottomLeft;
}

function drawFinder(context, x, y, cell, color) {
  context.fillStyle = color;
  context.fillRect(x, y, cell * 7, cell * 7);
  context.fillStyle = "#f7f1f6";
  context.fillRect(x + cell, y + cell, cell * 5, cell * 5);
  context.fillStyle = color;
  context.fillRect(x + cell * 2, y + cell * 2, cell * 3, cell * 3);
}

export function drawQr(canvas, matrix, accent, accentStrong, logo) {
  const quiet = 4;
  const size = matrix.size + quiet * 2;
  const pixels = 12;
  canvas.width = size * pixels;
  canvas.height = size * pixels;
  const context = canvas.getContext("2d");
  context.fillStyle = "#f7f1f6";
  context.fillRect(0, 0, canvas.width, canvas.height);
  const module = `rgb(${darken(accent, 0.55).join(",")})`;
  const finder = `rgb(${darken(accentStrong, 0.28).join(",")})`;
  const logoStart = Math.floor(matrix.size / 2) - 2;
  const logoEnd = logoStart + 5;
  for (let y = 0; y < matrix.size; y += 1) {
    for (let x = 0; x < matrix.size; x += 1) {
      if (!matrix.modules[y * matrix.size + x]) continue;
      if (isFinder(x, y, matrix.size)) continue;
      if (x >= logoStart && x < logoEnd && y >= logoStart && y < logoEnd) continue;
      const left = (x + quiet) * pixels + 1.2;
      const top = (y + quiet) * pixels + 1.2;
      context.fillStyle = module;
      context.fillRect(left, top, pixels - 2.4, pixels - 2.4);
    }
  }
  drawFinder(context, quiet * pixels, quiet * pixels, pixels, finder);
  drawFinder(context, (quiet + matrix.size - 7) * pixels, quiet * pixels, pixels, finder);
  drawFinder(context, quiet * pixels, (quiet + matrix.size - 7) * pixels, pixels, finder);
  if (logo) {
    const logoSize = pixels * 5;
    const logoX = (quiet + logoStart) * pixels;
    const logoY = (quiet + logoStart) * pixels;
    context.fillStyle = "#f7f1f6";
    context.fillRect(logoX, logoY, logoSize, logoSize);
    context.drawImage(logo, logoX + 4, logoY + 4, logoSize - 8, logoSize - 8);
  }
}

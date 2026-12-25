const KINDS = {
  rose: "petals",
  lavender: "petals",
  ocean: "bubbles",
  sunset: "rays",
  forest: "leaves",
  midnight: "stars",
  aurora: "aurora",
  cyber: "grid",
  ember: "embers",
  neon: "grid",
  synthwave: "synthwave",
  frost: "snow",
  gold: "dust",
  wine: "mist",
  mint: "pollen",
  moon: "moon",
  copper: "sparks",
  "corsair-rgb": "rgb",
};

const canvas = document.querySelector("#atmosphere");
const context = canvas?.getContext("2d");
const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

let themeId = "rose";
let particles = [];
let frame = 0;
let width = 0;
let height = 0;
let running = false;
let energy = 0;

export function setAtmospherePulse(value) {
  energy = Math.min(1, Math.max(0, Number(value) || 0));
}

function resize() {
  if (!canvas || !context) return false;
  const rect = canvas.getBoundingClientRect();
  const nextWidth = Math.max(1, Math.floor(rect.width || window.innerWidth));
  const nextHeight = Math.max(1, Math.floor(rect.height || window.innerHeight));
  if (nextWidth === width && nextHeight === height && canvas.width > 1) return false;
  const ratio = Math.min(window.devicePixelRatio || 1, 2);
  width = nextWidth;
  height = nextHeight;
  canvas.width = Math.max(1, Math.floor(width * ratio));
  canvas.height = Math.max(1, Math.floor(height * ratio));
  context.setTransform(ratio, 0, 0, ratio, 0, 0);
  return true;
}

function seed(count, factory) {
  particles = Array.from({ length: count }, (_, index) => factory(index));
}

function rebuild() {
  const kind = KINDS[themeId] || "petals";
  if (kind === "petals") {
    seed(28, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 7 + Math.random() * 9,
      vx: 0.15 + Math.random() * 0.25,
      vy: 0.25 + Math.random() * 0.35,
      spin: Math.random() * Math.PI,
    }));
  } else if (kind === "bubbles") {
    seed(22, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 6 + Math.random() * 14,
      vy: 0.2 + Math.random() * 0.35,
    }));
  } else if (kind === "leaves") {
    seed(14, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 6 + Math.random() * 6,
      vx: 0.2 + Math.random() * 0.3,
      vy: 0.18 + Math.random() * 0.28,
      spin: Math.random() * Math.PI,
    }));
  } else if (kind === "stars") {
    seed(42, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 0.6 + Math.random() * 1.6,
      phase: Math.random() * Math.PI * 2,
    }));
  } else if (kind === "embers") {
    seed(22, () => ({
      x: Math.random() * width,
      y: height + Math.random() * 40,
      r: 1.2 + Math.random() * 2.2,
      vy: 0.35 + Math.random() * 0.55,
      vx: -0.15 + Math.random() * 0.3,
    }));
  } else if (kind === "rgb") {
    seed(26, (index) => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 1.1 + Math.random() * 1.8,
      phase: Math.random() * Math.PI * 2,
      hue: (index * 37) % 360,
      driftX: 10 + Math.random() * 18,
      driftY: 12 + Math.random() * 20,
    }));
  } else if (kind === "snow") {
    seed(38, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 1.1 + Math.random() * 2.2,
      vx: -0.08 + Math.random() * 0.18,
      vy: 0.22 + Math.random() * 0.38,
      phase: Math.random() * Math.PI * 2,
    }));
  } else if (kind === "dust") {
    seed(32, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 0.8 + Math.random() * 1.6,
      vx: -0.08 + Math.random() * 0.16,
      vy: 0.12 + Math.random() * 0.22,
      phase: Math.random() * Math.PI * 2,
    }));
  } else if (kind === "pollen") {
    seed(26, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 1.4 + Math.random() * 2.4,
      vx: 0.08 + Math.random() * 0.18,
      vy: 0.1 + Math.random() * 0.18,
      phase: Math.random() * Math.PI * 2,
    }));
  } else if (kind === "sparks") {
    seed(24, () => ({
      x: Math.random() * width,
      y: height + Math.random() * 40,
      r: 1.1 + Math.random() * 2,
      vy: 0.28 + Math.random() * 0.48,
      vx: -0.12 + Math.random() * 0.24,
      phase: Math.random() * Math.PI * 2,
    }));
  } else if (kind === "moon") {
    seed(36, () => ({
      x: Math.random() * width,
      y: Math.random() * height,
      r: 0.6 + Math.random() * 1.5,
      phase: Math.random() * Math.PI * 2,
    }));
  } else {
    particles = [];
  }
}

function accent() {
  return getComputedStyle(document.querySelector(".app")).getPropertyValue("--accent-strong").trim() || "#d985a6";
}

function second() {
  return getComputedStyle(document.querySelector(".app")).getPropertyValue("--accent-2").trim() || "#855aa5";
}

function draw(time) {
  if (!context) return;
  context.clearRect(0, 0, width, height);
  const kind = KINDS[themeId] || "petals";
  const color = accent();
  const other = second();
  const boost = reduceMotion.matches ? 0 : energy;

  if (kind === "rays") {
    const cx = width * 0.82;
    const cy = -20;
    for (let i = 0; i < 8; i += 1) {
      const angle = -0.9 + i * 0.18 + Math.sin(time / 4000 + i) * 0.04;
      context.beginPath();
      context.moveTo(cx, cy);
      context.lineTo(cx + Math.cos(angle) * height * 1.3, cy + Math.sin(angle) * height * 1.3);
      context.strokeStyle = `rgba(255, 176, 120, ${(0.2 + boost * 0.2).toFixed(3)})`;
      context.lineWidth = 18 + boost * 10;
      context.stroke();
    }
  }

  if (kind === "rgb") {
    const wash = context.createLinearGradient(0, 0, width, height);
    wash.addColorStop(0, "rgba(48, 16, 42, 0.55)");
    wash.addColorStop(0.5, "rgba(16, 14, 28, 0.28)");
    wash.addColorStop(1, "rgba(18, 22, 48, 0.5)");
    context.fillStyle = wash;
    context.fillRect(0, 0, width, height);

    context.save();
    context.translate(width / 2, height / 2);
    context.rotate((18 * Math.PI) / 180);
    const travel = width + 920;
    for (let band = 0; band < 4; band += 1) {
      const bandWidth = 220 + band * 18;
      const duration = 7800 + band * 900;
      const progress = reduceMotion.matches ? 0.28 + band * 0.12 : ((time / duration) + band * 0.23) % 1;
      const x = -travel / 2 + progress * travel;
      const gradient = context.createLinearGradient(x, 0, x + bandWidth, 0);
      const hues = [348, 28, 52, 142, 186, 222, 278, 322];
      gradient.addColorStop(0, "rgba(0, 0, 0, 0)");
      for (let stop = 0; stop < hues.length; stop += 1) {
        const hue = (hues[(stop + band) % hues.length] + (reduceMotion.matches ? 0 : time / 40)) % 360;
        gradient.addColorStop(0.12 + stop * 0.1, `hsla(${hue}, 92%, 62%, 0.22)`);
      }
      gradient.addColorStop(1, "rgba(0, 0, 0, 0)");
      context.fillStyle = gradient;
      context.globalAlpha = 0.82 + boost * 0.18;
      context.fillRect(x, -height, bandWidth, height * 2.2);
    }
    context.restore();
    context.globalAlpha = 1;
  }

  if (kind === "grid" || kind === "synthwave") {
    context.strokeStyle = kind === "synthwave" ? "rgba(255, 92, 200, 0.28)" : "rgba(53, 231, 255, 0.24)";
    context.lineWidth = 1 + boost * 0.8;
    context.globalAlpha = 0.8 + boost * 0.2;
    const horizon = height * 0.62;
    for (let x = -width; x < width * 2; x += 46) {
      context.beginPath();
      context.moveTo(width / 2, horizon);
      context.lineTo(x + ((time / 40) % 46), height);
      context.stroke();
    }
    for (let y = horizon; y < height; y += 28) {
      const offset = ((time / 30) % 28);
      context.beginPath();
      context.moveTo(0, y + offset);
      context.lineTo(width, y + offset);
      context.stroke();
    }
    context.globalAlpha = 1;
    if (kind === "synthwave") {
      context.beginPath();
      context.fillStyle = "rgba(255, 184, 107, 0.18)";
      context.arc(width * 0.5, horizon - 10, 70, Math.PI, 0);
      context.fill();
    }
  }

  if (kind === "aurora") {
    for (let i = 0; i < 3; i += 1) {
      context.beginPath();
      for (let x = 0; x <= width; x += 16) {
        const y = 80 + i * 46 + Math.sin(x / 90 + time / 1400 + i) * 18;
        if (x === 0) context.moveTo(x, y);
        else context.lineTo(x, y);
      }
      context.strokeStyle = i === 1 ? other : color;
      context.globalAlpha = 0.3 + boost * 0.26;
      context.lineWidth = 16 + boost * 8;
      context.stroke();
      context.globalAlpha = 1;
    }
  }

  if (kind === "mist") {
    for (let i = 0; i < 3; i += 1) {
      const drift = reduceMotion.matches ? 0 : Math.sin(time / 2800 + i) * 28;
      const y = height * (0.28 + i * 0.22);
      const wash = context.createLinearGradient(0, y - 70, 0, y + 70);
      wash.addColorStop(0, "rgba(0, 0, 0, 0)");
      wash.addColorStop(0.5, i === 1 ? "rgba(224, 138, 160, 0.16)" : "rgba(178, 77, 106, 0.12)");
      wash.addColorStop(1, "rgba(0, 0, 0, 0)");
      context.fillStyle = wash;
      context.fillRect(drift - 40, y - 70, width + 80, 140);
    }
  }

  if (kind === "moon") {
    const mx = width * 0.82;
    const my = height * 0.16;
    const glow = context.createRadialGradient(mx, my, 10, mx, my, 96 + boost * 22);
    glow.addColorStop(0, `rgba(220, 230, 255, ${(0.24 + boost * 0.2).toFixed(3)})`);
    glow.addColorStop(1, "rgba(220, 230, 255, 0)");
    context.fillStyle = glow;
    context.beginPath();
    context.arc(mx, my, 96, 0, Math.PI * 2);
    context.fill();
    context.fillStyle = "rgba(236, 242, 255, 0.78)";
    context.beginPath();
    context.arc(mx, my, 26, 0, Math.PI * 2);
    context.fill();
    context.fillStyle = "rgba(16, 20, 28, 0.55)";
    context.beginPath();
    context.arc(mx + 10, my - 4, 22, 0, Math.PI * 2);
    context.fill();
  }

  for (const particle of particles) {
    if (kind === "stars" || kind === "moon") {
      const glow = Math.min(1, 0.3 + boost * 0.3 + Math.sin(time / 700 + particle.phase) * 0.3);
      context.globalAlpha = glow;
      context.fillStyle = kind === "moon" ? "#e8eefc" : "#f4f7ff";
      context.beginPath();
      context.arc(particle.x, particle.y, particle.r, 0, Math.PI * 2);
      context.fill();
      context.globalAlpha = 1;
      continue;
    }
    if (kind === "snow" || kind === "dust" || kind === "pollen" || kind === "sparks") {
      if (!reduceMotion.matches) {
        const sway = Math.sin(time / 1400 + (particle.phase || 0)) * (kind === "snow" ? 0.28 : 0.12);
        particle.x += (particle.vx || 0) + sway;
        particle.y += kind === "dust" || kind === "sparks" ? -(particle.vy || 0) : particle.vy || 0;
        if (particle.y > height + 16) particle.y = -12;
        if (particle.y < -16) particle.y = height + 10;
        if (particle.x > width + 16) particle.x = -10;
        if (particle.x < -16) particle.x = width + 10;
      }
      const twinkle = kind === "dust" || kind === "sparks"
        ? 0.36 + boost * 0.26 + Math.sin(time / 520 + (particle.phase || 0)) * 0.26
        : 0.58 + boost * 0.24;
      context.globalAlpha = twinkle;
      context.fillStyle = kind === "snow"
        ? "#e8f6ff"
        : kind === "dust"
          ? "#f0c56e"
          : kind === "pollen"
            ? color
            : "#e8a06a";
      context.beginPath();
      context.arc(particle.x, particle.y, particle.r, 0, Math.PI * 2);
      context.fill();
      context.globalAlpha = 1;
      continue;
    }
    if (kind === "rgb") {
      const twinkle = Math.min(1, 0.26 + boost * 0.28 + Math.sin(time / 640 + particle.phase) * 0.28);
      const x = particle.x + (reduceMotion.matches ? 0 : Math.sin(time / 1800 + particle.phase) * particle.driftX);
      const y = particle.y + (reduceMotion.matches ? 0 : Math.cos(time / 2100 + particle.phase) * particle.driftY);
      context.globalAlpha = twinkle;
      context.fillStyle = `hsl(${(particle.hue + time / 40) % 360}, 92%, 68%)`;
      context.beginPath();
      context.arc(x, y, particle.r, 0, Math.PI * 2);
      context.fill();
      context.globalAlpha = 1;
      continue;
    }
    if (!reduceMotion.matches) {
      particle.x += particle.vx || 0;
      particle.y += kind === "bubbles" ? -particle.vy : particle.vy || 0;
      particle.spin = (particle.spin || 0) + 0.01;
      if (particle.y > height + 20) particle.y = -16;
      if (particle.y < -20) particle.y = height + 10;
      if (particle.x > width + 20) particle.x = -10;
    }
    context.save();
    context.translate(particle.x, particle.y);
    context.rotate(particle.spin || 0);
    context.globalAlpha = Math.min(0.95, 0.66 + boost * 0.24);
    context.fillStyle = kind === "embers" ? "#ffb347" : color;
    if (kind === "bubbles") {
      context.strokeStyle = color;
      context.lineWidth = 1.2;
      context.beginPath();
      context.arc(0, 0, particle.r, 0, Math.PI * 2);
      context.stroke();
    } else {
      context.beginPath();
      context.ellipse(0, 0, particle.r, particle.r * 0.55, 0, 0, Math.PI * 2);
      context.fill();
    }
    context.restore();
  }
}

function tick(time) {
  if (!running) return;
  if (resize()) rebuild();
  draw(time);
  if (!reduceMotion.matches && !document.hidden) frame = requestAnimationFrame(tick);
}

export function setAtmosphere(nextTheme) {
  themeId = nextTheme || "rose";
  resize();
  rebuild();
  if (!running) {
    running = true;
    frame = requestAnimationFrame(tick);
  } else if (reduceMotion.matches) {
    draw(0);
  }
}

window.addEventListener("resize", () => {
  resize();
  rebuild();
  if (reduceMotion.matches) draw(0);
});

document.addEventListener("visibilitychange", () => {
  if (!document.hidden && running && !reduceMotion.matches) {
    cancelAnimationFrame(frame);
    frame = requestAnimationFrame(tick);
  }
});

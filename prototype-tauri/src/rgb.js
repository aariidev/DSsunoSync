const RGB_COLORS = [
  [255, 36, 76],
  [255, 134, 36],
  [255, 221, 52],
  [64, 230, 112],
  [46, 222, 230],
  [67, 126, 255],
  [166, 76, 255],
  [255, 66, 193],
];

const CYCLE_MS = 8000;
const runners = new WeakMap();

function mixChannel(from, to, amount) {
  return Math.round(from + (to - from) * amount);
}

function colorAt(progress, offset = 0) {
  const wrapped = ((progress + offset) % 1 + 1) % 1;
  const scaled = wrapped * RGB_COLORS.length;
  const index = Math.floor(scaled) % RGB_COLORS.length;
  const amount = scaled - Math.floor(scaled);
  const from = RGB_COLORS[index];
  const to = RGB_COLORS[(index + 1) % RGB_COLORS.length];
  return `rgb(${mixChannel(from[0], to[0], amount)}, ${mixChannel(from[1], to[1], amount)}, ${mixChannel(from[2], to[2], amount)})`;
}

function paintRgb(root, progress) {
  root.style.setProperty("--accent", colorAt(progress, 0));
  root.style.setProperty("--accent-strong", colorAt(progress, 0.12));
  root.style.setProperty("--accent-2", colorAt(progress, 0.38));
  root.style.setProperty("--progress-a", colorAt(progress, 0));
  root.style.setProperty("--progress-b", colorAt(progress, 0.5));
}

export function stopRgbCycle(root) {
  const frame = runners.get(root);
  if (frame) cancelAnimationFrame(frame);
  runners.delete(root);
}

export function startRgbCycle(root) {
  stopRgbCycle(root);
  if (!root) return;
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
    paintRgb(root, 0);
    return;
  }
  const started = performance.now();
  const tick = (now) => {
    if (!root.isConnected) {
      stopRgbCycle(root);
      return;
    }
    if (!document.hidden) paintRgb(root, ((now - started) / CYCLE_MS) % 1);
    runners.set(root, requestAnimationFrame(tick));
  };
  runners.set(root, requestAnimationFrame(tick));
}

export function isRgbTheme(themeId) {
  return themeId === "corsair-rgb";
}

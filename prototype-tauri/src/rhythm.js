const MIN_BEAT = 0.36;
const MAX_BEAT = 0.9;
const DEFAULT_BEAT = 0.5;

function setVar(root, name, value, cache) {
  const rounded = Math.round(value * 1000) / 1000;
  if (cache.get(name) === rounded) return;
  cache.set(name, rounded);
  root.style.setProperty(name, rounded.toFixed(3));
}

export function beatPeriodForLine(line) {
  const starts = (Array.isArray(line?.words) ? line.words : [])
    .map((word) => Number(word?.start))
    .filter(Number.isFinite)
    .sort((a, b) => a - b);
  if (starts.length >= 3) {
    const gaps = [];
    for (let index = 1; index < starts.length; index += 1) {
      const gap = starts[index] - starts[index - 1];
      if (gap >= 0.14 && gap <= 1.4) gaps.push(gap);
    }
    if (gaps.length) {
      gaps.sort((a, b) => a - b);
      let period = gaps[Math.floor(gaps.length / 2)];
      while (period > MAX_BEAT) period /= 2;
      while (period < MIN_BEAT) period *= 2;
      if (Number.isFinite(period)) return Math.min(MAX_BEAT, Math.max(MIN_BEAT, period));
    }
  }
  return DEFAULT_BEAT;
}

export function activeWordForLine(line, position) {
  const words = Array.isArray(line?.words) ? line.words : [];
  if (!words.length) return { index: line ? 0 : -1, progress: 0 };
  for (let index = 0; index < words.length; index += 1) {
    const word = words[index];
    if (position >= word.start && position < word.end) {
      const span = Math.max(0.05, word.end - word.start);
      return { index, progress: Math.min(1, Math.max(0, (position - word.start) / span)) };
    }
  }
  return { index: -1, progress: 0 };
}

export function lineForPosition(lines, position) {
  if (!Array.isArray(lines) || !lines.length) return null;
  for (let index = 0; index < lines.length; index += 1) {
    const line = lines[index];
    const end = line.end > line.start ? line.end : (lines[index + 1]?.start ?? line.start + 4);
    if (position >= line.start && position < end) return { line, index };
  }
  return null;
}

export function createRhythm() {
  return {
    pulse: 0,
    beat: 0,
    word: 0,
    line: 0,
    beatPeriod: DEFAULT_BEAT,
    lineKey: "",
    wordKey: "",
    wordHitAt: -1e9,
    lineHitAt: -1e9,
    lastNow: 0,
  };
}

export function updateRhythm(rhythm, { now, position, playing, line, lineKey, wordIndex }) {
  if (!playing) {
    rhythm.pulse *= 0.82;
    rhythm.beat *= 0.8;
    rhythm.word *= 0.8;
    rhythm.line *= 0.8;
    if (rhythm.pulse < 0.004) {
      rhythm.pulse = 0;
      rhythm.beat = 0;
      rhythm.word = 0;
      rhythm.line = 0;
    }
    rhythm.lineKey = "";
    rhythm.wordKey = "";
    rhythm.lastNow = now;
    return rhythm;
  }

  const key = String(lineKey ?? "");
  if (key !== rhythm.lineKey) {
    rhythm.lineKey = key;
    rhythm.lineHitAt = now;
    rhythm.wordKey = "";
    rhythm.beatPeriod = beatPeriodForLine(line);
  }

  if (Number.isInteger(wordIndex) && wordIndex >= 0) {
    const wordKey = `${key}|${wordIndex}`;
    if (wordKey !== rhythm.wordKey) {
      rhythm.wordKey = wordKey;
      rhythm.wordHitAt = now;
    }
  }

  const period = rhythm.beatPeriod || DEFAULT_BEAT;
  const beatCount = position / period;
  const phase = beatCount - Math.floor(beatCount);
  const bar = Math.floor(beatCount) % 4;
  const beat = Math.exp(-phase * 4.6) * (bar === 0 ? 1 : 0.82);
  const wordAge = Math.max(0, now - rhythm.wordHitAt) / 1000;
  const word = wordAge < 0.6 ? Math.exp(-wordAge * 8) : 0;
  const lineAge = Math.max(0, now - rhythm.lineHitAt) / 1000;
  const lineEnergy = lineAge < 1.3 ? Math.exp(-lineAge * 3.2) : 0;
  const target = Math.min(1, beat * 0.58 + word * 0.4 + lineEnergy * 0.2 + 0.05);

  const dt = Math.min(0.1, Math.max(0, (now - rhythm.lastNow) / 1000));
  rhythm.lastNow = now;
  const smoothing = 1 - Math.exp(-dt / 0.045);
  rhythm.pulse += (target - rhythm.pulse) * smoothing;
  rhythm.beat = beat;
  rhythm.word = word;
  rhythm.line = lineEnergy;
  return rhythm;
}

const caches = new WeakMap();

export function applyRhythmVars(root, rhythm, reduceMotion) {
  if (!root) return;
  let cache = caches.get(root);
  if (!cache) {
    cache = new Map();
    caches.set(root, cache);
  }
  const scale = reduceMotion ? 0 : 1;
  const pulse = rhythm.pulse * scale;
  const beat = rhythm.beat * scale;
  const word = rhythm.word * scale;
  const line = rhythm.line * scale;
  setVar(root, "--beat", pulse, cache);
  setVar(root, "--beat-raw", beat, cache);
  setVar(root, "--beat-word", word, cache);
  setVar(root, "--beat-line", line, cache);

  const time = (rhythm.lastNow || 0) / 1000;
  for (let index = 0; index < 5; index += 1) {
    const center = 1 - Math.abs(index - 2) / 3;
    const wave = 0.5 + 0.5 * Math.sin(time * (5.2 + index * 1.7) + index * 1.9);
    const bar = Math.min(1, 0.14 + beat * (0.5 + center * 0.3) * (0.55 + wave * 0.45) + word * 0.22 * center + line * 0.12);
    setVar(root, `--eq-${index + 1}`, bar * scale + 0.14 * (1 - scale), cache);
  }
}

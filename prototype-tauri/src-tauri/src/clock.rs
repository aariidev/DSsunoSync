use std::time::Instant;

const SNAP_THRESHOLD: f64 = 0.10;
const CORRECTION_HORIZON: f64 = 0.12;
const MAX_CORRECTION_RATE: f64 = 0.30;
const DEADBAND: f64 = 0.005;
const MAX_COMPENSATION: f64 = 0.28;
const MAX_TRUSTED_AGE: f64 = 0.80;

#[derive(Debug)]
pub struct PlaybackClock {
    has_anchor: bool,
    playing: bool,
    anchor_position: f64,
    anchor_at: Instant,
    rate: f64,
    duration: f64,
    last_captured_at_unix_ms: i64,
    smoothed_delay: f64,
}

impl Default for PlaybackClock {
    fn default() -> Self {
        Self {
            has_anchor: false,
            playing: false,
            anchor_position: 0.0,
            anchor_at: Instant::now(),
            rate: 1.0,
            duration: 0.0,
            last_captured_at_unix_ms: 0,
            smoothed_delay: 0.035,
        }
    }
}

impl PlaybackClock {
    pub fn reset(&mut self) {
        *self = Self::default();
    }

    pub fn update(
        &mut self,
        position: f64,
        playing: bool,
        duration: f64,
        captured_at_unix_ms: i64,
    ) {
        if !position.is_finite() {
            return;
        }
        if captured_at_unix_ms > 0
            && self.last_captured_at_unix_ms > 0
            && captured_at_unix_ms + 15 < self.last_captured_at_unix_ms
        {
            return;
        }

        let now = Instant::now();
        self.duration = if duration.is_finite() && duration > 0.0 {
            duration
        } else {
            0.0
        };
        if captured_at_unix_ms > self.last_captured_at_unix_ms {
            self.last_captured_at_unix_ms = captured_at_unix_ms;
        }

        let position = clamp(position, self.duration);
        if !playing {
            self.has_anchor = true;
            self.playing = false;
            self.anchor_position = position;
            self.anchor_at = now;
            self.rate = 1.0;
            return;
        }

        let mut sample = position;
        if captured_at_unix_ms > 0 {
            let now_ms = unix_ms();
            let age_ms = now_ms - captured_at_unix_ms;
            if age_ms >= 0 && (age_ms as f64) <= MAX_TRUSTED_AGE * 1000.0 {
                let age = age_ms as f64 / 1000.0;
                self.smoothed_delay = self.smoothed_delay * 0.65 + age * 0.35;
            }
            sample += self.smoothed_delay.clamp(0.0, MAX_COMPENSATION);
        }
        sample = clamp(sample, self.duration);

        if !self.has_anchor {
            self.anchor(sample, now, 1.0, true);
            return;
        }

        let predicted = self.current_at(now);
        let error = sample - predicted;
        if !self.playing || error.abs() >= SNAP_THRESHOLD {
            self.anchor(sample, now, 1.0, true);
            return;
        }
        if error.abs() <= DEADBAND {
            self.anchor(predicted, now, 1.0, true);
            return;
        }

        let rate =
            1.0 + (error / CORRECTION_HORIZON).clamp(-MAX_CORRECTION_RATE, MAX_CORRECTION_RATE);
        self.anchor(predicted, now, rate, true);
    }

    pub fn position(&self) -> f64 {
        if !self.has_anchor {
            return 0.0;
        }
        let position = if self.playing {
            self.current_at(Instant::now())
        } else {
            self.anchor_position
        };
        clamp(position, self.duration)
    }

    fn anchor(&mut self, position: f64, at: Instant, rate: f64, playing: bool) {
        self.has_anchor = true;
        self.playing = playing;
        self.anchor_position = position;
        self.anchor_at = at;
        self.rate = rate;
    }

    fn current_at(&self, at: Instant) -> f64 {
        self.anchor_position
            + at.saturating_duration_since(self.anchor_at).as_secs_f64() * self.rate
    }
}

fn clamp(position: f64, duration: f64) -> f64 {
    let position = position.max(0.0);
    if duration > 0.0 {
        position.min(duration)
    } else {
        position
    }
}

fn unix_ms() -> i64 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|duration| duration.as_millis() as i64)
        .unwrap_or(0)
}

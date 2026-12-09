//! Optional playful pitch/formant effects applied after the neural denoiser.
//!
//! audio-stretch uses a Signalsmith Stretch phase-vocoder port. Its state and
//! buffers are configured before the live audio stream starts; processing a
//! 10 ms mono frame does not allocate.

use std::sync::Arc;
use std::sync::atomic::{AtomicU8, Ordering::Relaxed};

use audio_stretch::Stretch;
use vidar_dsp::{Denoiser, EQ_BANDS, FRAME_SIZE, Frame, PCM_SCALE, VoiceEq};

const SAMPLE_RATE: f32 = 48_000.0;
const FADE_FRAMES: usize = 5;
const ECHO_SAMPLES: usize = 1_200; // 25 ms.
const GHOST_DELAY_SAMPLES: usize = 11_520; // 240 ms.
const GHOST_TAP_A: usize = 5_760; // 120 ms.
const GHOST_TAP_B: usize = 9_120; // 190 ms.

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
#[repr(u8)]
pub enum VoiceEffect {
    #[default]
    Natural = 0,
    Feminine = 1,
    Demon = 2,
    Robot = 3,
    Alien = 4,
    Ghost = 5,
    Chipmunk = 6,
}

impl VoiceEffect {
    pub fn from_key(key: &str) -> Self {
        match key {
            "female" => Self::Feminine,
            "demon" => Self::Demon,
            "robot" => Self::Robot,
            "alien" => Self::Alien,
            "ghost" => Self::Ghost,
            "chipmunk" => Self::Chipmunk,
            _ => Self::Natural,
        }
    }

    pub const fn key(self) -> &'static str {
        match self {
            Self::Natural => "natural",
            Self::Feminine => "female",
            Self::Demon => "demon",
            Self::Robot => "robot",
            Self::Alien => "alien",
            Self::Ghost => "ghost",
            Self::Chipmunk => "chipmunk",
        }
    }

    pub const fn label(self) -> &'static str {
        match self {
            Self::Natural => "Звичайний",
            Self::Feminine => "Жіночий",
            Self::Demon => "Демонічний",
            Self::Robot => "Робот",
            Self::Alien => "Прибулець",
            Self::Ghost => "Привид",
            Self::Chipmunk => "Бурундук",
        }
    }

    fn transpose_semitones(self) -> f32 {
        match self {
            Self::Natural | Self::Robot => 0.0,
            Self::Feminine => 8.0,
            Self::Demon => -6.0,
            Self::Alien => 5.0,
            Self::Ghost => -2.0,
            Self::Chipmunk => 12.0,
        }
    }

    fn formant_semitones(self) -> f32 {
        match self {
            Self::Natural | Self::Robot => 0.0,
            Self::Feminine => 5.0,
            Self::Demon => -3.0,
            Self::Alien => 7.0,
            Self::Ghost => 2.0,
            Self::Chipmunk => 8.0,
        }
    }

    fn eq_curve(self) -> [f64; EQ_BANDS] {
        match self {
            Self::Natural | Self::Robot => [0.0; EQ_BANDS],
            Self::Feminine => [0.0, -0.5, -1.0, 1.0, 2.0, 1.5, 1.0],
            Self::Demon => [2.5, 2.0, 0.0, -1.5, -2.0, -3.0, -4.0],
            Self::Alien => [0.0, -0.5, 1.0, 1.5, -0.5, 1.0, 1.5],
            Self::Ghost => [1.0, 0.5, -0.5, -1.5, -1.0, -0.5, 0.0],
            Self::Chipmunk => [0.0, -1.0, 0.0, 1.5, 2.5, 3.0, 2.0],
        }
    }
}

/// Cloneable handle shared by the UI and the real-time denoiser wrapper.
#[derive(Clone, Default)]
pub struct VoiceEffectControl {
    mode: Arc<AtomicU8>,
}

impl VoiceEffectControl {
    pub fn new(initial: VoiceEffect) -> Self {
        Self {
            mode: Arc::new(AtomicU8::new(initial as u8)),
        }
    }

    pub fn set(&self, effect: VoiceEffect) {
        self.mode.store(effect as u8, Relaxed);
    }

    pub fn get(&self) -> VoiceEffect {
        match self.mode.load(Relaxed) {
            1 => VoiceEffect::Feminine,
            2 => VoiceEffect::Demon,
            3 => VoiceEffect::Robot,
            4 => VoiceEffect::Alien,
            5 => VoiceEffect::Ghost,
            6 => VoiceEffect::Chipmunk,
            _ => VoiceEffect::Natural,
        }
    }
}

/// Wraps the selected neural model. Natural mode is a transparent pass-through.
pub fn with_voice_effect(
    inner: Box<dyn Denoiser>,
    control: VoiceEffectControl,
) -> Box<dyn Denoiser> {
    Box::new(VoiceEffectDenoiser::new(inner, control))
}

struct VoiceEffectDenoiser {
    inner: Box<dyn Denoiser>,
    control: VoiceEffectControl,
    mode: VoiceEffect,
    fade_out_mode: Option<VoiceEffect>,
    stretch: Stretch,
    effect_latency: usize,
    effect_delay_frames: usize,
    eq: VoiceEq,
    echo: [f32; ECHO_SAMPLES],
    echo_position: usize,
    ghost_delay: Vec<f32>,
    ghost_position: usize,
    ghost_lowpass: f32,
    modulation_phase: f32,
    level_delay: Vec<f64>,
    fade_remaining: usize,
}

impl VoiceEffectDenoiser {
    fn new(inner: Box<dyn Denoiser>, control: VoiceEffectControl) -> Self {
        let mode = control.get();
        let mut stretch = Stretch::new();
        // The cheaper preset reduces work and keeps all setup allocations off the
        // audio thread. Split computation is disabled to avoid adding its extra hop
        // to the already fixed phase-vocoder latency.
        stretch.preset_cheaper(1, SAMPLE_RATE, false);
        configure_stretch(&mut stretch, mode);
        let effect_latency = stretch.output_latency();
        let effect_delay_frames = effect_latency.div_ceil(FRAME_SIZE);

        let mut eq = VoiceEq::new(f64::from(SAMPLE_RATE));
        eq.set_gains(mode.eq_curve());

        Self {
            inner,
            control,
            mode,
            fade_out_mode: None,
            stretch,
            effect_latency,
            effect_delay_frames,
            eq,
            echo: [0.0; ECHO_SAMPLES],
            echo_position: 0,
            ghost_delay: vec![0.0; GHOST_DELAY_SAMPLES],
            ghost_position: 0,
            ghost_lowpass: 0.0,
            modulation_phase: 0.0,
            level_delay: vec![-100.0; effect_delay_frames],
            fade_remaining: if mode == VoiceEffect::Natural {
                0
            } else {
                FADE_FRAMES
            },
        }
    }

    fn switch_mode(&mut self, next: VoiceEffect) {
        if next == self.mode {
            return;
        }

        if next == VoiceEffect::Natural && self.mode != VoiceEffect::Natural {
            // Keep the previous effect state alive for a short fade-out.
            self.fade_out_mode = Some(self.mode);
            self.mode = VoiceEffect::Natural;
            self.fade_remaining = FADE_FRAMES;
            self.level_delay.fill(-100.0);
            return;
        }

        self.fade_out_mode = None;
        self.mode = next;
        configure_stretch(&mut self.stretch, next);
        self.stretch.reset();
        self.eq.set_gains(next.eq_curve());
        self.echo.fill(0.0);
        self.echo_position = 0;
        self.ghost_delay.fill(0.0);
        self.ghost_position = 0;
        self.ghost_lowpass = 0.0;
        self.modulation_phase = 0.0;
        self.level_delay.fill(-100.0);
        self.fade_remaining = if next == VoiceEffect::Natural {
            0
        } else {
            FADE_FRAMES
        };
    }

    fn process_demon_stage(&mut self, frame: &mut Frame) {
        const NORMALIZE: f32 = 1.0 / PCM_SCALE;
        const FEEDBACK: f32 = 0.22;
        const WET: f32 = 0.14;
        let denominator = 1.55_f32.tanh();

        for sample in frame.iter_mut() {
            let input = (*sample * NORMALIZE).clamp(-2.0, 2.0);
            let saturated = (input * 1.55).tanh() / denominator;
            let delayed = self.echo[self.echo_position];
            let output = (saturated + delayed * WET).clamp(-1.0, 1.0);
            self.echo[self.echo_position] = (saturated + delayed * FEEDBACK).clamp(-1.0, 1.0);
            self.echo_position = (self.echo_position + 1) % ECHO_SAMPLES;
            *sample = output * PCM_SCALE;
        }
    }

    /// Metallic ring-modulated voice. All phase state is retained between 10 ms frames.
    fn process_robot_stage(&mut self, frame: &mut Frame) {
        const NORMALIZE: f32 = 1.0 / PCM_SCALE;
        const CARRIER_HZ: f32 = 38.0;
        const WET: f32 = 0.82;
        const TWO_PI: f32 = std::f32::consts::TAU;

        for sample in frame.iter_mut() {
            let input = (*sample * NORMALIZE).clamp(-1.5, 1.5);
            let carrier = self.modulation_phase.sin();
            let ring_modulated = input * carrier;
            let mixed = input * (1.0 - WET) + ring_modulated * WET;
            *sample = (mixed * 1.12).tanh() / 1.12_f32.tanh() * PCM_SCALE;

            self.modulation_phase += TWO_PI * CARRIER_HZ / SAMPLE_RATE;
            if self.modulation_phase >= TWO_PI {
                self.modulation_phase -= TWO_PI;
            }
        }
    }

    /// Strange alien wobble: a shifted voice with gentle cyclic modulation.
    fn process_alien_stage(&mut self, frame: &mut Frame) {
        const MODULATION_HZ: f32 = 4.6;
        const DEPTH: f32 = 0.18;
        const TWO_PI: f32 = std::f32::consts::TAU;

        for sample in frame.iter_mut() {
            let lfo = self.modulation_phase.sin();
            let gain = 0.88 + (lfo + 1.0) * 0.5 * DEPTH;
            *sample *= gain;

            self.modulation_phase += TWO_PI * MODULATION_HZ / SAMPLE_RATE;
            if self.modulation_phase >= TWO_PI {
                self.modulation_phase -= TWO_PI;
            }
        }
    }

    /// Soft multi-tap echo gives the shifted voice a distant, spectral tail.
    fn process_ghost_stage(&mut self, frame: &mut Frame) {
        const NORMALIZE: f32 = 1.0 / PCM_SCALE;
        const FEEDBACK: f32 = 0.42;
        const WET: f32 = 0.30;

        for sample in frame.iter_mut() {
            let input = (*sample * NORMALIZE).clamp(-1.5, 1.5);
            let len = self.ghost_delay.len();
            let tap_a_index =
                (self.ghost_position + len - GHOST_TAP_A) % len;
            let tap_b_index =
                (self.ghost_position + len - GHOST_TAP_B) % len;
            let taps = self.ghost_delay[tap_a_index] * 0.62
                + self.ghost_delay[tap_b_index] * 0.38;

            // A one-pole low-pass in the feedback path keeps repeats soft.
            self.ghost_lowpass += (taps - self.ghost_lowpass) * 0.24;
            self.ghost_delay[self.ghost_position] =
                (input + self.ghost_lowpass * FEEDBACK).clamp(-1.0, 1.0);

            let output = (input * (1.0 - WET) + taps * WET).clamp(-1.0, 1.0);
            *sample = output * PCM_SCALE;
            self.ghost_position = (self.ghost_position + 1) % len;
        }
    }

    /// Bright, high-pitched cartoon timbre with gentle peak softening.
    fn process_chipmunk_stage(&mut self, frame: &mut Frame) {
        const NORMALIZE: f32 = 1.0 / PCM_SCALE;
        let denominator = 1.18_f32.tanh();

        for sample in frame.iter_mut() {
            let input = (*sample * NORMALIZE).clamp(-2.0, 2.0);
            *sample = ((input * 1.18).tanh() / denominator) * PCM_SCALE;
        }
    }

    fn process_effect(&mut self, frame: &mut Frame, effect: VoiceEffect) {
        let dry = *frame;
        self.stretch
            .process_interleaved(&dry, FRAME_SIZE, frame, FRAME_SIZE);
        self.eq.process(frame);
        match effect {
            VoiceEffect::Demon => self.process_demon_stage(frame),
            VoiceEffect::Robot => self.process_robot_stage(frame),
            VoiceEffect::Alien => self.process_alien_stage(frame),
            VoiceEffect::Ghost => self.process_ghost_stage(frame),
            VoiceEffect::Chipmunk => self.process_chipmunk_stage(frame),
            VoiceEffect::Natural | VoiceEffect::Feminine => {}
        }
    }

    fn effect_is_audible(&self) -> bool {
        self.control.get() != VoiceEffect::Natural || self.fade_out_mode.is_some()
    }
}

fn configure_stretch(stretch: &mut Stretch, effect: VoiceEffect) {
    stretch.set_transpose_semitones(effect.transpose_semitones(), 0.0);
    stretch.set_formant_semitones(effect.formant_semitones(), true);
}

impl Denoiser for VoiceEffectDenoiser {
    fn process_frame(&mut self, frame: &mut Frame) -> f64 {
        let speech_probability = self.inner.process_frame(frame);
        self.switch_mode(self.control.get());

        if self.mode == VoiceEffect::Natural {
            if let Some(fade_from) = self.fade_out_mode {
                let dry = *frame;
                let mut effected = dry;
                self.process_effect(&mut effected, fade_from);
                let wet_mix = self.fade_remaining as f32 / FADE_FRAMES as f32;
                for (output, (original, shaped)) in
                    frame.iter_mut().zip(dry.into_iter().zip(effected))
                {
                    *output = original * (1.0 - wet_mix) + shaped * wet_mix;
                }
                self.fade_remaining = self.fade_remaining.saturating_sub(1);
                if self.fade_remaining == 0 {
                    self.fade_out_mode = None;
                    self.stretch.reset();
                    self.eq.set_gains([0.0; EQ_BANDS]);
                    self.echo.fill(0.0);
                    self.echo_position = 0;
                    self.ghost_delay.fill(0.0);
                    self.ghost_position = 0;
                    self.ghost_lowpass = 0.0;
                    self.modulation_phase = 0.0;
                }
            }
            return speech_probability;
        }

        let dry = *frame;
        let mut effected = dry;
        self.process_effect(&mut effected, self.mode);

        let mix = if self.fade_remaining == 0 {
            1.0
        } else {
            let progress = FADE_FRAMES - self.fade_remaining + 1;
            self.fade_remaining -= 1;
            progress as f32 / FADE_FRAMES as f32
        };
        for (output, (original, shaped)) in frame.iter_mut().zip(dry.into_iter().zip(effected)) {
            *output = original * (1.0 - mix) + shaped * mix;
        }

        speech_probability
    }

    fn align_level(&mut self, level_db: f64) -> f64 {
        let aligned = self.inner.align_level(level_db);
        if !self.effect_is_audible() || self.level_delay.is_empty() {
            return aligned;
        }

        let output = self.level_delay[0];
        self.level_delay.copy_within(1.., 0);
        let last = self.level_delay.len() - 1;
        self.level_delay[last] = aligned;
        output
    }

    fn delay_samples(&self) -> usize {
        self.inner.delay_samples()
            + if self.effect_is_audible() {
                self.effect_latency
            } else {
                0
            }
    }

    fn reset(&mut self) {
        self.inner.reset();
        self.stretch.reset();
        self.eq.reset();
        self.echo.fill(0.0);
        self.echo_position = 0;
        self.ghost_delay.fill(0.0);
        self.ghost_position = 0;
        self.ghost_lowpass = 0.0;
        self.modulation_phase = 0.0;
        self.level_delay.fill(-100.0);
        self.fade_out_mode = None;
        self.fade_remaining = if self.mode == VoiceEffect::Natural {
            0
        } else {
            FADE_FRAMES
        };
    }

    fn name(&self) -> &'static str {
        self.inner.name()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use vidar_dsp::{Frame, PCM_SCALE};

    struct Passthrough;

    impl Denoiser for Passthrough {
        fn process_frame(&mut self, _frame: &mut Frame) -> f64 {
            0.95
        }
        fn delay_samples(&self) -> usize {
            2_400
        }
        fn reset(&mut self) {}
        fn name(&self) -> &'static str {
            "test-model"
        }
    }

    #[test]
    fn voice_effects_have_distinct_pitch_and_formant_profiles() {
        assert_eq!(VoiceEffect::Feminine.transpose_semitones(), 8.0);
        assert_eq!(VoiceEffect::Feminine.formant_semitones(), 5.0);
        assert_eq!(VoiceEffect::Demon.transpose_semitones(), -6.0);
        assert_eq!(VoiceEffect::Demon.formant_semitones(), -3.0);
        assert_eq!(VoiceEffect::Robot.transpose_semitones(), 0.0);
        assert_eq!(VoiceEffect::Alien.transpose_semitones(), 5.0);
        assert_eq!(VoiceEffect::Ghost.transpose_semitones(), -2.0);
        assert_eq!(VoiceEffect::Chipmunk.transpose_semitones(), 12.0);
    }

    #[test]
    fn every_effect_key_round_trips_through_preferences() {
        for effect in [
            VoiceEffect::Natural,
            VoiceEffect::Feminine,
            VoiceEffect::Demon,
            VoiceEffect::Robot,
            VoiceEffect::Alien,
            VoiceEffect::Ghost,
            VoiceEffect::Chipmunk,
        ] {
            assert_eq!(VoiceEffect::from_key(effect.key()), effect);
            let control = VoiceEffectControl::new(effect);
            assert_eq!(control.get(), effect);
        }
    }

    #[test]
    fn natural_mode_is_transparent_and_adds_no_delay() {
        let control = VoiceEffectControl::new(VoiceEffect::Natural);
        let mut model = with_voice_effect(Box::new(Passthrough), control);
        let mut frame = [0.25 * PCM_SCALE; FRAME_SIZE];
        let before = frame;
        assert_eq!(model.process_frame(&mut frame), 0.95);
        assert_eq!(frame, before);
        assert_eq!(model.delay_samples(), 2_400);
        assert_eq!(model.name(), "test-model");
    }

    #[test]
    fn playful_effects_are_finite_and_report_their_latency() {
        for effect in [
            VoiceEffect::Feminine,
            VoiceEffect::Demon,
            VoiceEffect::Robot,
            VoiceEffect::Alien,
            VoiceEffect::Ghost,
            VoiceEffect::Chipmunk,
        ] {
            let control = VoiceEffectControl::new(effect);
            let mut model = with_voice_effect(Box::new(Passthrough), control);
            let effect_latency = model.delay_samples() - 2_400;
            assert!(effect_latency > 0);
            assert!(effect_latency <= 2_880);

            for frame_index in 0..100 {
                let mut frame = [0.0; FRAME_SIZE];
                for (i, sample) in frame.iter_mut().enumerate() {
                    let t = (frame_index * FRAME_SIZE + i) as f32 / SAMPLE_RATE;
                    *sample = (2.0 * std::f32::consts::PI * 180.0 * t).sin() * PCM_SCALE * 0.4;
                }
                model.process_frame(&mut frame);
                assert!(frame.iter().all(|sample| sample.is_finite()));
            }
        }
    }

    #[test]
    fn switching_back_to_natural_removes_effect_latency_after_fade() {
        let control = VoiceEffectControl::new(VoiceEffect::Feminine);
        let mut model = with_voice_effect(Box::new(Passthrough), control.clone());
        assert!(model.delay_samples() > 2_400);
        control.set(VoiceEffect::Natural);

        for _ in 0..FADE_FRAMES {
            let mut frame = [0.25 * PCM_SCALE; FRAME_SIZE];
            model.process_frame(&mut frame);
            assert!(frame.iter().all(|sample| sample.is_finite()));
        }
        assert_eq!(model.delay_samples(), 2_400);
    }
}

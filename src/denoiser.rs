//! CPU-only RNNoise adapter for Vidar's frame-based DSP interface.
//!
//! Vidar passes 480-sample, 48 kHz frames scaled to the i16 amplitude range.
//! nnnoiseless uses the same input convention and runs entirely in Rust.

use nnnoiseless::DenoiseState;
use vidar_dsp::{Denoiser, FRAME_SIZE, Frame};

pub struct RnNoiseDenoiser {
    state: Box<DenoiseState<'static>>,
    input: Frame,
    output: Frame,
}

impl RnNoiseDenoiser {
    pub fn new() -> Self {
        let mut denoiser = Self {
            state: DenoiseState::new(),
            input: [0.0; FRAME_SIZE],
            output: [0.0; FRAME_SIZE],
        };
        denoiser.warm_up();
        denoiser
    }

    // Run lazy initialization before the real-time audio thread starts.
    fn warm_up(&mut self) {
        self.input.fill(0.0);
        self.output.fill(0.0);
        for _ in 0..8 {
            self.state
                .process_frame(&mut self.output[..], &self.input[..]);
        }
    }
}

impl Default for RnNoiseDenoiser {
    fn default() -> Self {
        Self::new()
    }
}

impl Denoiser for RnNoiseDenoiser {
    fn process_frame(&mut self, frame: &mut Frame) -> f64 {
        self.input.copy_from_slice(frame);
        let probability = self
            .state
            .process_frame(&mut self.output[..], &self.input[..]);
        frame.copy_from_slice(&self.output);

        if probability.is_finite() {
            f64::from(probability.clamp(0.0, 1.0))
        } else {
            0.0
        }
    }

    // Match the two-frame RNNoise delay measured in Vidar's reference implementation.
    fn delay_samples(&self) -> usize {
        2 * FRAME_SIZE
    }

    fn reset(&mut self) {
        self.state = DenoiseState::new();
        self.warm_up();
    }

    fn name(&self) -> &'static str {
        "rnnoise"
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn silence_stays_finite_and_silent() {
        let mut denoiser = RnNoiseDenoiser::new();
        let mut frame = [0.0; FRAME_SIZE];

        for _ in 0..20 {
            let probability = denoiser.process_frame(&mut frame);
            assert!(probability.is_finite());
            assert!((0.0..=1.0).contains(&probability));
            assert!(frame.iter().all(|sample| sample.is_finite()));
            assert!(frame.iter().all(|sample| sample.abs() < 1e-6));
        }
    }
}

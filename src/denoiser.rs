//! Preferred DPDFNet denoiser with an explicit RNNoise fallback.
//!
//! DPDFNet and its ONNX Runtime are loaded locally. No network access is performed at runtime.

use vidar_denoise::{DenoiseSpec, Engine as DenoiseEngine, create_with_fallback};
use vidar_dsp::Denoiser;

pub struct DenoiserSelection {
    pub processor: Box<dyn Denoiser>,
    pub label: &'static str,
    pub warning: Option<String>,
}

fn preferred_spec() -> DenoiseSpec {
    DenoiseSpec {
        engine: DenoiseEngine::DpdfNet,
        dpdfnet_vad: "spectral".to_owned(),
        dpdfnet_model: "dpdfnet2_48khz_hr".to_owned(),
        // Keep some of the original spectrum in every bin. This is a speech-first
        // compromise: strong suppression remains, but quiet consonants are less
        // likely to be completely erased by the model.
        dpdfnet_attn_limit_db: Some(15.0),
        ..DenoiseSpec::default()
    }
}

pub fn create_preferred_denoiser() -> Result<DenoiserSelection, String> {
    let (processor, active_engine, errors) = create_with_fallback(&preferred_spec());

    let processor = processor.ok_or_else(|| {
        let details = errors
            .iter()
            .map(ToString::to_string)
            .collect::<Vec<_>>()
            .join("; ");
        format!("Не вдалося запустити DPDFNet або резервну RNNoise: {details}")
    })?;

    match active_engine {
        Some(DenoiseEngine::DpdfNet) => Ok(DenoiserSelection {
            processor,
            label: "DPDFNet Voice HD",
            warning: None,
        }),
        Some(DenoiseEngine::RnNoise) => {
            let reason = errors
                .first()
                .map(ToString::to_string)
                .unwrap_or_else(|| "невідома помилка завантаження DPDFNet".to_owned());
            Ok(DenoiserSelection {
                processor,
                label: "RNNoise — резервний режим",
                warning: Some(format!(
                    "DPDFNet не запустилася ({reason}). Працює легша резервна модель RNNoise."
                )),
            })
        }
        Some(other) => Err(format!(
            "Отримано непідтримувану модель шумозаглушення: {}",
            other.as_str()
        )),
        None => Err("Аудіомодель не була створена.".to_owned()),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::PathBuf;

    #[test]
    fn preferred_model_is_dpdfnet_with_spectral_vad() {
        let spec = preferred_spec();
        assert_eq!(spec.engine, DenoiseEngine::DpdfNet);
        assert_eq!(spec.dpdfnet_vad, "spectral");
        assert_eq!(spec.dpdfnet_model, "dpdfnet2_48khz_hr");
        assert_eq!(spec.dpdfnet_attn_limit_db, Some(15.0));
    }

    /// Loads the real ONNX model and runtime, then runs actual audio frames through it.
    /// This is intentionally ignored during ordinary local tests because it needs the
    /// staged runtime files prepared by scripts/prepare-runtime.ps1.
    #[test]
    #[ignore = "requires staged DPDFNet ONNX model and ONNX Runtime DLL"]
    fn dpdfnet_runtime_loads_and_processes_audio_frames() {
        let model_dir = std::env::var_os("VIDAR_MODELS_DIR")
            .map(PathBuf::from)
            .expect("VIDAR_MODELS_DIR must point to the staged models directory");
        let runtime_dll = std::env::var_os("ORT_DYLIB_PATH")
            .map(PathBuf::from)
            .expect("ORT_DYLIB_PATH must point to the staged onnxruntime.dll");

        assert!(
            model_dir.join("dpdfnet2_48khz_hr.onnx").is_file(),
            "DPDFNet Voice HD model is missing from {}",
            model_dir.display()
        );
        assert!(
            runtime_dll.is_file(),
            "ONNX Runtime DLL is missing at {}",
            runtime_dll.display()
        );

        let mut spec = preferred_spec();
        spec.model_dirs.push(model_dir);
        let (processor, active_engine, errors) = create_with_fallback(&spec);

        assert_eq!(
            active_engine,
            Some(DenoiseEngine::DpdfNet),
            "DPDFNet failed to load; fallback errors: {errors:?}"
        );
        assert!(
            errors.is_empty(),
            "Unexpected errors while creating DPDFNet: {errors:?}"
        );

        let mut processor = processor.expect("DPDFNet processor must be available");
        for frame_index in 0..12 {
            let mut frame = [0.0_f32; 480];
            for (sample_index, sample) in frame.iter_mut().enumerate() {
                let t = (frame_index * 480 + sample_index) as f32;
                *sample = 2_500.0 * (t * 0.013).sin() + 300.0 * (t * 0.071).sin();
            }

            let speech_probability = processor.process_frame(&mut frame);
            assert!(
                speech_probability.is_finite(),
                "DPDFNet returned a non-finite speech probability"
            );
            assert!(
                frame.iter().all(|sample| sample.is_finite()),
                "DPDFNet produced non-finite audio samples"
            );
        }
    }
}

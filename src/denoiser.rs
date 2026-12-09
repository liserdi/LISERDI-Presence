//! Preferred DPDFNet denoiser with an explicit RNNoise fallback.
//!
//! DPDFNet and its ONNX Runtime are loaded locally. No network access is performed at runtime.

use vidar_denoise::{
    create_with_fallback, DenoiseSpec, Engine as DenoiseEngine,
};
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

    #[test]
    fn preferred_model_is_dpdfnet_with_spectral_vad() {
        let spec = preferred_spec();
        assert_eq!(spec.engine, DenoiseEngine::DpdfNet);
        assert_eq!(spec.dpdfnet_vad, "spectral");
        assert_eq!(spec.dpdfnet_model, "dpdfnet2_48khz_hr");
    }
}

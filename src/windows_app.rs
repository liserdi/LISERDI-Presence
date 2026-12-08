//! Minimal Windows UI and audio lifecycle. No updater, telemetry or audio recording.

use std::time::Duration;

use eframe::egui::{self, Color32, RichText};
use vidar_audio::{Engine, EngineConfig, Health};
use vidar_config::{Config, EngineSettings};
use vidar_win::router::{best_physical_mic, cable_render};
use vidar_win::{AudioSystem, Endpoint, Flow, WinAudio};

use crate::denoiser::RnNoiseDenoiser;

pub struct LiserdiVoice {
    engine: Option<Engine>,
    status: String,
    status_is_error: bool,
}

impl Default for LiserdiVoice {
    fn default() -> Self {
        Self {
            engine: None,
            status: "Готово. Натисни кнопку, щоб очистити звук мікрофона.".into(),
            status_is_error: false,
        }
    }
}

impl LiserdiVoice {
    fn toggle_processing(&mut self) {
        if let Some(engine) = self.engine.take() {
            engine.stop();
            self.status = "Обробку вимкнено.".into();
            self.status_is_error = false;
            return;
        }

        match start_engine() {
            Ok((engine, status)) => {
                self.engine = Some(engine);
                self.status = status;
                self.status_is_error = false;
            }
            Err(error) => {
                self.status = error;
                self.status_is_error = true;
            }
        }
    }

    fn refresh_health(&mut self) {
        let Some(engine) = self.engine.as_ref() else {
            return;
        };

        let message = match engine.health() {
            Health::Running => None,
            Health::Stalled => Some("Аудіопотік не відповідає. Вимкни й запусти обробку знову."),
            Health::DeviceLost => Some("Мікрофон або VB-CABLE від'єднано."),
            Health::Stopped => Some("Аудіопотік зупинився. Перезапусти обробку."),
        };

        if let Some(message) = message {
            self.status = message.into();
            self.status_is_error = true;
        }
    }
}

impl eframe::App for LiserdiVoice {
    fn update(&mut self, context: &egui::Context, _frame: &mut eframe::Frame) {
        context.set_visuals(egui::Visuals::dark());
        self.refresh_health();

        let active = self.engine.is_some();
        let (button_label, button_fill) = if active {
            ("ВИМКНУТИ", Color32::from_rgb(153, 54, 54))
        } else {
            ("УВІМКНУТИ ЧИСТИЙ ГОЛОС", Color32::from_rgb(42, 117, 91))
        };

        egui::CentralPanel::default().show(context, |ui| {
            ui.vertical_centered(|ui| {
                ui.add_space(24.0);
                ui.heading(RichText::new("LISERDI Voice").size(28.0).strong());
                ui.add_space(8.0);
                ui.label(
                    RichText::new("Чистіший голос для Discord")
                        .size(15.0)
                        .color(Color32::from_gray(190)),
                );
                ui.add_space(34.0);

                let clicked = ui
                    .add_sized(
                        [320.0, 82.0],
                        egui::Button::new(RichText::new(button_label).size(18.0).strong())
                            .fill(button_fill),
                    )
                    .clicked();

                if clicked {
                    self.toggle_processing();
                }

                ui.add_space(20.0);
                let status_color = if self.status_is_error {
                    Color32::from_rgb(235, 116, 116)
                } else if self.engine.is_some() {
                    Color32::from_rgb(120, 210, 160)
                } else {
                    Color32::from_gray(205)
                };
                ui.label(
                    RichText::new(self.status.as_str())
                        .size(14.0)
                        .color(status_color),
                );

                ui.add_space(18.0);
                ui.label(
                    RichText::new(
                        "У Discord вибери мікрофон «CABLE Output (VB-Audio Virtual Cable)».",
                    )
                    .size(12.0)
                    .color(Color32::from_gray(170)),
                );
                ui.add_space(5.0);
                ui.label(
                    RichText::new("Обробка локальна. Голос не записується.")
                        .size(12.0)
                        .color(Color32::from_gray(145)),
                );
            });
        });

        if active {
            context.request_repaint_after(Duration::from_millis(500));
        }
    }
}

/// Finds a physical input and an already-installed cable output. Windows defaults are not changed.
fn start_engine() -> Result<(Engine, String), String> {
    let endpoints = std::thread::spawn(
        || -> Result<(Endpoint, Endpoint), String> {
            let audio = WinAudio::new().map_err(|error| error.to_string())?;

            let microphone = audio
                .default_endpoint(Flow::Capture)
                .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
                .or_else(|| best_physical_mic(&audio))
                .ok_or_else(|| "Фізичний мікрофон не знайдено.".to_owned())?;

            let cable_output = cable_render(&audio, None).ok_or_else(|| {
                "VB-CABLE не знайдено. Встанови його окремо з офіційного сайту VB-Audio."
                    .to_owned()
            })?;

            Ok((microphone, cable_output))
        },
    )
    .join()
    .map_err(|_| "Не вдалося перевірити аудіопристрої.".to_owned())??;

    let (microphone, cable_output) = endpoints;
    let settings =
        EngineSettings::from_config(&Config::default(), microphone.is_laptop_mic());
    let denoiser = Box::new(RnNoiseDenoiser::new());

    let engine = Engine::start(
        EngineConfig {
            input_id: Some(microphone.id),
            output_id: Some(cable_output.id),
            settings,
            raw_capture: false,
            low_latency: false,
            bluetooth_buffer: microphone.bus.is_bluetooth(),
        },
        Some(denoiser),
    )
    .map_err(|error| format!("Не вдалося запустити обробку: {error}"))?;

    let status = format!(
        "Обробка активна: {} → {}",
        engine.info().input_name,
        engine.info().output_name
    );

    Ok((engine, status))
}

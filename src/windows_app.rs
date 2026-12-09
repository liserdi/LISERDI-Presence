//! Minimal Windows UI and audio lifecycle. No updater, telemetry or audio recording.

use std::time::Duration;

use eframe::egui::{self, Color32, RichText};
use vidar_audio::{Engine, EngineConfig, Health};
use vidar_config::{Config, EngineSettings};
use vidar_win::router::{best_physical_mic, cable_render};
use vidar_win::{AudioSystem, Endpoint, Flow, WinAudio};

use crate::denoiser::create_preferred_denoiser;

pub struct LiserdiVoice {
    engine: Option<Engine>,
    status: String,
    model_status: String,
    fallback_warning: Option<String>,
    status_is_error: bool,
}

impl Default for LiserdiVoice {
    fn default() -> Self {
        Self {
            engine: None,
            status: "Готово. Натисни кнопку, щоб увімкнути очищення голосу.".into(),
            model_status: String::new(),
            fallback_warning: None,
            status_is_error: false,
        }
    }
}

impl LiserdiVoice {
    fn toggle_processing(&mut self) {
        if let Some(engine) = self.engine.take() {
            engine.stop();
            self.status = "Обробку вимкнено.".into();
            self.model_status.clear();
            self.fallback_warning = None;
            self.status_is_error = false;
            return;
        }

        match start_engine() {
            Ok(started) => {
                self.engine = Some(started.engine);
                self.status = started.stream_status;
                self.model_status = started.model_status;
                self.fallback_warning = started.fallback_warning;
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
    fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
        let context = ui.ctx().clone();
        context.set_visuals(egui::Visuals::dark());
        self.refresh_health();

        let active = self.engine.is_some();
        let (button_label, button_fill) = if active {
            ("ВИМКНУТИ", Color32::from_rgb(153, 54, 54))
        } else {
            ("УВІМКНУТИ ЧИСТИЙ ГОЛОС", Color32::from_rgb(42, 117, 91))
        };

        egui::CentralPanel::default().show(ui, |ui| {
            ui.vertical_centered(|ui| {
                ui.add_space(20.0);
                ui.heading(RichText::new("LISERDI Voice").size(28.0).strong());
                ui.add_space(8.0);
                ui.label(
                    RichText::new("Локальне очищення голосу для Discord")
                        .size(15.0)
                        .color(Color32::from_gray(190)),
                );
                ui.add_space(28.0);

                let clicked = ui
                    .add_sized(
                        [320.0, 78.0],
                        egui::Button::new(RichText::new(button_label).size(18.0).strong())
                            .fill(button_fill),
                    )
                    .clicked();

                if clicked {
                    self.toggle_processing();
                }

                ui.add_space(18.0);
                let status_color = if self.status_is_error {
                    Color32::from_rgb(235, 116, 116)
                } else if self.engine.is_some() {
                    Color32::from_rgb(120, 210, 160)
                } else {
                    Color32::from_gray(205)
                };
                ui.label(
                    RichText::new(self.status.as_str())
                        .size(13.0)
                        .color(status_color),
                );

                if let Some(engine) = self.engine.as_ref() {
                    ui.add_space(8.0);
                    ui.label(
                        RichText::new(format!("Модель: {}", self.model_status))
                            .size(13.0)
                            .strong()
                            .color(Color32::from_rgb(155, 205, 255)),
                    );
                    let load = engine.meters().snapshot().load * 100.0;
                    ui.label(
                        RichText::new(format!(
                            "Навантаження аудіообробки: {load:.1}% одного ядра"
                        ))
                        .size(12.0)
                        .color(Color32::from_gray(180)),
                    );
                }

                if let Some(warning) = self.fallback_warning.as_deref() {
                    ui.add_space(6.0);
                    ui.label(
                        RichText::new(warning)
                            .size(11.0)
                            .color(Color32::from_rgb(240, 174, 100)),
                    );
                }

                ui.add_space(16.0);
                ui.label(
                    RichText::new(
                        "У Discord вибери «CABLE Output (VB-Audio Virtual Cable)».",
                    )
                    .size(12.0)
                    .color(Color32::from_gray(170)),
                );
                ui.add_space(5.0);
                ui.label(
                    RichText::new("Звук обробляється на цьому ПК і не записується.")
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

struct StartedEngine {
    engine: Engine,
    stream_status: String,
    model_status: String,
    fallback_warning: Option<String>,
}

/// Finds a physical input and an already-installed cable output. Windows defaults are not changed.
fn start_engine() -> Result<StartedEngine, String> {
    let endpoints = std::thread::spawn(|| -> Result<(Endpoint, Endpoint), String> {
        let audio = WinAudio::new().map_err(|error| error.to_string())?;

        let microphone = audio
            .default_endpoint(Flow::Capture)
            .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
            .or_else(|| best_physical_mic(&audio))
            .ok_or_else(|| "Фізичний мікрофон не знайдено.".to_owned())?;

        let cable_output = cable_render(&audio, None).ok_or_else(|| {
            "VB-CABLE не знайдено. Встанови його окремо з офіційного сайту VB-Audio.".to_owned()
        })?;

        Ok((microphone, cable_output))
    })
    .join()
    .map_err(|_| "Не вдалося перевірити аудіопристрої.".to_owned())??;

    let (microphone, cable_output) = endpoints;
    let settings = EngineSettings::from_config(&Config::default(), microphone.is_laptop_mic());

    // DPDFNet is preferred. If its model or ONNX Runtime is unavailable, the UI states
    // explicitly that the lighter RNNoise fallback is active.
    let selection = create_preferred_denoiser()?;

    let engine = Engine::start(
        EngineConfig {
            input_id: Some(microphone.id),
            output_id: Some(cable_output.id),
            settings,
            raw_capture: false,
            low_latency: false,
            bluetooth_buffer: microphone.bus.is_bluetooth(),
        },
        Some(selection.processor),
    )
    .map_err(|error| format!("Не вдалося запустити обробку: {error:?}"))?;

    let stream_status = format!(
        "Обробка активна: {} → {}",
        engine.info().input_name,
        engine.info().output_name
    );

    Ok(StartedEngine {
        engine,
        stream_status,
        model_status: selection.label.to_owned(),
        fallback_warning: selection.warning,
    })
}

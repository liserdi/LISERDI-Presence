//! Minimal Windows UI, live audio lifecycle and an opt-in in-memory microphone test.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering::Relaxed};
use std::sync::mpsc::{self, Receiver, Sender, TryRecvError};
use std::thread::{self, JoinHandle};
use std::time::Duration;

use eframe::egui::{self, Color32, RichText};
use vidar_audio::voice_test;
use vidar_audio::{Engine, EngineConfig, Health};
use vidar_config::{Config, EngineSettings};
use vidar_win::router::{best_physical, best_physical_mic, cable_render};
use vidar_win::{AudioSystem, Endpoint, Flow, WinAudio};

use crate::denoiser::create_preferred_denoiser;
use crate::preferences::Preferences;
use crate::voice_effect::{VoiceEffect, VoiceEffectControl, with_voice_effect};

const VOICE_PRESETS: [(&str, &str); 5] = [
    ("natural", "Природний"),
    ("clear", "Чіткий"),
    ("warm", "Теплий"),
    ("soft", "М'який"),
    ("radio", "Радіо"),
];

const VOICE_EFFECTS: [(&str, &str); 4] = [
    ("natural", "Звичайний"),
    ("female", "Жіночий"),
    ("demon", "Демонічний"),
    ("chipmunk", "Бурундук"),
];

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum TestPhase {
    Idle,
    Recording,
    Processing,
    Ready,
    Playing(usize),
}

struct TestClip {
    original: Vec<f32>,
    cleaned: Vec<f32>,
}

enum TestEvent {
    RecordingProgress(f32),
    Processing,
    Ready {
        clip: TestClip,
        metrics: voice_test::Metrics,
        cpu_percent: f64,
        delay_ms: f64,
        model_label: String,
        warning: Option<String>,
    },
    Error(String),
    Cancelled,
    PlaybackFinished(Option<String>),
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
enum AppView {
    #[default]
    Home,
    Voice,
    Test,
}

pub struct LiserdiVoice {
    active_view: AppView,
    engine: Option<Engine>,
    active_settings: Option<EngineSettings>,
    microphone_id: Option<String>,
    microphones: Vec<Endpoint>,
    preferences: Preferences,
    voice_preset: String,
    selected_voice_effect: String,
    voice_effect_control: VoiceEffectControl,
    status: String,
    model_status: String,
    fallback_warning: Option<String>,
    status_is_error: bool,

    test_seconds: u32,
    test_phase: TestPhase,
    test_progress: f32,
    test_status: String,
    test_clip: Option<Arc<TestClip>>,
    test_metrics: Option<voice_test::Metrics>,
    test_cpu_percent: Option<f64>,
    test_delay_ms: Option<f64>,
    test_model_status: String,
    test_warning: Option<String>,
    test_tx: Sender<TestEvent>,
    test_rx: Receiver<TestEvent>,
    test_record_cancel: Arc<AtomicBool>,
    test_playback_cancel: Option<Arc<AtomicBool>>,
    test_playback_track: Option<Arc<AtomicUsize>>,
    test_worker: Option<JoinHandle<()>>,
}

impl Default for LiserdiVoice {
    fn default() -> Self {
        let (test_tx, test_rx) = mpsc::channel();
        let mut preferences = Preferences::load();
        let microphones = enumerate_physical_microphones();
        let mut missing_saved_microphone = false;

        if preferences.microphone_id.is_some() {
            let saved = microphones
                .iter()
                .find(|mic| Some(mic.id.as_str()) == preferences.microphone_id.as_deref())
                .or_else(|| {
                    preferences.microphone_name.as_deref().and_then(|name| {
                        microphones
                            .iter()
                            .find(|mic| mic.name.eq_ignore_ascii_case(name))
                    })
                });
            if let Some(microphone) = saved {
                preferences.microphone_id = Some(microphone.id.clone());
                preferences.microphone_name = Some(microphone.name.clone());
            } else {
                preferences.microphone_id = None;
                preferences.microphone_name = None;
                missing_saved_microphone = true;
            }
        }
        if missing_saved_microphone {
            let _ = preferences.save();
        }

        let voice_effect_control =
            VoiceEffectControl::new(VoiceEffect::from_key(&preferences.voice_effect));
        let status = if missing_saved_microphone {
            "Збережений мікрофон не знайдено. Використовується пристрій Windows за замовчуванням."
                .into()
        } else {
            "Готово. Натисни кнопку, щоб увімкнути очищення голосу.".into()
        };

        Self {
            active_view: AppView::Home,
            engine: None,
            active_settings: None,
            microphone_id: None,
            microphones,
            preferences: preferences.clone(),
            voice_preset: preferences.voice_preset.clone(),
            selected_voice_effect: preferences.voice_effect.clone(),
            voice_effect_control,
            status,
            model_status: String::new(),
            fallback_warning: None,
            status_is_error: false,

            test_seconds: 5,
            test_phase: TestPhase::Idle,
            test_progress: 0.0,
            test_status: "Запис не зберігається на диск.".into(),
            test_clip: None,
            test_metrics: None,
            test_cpu_percent: None,
            test_delay_ms: None,
            test_model_status: String::new(),
            test_warning: None,
            test_tx,
            test_rx,
            test_record_cancel: Arc::new(AtomicBool::new(false)),
            test_playback_cancel: None,
            test_playback_track: None,
            test_worker: None,
        }
    }
}

impl LiserdiVoice {
    fn toggle_processing(&mut self) {
        if let Some(engine) = self.engine.take() {
            engine.stop();
            self.active_settings = None;
            self.microphone_id = None;
            self.status = "Обробку вимкнено.".into();
            self.model_status.clear();
            self.fallback_warning = None;
            self.status_is_error = false;
            return;
        }

        match start_engine(
            &self.voice_preset,
            self.voice_effect_control.clone(),
            self.preferences.microphone_id.clone(),
        ) {
            Ok(started) => {
                self.microphone_id = Some(started.microphone_id);
                self.active_settings = Some(started.settings);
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

    fn apply_voice_preset(&mut self, preset: &str) {
        self.voice_preset = preset.to_owned();
        let gains = preset_gains(preset);
        if let Some(settings) = self.active_settings.as_mut() {
            settings.eq_db = gains;
        }
        if let Some(engine) = self.engine.as_ref() {
            engine.controls().set_eq(gains);
        }
        let label = preset_label(preset);
        self.preferences.voice_preset = preset.to_owned();
        self.status = format!("Профіль голосу: {label}.");
        self.status_is_error = false;
        self.persist_preferences();
    }

    fn apply_voice_effect(&mut self, key: &str) {
        let effect = VoiceEffect::from_key(key);
        self.selected_voice_effect = effect.key().to_owned();
        self.voice_effect_control.set(effect);
        self.preferences.voice_effect = effect.key().to_owned();
        self.status = format!("Голосовий ефект: {}.", effect.label());
        self.status_is_error = false;
        self.persist_preferences();
    }

    fn persist_preferences(&mut self) {
        if let Err(error) = self.preferences.save() {
            self.status = format!("Не вдалося зберегти налаштування: {error}");
            self.status_is_error = true;
        }
    }

    fn refresh_microphones(&mut self) {
        self.microphones = enumerate_physical_microphones();
        if let Some(saved_id) = self.preferences.microphone_id.clone() {
            let saved_name = self.preferences.microphone_name.clone();
            let microphone = self
                .microphones
                .iter()
                .find(|mic| mic.id == saved_id)
                .or_else(|| {
                    saved_name.as_deref().and_then(|name| {
                        self.microphones
                            .iter()
                            .find(|mic| mic.name.eq_ignore_ascii_case(name))
                    })
                });
            if let Some(microphone) = microphone {
                self.preferences.microphone_id = Some(microphone.id.clone());
                self.preferences.microphone_name = Some(microphone.name.clone());
            } else {
                self.preferences.microphone_id = None;
                self.preferences.microphone_name = None;
                self.status = "Збережений мікрофон недоступний. Вибери інший пристрій.".into();
                self.status_is_error = true;
            }
        }
        self.persist_preferences();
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

    fn reap_test_worker(&mut self) {
        if self
            .test_worker
            .as_ref()
            .is_some_and(JoinHandle::is_finished)
        {
            if let Some(worker) = self.test_worker.take() {
                let _ = worker.join();
            }
        }
    }

    fn refresh_test_events(&mut self) {
        loop {
            match self.test_rx.try_recv() {
                Ok(TestEvent::RecordingProgress(progress)) => {
                    self.test_progress = progress.clamp(0.0, 1.0);
                }
                Ok(TestEvent::Processing) => {
                    self.test_phase = TestPhase::Processing;
                    self.test_progress = 1.0;
                    self.test_status = "Запис готовий. Обробляю його DPDFNet…".into();
                }
                Ok(TestEvent::Ready {
                    clip,
                    metrics,
                    cpu_percent,
                    delay_ms,
                    model_label,
                    warning,
                }) => {
                    self.test_clip = Some(Arc::new(clip));
                    self.test_metrics = Some(metrics);
                    self.test_cpu_percent = Some(cpu_percent);
                    self.test_delay_ms = Some(delay_ms);
                    self.test_model_status = model_label;
                    self.test_warning = warning;
                    self.test_phase = TestPhase::Ready;
                    self.test_progress = 1.0;
                    self.test_status = "Готово. Перемикай оригінал та очищений звук.".into();
                }
                Ok(TestEvent::Error(message)) => {
                    self.test_phase = TestPhase::Idle;
                    self.test_progress = 0.0;
                    self.test_status = message;
                }
                Ok(TestEvent::Cancelled) => {
                    self.test_phase = TestPhase::Idle;
                    self.test_progress = 0.0;
                    self.test_status = "Тест скасовано.".into();
                }
                Ok(TestEvent::PlaybackFinished(error)) => {
                    self.test_playback_cancel = None;
                    self.test_playback_track = None;
                    self.test_phase = if self.test_clip.is_some() {
                        TestPhase::Ready
                    } else {
                        TestPhase::Idle
                    };
                    if let Some(message) = error {
                        self.test_status = message;
                    } else {
                        self.test_status = "Прослуховування зупинено.".into();
                    }
                }
                Err(TryRecvError::Empty) => break,
                Err(TryRecvError::Disconnected) => break,
            }
        }
        self.reap_test_worker();
    }

    fn start_test_recording(&mut self) {
        self.reap_test_worker();
        if self.test_worker.is_some()
            || !matches!(self.test_phase, TestPhase::Idle | TestPhase::Ready)
        {
            return;
        }

        let Some(input_id) = self.microphone_id.clone() else {
            self.test_status = "Спочатку увімкни очищення голосу.".into();
            return;
        };
        let Some(settings) = self.active_settings.clone() else {
            self.test_status = "Спочатку увімкни очищення голосу.".into();
            return;
        };
        let selected_effect = VoiceEffect::from_key(&self.selected_voice_effect);

        self.test_record_cancel.store(false, Relaxed);
        self.test_clip = None;
        self.test_metrics = None;
        self.test_cpu_percent = None;
        self.test_delay_ms = None;
        self.test_model_status.clear();
        self.test_warning = None;
        self.test_progress = 0.0;
        self.test_phase = TestPhase::Recording;
        self.test_status = format!("Говори. Запис триває до {} секунд…", self.test_seconds);

        let seconds = self.test_seconds;
        let cancel = self.test_record_cancel.clone();
        let tx = self.test_tx.clone();

        self.test_worker = Some(thread::spawn(move || {
            let recorded = voice_test::record_raw(
                Some(&input_id),
                f64::from(seconds),
                &|| cancel.load(Relaxed),
                &mut |progress, _level_db| {
                    let _ = tx.send(TestEvent::RecordingProgress(progress as f32));
                },
            );

            let original = match recorded {
                Ok(samples) if !cancel.load(Relaxed) && samples.len() >= 48_000 => samples,
                Ok(_) if cancel.load(Relaxed) => {
                    let _ = tx.send(TestEvent::Cancelled);
                    return;
                }
                Ok(_) => {
                    let _ = tx.send(TestEvent::Error(
                        "Запис вийшов надто коротким. Спробуй ще раз.".into(),
                    ));
                    return;
                }
                Err(error) => {
                    let _ = tx.send(TestEvent::Error(format!(
                        "{}. {}",
                        error.title, error.advice
                    )));
                    return;
                }
            };

            if cancel.load(Relaxed) {
                let _ = tx.send(TestEvent::Cancelled);
                return;
            }

            let _ = tx.send(TestEvent::Processing);
            let selection = match create_preferred_denoiser() {
                Ok(selection) => selection,
                Err(error) => {
                    let _ = tx.send(TestEvent::Error(error));
                    return;
                }
            };

            let model_label = format!("{} · {}", selection.label, selected_effect.label());
            let warning = selection.warning.clone();
            let processor = with_voice_effect(
                selection.processor,
                VoiceEffectControl::new(selected_effect),
            );
            let processed = voice_test::process(&original, &settings, Some(processor));
            let metrics = voice_test::metrics(&original, &processed.samples, None);

            let _ = tx.send(TestEvent::Ready {
                clip: TestClip {
                    original,
                    cleaned: processed.samples,
                },
                metrics,
                cpu_percent: processed.cpu_percent,
                delay_ms: processed.delay_ms,
                model_label,
                warning,
            });
        }));
    }

    fn cancel_test_recording(&mut self) {
        if self.test_phase == TestPhase::Recording {
            self.test_record_cancel.store(true, Relaxed);
            self.test_status = "Скасовую запис…".into();
        }
    }

    fn play_test_track(&mut self, track_index: usize) {
        let Some(clip) = self.test_clip.clone() else {
            return;
        };

        if let Some(current) = self.test_playback_track.as_ref() {
            current.store(track_index.min(1), Relaxed);
            self.test_phase = TestPhase::Playing(track_index.min(1));
            self.test_status = if track_index == 0 {
                "Зараз звучить оригінал. Можеш перемкнути на очищений.".into()
            } else {
                "Зараз звучить очищений голос. Можеш перемкнути на оригінал.".into()
            };
            return;
        }

        self.reap_test_worker();
        if self.test_worker.is_some() {
            return;
        }

        let current = Arc::new(AtomicUsize::new(track_index.min(1)));
        let cancel = Arc::new(AtomicBool::new(false));
        let tx = self.test_tx.clone();
        let current_for_worker = current.clone();
        let cancel_for_worker = cancel.clone();

        self.test_playback_track = Some(current);
        self.test_playback_cancel = Some(cancel);
        self.test_phase = TestPhase::Playing(track_index.min(1));
        self.test_status = "Відтворення по колу. Перемикай A/B для порівняння.".into();

        self.test_worker = Some(thread::spawn(move || {
            let audio = match WinAudio::new() {
                Ok(audio) => audio,
                Err(error) => {
                    let _ = tx.send(TestEvent::PlaybackFinished(Some(format!(
                        "Не вдалося відкрити аудіопристрої Windows: {error}"
                    ))));
                    return;
                }
            };
            let speaker = audio
                .default_endpoint(Flow::Render)
                .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
                .or_else(|| best_physical(&audio, Flow::Render));
            let Some(speaker_id) = speaker.map(|endpoint| endpoint.id) else {
                let _ = tx.send(TestEvent::PlaybackFinished(Some(
                    "Не знайдено фізичні навушники або динаміки.".into(),
                )));
                return;
            };

            let tracks = [clip.original.as_slice(), clip.cleaned.as_slice()];
            let length = clip.original.len();
            let playback = voice_test::Playback {
                tracks: &tracks,
                current: &current_for_worker,
                start: 0,
                range: 0..length,
                looping: true,
                tone: None,
            };
            let result = voice_test::play(
                Some(&speaker_id),
                &playback,
                &cancel_for_worker,
                &mut |_| {},
            );
            let error = result.err().map(|e| format!("{}. {}", e.title, e.advice));
            let _ = tx.send(TestEvent::PlaybackFinished(error));
        }));
    }

    fn stop_test_playback(&mut self) {
        if let Some(cancel) = self.test_playback_cancel.as_ref() {
            cancel.store(true, Relaxed);
            self.test_status = "Зупиняю відтворення…".into();
        }
    }
}

impl Drop for LiserdiVoice {
    fn drop(&mut self) {
        self.test_record_cancel.store(true, Relaxed);
        if let Some(cancel) = self.test_playback_cancel.as_ref() {
            cancel.store(true, Relaxed);
        }
        if let Some(worker) = self.test_worker.take() {
            let _ = worker.join();
        }
        if let Some(engine) = self.engine.take() {
            engine.stop();
        }
    }
}

impl eframe::App for LiserdiVoice {
    fn ui(&mut self, ui: &mut egui::Ui, _frame: &mut eframe::Frame) {
        let context = ui.ctx().clone();
        let bg = Color32::from_rgb(11, 16, 24);
        let sidebar = Color32::from_rgb(14, 21, 31);
        let surface = Color32::from_rgb(20, 29, 42);
        let raised = Color32::from_rgb(28, 40, 56);
        let border = Color32::from_rgb(34, 47, 64);
        let fg = Color32::from_rgb(237, 243, 250);
        let muted = Color32::from_rgb(143, 159, 179);
        let accent = Color32::from_rgb(91, 218, 187);
        let danger = Color32::from_rgb(231, 112, 124);

        let mut visuals = egui::Visuals::dark();
        visuals.panel_fill = bg;
        visuals.window_fill = bg;
        visuals.extreme_bg_color = Color32::from_rgb(9, 13, 20);
        visuals.faint_bg_color = raised;
        visuals.hyperlink_color = accent;
        visuals.selection.bg_fill = Color32::from_rgb(35, 91, 82);
        visuals.widgets.noninteractive.bg_fill = surface;
        visuals.widgets.noninteractive.fg_stroke = egui::Stroke::new(1.0, fg);
        visuals.widgets.inactive.bg_fill = raised;
        visuals.widgets.inactive.weak_bg_fill = raised;
        visuals.widgets.inactive.fg_stroke = egui::Stroke::new(1.0, fg);
        visuals.widgets.inactive.bg_stroke = egui::Stroke::NONE;
        visuals.widgets.hovered.bg_fill = Color32::from_rgb(39, 57, 76);
        visuals.widgets.hovered.weak_bg_fill = Color32::from_rgb(39, 57, 76);
        visuals.widgets.hovered.bg_stroke = egui::Stroke::new(1.0, accent);
        visuals.widgets.hovered.fg_stroke = egui::Stroke::new(1.0, fg);
        visuals.widgets.active.bg_fill = Color32::from_rgb(39, 103, 91);
        visuals.widgets.active.weak_bg_fill = Color32::from_rgb(39, 103, 91);
        visuals.widgets.active.bg_stroke = egui::Stroke::new(1.0, accent);
        visuals.widgets.active.fg_stroke = egui::Stroke::new(1.0, fg);
        visuals.widgets.inactive.corner_radius = egui::CornerRadius::same(10);
        visuals.widgets.hovered.corner_radius = egui::CornerRadius::same(10);
        visuals.widgets.active.corner_radius = egui::CornerRadius::same(10);
        context.set_visuals(visuals);

        self.refresh_test_events();
        self.refresh_health();

        let active = self.engine.is_some();
        let can_change_options = matches!(self.test_phase, TestPhase::Idle | TestPhase::Ready);

        egui::CentralPanel::default()
            .frame(egui::Frame::new().fill(bg).inner_margin(egui::Margin::same(0)))
            .show(ui, |ui| {
                let height = ui.available_height();
                ui.horizontal(|ui| {
                    ui.allocate_ui_with_layout(
                        egui::vec2(204.0, height),
                        egui::Layout::top_down(egui::Align::Min),
                        |side| {
                            egui::Frame::new()
                                .fill(sidebar)
                                .stroke(egui::Stroke::new(1.0, border))
                                .inner_margin(egui::Margin::symmetric(18, 22))
                                .show(side, |ui| {
                                    ui.set_min_width(166.0);
                                    ui.set_max_width(166.0);
                                    ui.set_min_height((height - 44.0).max(400.0));

                                    ui.horizontal(|ui| {
                                        egui::Frame::new()
                                            .fill(Color32::from_rgb(29, 76, 72))
                                            .corner_radius(egui::CornerRadius::same(13))
                                            .inner_margin(egui::Margin::same(10))
                                            .show(ui, |ui| {
                                                ui.label(
                                                    RichText::new("LV")
                                                        .size(18.0)
                                                        .strong()
                                                        .color(accent),
                                                );
                                            });
                                        ui.add_space(9.0);
                                        ui.vertical(|ui| {
                                            ui.label(
                                                RichText::new("LISERDI")
                                                    .size(15.0)
                                                    .strong()
                                                    .color(fg),
                                            );
                                            ui.label(
                                                RichText::new("VOICE")
                                                    .size(10.0)
                                                    .strong()
                                                    .color(accent),
                                            );
                                        });
                                    });

                                    ui.add_space(38.0);
                                    ui.label(
                                        RichText::new("РОБОЧИЙ ПРОСТІР")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.add_space(10.0);
                                    if nav_button(
                                        ui,
                                        "Огляд",
                                        self.active_view == AppView::Home,
                                        accent,
                                        fg,
                                    ) {
                                        self.active_view = AppView::Home;
                                    }
                                    if nav_button(
                                        ui,
                                        "Голос і мікрофон",
                                        self.active_view == AppView::Voice,
                                        accent,
                                        fg,
                                    ) {
                                        self.active_view = AppView::Voice;
                                    }
                                    if nav_button(
                                        ui,
                                        "Тест мікрофона",
                                        self.active_view == AppView::Test,
                                        accent,
                                        fg,
                                    ) {
                                        self.active_view = AppView::Test;
                                    }

                                    ui.add_space(26.0);
                                    ui.separator();
                                    ui.add_space(12.0);
                                    ui.label(
                                        RichText::new("СТАН ОБРОБКИ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.horizontal(|ui| {
                                        ui.label(
                                            RichText::new("●")
                                                .size(11.0)
                                                .color(if active { accent } else { muted }),
                                        );
                                        ui.label(
                                            RichText::new(if active {
                                                "Увімкнено"
                                            } else {
                                                "Вимкнено"
                                            })
                                            .size(12.0)
                                            .color(fg),
                                        );
                                    });
                                    ui.add_space(8.0);
                                    ui.label(
                                        RichText::new("Обробка відбувається локально на цьому ПК.")
                                            .size(10.0)
                                            .color(muted),
                                    );
                                });
                        },
                    );

                    let content_width = ui.available_width();
                    ui.allocate_ui_with_layout(
                        egui::vec2(content_width, height),
                        egui::Layout::top_down(egui::Align::Min),
                        |content| {
                            egui::Frame::new()
                                .fill(bg)
                                .inner_margin(egui::Margin::symmetric(28, 24))
                                .show(content, |content| {
                                    egui::ScrollArea::vertical()
                                        .auto_shrink([false, false])
                                        .show(content, |ui| match self.active_view {
                                            AppView::Home => {
                                                page_heading(
                                                    ui,
                                                    "LISERDI VOICE  /  ОГЛЯД",
                                                    "Чистий голос. Без зайвого шуму.",
                                                    "Керуй обробкою мікрофона та перевіряй результат.",
                                                    accent,
                                                    fg,
                                                    muted,
                                                );

                                                surface_frame(surface, border).show(ui, |ui| {
                                                    ui.horizontal(|ui| {
                                                        ui.label(
                                                            RichText::new("●")
                                                                .size(15.0)
                                                                .color(if active {
                                                                    accent
                                                                } else {
                                                                    muted
                                                                }),
                                                        );
                                                        ui.vertical(|ui| {
                                                            ui.label(
                                                                RichText::new(if active {
                                                                    "Обробка активна"
                                                                } else {
                                                                    "Мікрофон готовий"
                                                                })
                                                                .size(21.0)
                                                                .strong()
                                                                .color(fg),
                                                            );
                                                            ui.label(
                                                                RichText::new(if active {
                                                                    "Очищений голос передається у VB-CABLE."
                                                                } else {
                                                                    "Увімкни обробку, щоб передавати чистий звук у Discord."
                                                                })
                                                                .size(12.0)
                                                                .color(muted),
                                                            );
                                                        });
                                                    });

                                                    ui.add_space(20.0);
                                                    let (label, fill, button_text) = if active {
                                                        ("Зупинити обробку", danger, Color32::WHITE)
                                                    } else {
                                                        (
                                                            "Увімкнути обробку",
                                                            accent,
                                                            Color32::from_rgb(9, 31, 28),
                                                        )
                                                    };
                                                    if ui
                                                        .add_sized(
                                                            [ui.available_width(), 54.0],
                                                            egui::Button::new(
                                                                RichText::new(label)
                                                                    .size(15.0)
                                                                    .strong()
                                                                    .color(button_text),
                                                            )
                                                            .fill(fill)
                                                            .stroke(egui::Stroke::NONE),
                                                        )
                                                        .clicked()
                                                    {
                                                        self.toggle_processing();
                                                    }

                                                    ui.add_space(12.0);
                                                    ui.label(
                                                        RichText::new(self.status.as_str())
                                                            .size(12.0)
                                                            .color(if self.status_is_error {
                                                                danger
                                                            } else if active {
                                                                accent
                                                            } else {
                                                                muted
                                                            }),
                                                    );

                                                    if active {
                                                        ui.add_space(16.0);
                                                        ui.horizontal_wrapped(|ui| {
                                                            detail_tile(
                                                                ui,
                                                                "МОДЕЛЬ ШУМОЗАГЛУШЕННЯ",
                                                                self.model_status.as_str(),
                                                                raised,
                                                                fg,
                                                                muted,
                                                            );
                                                            if let Some(engine) = self.engine.as_ref() {
                                                                let load = engine
                                                                    .meters()
                                                                    .snapshot()
                                                                    .load
                                                                    * 100.0;
                                                                detail_tile(
                                                                    ui,
                                                                    "НАВАНТАЖЕННЯ CPU",
                                                                    &format!("{load:.1}% одного ядра"),
                                                                    raised,
                                                                    fg,
                                                                    muted,
                                                                );
                                                            }
                                                        });
                                                    }

                                                    if let Some(warning) =
                                                        self.fallback_warning.as_deref()
                                                    {
                                                        ui.add_space(10.0);
                                                        ui.label(
                                                            RichText::new(format!("Увага: {warning}"))
                                                                .size(11.0)
                                                                .color(Color32::from_rgb(
                                                                    238, 183, 111,
                                                                )),
                                                        );
                                                    }
                                                });

                                                ui.add_space(16.0);
                                                surface_frame(surface, border).show(ui, |ui| {
                                                    ui.label(
                                                        RichText::new("ПОТОЧНІ НАЛАШТУВАННЯ")
                                                            .size(10.0)
                                                            .strong()
                                                            .color(accent),
                                                    );
                                                    ui.add_space(13.0);
                                                    ui.horizontal_wrapped(|ui| {
                                                        detail_tile(
                                                            ui,
                                                            "МІКРОФОН",
                                                            self.preferences
                                                                .microphone_name
                                                                .as_deref()
                                                                .unwrap_or("Автовибір Windows"),
                                                            raised,
                                                            fg,
                                                            muted,
                                                        );
                                                        detail_tile(
                                                            ui,
                                                            "ПРОФІЛЬ",
                                                            preset_label(&self.voice_preset),
                                                            raised,
                                                            fg,
                                                            muted,
                                                        );
                                                        let effect_label = VOICE_EFFECTS
                                                            .iter()
                                                            .find(|(key, _)| {
                                                                *key
                                                                    == self.selected_voice_effect
                                                            })
                                                            .map_or("Звичайний", |(_, label)| {
                                                                *label
                                                            });
                                                        detail_tile(
                                                            ui,
                                                            "ГОЛОСОВИЙ ЕФЕКТ",
                                                            effect_label,
                                                            raised,
                                                            fg,
                                                            muted,
                                                        );
                                                    });
                                                    ui.add_space(15.0);
                                                    ui.horizontal_wrapped(|ui| {
                                                        if ui
                                                            .add_sized(
                                                                [205.0, 42.0],
                                                                egui::Button::new(
                                                                    "Налаштувати голос",
                                                                ),
                                                            )
                                                            .clicked()
                                                        {
                                                            self.active_view = AppView::Voice;
                                                        }
                                                        if ui
                                                            .add_sized(
                                                                [205.0, 42.0],
                                                                egui::Button::new(
                                                                    "Перевірити мікрофон",
                                                                ),
                                                            )
                                                            .clicked()
                                                        {
                                                            self.active_view = AppView::Test;
                                                        }
                                                    });
                                                });

                                                ui.add_space(12.0);
                                                ui.label(
                                                    RichText::new(
                                                        "Тестовий запис зберігається лише в оперативній пам’яті.",
                                                    )
                                                    .size(10.0)
                                                    .color(muted),
                                                );
                                            }
                                            AppView::Voice => {
                                                page_heading(
                                                    ui,
                                                    "НАЛАШТУВАННЯ",
                                                    "Голос і мікрофон",
                                                    "Обери джерело звуку та налаштуй характер голосу.",
                                                    accent,
                                                    fg,
                                                    muted,
                                                );

                                                surface_frame(surface, border).show(ui, |ui| {
                                                    ui.label(
                                                        RichText::new("Мікрофон")
                                                            .size(17.0)
                                                            .strong()
                                                            .color(fg),
                                                    );
                                                    ui.add_space(4.0);
                                                    ui.label(
                                                        RichText::new(
                                                            "Фізичний пристрій, з якого програма бере звук.",
                                                        )
                                                        .size(11.0)
                                                        .color(muted),
                                                    );
                                                    ui.add_space(14.0);

                                                    let microphones = self.microphones.clone();
                                                    let mut selected_microphone_id =
                                                        self.preferences.microphone_id.clone();
                                                    let selected_microphone_label =
                                                        selected_microphone_id
                                                            .as_deref()
                                                            .and_then(|id| {
                                                                microphones
                                                                    .iter()
                                                                    .find(|mic| mic.id == id)
                                                            })
                                                            .map_or_else(
                                                                || {
                                                                    "Автовибір Windows".to_owned()
                                                                },
                                                                |mic| mic.name.clone(),
                                                            );
                                                    let microphone_before =
                                                        selected_microphone_id.clone();

                                                    ui.add_enabled_ui(!active, |ui| {
                                                        egui::ComboBox::from_id_salt(
                                                            "input_microphone",
                                                        )
                                                        .width(ui.available_width().max(220.0))
                                                        .selected_text(
                                                            selected_microphone_label,
                                                        )
                                                        .show_ui(ui, |ui| {
                                                            ui.selectable_value(
                                                                &mut selected_microphone_id,
                                                                None,
                                                                "Автовибір Windows",
                                                            );
                                                            for microphone in &microphones {
                                                                ui.selectable_value(
                                                                    &mut selected_microphone_id,
                                                                    Some(microphone.id.clone()),
                                                                    microphone.name.as_str(),
                                                                );
                                                            }
                                                        });
                                                    });

                                                    if microphone_before != selected_microphone_id {
                                                        self.preferences.microphone_id =
                                                            selected_microphone_id;
                                                        self.preferences.microphone_name = self
                                                            .preferences
                                                            .microphone_id
                                                            .as_deref()
                                                            .and_then(|id| {
                                                                self.microphones
                                                                    .iter()
                                                                    .find(|mic| mic.id == id)
                                                                    .map(|mic| mic.name.clone())
                                                            });
                                                        self.status = self
                                                            .preferences
                                                            .microphone_name
                                                            .as_ref()
                                                            .map_or(
                                                                "Мікрофон: автовибір Windows."
                                                                    .to_owned(),
                                                                |name| format!("Мікрофон: {name}."),
                                                            );
                                                        self.status_is_error = false;
                                                        self.persist_preferences();
                                                    }

                                                    ui.add_space(10.0);
                                                    let mut refresh_microphones = false;
                                                    if ui
                                                        .add_enabled(
                                                            !active,
                                                            egui::Button::new(
                                                                "Оновити список пристроїв",
                                                            ),
                                                        )
                                                        .clicked()
                                                    {
                                                        refresh_microphones = true;
                                                    }
                                                    if refresh_microphones {
                                                        self.refresh_microphones();
                                                    }

                                                    let hint = if active {
                                                        "Щоб змінити пристрій, спочатку вимкни обробку."
                                                    } else if microphones.is_empty() {
                                                        "Не знайдено активних фізичних мікрофонів."
                                                    } else {
                                                        "Вибір буде збережено автоматично."
                                                    };
                                                    ui.add_space(6.0);
                                                    ui.label(
                                                        RichText::new(hint)
                                                            .size(11.0)
                                                            .color(muted),
                                                    );
                                                });

                                                ui.add_space(16.0);
                                                surface_frame(surface, border).show(ui, |ui| {
                                                    ui.label(
                                                        RichText::new("Профіль звучання")
                                                            .size(17.0)
                                                            .strong()
                                                            .color(fg),
                                                    );
                                                    ui.add_space(4.0);
                                                    ui.label(
                                                        RichText::new(
                                                            "Еквалайзер змінює тембр, але не силу шумозаглушення.",
                                                        )
                                                        .size(11.0)
                                                        .color(muted),
                                                    );
                                                    ui.add_space(14.0);

                                                    let mut requested_preset = None;
                                                    ui.add_enabled_ui(
                                                        can_change_options,
                                                        |ui| {
                                                            ui.horizontal_wrapped(|ui| {
                                                                for (key, label) in VOICE_PRESETS {
                                                                    if choice_button(
                                                                        ui,
                                                                        112.0,
                                                                        label,
                                                                        self.voice_preset == key,
                                                                        accent,
                                                                        fg,
                                                                        raised,
                                                                    ) {
                                                                        requested_preset =
                                                                            Some(key.to_owned());
                                                                    }
                                                                }
                                                            });
                                                        },
                                                    );
                                                    if let Some(preset) = requested_preset {
                                                        self.apply_voice_preset(&preset);
                                                    }

                                                    ui.add_space(18.0);
                                                    ui.separator();
                                                    ui.add_space(14.0);
                                                    ui.label(
                                                        RichText::new("Голосові ефекти")
                                                            .size(17.0)
                                                            .strong()
                                                            .color(fg),
                                                    );
                                                    ui.add_space(4.0);
                                                    ui.label(
                                                        RichText::new(
                                                            "Додаткова зміна тембру після очищення голосу.",
                                                        )
                                                        .size(11.0)
                                                        .color(muted),
                                                    );
                                                    ui.add_space(14.0);

                                                    let mut requested_effect = None;
                                                    ui.add_enabled_ui(
                                                        can_change_options,
                                                        |ui| {
                                                            ui.horizontal_wrapped(|ui| {
                                                                for (key, label) in VOICE_EFFECTS {
                                                                    if choice_button(
                                                                        ui,
                                                                        142.0,
                                                                        label,
                                                                        self.selected_voice_effect
                                                                            == key,
                                                                        accent,
                                                                        fg,
                                                                        raised,
                                                                    ) {
                                                                        requested_effect =
                                                                            Some(key.to_owned());
                                                                    }
                                                                }
                                                            });
                                                        },
                                                    );
                                                    if let Some(effect) = requested_effect {
                                                        self.apply_voice_effect(&effect);
                                                    }

                                                    if !can_change_options {
                                                        ui.add_space(8.0);
                                                        ui.label(
                                                            RichText::new(
                                                                "Заверши поточне тестування, щоб змінити налаштування.",
                                                            )
                                                            .size(11.0)
                                                            .color(muted),
                                                        );
                                                    }
                                                });
                                            }
                                            AppView::Test => {
                                                page_heading(
                                                    ui,
                                                    "ПЕРЕВІРКА ЗВУКУ",
                                                    "Тест мікрофона",
                                                    "Запиши короткий фрагмент і порівняй звук до та після очищення.",
                                                    accent,
                                                    fg,
                                                    muted,
                                                );

                                                surface_frame(surface, border).show(ui, |ui| {
                                                    ui.label(
                                                        RichText::new("Тривалість запису")
                                                            .size(17.0)
                                                            .strong()
                                                            .color(fg),
                                                    );
                                                    ui.add_space(4.0);
                                                    ui.label(
                                                        RichText::new(
                                                            "Аудіо не записується у файл і залишається в пам’яті програми.",
                                                        )
                                                        .size(11.0)
                                                        .color(muted),
                                                    );
                                                    ui.add_space(14.0);

                                                    ui.add_enabled_ui(
                                                        matches!(
                                                            self.test_phase,
                                                            TestPhase::Idle | TestPhase::Ready
                                                        ),
                                                        |ui| {
                                                            ui.horizontal(|ui| {
                                                                if choice_button(
                                                                    ui,
                                                                    104.0,
                                                                    "5 секунд",
                                                                    self.test_seconds == 5,
                                                                    accent,
                                                                    fg,
                                                                    raised,
                                                                ) {
                                                                    self.test_seconds = 5;
                                                                }
                                                                if choice_button(
                                                                    ui,
                                                                    104.0,
                                                                    "10 секунд",
                                                                    self.test_seconds == 10,
                                                                    accent,
                                                                    fg,
                                                                    raised,
                                                                ) {
                                                                    self.test_seconds = 10;
                                                                }
                                                            });
                                                        },
                                                    );

                                                    ui.add_space(14.0);
                                                    match self.test_phase {
                                                        TestPhase::Recording => {
                                                            ui.add(
                                                                egui::ProgressBar::new(
                                                                    self.test_progress,
                                                                )
                                                                .desired_height(9.0)
                                                                .show_percentage(),
                                                            );
                                                            ui.add_space(8.0);
                                                            if ui
                                                                .button("Скасувати запис")
                                                                .clicked()
                                                            {
                                                                self.cancel_test_recording();
                                                            }
                                                        }
                                                        TestPhase::Processing => {
                                                            ui.horizontal(|ui| {
                                                                ui.spinner();
                                                                ui.label(
                                                                    RichText::new(
                                                                        "Обробляю запис через DPDFNet…",
                                                                    )
                                                                    .color(accent),
                                                                );
                                                            });
                                                        }
                                                        TestPhase::Playing(_) => {
                                                            ui.label(
                                                                RichText::new(
                                                                    "Відтворення зациклене. Можеш перемикати A/B.",
                                                                )
                                                                .size(11.0)
                                                                .color(muted),
                                                            );
                                                            ui.add_space(8.0);
                                                            if ui
                                                                .button(
                                                                    "Зупинити прослуховування",
                                                                )
                                                                .clicked()
                                                            {
                                                                self.stop_test_playback();
                                                            }
                                                        }
                                                        TestPhase::Idle | TestPhase::Ready => {
                                                            let can_record =
                                                                active && self.test_worker.is_none();
                                                            let label = if self.test_clip.is_some() {
                                                                "Записати ще раз"
                                                            } else {
                                                                "Почати запис"
                                                            };
                                                            if ui
                                                                .add_enabled(
                                                                    can_record,
                                                                    egui::Button::new(
                                                                        RichText::new(label)
                                                                            .strong()
                                                                            .color(Color32::from_rgb(
                                                                                9, 31, 28,
                                                                            )),
                                                                    )
                                                                    .fill(accent)
                                                                    .stroke(egui::Stroke::NONE)
                                                                    .min_size(egui::vec2(
                                                                        190.0, 48.0,
                                                                    )),
                                                                )
                                                                .clicked()
                                                            {
                                                                self.start_test_recording();
                                                            }
                                                            if !active {
                                                                ui.add_space(8.0);
                                                                ui.label(
                                                                    RichText::new(
                                                                        "Спочатку увімкни обробку на екрані «Огляд».",
                                                                    )
                                                                    .size(11.0)
                                                                    .color(muted),
                                                                );
                                                            }
                                                        }
                                                    }

                                                    ui.add_space(10.0);
                                                    ui.label(
                                                        RichText::new(self.test_status.as_str())
                                                            .size(11.0)
                                                            .color(if matches!(
                                                                self.test_phase,
                                                                TestPhase::Recording
                                                                    | TestPhase::Processing
                                                            ) {
                                                                accent
                                                            } else {
                                                                muted
                                                            }),
                                                    );
                                                });

                                                if let Some(sample_count) =
                                                    self.test_clip.as_ref().map(|clip| {
                                                        clip.original.len()
                                                    })
                                                {
                                                    let phase = self.test_phase;
                                                    let can_play = self.test_worker.is_none()
                                                        || matches!(phase, TestPhase::Playing(_));
                                                    let duration = sample_count as f64 / 48_000.0;
                                                    let model = self.test_model_status.clone();
                                                    let mut requested_track = None;

                                                    ui.add_space(16.0);
                                                    surface_frame(surface, border).show(ui, |ui| {
                                                        ui.label(
                                                            RichText::new("Порівняння запису")
                                                                .size(17.0)
                                                                .strong()
                                                                .color(fg),
                                                        );
                                                        ui.add_space(4.0);
                                                        ui.label(
                                                            RichText::new(format!(
                                                                "{duration:.1} с · {model}"
                                                            ))
                                                            .size(11.0)
                                                            .color(muted),
                                                        );
                                                        ui.add_space(14.0);
                                                        ui.horizontal(|ui| {
                                                            let button_width =
                                                                ((ui.available_width() - 8.0) * 0.5)
                                                                    .max(120.0);
                                                            if ui
                                                                .add_enabled(
                                                                    can_play,
                                                                    egui::Button::new(
                                                                        RichText::new(
                                                                            "A   Оригінал",
                                                                        )
                                                                        .size(14.0)
                                                                        .strong()
                                                                        .color(fg),
                                                                    )
                                                                    .fill(if phase
                                                                        == TestPhase::Playing(0)
                                                                    {
                                                                        Color32::from_rgb(
                                                                            43, 82, 112,
                                                                        )
                                                                    } else {
                                                                        raised
                                                                    })
                                                                    .stroke(egui::Stroke::NONE)
                                                                    .min_size(egui::vec2(
                                                                        button_width, 54.0,
                                                                    )),
                                                                )
                                                                .clicked()
                                                            {
                                                                requested_track = Some(0);
                                                            }
                                                            if ui
                                                                .add_enabled(
                                                                    can_play,
                                                                    egui::Button::new(
                                                                        RichText::new(
                                                                            "B   Очищений",
                                                                        )
                                                                        .size(14.0)
                                                                        .strong()
                                                                        .color(fg),
                                                                    )
                                                                    .fill(if phase
                                                                        == TestPhase::Playing(1)
                                                                    {
                                                                        Color32::from_rgb(
                                                                            38, 91, 77,
                                                                        )
                                                                    } else {
                                                                        raised
                                                                    })
                                                                    .stroke(egui::Stroke::NONE)
                                                                    .min_size(egui::vec2(
                                                                        button_width, 54.0,
                                                                    )),
                                                                )
                                                                .clicked()
                                                            {
                                                                requested_track = Some(1);
                                                            }
                                                        });

                                                        if let Some(metrics) = self.test_metrics {
                                                            ui.add_space(14.0);
                                                            ui.horizontal_wrapped(|ui| {
                                                                detail_tile(
                                                                    ui,
                                                                    "ЗМІНА ШУМУ В ПАУЗАХ",
                                                                    &format!(
                                                                        "{:+.1} дБ",
                                                                        metrics.noise_removed_db
                                                                    ),
                                                                    raised,
                                                                    fg,
                                                                    muted,
                                                                );
                                                                detail_tile(
                                                                    ui,
                                                                    "ЗМІНА РІВНЯ ГОЛОСУ",
                                                                    &format!(
                                                                        "{:+.1} дБ",
                                                                        metrics.voice_change_db
                                                                    ),
                                                                    raised,
                                                                    fg,
                                                                    muted,
                                                                );
                                                            });
                                                        }

                                                        if let (Some(cpu), Some(delay)) =
                                                            (self.test_cpu_percent, self.test_delay_ms)
                                                        {
                                                            ui.add_space(10.0);
                                                            ui.label(
                                                                RichText::new(format!(
                                                                    "CPU: {cpu:.1}% одного ядра   ·   затримка моделі: {delay:.0} мс"
                                                                ))
                                                                .size(11.0)
                                                                .color(muted),
                                                            );
                                                        }
                                                        if let Some(warning) =
                                                            self.test_warning.as_deref()
                                                        {
                                                            ui.add_space(8.0);
                                                            ui.label(
                                                                RichText::new(warning)
                                                                    .size(11.0)
                                                                    .color(Color32::from_rgb(
                                                                        238, 183, 111,
                                                                    )),
                                                            );
                                                        }
                                                    });
                                                    if let Some(track) = requested_track {
                                                        self.play_test_track(track);
                                                    }
                                                }
                                            }
                                        });
                                });
                        },
                    );
                });
            });

        if active
            || matches!(
                self.test_phase,
                TestPhase::Recording | TestPhase::Processing | TestPhase::Playing(_)
            )
        {
            context.request_repaint_after(Duration::from_millis(250));
        }
    }
}

fn surface_frame(fill: Color32, border: Color32) -> egui::Frame {
    egui::Frame::new()
        .fill(fill)
        .stroke(egui::Stroke::new(1.0, border))
        .corner_radius(egui::CornerRadius::same(16))
        .inner_margin(egui::Margin::same(20))
}

fn page_heading(
    ui: &mut egui::Ui,
    eyebrow: &str,
    title: &str,
    description: &str,
    accent: Color32,
    text: Color32,
    muted: Color32,
) {
    ui.label(RichText::new(eyebrow).size(10.0).strong().color(accent));
    ui.add_space(6.0);
    ui.label(RichText::new(title).size(27.0).strong().color(text));
    ui.add_space(4.0);
    ui.label(RichText::new(description).size(12.0).color(muted));
    ui.add_space(22.0);
}

fn nav_button(
    ui: &mut egui::Ui,
    label: &str,
    selected: bool,
    accent: Color32,
    text: Color32,
) -> bool {
    let width = ui.available_width();
    ui.add_sized(
        [width, 44.0],
        egui::Button::new(
            RichText::new(label)
                .size(13.0)
                .strong()
                .color(if selected { accent } else { text }),
        )
        .fill(if selected {
            Color32::from_rgb(28, 53, 54)
        } else {
            Color32::TRANSPARENT
        })
        .stroke(egui::Stroke::NONE),
    )
    .clicked()
}

fn choice_button(
    ui: &mut egui::Ui,
    width: f32,
    label: &str,
    selected: bool,
    accent: Color32,
    text: Color32,
    surface_alt: Color32,
) -> bool {
    ui.add_sized(
        [width, 42.0],
        egui::Button::new(
            RichText::new(label)
                .size(12.0)
                .strong()
                .color(if selected { accent } else { text }),
        )
        .fill(if selected {
            Color32::from_rgb(29, 62, 59)
        } else {
            surface_alt
        })
        .stroke(if selected {
            egui::Stroke::new(1.0, Color32::from_rgb(63, 133, 119))
        } else {
            egui::Stroke::NONE
        }),
    )
    .clicked()
}

fn detail_tile(
    ui: &mut egui::Ui,
    label: &str,
    value: &str,
    fill: Color32,
    text: Color32,
    muted: Color32,
) {
    egui::Frame::new()
        .fill(fill)
        .corner_radius(egui::CornerRadius::same(12))
        .inner_margin(egui::Margin::same(13))
        .show(ui, |ui| {
            ui.set_min_width(155.0);
            ui.label(RichText::new(label).size(9.0).strong().color(muted));
            ui.add_space(5.0);
            ui.label(RichText::new(value).size(13.0).strong().color(text));
        });
}

struct StartedEngine {
    engine: Engine,
    microphone_id: String,
    settings: EngineSettings,
    stream_status: String,
    model_status: String,
    fallback_warning: Option<String>,
}

fn preset_gains(preset: &str) -> [f64; vidar_dsp::EQ_BANDS] {
    let name = match preset {
        "clear" => "clear",
        "warm" => "warm",
        "soft" => "soft",
        "radio" => "broadcast",
        _ => "off",
    };
    vidar_dsp::eq_preset(name).unwrap_or([0.0; vidar_dsp::EQ_BANDS])
}

fn preset_label(preset: &str) -> &'static str {
    VOICE_PRESETS
        .iter()
        .find(|(key, _)| *key == preset)
        .map_or("Природний", |(_, label)| *label)
}

/// Finds a physical input and an already-installed cable output. Windows defaults are not changed.
fn enumerate_physical_microphones() -> Vec<Endpoint> {
    thread::spawn(|| {
        let audio = WinAudio::new().ok()?;
        let default_id = audio
            .default_endpoint(Flow::Capture)
            .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
            .map(|endpoint| endpoint.id);
        let mut microphones = audio
            .endpoints(Flow::Capture)
            .into_iter()
            .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
            .collect::<Vec<_>>();
        microphones.sort_by(|left, right| {
            let left_default = default_id.as_deref() == Some(left.id.as_str());
            let right_default = default_id.as_deref() == Some(right.id.as_str());
            right_default
                .cmp(&left_default)
                .then_with(|| left.name.to_lowercase().cmp(&right.name.to_lowercase()))
        });
        Some(microphones)
    })
    .join()
    .ok()
    .flatten()
    .unwrap_or_default()
}

/// Keep the adaptive gate focused on intelligibility rather than aggressive silence.
fn tune_gate_for_speech_intelligibility(settings: &mut EngineSettings) {
    settings.gate.threshold = 0.64;
    settings.gate.close_threshold = 0.48;
    settings.gate.hangover_ms = 420.0;
    settings.gate.onset_threshold = 0.30;
    settings.gate.onset_snr_db = 8.0;
    settings.gate.floor_gain = 0.08;
    settings.gate.sustain_snr_db = 5.0;
    settings.gate.sustain_threshold = 0.20;
}

fn start_engine(
    preset: &str,
    voice_effect: VoiceEffectControl,
    selected_microphone_id: Option<String>,
) -> Result<StartedEngine, String> {
    let endpoints = thread::spawn(move || -> Result<(Endpoint, Endpoint), String> {
        let audio = WinAudio::new().map_err(|error| error.to_string())?;

        let microphone = if let Some(id) = selected_microphone_id.as_deref() {
            audio
                .endpoint(id)
                .filter(|endpoint| {
                    endpoint.is_active() && endpoint.flow == Flow::Capture && !endpoint.is_virtual()
                })
                .ok_or_else(|| {
                    "Вибраний мікрофон більше недоступний. Онови список пристроїв.".to_owned()
                })?
        } else {
            audio
                .default_endpoint(Flow::Capture)
                .filter(|endpoint| endpoint.is_active() && !endpoint.is_virtual())
                .or_else(|| best_physical_mic(&audio))
                .ok_or_else(|| "Фізичний мікрофон не знайдено.".to_owned())?
        };

        let cable_output = cable_render(&audio, None).ok_or_else(|| {
            "VB-CABLE не знайдено. Встанови його окремо з офіційного сайту VB-Audio.".to_owned()
        })?;

        Ok((microphone, cable_output))
    })
    .join()
    .map_err(|_| "Не вдалося перевірити аудіопристрої.".to_owned())??;

    let (microphone, cable_output) = endpoints;
    let mut settings = EngineSettings::from_config(&Config::default(), microphone.is_laptop_mic());
    tune_gate_for_speech_intelligibility(&mut settings);
    settings.eq_db = preset_gains(preset);

    let selection = create_preferred_denoiser()?;
    let model_status = selection.label.to_owned();
    let fallback_warning = selection.warning;
    let processor = with_voice_effect(selection.processor, voice_effect);

    let engine = Engine::start(
        EngineConfig {
            input_id: Some(microphone.id.clone()),
            output_id: Some(cable_output.id),
            settings: settings.clone(),
            raw_capture: false,
            low_latency: false,
            bluetooth_buffer: microphone.bus.is_bluetooth(),
        },
        Some(processor),
    )
    .map_err(|error| format!("Не вдалося запустити обробку: {error:?}"))?;

    let stream_status = format!(
        "Обробка активна: {} → {}",
        engine.info().input_name,
        engine.info().output_name
    );

    Ok(StartedEngine {
        engine,
        microphone_id: microphone.id,
        settings,
        stream_status,
        model_status,
        fallback_warning,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_voice_preset_has_a_finite_bounded_eq_curve() {
        for (key, _) in VOICE_PRESETS {
            let gains = preset_gains(key);
            assert!(
                gains
                    .iter()
                    .all(|gain| gain.is_finite() && gain.abs() <= vidar_dsp::EQ_MAX_DB),
                "invalid EQ gains in preset {key}"
            );
        }
    }

    #[test]
    fn speech_gate_uses_less_aggressive_thresholds_and_audible_floor() {
        let mut settings = EngineSettings::from_config(&Config::default(), false);
        tune_gate_for_speech_intelligibility(&mut settings);

        assert_eq!(settings.gate.threshold, 0.64);
        assert_eq!(settings.gate.close_threshold, 0.48);
        assert_eq!(settings.gate.hangover_ms, 420.0);
        assert_eq!(settings.gate.onset_threshold, 0.30);
        assert_eq!(settings.gate.onset_snr_db, 8.0);
        assert_eq!(settings.gate.floor_gain, 0.08);
        assert_eq!(settings.gate.sustain_snr_db, 5.0);
        assert_eq!(settings.gate.sustain_threshold, 0.20);
    }

    #[test]
    fn natural_preset_is_flat_and_radio_uses_broadcast_curve() {
        assert_eq!(preset_gains("natural"), [0.0; vidar_dsp::EQ_BANDS]);
        assert_eq!(
            preset_gains("radio"),
            vidar_dsp::eq_preset("broadcast").unwrap()
        );
    }
}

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

const VOICE_EFFECTS: [(&str, &str); 7] = [
    ("natural", "Звичайний"),
    ("female", "Жіночий"),
    ("demon", "Демонічний"),
    ("robot", "Робот"),
    ("alien", "Прибулець"),
    ("ghost", "Привид"),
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
        let mut visuals = egui::Visuals::dark();
        let background = Color32::from_rgb(13, 18, 29);
        let text = Color32::from_rgb(235, 242, 249);
        let muted = Color32::from_rgb(151, 166, 184);
        let accent = Color32::from_rgb(87, 210, 190);

        visuals.panel_fill = background;
        visuals.window_fill = background;
        visuals.extreme_bg_color = Color32::from_rgb(8, 12, 20);
        visuals.faint_bg_color = Color32::from_rgb(28, 39, 55);
        visuals.hyperlink_color = accent;
        visuals.selection.bg_fill = Color32::from_rgb(35, 105, 103);
        visuals.widgets.inactive.bg_fill = Color32::from_rgb(30, 43, 60);
        visuals.widgets.inactive.weak_bg_fill = Color32::from_rgb(30, 43, 60);
        visuals.widgets.inactive.fg_stroke = egui::Stroke::new(1.0, text);
        visuals.widgets.inactive.bg_stroke = egui::Stroke::new(1.0, Color32::from_rgb(54, 72, 94));
        visuals.widgets.hovered.bg_fill = Color32::from_rgb(39, 61, 78);
        visuals.widgets.hovered.weak_bg_fill = Color32::from_rgb(39, 61, 78);
        visuals.widgets.hovered.bg_stroke = egui::Stroke::new(1.0, accent);
        visuals.widgets.hovered.fg_stroke = egui::Stroke::new(1.0, text);
        visuals.widgets.active.bg_fill = Color32::from_rgb(35, 105, 103);
        visuals.widgets.active.weak_bg_fill = Color32::from_rgb(35, 105, 103);
        visuals.widgets.active.bg_stroke = egui::Stroke::new(1.0, accent);
        visuals.widgets.active.fg_stroke = egui::Stroke::new(1.0, text);
        visuals.widgets.noninteractive.fg_stroke = egui::Stroke::new(1.0, text);
        visuals.widgets.inactive.corner_radius = egui::CornerRadius::same(8);
        visuals.widgets.hovered.corner_radius = egui::CornerRadius::same(8);
        visuals.widgets.active.corner_radius = egui::CornerRadius::same(8);
        context.set_visuals(visuals);

        self.refresh_test_events();
        self.refresh_health();

        let active = self.engine.is_some();
        let can_change_options = matches!(self.test_phase, TestPhase::Idle | TestPhase::Ready);

        egui::CentralPanel::default()
            .frame(
                egui::Frame::new()
                    .fill(background)
                    .inner_margin(egui::Margin::same(16)),
            )
            .show(ui, |ui| {
                egui::ScrollArea::vertical()
                    .auto_shrink([false, false])
                    .show(ui, |ui| {
                        // Compact application header. All content below uses one
                        // vertical column so controls never compete for narrow widths.
                        ui.horizontal(|ui| {
                            egui::Frame::new()
                                .fill(Color32::from_rgb(23, 73, 76))
                                .stroke(egui::Stroke::new(
                                    1.0,
                                    Color32::from_rgb(54, 139, 132),
                                ))
                                .corner_radius(egui::CornerRadius::same(10))
                                .inner_margin(egui::Margin::same(9))
                                .show(ui, |ui| {
                                    ui.label(
                                        RichText::new("LV")
                                            .size(19.0)
                                            .strong()
                                            .color(accent),
                                    );
                                });
                            ui.add_space(9.0);
                            ui.vertical(|ui| {
                                ui.label(
                                    RichText::new("LISERDI Voice")
                                        .size(24.0)
                                        .strong()
                                        .color(text),
                                );
                                ui.label(
                                    RichText::new("Чистий голос · локальна обробка")
                                        .size(11.0)
                                        .color(muted),
                                );
                            });
                            ui.with_layout(
                                egui::Layout::right_to_left(egui::Align::Center),
                                |ui| {
                                    let (label, fill, dot) = if active {
                                        (
                                            "АКТИВНО",
                                            Color32::from_rgb(22, 68, 58),
                                            Color32::from_rgb(100, 228, 177),
                                        )
                                    } else {
                                        (
                                            "ВИМКНЕНО",
                                            Color32::from_rgb(35, 47, 64),
                                            Color32::from_rgb(155, 174, 195),
                                        )
                                    };
                                    egui::Frame::new()
                                        .fill(fill)
                                        .corner_radius(egui::CornerRadius::same(16))
                                        .inner_margin(egui::Margin::symmetric(9, 7))
                                        .show(ui, |ui| {
                                            ui.horizontal(|ui| {
                                                ui.label(
                                                    RichText::new("●")
                                                        .size(10.0)
                                                        .color(dot),
                                                );
                                                ui.label(
                                                    RichText::new(label)
                                                        .size(9.0)
                                                        .strong()
                                                        .color(text),
                                                );
                                            });
                                        });
                                },
                            );
                        });

                        ui.add_space(14.0);

                        // Navigation changes the visible workspace instead of
                        // stacking every control into one long form.
                        ui.horizontal_wrapped(|ui| {
                            for (view, label) in [
                                (AppView::Home, "Огляд"),
                                (AppView::Voice, "Голос і мікрофон"),
                                (AppView::Test, "Тестування"),
                            ] {
                                let selected = self.active_view == view;
                                let button = egui::Button::new(
                                    RichText::new(label)
                                        .size(12.0)
                                        .strong()
                                        .color(if selected { accent } else { text }),
                                )
                                .fill(if selected {
                                    Color32::from_rgb(30, 69, 70)
                                } else {
                                    Color32::from_rgb(24, 34, 49)
                                })
                                .stroke(egui::Stroke::new(
                                    1.0,
                                    if selected {
                                        Color32::from_rgb(63, 147, 137)
                                    } else {
                                        Color32::from_rgb(42, 57, 75)
                                    },
                                ));
                                if ui.add(button).clicked() {
                                    self.active_view = view;
                                }
                            }
                        });

                        ui.add_space(13.0);

                        match self.active_view {
                            AppView::Home => {
                                card_frame().show(ui, |ui| {
                                    ui.label(
                                        RichText::new("ОБРОБКА МІКРОФОНА")
                                            .size(9.0)
                                            .strong()
                                            .color(accent),
                                    );
                                    ui.add_space(4.0);
                                    ui.label(
                                        RichText::new(if active {
                                            "Твій голос очищується"
                                        } else {
                                            "Готовий до роботи"
                                        })
                                        .size(20.0)
                                        .strong()
                                        .color(text),
                                    );
                                    ui.add_space(11.0);

                                    let (button_label, button_fill) = if active {
                                        (
                                            "ВИМКНУТИ ОБРОБКУ",
                                            Color32::from_rgb(137, 62, 70),
                                        )
                                    } else {
                                        (
                                            "УВІМКНУТИ ЧИСТИЙ ГОЛОС",
                                            Color32::from_rgb(35, 139, 119),
                                        )
                                    };
                                    let clicked = ui
                                        .add_sized(
                                            [ui.available_width(), 54.0],
                                            egui::Button::new(
                                                RichText::new(button_label)
                                                    .size(15.0)
                                                    .strong(),
                                            )
                                            .fill(button_fill),
                                        )
                                        .clicked();
                                    if clicked {
                                        self.toggle_processing();
                                    }

                                    ui.add_space(10.0);
                                    let status_color = if self.status_is_error {
                                        Color32::from_rgb(245, 133, 133)
                                    } else if active {
                                        Color32::from_rgb(119, 220, 177)
                                    } else {
                                        muted
                                    };
                                    ui.label(
                                        RichText::new(self.status.as_str())
                                            .size(11.0)
                                            .color(status_color),
                                    );

                                    if active {
                                        ui.add_space(10.0);
                                        ui.horizontal_wrapped(|ui| {
                                            metric_chip(
                                                ui,
                                                "МОДЕЛЬ",
                                                self.model_status.as_str(),
                                                Color32::from_rgb(173, 213, 255),
                                            );
                                            if let Some(engine) = self.engine.as_ref() {
                                                let load =
                                                    engine.meters().snapshot().load * 100.0;
                                                metric_chip(
                                                    ui,
                                                    "CPU",
                                                    &format!("{load:.1}% одного ядра"),
                                                    text,
                                                );
                                            }
                                        });
                                    }

                                    if let Some(warning) = self.fallback_warning.as_deref() {
                                        ui.add_space(8.0);
                                        ui.label(
                                            RichText::new(format!("Увага: {warning}"))
                                                .size(11.0)
                                                .color(Color32::from_rgb(244, 183, 111)),
                                        );
                                    }
                                });

                                ui.add_space(12.0);

                                card_frame().show(ui, |ui| {
                                    section_heading(
                                        ui,
                                        "ПОТОЧНІ НАЛАШТУВАННЯ",
                                        "Твій звуковий ланцюг",
                                        accent,
                                        text,
                                        muted,
                                    );
                                    let microphone = self
                                        .preferences
                                        .microphone_name
                                        .as_deref()
                                        .unwrap_or("Автовибір Windows");
                                    ui.add_space(5.0);
                                    ui.label(
                                        RichText::new("МІКРОФОН")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.label(
                                        RichText::new(microphone)
                                            .size(13.0)
                                            .color(text),
                                    );
                                    ui.add_space(8.0);
                                    ui.label(
                                        RichText::new("ПРОФІЛЬ ГОЛОСУ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.label(
                                        RichText::new(preset_label(&self.voice_preset))
                                            .size(13.0)
                                            .strong()
                                            .color(text),
                                    );
                                    ui.add_space(8.0);
                                    ui.label(
                                        RichText::new("ЕФЕКТ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    let effect_label = VOICE_EFFECTS
                                        .iter()
                                        .find(|(key, _)| {
                                            *key == self.selected_voice_effect.as_str()
                                        })
                                        .map_or("Звичайний", |(_, label)| *label);
                                    ui.label(
                                        RichText::new(effect_label)
                                            .size(13.0)
                                            .color(text),
                                    );
                                    ui.add_space(10.0);
                                    if ui
                                        .add_sized(
                                            [ui.available_width(), 38.0],
                                            egui::Button::new("Налаштувати мікрофон і голос"),
                                        )
                                        .clicked()
                                    {
                                        self.active_view = AppView::Voice;
                                    }
                                    if ui
                                        .add_sized(
                                            [ui.available_width(), 38.0],
                                            egui::Button::new("Відкрити тест мікрофона"),
                                        )
                                        .clicked()
                                    {
                                        self.active_view = AppView::Test;
                                    }
                                });

                                ui.add_space(12.0);
                                ui.horizontal_wrapped(|ui| {
                                    ui.label(
                                        RichText::new("● ЛОКАЛЬНА ОБРОБКА")
                                            .size(9.0)
                                            .strong()
                                            .color(accent),
                                    );
                                    ui.label(
                                        RichText::new(
                                            "Записи тесту зберігаються лише в оперативній пам'яті.",
                                        )
                                        .size(9.0)
                                        .color(muted),
                                    );
                                });
                            }

                            AppView::Voice => {
                                card_frame().show(ui, |ui| {
                                    section_heading(
                                        ui,
                                        "01",
                                        "Мікрофон",
                                        accent,
                                        text,
                                        muted,
                                    );
                                    ui.add_space(7.0);
                                    ui.label(
                                        RichText::new("ДЖЕРЕЛО ВХІДНОГО ЗВУКУ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );

                                    let microphones = self.microphones.clone();
                                    let mut selected_microphone_id =
                                        self.preferences.microphone_id.clone();
                                    let selected_microphone_label = selected_microphone_id
                                        .as_deref()
                                        .and_then(|id| {
                                            microphones.iter().find(|mic| mic.id == id)
                                        })
                                        .map_or_else(
                                            || "Автовибір Windows".to_owned(),
                                            |mic| mic.name.clone(),
                                        );
                                    let microphone_before = selected_microphone_id.clone();

                                    ui.add_enabled_ui(!active, |ui| {
                                        egui::ComboBox::from_id_salt("input_microphone")
                                            .width(ui.available_width().min(560.0))
                                            .selected_text(selected_microphone_label)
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
                                                "Мікрофон: автовибір Windows.".to_owned(),
                                                |name| format!("Мікрофон: {name}."),
                                            );
                                        self.status_is_error = false;
                                        self.persist_preferences();
                                    }

                                    ui.add_space(7.0);
                                    let mut refresh_microphones = false;
                                    if ui
                                        .add_enabled(
                                            !active,
                                            egui::Button::new("Оновити список пристроїв"),
                                        )
                                        .clicked()
                                    {
                                        refresh_microphones = true;
                                    }
                                    if refresh_microphones {
                                        self.refresh_microphones();
                                    }

                                    let microphone_hint = if active {
                                        "Щоб змінити мікрофон, спочатку вимкни обробку."
                                    } else if microphones.is_empty() {
                                        "Не знайдено активних фізичних мікрофонів."
                                    } else {
                                        "Вибраний пристрій буде збережено автоматично."
                                    };
                                    ui.add_space(4.0);
                                    ui.label(
                                        RichText::new(microphone_hint)
                                            .size(10.0)
                                            .color(muted),
                                    );
                                });

                                ui.add_space(12.0);

                                card_frame().show(ui, |ui| {
                                    section_heading(
                                        ui,
                                        "02",
                                        "Профіль звучання",
                                        accent,
                                        text,
                                        muted,
                                    );
                                    ui.add_space(7.0);
                                    ui.label(
                                        RichText::new(
                                            "Еквалайзер змінює тембр, але не силу шумозаглушення.",
                                        )
                                        .size(10.0)
                                        .color(muted),
                                    );

                                    let mut requested_preset = None;
                                    ui.add_enabled_ui(can_change_options, |ui| {
                                        ui.horizontal_wrapped(|ui| {
                                            for (key, label) in VOICE_PRESETS {
                                                let selected = self.voice_preset == key;
                                                if ui
                                                    .selectable_label(
                                                        selected,
                                                        RichText::new(label).size(12.0),
                                                    )
                                                    .clicked()
                                                {
                                                    requested_preset = Some(key.to_owned());
                                                }
                                            }
                                        });
                                    });
                                    if let Some(preset) = requested_preset {
                                        self.apply_voice_preset(&preset);
                                    }

                                    ui.add_space(12.0);
                                    ui.separator();
                                    ui.add_space(10.0);
                                    ui.label(
                                        RichText::new("ГОЛОСОВІ ЕФЕКТИ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.label(
                                        RichText::new(
                                            "Ефекти змінюють висоту й характер голосу після очищення.",
                                        )
                                        .size(10.0)
                                        .color(muted),
                                    );

                                    let mut requested_effect = None;
                                    ui.add_enabled_ui(can_change_options, |ui| {
                                        ui.horizontal_wrapped(|ui| {
                                            for (key, label) in VOICE_EFFECTS {
                                                let selected =
                                                    self.selected_voice_effect == key;
                                                if ui
                                                    .selectable_label(
                                                        selected,
                                                        RichText::new(label).size(12.0),
                                                    )
                                                    .clicked()
                                                {
                                                    requested_effect = Some(key.to_owned());
                                                }
                                            }
                                        });
                                    });
                                    if let Some(effect) = requested_effect {
                                        self.apply_voice_effect(&effect);
                                    }

                                    if !can_change_options {
                                        ui.add_space(5.0);
                                        ui.label(
                                            RichText::new(
                                                "Заверши тестування, щоб змінити ці налаштування.",
                                            )
                                            .size(10.0)
                                            .color(muted),
                                        );
                                    }
                                });

                                ui.add_space(10.0);
                                if ui
                                    .add_sized(
                                        [ui.available_width(), 38.0],
                                        egui::Button::new("← Повернутися до огляду"),
                                    )
                                    .clicked()
                                {
                                    self.active_view = AppView::Home;
                                }
                            }

                            AppView::Test => {
                                card_frame().show(ui, |ui| {
                                    section_heading(
                                        ui,
                                        "01",
                                        "Перевірка мікрофона",
                                        accent,
                                        text,
                                        muted,
                                    );
                                    ui.add_space(5.0);
                                    ui.label(
                                        RichText::new(
                                            "Запиши короткий фрагмент і порівняй оригінал з очищеним голосом.",
                                        )
                                        .size(11.0)
                                        .color(muted),
                                    );
                                    ui.add_space(11.0);

                                    ui.label(
                                        RichText::new("ТРИВАЛІСТЬ ЗАПИСУ")
                                            .size(9.0)
                                            .strong()
                                            .color(muted),
                                    );
                                    ui.horizontal(|ui| {
                                        ui.selectable_value(
                                            &mut self.test_seconds,
                                            5,
                                            "5 секунд",
                                        );
                                        ui.selectable_value(
                                            &mut self.test_seconds,
                                            10,
                                            "10 секунд",
                                        );
                                    });

                                    ui.add_space(10.0);
                                    match self.test_phase {
                                        TestPhase::Recording => {
                                            ui.add(
                                                egui::ProgressBar::new(self.test_progress)
                                                    .show_percentage()
                                                    .text("Запис голосу"),
                                            );
                                            if ui.button("Скасувати запис").clicked() {
                                                self.cancel_test_recording();
                                            }
                                        }
                                        TestPhase::Processing => {
                                            ui.horizontal(|ui| {
                                                ui.spinner();
                                                ui.label("Обробляю запис через DPDFNet…");
                                            });
                                        }
                                        TestPhase::Playing(_) => {
                                            ui.label(
                                                RichText::new(
                                                    "Відтворення зациклене. Нижче можна перемикати A/B.",
                                                )
                                                .size(10.0)
                                                .color(muted),
                                            );
                                            if ui.button("Зупинити прослуховування").clicked() {
                                                self.stop_test_playback();
                                            }
                                        }
                                        TestPhase::Idle | TestPhase::Ready => {
                                            let can_record =
                                                active && self.test_worker.is_none();
                                            if ui
                                                .add_enabled(
                                                    can_record,
                                                    egui::Button::new("●  Записати тест")
                                                        .fill(Color32::from_rgb(35, 119, 111)),
                                                )
                                                .clicked()
                                            {
                                                self.start_test_recording();
                                            }
                                            if !active {
                                                ui.label(
                                                    RichText::new(
                                                        "Спочатку увімкни очищення на вкладці «Огляд».",
                                                    )
                                                    .size(10.0)
                                                    .color(muted),
                                                );
                                            }
                                        }
                                    }

                                    ui.add_space(8.0);
                                    ui.label(
                                        RichText::new(self.test_status.as_str())
                                            .size(11.0)
                                            .color(if matches!(
                                                self.test_phase,
                                                TestPhase::Recording | TestPhase::Processing
                                            ) {
                                                accent
                                            } else {
                                                muted
                                            }),
                                    );

                                    if let Some(clip_length_samples) =
                                        self.test_clip.as_ref().map(|clip| clip.original.len())
                                    {
                                        let current_phase = self.test_phase;
                                        let can_play = self.test_worker.is_none()
                                            || matches!(
                                                current_phase,
                                                TestPhase::Playing(_)
                                            );
                                        let duration_seconds =
                                            clip_length_samples as f64 / 48_000.0;
                                        let model_status = self.test_model_status.clone();
                                        let mut requested_track = None;

                                        ui.add_space(12.0);
                                        ui.separator();
                                        ui.add_space(10.0);
                                        ui.label(
                                            RichText::new("ПОРІВНЯННЯ A/B")
                                                .size(9.0)
                                                .strong()
                                                .color(accent),
                                        );
                                        ui.add_space(6.0);
                                        ui.horizontal_wrapped(|ui| {
                                            let original_fill =
                                                if current_phase == TestPhase::Playing(0) {
                                                    Color32::from_rgb(45, 90, 112)
                                                } else {
                                                    Color32::from_rgb(30, 43, 60)
                                                };
                                            let cleaned_fill =
                                                if current_phase == TestPhase::Playing(1) {
                                                    Color32::from_rgb(35, 105, 91)
                                                } else {
                                                    Color32::from_rgb(30, 43, 60)
                                                };

                                            if ui
                                                .add_enabled(
                                                    can_play,
                                                    egui::Button::new("A · Оригінал")
                                                        .fill(original_fill),
                                                )
                                                .clicked()
                                            {
                                                requested_track = Some(0);
                                            }
                                            if ui
                                                .add_enabled(
                                                    can_play,
                                                    egui::Button::new("B · Очищений")
                                                        .fill(cleaned_fill),
                                                )
                                                .clicked()
                                            {
                                                requested_track = Some(1);
                                            }
                                            ui.label(
                                                RichText::new(format!(
                                                    "{duration_seconds:.1} с · {model_status}"
                                                ))
                                                .size(10.0)
                                                .color(muted),
                                            );
                                        });

                                        if let Some(track) = requested_track {
                                            self.play_test_track(track);
                                        }

                                        if let Some(metrics) = self.test_metrics {
                                            ui.add_space(9.0);
                                            ui.horizontal_wrapped(|ui| {
                                                metric_chip(
                                                    ui,
                                                    "ШУМ У ПАУЗАХ",
                                                    &format!(
                                                        "{:+.1} дБ",
                                                        metrics.noise_removed_db
                                                    ),
                                                    text,
                                                );
                                                metric_chip(
                                                    ui,
                                                    "ЗМІНА ГОЛОСУ",
                                                    &format!(
                                                        "{:+.1} дБ",
                                                        metrics.voice_change_db
                                                    ),
                                                    text,
                                                );
                                            });
                                        }

                                        if let (Some(cpu), Some(delay)) =
                                            (self.test_cpu_percent, self.test_delay_ms)
                                        {
                                            ui.add_space(6.0);
                                            ui.label(
                                                RichText::new(format!(
                                                    "CPU: {cpu:.1}% одного ядра · затримка моделі: {delay:.0} мс"
                                                ))
                                                .size(10.0)
                                                .color(muted),
                                            );
                                        }

                                        if let Some(warning) = self.test_warning.as_deref() {
                                            ui.add_space(6.0);
                                            ui.label(
                                                RichText::new(warning)
                                                    .size(10.0)
                                                    .color(Color32::from_rgb(244, 183, 111)),
                                            );
                                        }
                                    }
                                });

                                ui.add_space(10.0);
                                if ui
                                    .add_sized(
                                        [ui.available_width(), 38.0],
                                        egui::Button::new("← Повернутися до огляду"),
                                    )
                                    .clicked()
                                {
                                    self.active_view = AppView::Home;
                                }
                            }
                        }

                        ui.add_space(14.0);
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

fn card_frame() -> egui::Frame {
    egui::Frame::new()
        .fill(Color32::from_rgb(19, 28, 42))
        .stroke(egui::Stroke::new(1.0, Color32::from_rgb(39, 55, 73)))
        .corner_radius(egui::CornerRadius::same(14))
        .inner_margin(egui::Margin::same(14))
}

fn section_heading(
    ui: &mut egui::Ui,
    number: &str,
    title: &str,
    accent: Color32,
    text: Color32,
    muted: Color32,
) {
    ui.horizontal(|ui| {
        ui.label(RichText::new(number).size(9.0).strong().color(accent));
        ui.label(RichText::new(title).size(15.0).strong().color(text));
    });
    ui.add_space(3.0);
    ui.label(
        RichText::new("────────────────")
            .size(8.0)
            .color(Color32::from_rgb(
                muted.r().saturating_sub(80),
                muted.g().saturating_sub(80),
                muted.b().saturating_sub(80),
            )),
    );
}

fn metric_chip(ui: &mut egui::Ui, label: &str, value: &str, value_color: Color32) {
    egui::Frame::new()
        .fill(Color32::from_rgb(27, 43, 60))
        .corner_radius(egui::CornerRadius::same(8))
        .inner_margin(egui::Margin::same(9))
        .show(ui, |ui| {
            ui.vertical(|ui| {
                ui.label(
                    RichText::new(label)
                        .size(8.0)
                        .strong()
                        .color(Color32::from_rgb(151, 166, 184)),
                );
                ui.label(RichText::new(value).size(12.0).strong().color(value_color));
            });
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

#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

#[cfg(windows)]
mod denoiser;
#[cfg(windows)]
mod windows_app;

#[cfg(windows)]
fn main() -> eframe::Result<()> {
    use eframe::egui;

    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_title("LISERDI Voice")
            .with_inner_size([460.0, 390.0])
            .with_min_inner_size([420.0, 350.0])
            .with_maximize_button(false),
        centered: true,
        ..Default::default()
    };

    eframe::run_native(
        "LISERDI Voice",
        options,
        Box::new(|_creation_context| Ok(Box::new(windows_app::LiserdiVoice::default()))),
    )
}

#[cfg(not(windows))]
fn main() {
    eprintln!("LISERDI Voice is currently a Windows-only application.");
}

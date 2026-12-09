//! Small, app-owned settings file for microphone and voice choices.

use std::fs::{self, File};
use std::io::{self, Write};
use std::path::PathBuf;

const HEADER: &str = "LISERDI_VOICE_SETTINGS_V1";

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Preferences {
    pub microphone_id: Option<String>,
    pub microphone_name: Option<String>,
    pub voice_preset: String,
    pub voice_effect: String,
}

impl Default for Preferences {
    fn default() -> Self {
        Self {
            microphone_id: None,
            microphone_name: None,
            voice_preset: "natural".to_owned(),
            voice_effect: "natural".to_owned(),
        }
    }
}

fn settings_path() -> PathBuf {
    let root = std::env::var_os("APPDATA")
        .or_else(|| std::env::var_os("LOCALAPPDATA"))
        .or_else(|| std::env::var_os("USERPROFILE"))
        .map(PathBuf::from)
        .unwrap_or_else(std::env::temp_dir);
    root.join("LISERDI Voice").join("settings.ini")
}

fn encode_hex(value: &str) -> String {
    let mut encoded = String::with_capacity(value.len() * 2);
    for byte in value.as_bytes() {
        encoded.push_str(&format!("{byte:02x}"));
    }
    encoded
}

fn decode_hex(value: &str) -> Option<String> {
    if value.len() % 2 != 0 {
        return None;
    }
    let bytes = (0..value.len())
        .step_by(2)
        .map(|index| u8::from_str_radix(&value[index..index + 2], 16).ok())
        .collect::<Option<Vec<_>>>()?;
    String::from_utf8(bytes).ok()
}

impl Preferences {
    pub fn load() -> Self {
        let Ok(contents) = fs::read_to_string(settings_path()) else {
            return Self::default();
        };
        let mut lines = contents.lines();
        if lines.next() != Some(HEADER) {
            return Self::default();
        }

        let mut preferences = Self::default();
        for line in lines {
            let Some((key, value)) = line.split_once('=') else {
                continue;
            };
            match key {
                "microphone_id" => {
                    preferences.microphone_id = decode_hex(value).filter(|s| !s.is_empty())
                }
                "microphone_name" => {
                    preferences.microphone_name = decode_hex(value).filter(|s| !s.is_empty())
                }
                "voice_preset"
                    if matches!(value, "natural" | "clear" | "warm" | "soft" | "radio") =>
                {
                    preferences.voice_preset = value.to_owned();
                }
                "voice_effect"
                    if matches!(value, "natural" | "female" | "demon" | "chipmunk") =>
                {
                    preferences.voice_effect = value.to_owned();
                }
                _ => {}
            }
        }
        preferences
    }

    pub fn save(&self) -> io::Result<()> {
        let path = settings_path();
        let parent = path.parent().ok_or_else(|| {
            io::Error::new(io::ErrorKind::InvalidInput, "settings path has no parent")
        })?;
        fs::create_dir_all(parent)?;

        let contents = format!(
            "{HEADER}\nmicrophone_id={}\nmicrophone_name={}\nvoice_preset={}\nvoice_effect={}\n",
            self.microphone_id
                .as_deref()
                .map(encode_hex)
                .unwrap_or_default(),
            self.microphone_name
                .as_deref()
                .map(encode_hex)
                .unwrap_or_default(),
            self.voice_preset,
            self.voice_effect
        );
        let temporary = parent.join(format!(".settings-{}.tmp", std::process::id()));
        let result = (|| -> io::Result<()> {
            let mut file = File::create(&temporary)?;
            file.write_all(contents.as_bytes())?;
            file.sync_all()?;
            drop(file);

            if path.exists() {
                fs::remove_file(&path)?;
            }
            fs::rename(&temporary, &path)?;
            Ok(())
        })();
        if result.is_err() {
            let _ = fs::remove_file(&temporary);
        }
        result
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn hex_round_trip_preserves_unicode_and_device_ids() {
        for value in [
            "{0.0.1.00000000}.{4c5be058-7443-489e-bb45-46faebd06431}",
            "Мікрофон (Realtek(R) Audio)",
        ] {
            assert_eq!(decode_hex(&encode_hex(value)).as_deref(), Some(value));
        }
    }

    #[test]
    fn invalid_hex_is_rejected() {
        assert!(decode_hex("0").is_none());
        assert!(decode_hex("gg").is_none());
        assert!(decode_hex("ff").is_none());
    }
}

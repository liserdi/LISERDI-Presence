# Implementation notes — first Windows prototype

Date: 2026-12-08  
Status: source compiles and unit tests pass on the Windows CI runner; release artifact still pending.

## What is implemented in source

- A small Ukrainian Windows window with one start/stop button.
- The default physical Windows microphone is used when it is not virtual; otherwise the first
  available physical microphone is selected.
- The stream is sent only to the playback endpoint of an already-installed VB-CABLE.
- The Vidar WASAPI engine and DSP chain are consumed from the pinned Git revision documented in
  [UPSTREAM_BASELINES.md](UPSTREAM_BASELINES.md).
- Noise suppression is adapted through `nnnoiseless 0.5.2` (RNNoise), with model warm-up before
  starting the real-time audio engine.
- The Discord input device is expected to be VB-CABLE's recording endpoint
  (normally shown as `CABLE Output (VB-Audio Virtual Cable)`).

## Deliberate safety choices

- No VB-CABLE driver is bundled or installed by the application.
- No Windows default input or output device is changed.
- A virtual/loopback capture endpoint is never selected as the input microphone.
- The application does not expose recording, cloud processing, telemetry, updater, or network
  client features.
- Source builds fetch pinned Rust code and crate dependencies at build time. This is distinct
  from runtime behaviour.
- CI runs a static source guard against common direct network APIs. This does not prove that
  transitive dependencies or the final binary never open a network connection; that requires
  a separate Windows traffic audit.

## Why RNNoise first

Vidar's bundled RNNoise build expects a separate large model-data download and native C build.
For the first CPU prototype we use the pure-Rust `nnnoiseless` port instead. It works in
480-sample frames at 48 kHz, matches the frame contract used by the selected Vidar DSP pipeline,
and avoids a native RNNoise toolchain step.

DPDFNet/ONNX is not removed from the long-term evaluation. It is deferred until the first
Windows build and ZBook measurements show whether the lighter baseline is adequate.

## Current limitations

- Windows CI has passed `cargo fmt`, `cargo check`, and `cargo test --all-targets` for the
  current prototype revision.
- Release build and temporary artifact upload are still pending.
- Cargo.lock is generated during CI and will be included in the build artifact, but it is not yet
  committed to the repository.
- There is no microphone selector or persisted device preference yet.
- VB-CABLE must already be installed by the user.
- Discord has to be configured manually to use the cable's recording endpoint.
- CPU use, end-to-end latency, voice naturalness, reconnect handling, and 30-minute stability
  have not yet been tested on the HP ZBook.
- No installer or public release exists.

# Implementation notes — DPDFNet transition

Date: 2026-12-09  
Status: DPDFNet integration and portable-asset preparation are committed to main. The new Windows CI run is the next verification gate; no claim is made yet about successful compilation or live quality on the HP ZBook.

## What changed

- The app now requests DPDFNet Voice HD (dpdfnet2_48khz_hr) first, using Vidar's pinned vidar-denoise crate.
- DPDFNet uses the spectral speech detector to avoid running a second RNNoise network solely for VAD.
- If DPDFNet cannot initialise because the model or ONNX Runtime is missing/unavailable, create_with_fallback selects RNNoise. The UI explicitly identifies the fallback and shows the primary-model error.
- The UI displays the active denoiser and the audio processing time as a percentage of one CPU core.
- The app uses ONNX Runtime CPU execution. No NVIDIA GPU is required.
- The app still captures a physical microphone and plays only to an already-installed VB-CABLE playback endpoint. Discord should capture from VB-CABLE's recording endpoint.

## Runtime assets

The Windows build uses scripts/prepare-runtime.ps1 to prepare external assets:

- RNNoise model source for the pinned Vidar dependency's C build, SHA-256 checked against its committed model_version.
- DPDFNet Voice HD ONNX file, pinned to Hugging Face revision dd6818d00f50c836fed43a6243ebe49116de5964 and SHA-256 checked.
- Microsoft ONNX Runtime 1.32.0 from the official NuGet package, with the package SHA-256 checked.
- Required model/runtime licence notices in the portable bundle.

The model and DLL are placed beside the executable in models/ and the bundle root respectively. They are not committed to Git. The running app loads them from disk and does not fetch assets from the network.

## Expected trade-offs

- DPDFNet Voice HD has a longer algorithmic delay than RNNoise (the model pipeline contributes about 50 ms before WASAPI/VB-CABLE/Discord buffering).
- Upstream Vidar's published benchmarks report a clear quality improvement over RNNoise, but those are upstream test-set results, not measurements on the user's microphone.
- Upstream reports around 0.88 ms per 10 ms frame with the spectral detector on a Ryzen 7 9800X3D. This is not a prediction for the older HP ZBook CPU; the application now displays the live processing load so it can be measured there.
- The app uses an explicit RNNoise fallback instead of silently passing unprocessed audio if DPDFNet cannot load.

## Privacy and safety choices

- No VB-CABLE driver is bundled or installed.
- No Windows default input or output device is changed.
- No recording, cloud processing, telemetry, updater or application-owned network client is added.
- Downloading model/build assets happens only in the build-preparation script. Every model/archive/package is checked against a pinned SHA-256 before use.
- The static source guard covers common direct network APIs in the app's Rust source. It does not prove that transitive dependencies or the final binary never open a network connection; a separate Windows traffic audit remains required.

## Remaining verification

- New Windows CI run: formatting, source guard, compile, tests and release build.
- Confirm the CI portable package contains the EXE, DPDFNet model, ONNX Runtime DLL and licence notices.
- Run the new build on the user's ZBook; verify the UI reports DPDFNet Voice HD rather than RNNoise fallback.
- Compare raw / RNNoise / DPDFNet with the same microphone and Discord settings.
- Measure CPU, latency, memory, dropouts and 30-minute stability.
- Perform a Windows runtime network-traffic audit before any public release.

No installer or public release is ready yet.

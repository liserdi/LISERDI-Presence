# Implementation notes — DPDFNet, A/B voice test, EQ presets and voice effects

Date: 2026-12-09  
Status: DPDFNet, the in-memory test recorder, A/B playback, five EQ profiles and experimental pitch/formant voice effects have been added to main. Windows CI and hardware verification are required before calling the new effects complete.

## DPDFNet engine

- The app requests DPDFNet Voice HD (dpdfnet2_48khz_hr) first, using Vidar's pinned vidar-denoise crate.
- DPDFNet uses the spectral speech detector to avoid running a second RNNoise network solely for VAD.
- If DPDFNet cannot initialise because the model or ONNX Runtime is missing/unavailable, create_with_fallback selects RNNoise. The UI explicitly identifies the fallback and shows the primary-model error.
- The UI displays the active denoiser and the audio processing time as a percentage of one CPU core.
- The app uses ONNX Runtime CPU execution. No NVIDIA GPU is required.

### Speech-preserving denoising and gate

- DPDFNet is configured with a 15 dB maximum per-bin attenuation limit. The limiter mixes a bounded share of the time-aligned original spectrum back into the enhanced spectrum; it does not disable the neural denoiser.
- The adaptive gate uses a lower open/close threshold, a longer hangover, a more permissive onset/sustain rule, and a slightly higher closed-state floor to reduce clipped quiet syllables.
- These values are a first speech-first balance based on the user's HP ZBook listening feedback. The trade-off must be checked again on the same microphone: preserve word beginnings and consonants without bringing clicks and keyboard taps back.

## Test recorder and A/B playback

- The UI offers an explicitly initiated 5- or 10-second test.
- The test worker opens the same physical microphone with Vidar's WASAPI shared-mode recorder. The upstream Vidar worker uses the same pattern while live noise cancellation is running.
- Captured mono samples are held in memory only.
- The worker creates the same preferred denoiser, then calls Vidar's offline voice_test::process. That function uses the same Processor and aligns the output with the original.
- A/B playback uses voice_test::Playback with original and cleaned tracks, loops until stopped, and switches tracks through an AtomicUsize. The Vidar playback function crossfades when the selected track changes.
- Playback is routed to the default active physical render device (or another physical render fallback), never to the VB-CABLE endpoint.
- No WAV/MP3 files are created. A new test replaces the previous clip; application shutdown cancels any active test/playback and releases the buffers.
- The displayed noise/voice values are rough estimates from a short clip, not objective speech-quality scores.

## EQ voice profiles

- Natural is flat EQ.
- Clear, Warm and Soft use the corresponding presets already defined in pinned Vidar VoiceEq.
- Radio uses Vidar's existing Broadcast curve.
- EQ changes are applied through Engine.controls().set_eq and are crossfaded by Vidar's VoiceEq.
- Test processing receives the selected EQ curve in its EngineSettings snapshot.

## Experimental pitch/formant voice effects

- The optional effects wrap the selected Denoiser. DPDFNet still runs first; audio-stretch modifies its output frame afterwards.
- Dependency: locally vendored audio-stretch 0.1.0, MIT, a Rust port of Signalsmith Stretch 1.3.2.
- The only local upstream-source change adds Send to the stored frequency-map closure type and setter bound. The app does not set a custom map; the bound makes the dependency safely movable into Vidar's worker thread without unsafe code.
- Original upstream revision: d5c351dfd7c31c5cd34e6790fbda04637cc4c91e.
- The mono 48-kHz stretcher uses the cheaper preset, configured once before the live stream. Each 10-ms frame is sent through process_interleaved using stack buffers; no audio-thread heap allocation is intended.
- Feminine: +8 semitones pitch, +5 semitones formant shift, plus a light presence EQ. This is a stronger experimental shift and still needs subjective listening tests.
- Demon: -6 semitones pitch, -3 semitones formant shift, darker EQ, soft saturation and a 25-ms feedback echo.
- Natural is transparent and adds no pitch-shifter latency. The wrapper reads the selected effect from an atomic control so the UI can change it without restarting WASAPI. A short fade-in/out reduces switching artefacts.
- The wrapper adds the audio-stretch output_latency() to the inner model delay and delays level measurements by the corresponding number of 10-ms frames so the adaptive gate stays aligned.
- The voice-test worker snapshots the selected effect at record start and uses the same wrapper for its offline A/B processing.

## Runtime assets

The Windows build uses scripts/prepare-runtime.ps1 to prepare external assets:

- RNNoise model source for the pinned Vidar dependency's C build, SHA-256 checked against its committed model_version.
- DPDFNet Voice HD ONNX file, pinned to Hugging Face revision dd6818d00f50c836fed43a6243ebe49116de5964 and SHA-256 checked.
- Microsoft ONNX Runtime 1.32.0 from the official NuGet package, with the package SHA-256 checked.
- Required model/runtime licence notices in the portable bundle.

The model and DLL are placed beside the executable in models/ and the bundle root respectively. They are not committed to Git. The running app loads them from disk and does not fetch assets from the network.

## Expected trade-offs and remaining checks

- DPDFNet Voice HD has about 50 ms of algorithmic delay before WASAPI/VB-CABLE/Discord buffering.
- The 5/10-second offline processing pass uses a second DPDFNet instance briefly while the live engine is still running. Measure dropouts and CPU on the HP ZBook. If this causes glitches, the test worker should be throttled or the app should offer a pause-before-analysis option.
- The test creates a second shared-mode capture client. Confirm the installed Realtek/Intel/USB capture driver permits it.
- The EQ profiles are starting curves, not guaranteed best settings for every microphone. Listen to each one on the target laptop.
- The voice effects are experimental. Verify naturalness, pitch stability, CPU, latency and switching artefacts on the HP ZBook before relying on them in Discord.

## Privacy and safety choices

- No VB-CABLE driver is bundled or installed.
- No Windows default input or output device is changed.
- No cloud processing, telemetry, updater or application-owned runtime network client is added.
- The only audio capture outside the live pipeline is the user-started 5/10-second A/B test, held in RAM only.
- Downloading model/build assets happens only in the build-preparation script. Every model/archive/package is checked against a pinned SHA-256 before use.
- The static source guard covers common direct network APIs in the app's Rust source. It does not prove that transitive dependencies or the final binary never open a network connection; a separate Windows traffic audit remains required.

No installer or public release is ready yet.

# Third-party notices

This is a private development project. The portable build is intended for testing by the project owner. A public binary release requires a complete resolved dependency licence report and a separate runtime network audit.

## Vidar audio engine, DSP and denoiser

The application uses these pinned Rust crates from Vidar:

- vidar-audio
- vidar-config
- vidar-denoise
- vidar-dsp
- vidar-win

Source: https://github.com/skraga/vidar  
Pinned revision: 615e5b97667a754d8409c70191c0d460f3a4457f (release v0.4.1)  
Licence: MIT  
Copyright: Copyright (c) 2026 Ihsan (@skttr87)

The MIT licence text is retained in third_party/licenses/VIDAR-MIT.txt. The app does not use Vidar's desktop UI, updater, driver installer, or endpoint-branding functions. VB-CABLE driver files are not bundled or redistributed.

## DPDFNet Voice HD model

The application uses the dpdfnet2_48khz_hr.onnx model as its preferred denoiser.

Source: https://huggingface.co/Ceva-IP/DPDFNet  
Pinned model revision: dd6818d00f50c836fed43a6243ebe49116de5964  
SHA-256: 7f0575a5cec0ba4ffd8f8bd657e06d007e4ccdd955d76faab922b9d3291dc14b  
Licence: Apache-2.0 (model card and upstream project licence).  
Copyright holder: the model card does not identify a specific copyright holder.

The model is downloaded only during build/package preparation, verified by SHA-256, and distributed unmodified. The portable bundle includes a copy of the Apache-2.0 licence. No model download is performed by the running application.

## Microsoft ONNX Runtime

The portable package includes onnxruntime.dll from Microsoft's official NuGet package:

- Package: Microsoft.ML.OnnxRuntime 1.32.0
- Source: https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0
- NuGet package SHA-256: a9150bc2992cbbb6722070da9910e1ffa989a8bfc67bdd5bb8e745ca755641db
- Licence: MIT, with additional notices for third-party components included in the package.

The package preparation script copies Microsoft's LICENSE and ThirdPartyNotices.txt into the portable bundle. The runtime is loaded locally; the app does not download ONNX Runtime at startup.

## RNNoise fallback and build weights

RNNoise is included through the pinned vidar-denoise dependency and serves as a lighter fallback if DPDFNet cannot load.

- Source: https://github.com/xiph/rnnoise
- Revision: 70f1d256acd4b34a572f999a05c87bf00b67730d (as recorded by the pinned Vidar revision)
- Licence: BSD-3-Clause.
- Model weights: fetched from https://media.xiph.org/rnnoise/models/ and verified against the SHA-256 recorded in the pinned dependency's third_party/rnnoise/model_version.

The portable bundle includes the RNNoise COPYING and AUTHORS notices. Build weights are fetched into the Cargo Git checkout only to compile the dependency; they are not copied as loose runtime files because the dependency compiles them into the executable.

## Pitch and formant voice effects

The optional experimental voice effects use audio-stretch 0.1.0:

- Source: https://github.com/neodsp/audio-stretch
- Crate: https://crates.io/crates/audio-stretch (version 0.1.0, locally vendored).
- Upstream revision: d5c351dfd7c31c5cd34e6790fbda04637cc4c91e.
- Local patch: require the custom frequency-map callback to implement Send, so the stretcher safely satisfies Vidar's Send audio-denoiser contract. No pitch/time-stretch algorithm code is otherwise changed.
- Licence: MIT.
- Algorithm attribution: native Rust port of Signalsmith Stretch 1.3.2 by Geraint Luff / Signalsmith Audio Ltd.
- Upstream revision used by the crate: d5c351dfd7c31c5cd34e6790fbda04637cc4c91e (audio-stretch source repository).

The dependency is used for local phase-vocoder pitch shifting and formant adjustment. Its upstream LICENSE and NOTICE.md are retained in third_party/licenses/ and copied into the portable bundle's licenses/ folder. The C++ reference sources in that repository are not linked into LISERDI Voice.

## VB-CABLE

VB-CABLE is **not bundled, modified, installed, or redistributed** by LISERDI Voice. The user installs it separately from the official source: https://vb-audio.com/Cable/

VB-CABLE is VB-Audio donationware with its own terms. LISERDI Voice does not claim ownership of it or repackage its driver.

## Remaining dependency notices

The current manifest does not yet include a committed Cargo.lock or a generated complete third-party licence inventory for every resolved Rust dependency. Do not publish or redistribute this build as a public release until the lockfile is committed and the full licence report is reviewed.

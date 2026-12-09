# Attribution and licenses

This crate is a native Rust port of **Signalsmith Stretch 1.3.2**:

- Upstream: https://github.com/Signalsmith-Audio/signalsmith-stretch
- Upstream revision used: 88061fd4eda56a2353c5d65c74aa3f4ccf76f9da
- Original author/copyright: Geraint Luff / Signalsmith Audio Ltd.
- Original license: MIT (reproduced in AUDIO-STRETCH-MIT.txt).

The unmodified upstream C++ header is retained in the audio-stretch repository's reference/signalsmith-stretch folder together with its license. The C++ programs in that repository are test and benchmark drivers for the original code; they are not linked into LISERDI Voice.

The original C++ implementation depends on Signalsmith Linear 0.6.6, also MIT licensed. The Rust implementation uses RustFFT, num-complex, and num-traits as separate projects under their own licenses. Optional real-time safety checks use rtsan-standalone-rs (Apache-2.0). No C++ code is linked into this Rust crate.

The Rust port is also released under the MIT license. The original copyright and permission notice must be retained in copies or substantial portions of the software, as required by that license.

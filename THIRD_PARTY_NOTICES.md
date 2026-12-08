# Third-party notices

This repository is a private development project. No installer or binary release is produced
by the current prototype. Before distributing a binary, the complete resolved dependency graph
must be audited and its licence texts packaged.

## Vidar audio engine and DSP

The prototype uses these Rust crates from Vidar as pinned Git dependencies:

- `vidar-audio`
- `vidar-config`
- `vidar-dsp`
- `vidar-win`

Source: https://github.com/skraga/vidar  
Pinned revision: `615e5b97667a754d8409c70191c0d460f3a4457f` (release v0.4.1)  
Licence: MIT  
Copyright: Copyright (c) 2026 Ihsan (@skttr87)

The MIT licence text is retained in [third_party/licenses/VIDAR-MIT.txt](third_party/licenses/VIDAR-MIT.txt).
The app does not use Vidar's desktop UI or updater. It does not call Vidar's VB-CABLE installer
or endpoint-branding functions, and no VB-CABLE driver files are included in this repository.

## nnnoiseless / RNNoise

The microphone denoiser uses `nnnoiseless` version `0.5.2`, a pure-Rust implementation derived
from Xiph's RNNoise.

Source: https://github.com/jneem/nnnoiseless  
Licence: BSD 3-Clause  
Copyright notices and conditions: [third_party/licenses/RNNOISE-BSD-3-Clause.txt](third_party/licenses/RNNOISE-BSD-3-Clause.txt)

## VB-CABLE

VB-CABLE is **not bundled, modified, installed, or redistributed** by LISERDI Voice. The user
installs it separately from the official source: https://vb-audio.com/Cable/

VB-CABLE is VB-Audio donationware with its own terms. LISERDI Voice does not claim ownership
of it or repackage its driver.

## Remaining dependency notices

The first source prototype does not yet contain a generated `Cargo.lock` or a complete
third-party licence inventory for the transitive GUI and Windows dependencies. Do not publish
or distribute binaries until the lockfile is committed and a complete licence report has been
reviewed.

# Public-release obligations

Research date: 2026-08-14, updated 2026-11-28 for 2.0. This is an engineering release checklist, not legal advice.

## Release decision summary

The portable release builder bundles the app MIT license; ParakeetRuntime.Net's
MIT text and its `THIRD-PARTY-NOTICES.md`; the System.IO.Abstractions and
Testably.Abstractions MIT texts; and the NAudio and .NET license materials. The
release test fails if any expected notice is missing. A final-artifact audit and
clean-machine test remain required before public publication.

## Model: NVIDIA Parakeet TDT 0.6B v3

The model is licensed CC-BY-4.0 according to NVIDIA's
[model card](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3). The user
downloads it from NVIDIA's repository after accepting its terms, so the ZIP does
not redistribute it: `Build-PortableRelease.ps1` excludes `models/`, and the
release test fails if one is present. The setup window names the model, its
source (NVIDIA on Hugging Face), and links the CC-BY-4.0 terms. Bundling or
mirroring it would require CC-BY-4.0 attribution and a link to the license
alongside the copy.

Releases up to 1.6 also offered NVIDIA's Nemotron 3.5 ASR Streaming 0.6B under
OpenMDW-1.1. 2.0 removed it, together with the native NeMo-Speech.cpp engine and
the Vulkan loader those releases shipped, and their notices.

## Speech engine notices

ParakeetRuntime.Net 0.6.0 is MIT-licensed managed code with no native binaries.
Its engine is a C# port of parts of NVIDIA's NeMo-Speech.cpp, which is
Apache-2.0; the package's `THIRD-PARTY-NOTICES.md` carries that attribution and
ships in the release as `licenses\ParakeetRuntime.Net-THIRD-PARTY-NOTICES.md`.
`Build-PortableRelease.ps1` writes the package's MIT text from its declared
copyright line and fails if the package stops being MIT-licensed. Re-check both
whenever the pinned package version changes.

## Windows distribution and signing

Microsoft's [code-signing guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)
recommends Microsoft Store/MSIX for most new Windows apps; the Store signs and
distributes the package. For a non-Store path, Microsoft recommends Azure
Artifact Signing. Microsoft's [distribution-path guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)
describes MSIX direct distribution with a CA-trusted signature and `.appinstaller`
updates. Its [SmartScreen guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
states that every binary and code path must be signed consistently and must not
be modified after signing; new signed files may still need time to earn
reputation.

Choose one route before packaging:

| Option | Owner decision | Release implication |
|---|---|---|
| Microsoft Store MSIX | Store publisher account and listing | Store signing, discovery, and updates. |
| Direct MSIX | Certificate/Artifact Signing identity and update host | Sign package and publish an `.appinstaller` feed. |
| Direct ZIP | Signing identity and manual-update policy | Sign every executable/DLL, publish checksums, and explain updates clearly. |

## Remaining publication gates

- [x] Choose direct ZIP distribution with manual updates for the initial release.
- [x] Bundle the required notice and license materials, and verify their presence in the ZIP.
- [ ] Produce the final `v1.0.0` ZIP and SHA-256 in a GitHub draft release from a clean checkout, including the exact native dependency/import inventory.
- [ ] Download the exact draft assets and run the documented clean-machine acceptance test.
- [ ] Publish the accepted draft without rebuilding or replacing its ZIP or SHA-256.
- [x] Sign PrivateType's own executables (both `PrivateType.exe` files) in the release workflow; see [PORTABLE_RELEASE.md](../PORTABLE_RELEASE.md#signed-releases). Third-party binaries keep their publishers' signatures, or none. Releases up to 1.5.3 are unsigned.

## Evidence reviewed in this repository

- `Build-PortableRelease.ps1` publishes the self-contained app (which includes
  ParakeetRuntime.Net and its two System.IO.Abstractions dependencies) and writes
  the `licenses` bundle and `THIRD-PARTY-NOTICES.txt` from
  `src/PrivateType.App/Credits.json`, the same list the Licenses window shows.
- `Test-PortableRelease.ps1` checks that the engine DLLs and every notice file are
  present and that no `engine` folder or model is in the ZIP.
- `MODEL_ARTIFACT.md` pins the downloaded model revision and SHA-256.

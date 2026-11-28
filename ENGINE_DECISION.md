# Speech engine decision

**Status: selected for the Windows portable release, since 2.0.**

PrivateType runs NVIDIA's `nvidia/parakeet-tdt-0.6b-v3` Q8_0 model (see [MODEL_ARTIFACT.md](MODEL_ARTIFACT.md)) inside its own process on the [ParakeetRuntime.Net](https://www.nuget.org/packages/ParakeetRuntime.Net) package, version 0.5.0. The package is managed C#, a port of parts of NVIDIA's NeMo-Speech.cpp, and runs on a Direct3D 12 graphics device or on the processor. There is no separate engine process and nothing listens on the network. PrivateType hands it the held recording as 16 kHz mono float samples on release, and about once a second while the shortcut is held, for the preview.

## Device choice

**Settings → General → Run model on** offers Automatic, Processor, and each graphics adapter by name, listed through DXGI. Automatic lets the package pick a usable discrete graphics card and skip integrated graphics, which were slower than the processor on the machines measured; it falls back to the processor when no card qualifies. Naming an adapter passes its name to the package, which then uses it even when it is integrated, again falling back to the processor if it cannot. A graphics device needs Direct3D 12 and at least 900 MiB of video memory.

Measured on 2026-11-27 on an Intel Core i7-11850H laptop with an NVIDIA GeForce MX450, 70 s of looped public FLEURS clips, time after release:

| Device | 70 s of speech |
| --- | --- |
| NVIDIA GeForce MX450 (Direct3D 12) | 1.15–1.28 s |
| Processor | 5.2–7.4 s |

## Before 2.0: NeMo-Speech.cpp

Up to 1.6, PrivateType shipped NVIDIA's NeMo-Speech.cpp as a separate loopback-only process: built from source (revision `1118951337094db3b362fbf1b27e871696f10590`, CPU only) up to 1.4.0, then NVIDIA's prebuilt 0.2.0 Windows release with CPU and Vulkan backends and a pinned copy of LunarG's Vulkan loader. It served the Nemotron 3.5 ASR Streaming 0.6B model over a realtime WebSocket, and Parakeet over `/v1/audio/transcriptions`. PrivateType chose its device from `nemo-speech --json doctor`, warmed it up with a silent request, and fell back to the processor when a graphics device failed.

Measured on 2026-10-07 on the same laptop, Parakeet Q8_0, 70 s of synthetic English speech, warm engine:

| Device | 70 s clip | Ready after start |
| --- | --- | --- |
| Pinned 1.4.0 build, CPU, 4 threads | 14.6–15.5 s | about 1.3 s |
| 0.2.0, CPU, 8 threads | 12.5–15.5 s | about 2 s |
| 0.2.0, Intel UHD (Vulkan) | 6.3–6.8 s | about 1.1 s |
| 0.2.0, NVIDIA MX450 (Vulkan) | 1.85–1.9 s | about 1.6 s |

On that server a preview still running at release held up the final pass, because the engine could not abandon a request, so PrivateType restarted it when a preview had not finished within one second. The server also returned word timings, which let PrivateType transcribe again any speech left after the last recognized word. Both went with the move in-process, together with Nemotron, its languages and its vocabulary boosting.

## Scope

This is not a general engine benchmark or a cross-platform commitment. Future decoder or engine experiments are listed in [TODO.md](TODO.md).

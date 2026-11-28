# Speech model artifact

PrivateType runs one model. It is downloaded separately after the user accepts its terms, and it is not included in the portable ZIP. The identity below is pinned in `src/PrivateType.Core/Model/ParakeetModel.cs`, and a test checks that it matches the file the ParakeetRuntime.Net package pins.

## Parakeet TDT 0.6B v3

| Field | Value |
|---|---|
| Model | `nvidia/parakeet-tdt-0.6b-v3` |
| Runtime format | GGUF Q8_0, published by NVIDIA in the model repository |
| Pinned repository revision | `541d1f99c6b0c3cd0b11a95167540bb8edefd82b` |
| File | `parakeet-tdt-0.6b-v3.q8_0.gguf` |
| Expected bytes | `713975456` |
| Expected SHA-256 | `e3880d0aaaaf2c308ea2c35016b2b895c423eb3fda924c1b463d1c19b7f4d32e` |
| License | CC-BY-4.0 (attribution: NVIDIA); it is accepted separately before download. |

PrivateType verifies both the byte count and SHA-256 before activating the downloaded file.

The model is offline-only: it transcribes a whole recording rather than streaming. PrivateType keeps the held audio in memory and, on release, passes it once as 16 kHz mono float samples to the ParakeetRuntime.Net package, which runs in the app's own process and loads this same file; nothing is sent over the network. The model detects the language itself and has no vocabulary boosting.

Until 2026-11 the file ran on the NeMo-Speech.cpp server instead, which loaded it as a TDT transducer (`head=tdt`, durations 0–4) but refused it on `/v1/realtime` ("this transducer encoder is offline-only and cannot serve StreamingRecognize"), so the app posted a 16 kHz PCM16 WAV to `/v1/audio/transcriptions`. Releases up to 1.6 also offered NVIDIA's Nemotron 3.5 ASR Streaming 0.6B (revision `ea30d66`, 742,090,464 bytes, OpenMDW-1.1); 2.0 removed it.

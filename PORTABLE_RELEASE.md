# PrivateType portable release

## What the ZIP contains

`Build-PortableRelease.ps1` creates a versioned `win-x64` application folder and ZIP. The extracted folder keeps a prominent native `PrivateType.exe` launcher and a short start-here document at the top level. The self-contained .NET application, its in-process speech engine (the ParakeetRuntime.Net package), portable data, and notices live under `app`. The ZIP deliberately excludes the speech model.

By default, the model is downloaded on first run into the current Windows user's
`%LOCALAPPDATA%\PrivateType\models\<lowercase-sha256>` shared cache. Once
verified, cache-aware PrivateType versions reuse that artifact without another
download. The application does not have a cloud-recognition fallback.

## Install and use

1. Unpack the ZIP into a writable folder. Do not run it from a read-only archive, Program Files, or a protected network location.
2. For a self-contained release, create an empty `app\models` directory before
   first launch. This explicit directory selects portable-local mode; otherwise
   the shared per-user cache is used. Launch `PrivateType.exe` and allow the
   initial local-model download to finish. The application verifies the file
   before activating it.
3. Open **Settings** from the tray or ready bubble to select a microphone and the shortcut.
4. Hold the dictation shortcut to dictate, then release it to insert only finalized text into the original eligible target.

In portable-local mode, the complete versioned folder is portable: after the
initial verified model download, move the whole folder, including `app/models/`
and `app/data/`, to retain the downloaded model and settings. In the default
shared mode, settings live in `%LOCALAPPDATA%\PrivateType\settings.json` and
the model in the per-user cache, so every copy shares them and the folder can
be moved freely. A new copy with no settings offers to import them from an
earlier copy it finds, only with your consent. Earlier folders stay in place as
independent rollback copies until you remove them manually.

After closing every PrivateType version, shared model directories can be removed
from `%LOCALAPPDATA%\PrivateType\models` to reclaim space. A cache-aware version
downloads its pinned model again when needed.

## Privacy and supported targets

- Audio and recognition stay on the computer. The speech engine runs inside the app and listens on no network port; there is no account, telemetry, or cloud fallback.
- The application never writes audio or dictated text to disk. Recent dictations stay in memory only and can be turned off in Settings. Its settings file (`%LOCALAPPDATA%\PrivateType\settings.json`, or `app/data/settings.json` for a portable copy) stores preferences and vocabulary, never audio or dictated text. After most crashes, `last-crash.txt` beside it holds the error types and code locations, without their messages.
- Unicode insertion is supported for ordinary desktop text fields. Elevated applications, secure/password fields, remote desktops, games, and applications that reject synthetic input are intentionally unsupported. The application cancels instead of redirecting text after a foreground-target change.

## Model and runtime notices

- Model: `nvidia/parakeet-tdt-0.6b-v3`, Q8_0 GGUF, 713,975,456 bytes, CC-BY-4.0; see [MODEL_ARTIFACT.md](MODEL_ARTIFACT.md). The user downloads it; the ZIP does not redistribute it.
- Speech engine: ParakeetRuntime.Net 0.6.0 (MIT), a C# port of parts of NVIDIA's NeMo-Speech.cpp (Apache-2.0) that runs on Direct3D 12 or the processor; its `THIRD-PARTY-NOTICES.md` ships beside its MIT text. It uses System.IO.Abstractions (MIT). See [ENGINE_DECISION.md](ENGINE_DECISION.md) for how it was chosen and measured.

## Release verification

Build:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-PortableRelease.ps1 -Version 1.0.6
```

Verify a freshly created archive without overwriting an existing directory:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-PortableRelease.ps1 -ExpectedVersion 1.0.6
```

The smoke script validates the top-level launcher, embedded application version, clean unpack, the speech engine's files and notices, absence of a bundled model, and whole-folder relocation. It does not download the model or launch the tray application. Before a release handoff, manually complete first-run download, offline second launch, relocation launch, Notepad insertion, browser-textarea insertion, focus-change cancellation, and hotkey cleanup using a disposable writable folder.

Pushing a version tag such as `v1.0.6` requires a matching `.github/release-notes/v1.0.6.md`, builds `PrivateType-1.0.6-win-x64.zip` and its checksum, and creates a GitHub draft release from those polished notes. Download and test those exact draft assets on a clean supported Windows installation before publishing the draft. Do not rebuild or replace an accepted ZIP between acceptance and publication.

## Signed releases

`.github/workflows/release.yml` builds the folder unzipped, signs both `PrivateType.exe` files (the launcher and `app\PrivateType.exe`) through the shared [gh-release-signing](https://github.com/kkolodziejczak/gh-release-signing) workflow, and only then zips, hashes and drafts the release. `Test-PortableRelease.ps1 -ExpectedSignerThumbprint` fails unless both carry a valid, timestamped signature from that certificate. Third-party files, such as the ParakeetRuntime.Net and NAudio libraries and the .NET runtime, keep their publishers' signatures, or none, so they stay unmodified.

After pushing the tag, run this in the repository folder and keep the window open:

```powershell
gh release-signing approve -Tag v1.0.6
```

It asks you to approve the `code-signing` environment, then for the SimplySign phone code. The environment only accepts `v*.*.*` tags. A manual run of the workflow from a branch skips signing and builds an unsigned test ZIP without a release. If the code expires, run `gh run rerun <run-id> --failed`, then `gh release-signing approve -RunId <run-id> -Tag v1.0.6`.

Release notes for a signed version should say, under **Download and start**, that `PrivateType.exe` is signed by **Open Source Developer Krzysztof Kołodziejczak** (Certum), which users can check under the file's **Properties → Digital Signatures**. Windows SmartScreen may still show "Windows protected your PC" while the new certificate builds reputation; **More info** then shows that publisher, and **Run anyway** starts the app.

## Recorded package evidence

The 2.1.0 release run on 2026-12-23 produced a 183,341,435-byte application folder (before signing) and a 77,891,569-byte ZIP. For comparison, 1.5.2, which still bundled the NeMo-Speech.cpp engine, was 242,530,596 and 96,739,709 bytes. The excluded model is 713,975,456 bytes.

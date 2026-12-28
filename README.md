# PrivateType

PrivateType is local, hold-to-dictate speech input for Windows: hold a shortcut, speak, and let go to drop text into whatever window has focus. Everything runs on your machine with NVIDIA's Parakeet TDT 0.6B v3 model, which detects the language on its own across 25 European languages, with no account or cloud service.

![The PrivateType bubble while dictating](docs/images/recording-bubble.png)

## Get started

1. Download `PrivateType-<version>-win-x64.zip` from [Releases](https://github.com/kkolodziejczak/privatetype/releases).
2. Unpack it into a writable folder (not `Program Files`).
3. Run `PrivateType.exe`.
4. Accept the model's terms so PrivateType can download it once (about 681 MiB).
5. A short walkthrough opens to check your microphone, try a dictation, and fix a misheard word with Teach. Each step unlocks the next; **Skip tour** exits any time, and **Settings → Getting started…** reopens it later.

To update, unpack the new ZIP and run its `PrivateType.exe`. If an older copy is running, click **Use** with the new version number (**Use 2.1.0**, for example) to close it; every copy shares your settings and downloaded model. Coming from 1.x, your first shortcut becomes the dictation shortcut and your per-language vocabularies merge into one list, while older copies still keep their own settings.

<details>
<summary>Verify the download (optional)</summary>

Each release includes a `.zip.sha256` file beside the ZIP. Compare it against:

```powershell
Get-FileHash .\PrivateType-2.1.0-win-x64.zip -Algorithm SHA256
```

Releases after 1.5.3 sign `PrivateType.exe` as **Open Source Developer Krzysztof Kołodziejczak** (Certum), visible under **Properties → Digital Signatures**. Windows SmartScreen may still warn while the certificate builds reputation. Releases up to 1.5.3 are unsigned. Download only from this repository.
</details>

## Use it

| Shortcut | What it does |
| --- | --- |
| `Ctrl+Shift+E` | Dictate in any of 25 European languages |
| `Win+Shift+V` | Paste a recent dictation, including one that wasn't inserted |

Hold `Ctrl+Shift+E`, wait for the short ping, speak, and let go. While you hold the keys, the bubble updates a preview about once a second. On release, PrivateType transcribes the full recording in one pass and inserts that text.

On a new install, the bubble appears at the bottom of the screen only while you dictate. If you want the round bubble parked on screen where you drag it, set **Settings → General → Show bubble** to **Always**. Right-click either the bubble or the tray icon for **Recent dictations**, **Vocabulary**, and **Teach**.

In **Settings → General**, you can remap the shortcut, switch to **Press to start and stop** so you don't have to hold keys, or pick **Typing characters** for apps like Vim and PuTTY where `Ctrl+V` doesn't paste. When pasting, PrivateType puts your previous clipboard back afterwards.

If you switch windows before the text arrives, or the focused app won't accept typing, the bubble holds the text with a **Copy** button instead of dumping it in the wrong place. You can also press `Win+Shift+V` for **Recent dictations** (newest first, marked **Not inserted**) and hit `Enter` to paste it now.

All shortcuts, including keys inside PrivateType's windows, are in the [settings guide](docs/SETTINGS.md#keyboard-shortcuts).

![Settings](docs/images/settings-general-top.png)

Every setting and its default is covered in the [settings guide](docs/SETTINGS.md).

### Speed

Parakeet TDT 0.6B v3 runs in-process through `ParakeetRuntime.Net`, either on a Direct3D 12 graphics card with at least 900 MiB of video memory or on your processor. We skip integrated graphics by default because the processor was faster on the machines we measured; to try yours anyway, or stay on the processor to save battery, pick a device in **Settings → General → Run model on**.

Measured with ParakeetRuntime.Net 0.5.0 (PrivateType now uses 0.6.0) on a laptop with an Intel Core i7-11850H on 2026-11-27, 70 seconds of speech took:

| Device | Time after release |
| --- | --- |
| NVIDIA GeForce MX450 graphics card | about 1.2 s |
| Processor only | about 5–7 s |

### Vocabulary

When PrivateType keeps misspelling a name or technical term, pick **Teach from last dictation…** from the bubble or tray menu, click the wrong words, and type the right spelling. That saves both the phrase and a replacement rule for future dictations.

![Teach from last dictation](docs/images/teach-vocabulary.png)

You can also add phrases, edit **Heard → Write** rules, or import and export packs in **Settings → Vocabulary**. One list applies across every language.

## Requirements

- Windows 10 or 11 (64-bit, x86-64 CPU). No GPU is required, though a Direct3D 12 graphics card with at least 900 MiB of video memory transcribes several times faster.
- 8 GB RAM recommended. On the processor, the loaded model uses about 1 GiB of memory; on a graphics card it sits in video memory and PrivateType uses about 0.2 GiB (measured on the Intel Core i7-11850H laptop above on 2026-11-29).
- About 1.2 GB of free disk space for the app, the model, and working room.

## Privacy

Audio never hits disk, and recognition runs on your computer. Recent dictations stay in memory only and clear on exit by default; you can shorten that window or turn the list off in Settings.

Settings and vocabulary live in `%LOCALAPPDATA%\PrivateType\settings.json` (shared by every copy on your Windows account), or in `app\data` for a portable copy. PrivateType downloads the speech model directly from NVIDIA's public release on Hugging Face; the pinned file, size, and SHA-256 hash are in [ParakeetModel.cs](src/PrivateType.Core/Model/ParakeetModel.cs).

If you switch it on in the walkthrough or in **Settings → General → Updates**, PrivateType asks GitHub when it starts, at most once a day, whether a newer release exists and, if so, shows its release notes with **Open on GitHub** to open the download page. Nothing about you or your dictations is sent, and nothing downloads or installs on its own.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| First dictation pauses, or shows **Loading the model** | Start talking as soon as you hear the ready sound; your recording waits in memory while the model loads. If the bubble shows **Loading the model** (for example after switching devices), keep holding until listening starts. |
| Text wasn't inserted | Password fields, apps running as administrator, remote desktops, and games aren't supported. Use **Copy** on the bubble or paste from `Win+Shift+V`. |
| Recognition is weak | Pick the right microphone in Settings and speak close to it. Add names or terms in Vocabulary. |

Still stuck? Open **Settings → Diagnostics…** and [open an issue](https://github.com/kkolodziejczak/privatetype/issues), leaving out dictated text, audio, and settings files.

## License

PrivateType is [MIT licensed](LICENSE). Third-party notices live in `app/licenses` and in **Settings → Licenses…**.

## Contributing

Discuss larger changes in an [issue](https://github.com/kkolodziejczak/privatetype/issues) first. See [SECURITY.md](SECURITY.md) and the roadmap in [TODO.md](TODO.md). Agents should follow [AGENTS.md](AGENTS.md).

```powershell
dotnet test .\tests\PrivateType.Core.Tests\PrivateType.Core.Tests.csproj
dotnet test .\tests\PrivateType.App.Tests\PrivateType.App.Tests.csproj
dotnet run --project .\tests\PrivateType.App.LayoutProbe\PrivateType.App.LayoutProbe.csproj
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-PortableRelease.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-PortableRelease.ps1
```

Screenshots in `docs/images` come from the layout probe (output in `%TEMP%\live-dictation-layout-probe`): `status-panel-recording.png`, `teach-one-fix.png` (as `teach-vocabulary.png`), and everything in its `docs` folder. Pass `-p:Version=<release>` so the window title shows the release version.

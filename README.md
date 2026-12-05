# PrivateType

PrivateType is local, hold-to-dictate speech input for Windows. Hold a shortcut, speak, and release it: the text goes into the window you were using, with no account, no cloud, and no saved transcript history.

Everything runs on your computer using NVIDIA's Parakeet TDT 0.6B v3 model, which detects the language on its own across 25 European languages.

![The PrivateType bubble while dictating](docs/images/recording-bubble.png)

## Get started

1. Download `PrivateType-<version>-win-x64.zip` from [Releases](https://github.com/kkolodziejczak/privatetype/releases).
2. Unpack it into a folder you can write to (not `Program Files`).
3. Start `PrivateType.exe`.
4. Accept the model's terms and let PrivateType download it once (about 681 MiB).
5. A short walkthrough opens: pick your microphone and watch its meter move, change the shortcut if you like, try a first dictation right there, get it back, and fix a word it misheard with Teach. Each step unlocks the next; **Skip tour** leaves at any time. You can reopen it later from **Settings → Getting started…**.

To update, unpack the new ZIP and start the new `PrivateType.exe`. If an older copy is running, choose **Use** and PrivateType closes it so only one copy runs. Every copy shares your settings and the downloaded model. When updating from 1.x, your first shortcut becomes the dictation shortcut and your vocabulary across languages is merged into one list, while older copies still find their own settings unchanged.

<details>
<summary>Verify the download (optional)</summary>

Each release has a `.zip.sha256` file next to the ZIP. The hash must match:

```powershell
Get-FileHash .\PrivateType-2.0.0-win-x64.zip -Algorithm SHA256
```

Releases after 1.5.3 sign `PrivateType.exe` as **Open Source Developer Krzysztof Kołodziejczak** (Certum); you can check that under **Properties → Digital Signatures**. Windows SmartScreen may still warn while the certificate builds reputation. Releases up to 1.5.3 are unsigned. Download only from this repository.
</details>

## Use it

| Shortcut | What it does |
| --- | --- |
| `Ctrl+Shift+E` | Dictate in any of 25 European languages |
| `Win+Shift+V` | Paste a recent dictation, including one that wasn't inserted |

Hold `Ctrl+Shift+E`, wait for the short ping, speak, and let go. While you hold the keys, the bubble updates a preview about once a second; the text that goes into your window comes from one pass over the full recording after you release.

New installs show the bubble only while you dictate, at the bottom of the screen; to keep the round bubble on screen where you drag it, set **Settings → General → Show bubble** to **Always**. Right-click the bubble or the tray icon for **Recent dictations**, **Vocabulary**, and **Teach**.

In **Settings → General**, you can change the shortcut, switch to **Press to start and stop** if holding keys gets tiring, or switch to **Typing characters** for apps like Vim and PuTTY where `Ctrl+V` doesn't paste. When pasting, PrivateType puts your clipboard back afterwards.

**Text not inserted?** If you switch windows before the text arrives, or the app doesn't accept typing, the bubble tells you and holds the text with a **Copy** button. You can also press `Win+Shift+V` to open **Recent dictations** (newest first, marked **Not inserted**) and hit `Enter` to paste it where you are now. Recent dictations live in memory only and clear when PrivateType exits by default.

All shortcuts, including keys inside PrivateType's windows, are in the [settings guide](docs/SETTINGS.md#keyboard-shortcuts).

![Settings](docs/images/settings-general-top.png)

Every setting, its default, and when to change it is in the [settings guide](docs/SETTINGS.md).

### Speed

Parakeet TDT 0.6B v3 runs inside PrivateType through `ParakeetRuntime.Net`, either on a Direct3D 12 graphics card (with at least 900 MiB of video memory) or on your processor. By default, PrivateType skips integrated graphics because the processor was faster on the machines we measured; if you want to test yours, or stay on the processor to save battery, pick a device in **Settings → General → Run model on**.

Measured with Parakeet on a laptop with an Intel Core i7-11850H on 2026-11-27, 70 seconds of speech took:

| Device | Time after release |
| --- | --- |
| NVIDIA GeForce MX450 graphics card | about 1.2 s |
| Processor only | about 5–7 s |

### Vocabulary

If PrivateType keeps misspelling a name or technical term, choose **Teach from last dictation…** in the bubble or tray menu, click the words it got wrong, and type how they should be written. PrivateType adds the phrase and a replacement rule so future dictations come out right.

![Teach from last dictation](docs/images/teach-vocabulary.png)

You can also add phrases, edit **Heard → Write** rules, or import and export packs in **Settings → Vocabulary**. One vocabulary list applies across every language.

## Requirements

- Windows 10 or 11, 64-bit, with an x86-64 CPU. No GPU is required, though a Direct3D 12 graphics card with at least 900 MiB of video memory makes transcription several times faster.
- 8 GB RAM recommended. On the processor, the loaded model uses about 1 GiB of memory; on a graphics card it sits in graphics memory and PrivateType uses about 0.2 GiB (measured on the laptop above on 2026-11-29).
- About 1.2 GB of free disk space for the app, the model, and working room.

## Privacy

Audio is never written to disk, and speech recognition runs on your computer. Recent dictations stay in memory only and clear when PrivateType exits (or sooner, or never kept, in Settings).

Settings and vocabulary live in `%LOCALAPPDATA%\PrivateType\settings.json`, shared by every copy on your Windows account. A portable copy keeps them in its own `app\data` folder instead. The speech model downloads directly from NVIDIA's public release on Hugging Face; see [MODEL_ARTIFACT.md](MODEL_ARTIFACT.md) for the pinned file, size, and SHA-256 hash.

Once a day, PrivateType asks GitHub whether a newer release exists and, if so, shows its release notes with **Open on GitHub**, which opens the release's download page. Nothing about you or your dictations is sent, and nothing is downloaded or installed by itself. Turn it off in **Settings → General → Updates**.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| First dictation takes a moment, or shows **Loading the model** | You can speak as soon as you hear the ready sound while the model loads in the background; your recording waits in memory. If the bubble shows **Loading the model** (for example after switching devices), keep holding until listening starts. |
| Text was not inserted | Password fields, apps running as administrator, remote desktops, and games aren't supported. Use **Copy** on the bubble or paste from `Win+Shift+V`. |
| Recognition is weak | Pick the right microphone in Settings and speak close to it. Add tricky names or terms in Vocabulary. |

Still stuck? Open **Settings → Diagnostics…** and [open an issue](https://github.com/kkolodziejczak/privatetype/issues). Don't include dictated text, audio, or settings files.

## License

PrivateType is [MIT licensed](LICENSE). Third-party notices are in `app/licenses` and in **Settings → Licenses…**.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md), and the roadmap in [TODO.md](TODO.md). Agents should follow [AGENTS.md](AGENTS.md).

```powershell
dotnet test .\tests\PrivateType.Core.Tests\PrivateType.Core.Tests.csproj
dotnet test .\tests\PrivateType.App.Tests\PrivateType.App.Tests.csproj
dotnet run --project .\tests\PrivateType.App.LayoutProbe\PrivateType.App.LayoutProbe.csproj
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-PortableRelease.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-PortableRelease.ps1
```

Screenshots in `docs/images` come from the layout probe (output in `%TEMP%\live-dictation-layout-probe`): `status-panel-recording.png`, `teach-one-fix.png` (as `teach-vocabulary.png`), and everything in its `docs` folder. Pass `-p:Version=<release>` so the window title shows the release version.

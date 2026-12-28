# Settings guide

Open **Settings** from the tray icon or the bubble menu. There are two tabs, [General](#general) and [Vocabulary](#vocabulary). Nothing applies until you click **Save changes**; **Cancel** drops your edits.

The defaults fit most setups. Usually you only change **Microphone** if Windows jumps devices on you, remap **Dictate with** if `Ctrl+Shift+E` clashes with another app, or add words the model keeps mishearing under **Vocabulary**.

## General

![Settings, General tab, top](images/settings-general-top.png)

### Dictate with

One global shortcut starts dictation (`Ctrl+Shift+E` by default). Click the keys, then press `Ctrl+Shift` plus any letter, number, or function key.

We dropped the language picker and per-language shortcuts because Parakeet TDT 0.6B v3 detects the language itself across 25 European languages.

### Input

**Microphone** defaults to **System default**, following whatever input Windows has active when you press the shortcut. Pick a named device if Windows tends to switch to a webcam or monitor mic; a headset or desk mic close to your mouth works best.

**Shortcut behavior** defaults to **Hold to talk**: hold while speaking, let go to insert. If holding keys gets tiring on long passages, switch to **Press to start and stop** to start listening on one press and insert on the next. Locking Windows ends a dictation that is still running; its text waits in **Recent dictations**, and is lost if you chose **Don't keep**.

**Insert text by** defaults to **Pasting**, dropping the whole text in at once so hitting Enter right after won't send half a sentence. Your previous clipboard comes back afterwards unless you copied something new in the meantime. Switch to **Typing characters** for apps like Vim or PuTTY where `Ctrl+V` doesn't paste; it types one character at a time and never touches the clipboard.

### Recent dictations

If you switch windows before the text arrives, PrivateType won't dump it into the wrong app. Press `Win+Shift+V` (or pick **Recent dictations…** in the bubble menu) to see up to 50 recent dictations, newest first, showing when each finished (such as "Just now") and a **Not inserted** mark if it wasn't typed.

**Keep dictations** controls how long entries stay in memory: **Until PrivateType exits** (default), **For 1 hour**, **For 15 minutes**, or **Don't keep**. Picking **Don't keep** turns the list off and hands the shortcut back to Windows and other apps. Entries never touch disk; pick a shorter window on a shared PC.

**Picker shortcut** defaults to `Win+Shift+V`. Click the keys, then press `Win`, or any two of `Ctrl`, `Alt`, and `Shift`, plus a letter, number, or function key. PrivateType refuses:

- a single modifier such as `Ctrl+V`, which would break typing or pasting;
- `Ctrl+Alt` combinations, which act as AltGr on many keyboards and type characters like `ą`;
- the same combination as your dictation shortcut.

Windows reserves some `Win` shortcuts, like `Win+L`, so those can't be used either.

**Show in clipboard history** (off by default, **Pasting** only) lets pasted dictations show up in Windows clipboard history (`Win+V`). Windows keeps them until you clear them or restart, and other clipboard tools can read them. Cloud clipboard skips dictated text either way.

### Bubble

**Show bubble** controls whether the bubble stays visible at rest. New installs default to **Only while dictating**: nothing sits on screen until you speak, then the bubble appears at the bottom centre of the active screen and hides once the text lands. Pre-2.0 settings keep **Always**, leaving the round bubble where you drag it. Either way, the tray icon menu has **Recent dictations…**, **Teach from last dictation…**, **Vocabulary…**, and **Settings…**.

![Settings, General tab, bottom](images/settings-general-bottom.png)

### Startup

**Start PrivateType with Windows** (off by default) registers PrivateType for your Windows account only. Launching a different version later asks whether that copy should start with Windows instead.

Only one copy runs at a time. Starting another asks which to keep, and **Use** with the new version number closes the running one. Versions 1.6.0 and earlier can't be asked to quit politely, so they exit immediately and lose any dictation in progress.

### Updates

**Check for updates when PrivateType starts** (off until you switch it on, here or on the walkthrough's last page) asks GitHub for the latest release at most once a day, about a minute after PrivateType starts, sending only the name PrivateType and nothing about you, your settings, or your dictations. When a newer release exists, PrivateType waits until you are idle and shows its release notes with **Open on GitHub** (opens the download page in your browser), **Later** (asks again on the first start of another day), and **Skip this version** (stays quiet until an even newer release comes out). Nothing downloads or installs automatically, and builds from source don't check.

### Model

PrivateType runs one local model, NVIDIA Parakeet TDT 0.6B v3 (about 681 MiB). While you hold the shortcut, a preview transcribes recent speech about once a second; the inserted text always comes from one full pass on release.

**Run model on** picks the hardware. **Automatic (fastest available)** (default) uses a dedicated Direct3D 12 graphics card with at least 900 MiB of video memory and falls back to the processor if none qualifies; we skip integrated graphics because the processor was faster on the machines we measured. Pick **Processor** to save battery on a laptop, or pick any graphics adapter by name to force it even if **Automatic** would skip integrated graphics. The status line below shows where the model runs now (for example, `Now running on: NVIDIA GeForce MX450 graphics card`) or where it will load next, turning amber if a graphics card failed to start and PrivateType fell back to the processor. Changes take effect on the next load.

**Unload model after** frees the model's memory (about 1 GiB on the processor, or video memory on a graphics card) when idle. Options are **Each dictation**, **5 minutes**, **10 minutes**, **15 minutes**, and **30 minutes**. New installs default to **Each dictation**; existing settings keep their earlier choice. With **Each dictation**, the model loads when you press the shortcut and unloads once the text lands; you can still start speaking on the ready sound while it loads, because audio buffers in memory. Pick 15 or 30 minutes if you dictate often and have 8 GB of RAM or more.

All copies on your Windows account share `%LOCALAPPDATA%\PrivateType\models` by default. For a portable copy, create an empty `app\models` folder inside its directory before the first launch. There is no delete button in Settings: quit PrivateType and delete `%LOCALAPPDATA%\PrivateType\models` (or `app\models`), keeping in mind other copies share that file and will re-download it when needed.

### Sound

The ready sound plays when the microphone starts listening so you don't clip your first word. Leave a sound on unless you watch the bubble.

**Ready sound** offers **Ping** (default), **Chime**, **Bell**, or **Custom file**, with **▶** to preview. **Volume** runs from 0–100% (default 80%), and 0% mutes both the ready sound and spoken cues. With **Custom file** picked, click **Browse…** to select a WAV or MP3; saving copies it into PrivateType's storage, only the first 3 seconds play, and PrivateType falls back to Ping if the file becomes unreadable.

**Spoken cues** defaults to **Female voice**, with **Male voice** and **Off** as alternatives (also previewable with **▶**). At the same volume, it says "Loading model" when you need to wait and "Transcribing" while long text finishes. Releasing the shortcut plays a soft falling blip when the microphone closes, or "Transcribing" if processing will take a moment.

### Other copies

Every copy on your Windows account shares one settings file, so updates carry your setup forward. Versions up to 1.3 kept settings in their own folder; when a newer copy starts without shared settings, it checks its own folder, the startup copy, and sibling folders, then asks **Bring over your settings?**.

**Import settings** copies your dictation shortcut, microphone, vocabulary and packs, sounds (including any custom sound file), and recent dictation options. Windows startup is asked separately, and the older folder isn't touched. Importing from 1.x converts the first shortcut and merges vocabularies across languages, without importing a model choice. **Start fresh** (or **×**) keeps the defaults and won't ask again.

To import from a portable copy or another folder later, use **Settings from another copy → Import…**, confirm the folder, and check the populated fields before clicking **Save changes**.

## Vocabulary

Vocabulary fixes names, acronyms, and technical terms after transcription. Add a phrase only when the model keeps getting it wrong. One list applies across every language.

![Settings, Vocabulary tab](images/settings-vocabulary.png)

### Your phrases

Type each word or phrase as you want it written. Use **+ Add phrase** to add a row, hover a row and click its bin icon to remove it, or click **Export…** to save a shareable pack file.

In daily use, **Teach from last dictation…** in the bubble menu is faster: click the wrong words, type the right spelling, and click **Save fix**.

### After dictation

**Fix phrases after dictation** (on by default) rewrites the transcript before inserting it, turning spoken forms like "three D printing" or "fusion three sixty" into "3D printing" and "Fusion 360" when those phrases are in your vocabulary. Numbers and letters are recognized in English and Polish.

The **Heard → Write** list holds your own replacements. Teach adds rows here automatically, and you can edit them or add your own with **+ Add correction**. Matches apply to whole words only and never cross punctuation, unless your phrase has the same punctuation itself, as in `Node.js` or `Let's Encrypt`. Keep **Fix phrases after dictation** on, because Parakeet doesn't use vocabulary boosting.

### Packs

Packs are named phrase lists you can share, such as a team's product names. Click **Import pack…** to load a `.privatetype-vocabulary.json` file and review its entries first. Each pack has a checkbox to toggle it on or off, plus **Edit**, **Export…** (writes only checked phrases), and **Remove…**.

PrivateType never downloads packs on its own. The pack file format is described in [vocabulary-packs](../vocabulary-packs/); no ready-made packs are published there yet.

### Limits

- Up to **1,000 phrases** stored across your phrases and all packs, enabled or not.
- Up to **50 packs**.
- Up to **120 characters** per phrase.
- Up to **1,000 phrases** and **512 KB** per pack file.

The counter under Packs shows your total: `N of 1,000 phrases stored.`

## Keyboard shortcuts

These work anywhere in Windows:

| Shortcut | What it does | Change it |
| --- | --- | --- |
| `Ctrl+Shift+E` | Dictate in any of 25 European languages | **General → Dictate with** |
| `Win+Shift+V` | Open **Recent dictations** to paste one again, including entries marked **Not inserted** | **General → Recent dictations → Picker shortcut**. Off when **Keep dictations** is **Don't keep** |

In **Recent dictations**:

| Key | What it does |
| --- | --- |
| `↑` / `↓` | Choose a dictation |
| `Enter` | Paste it into the window you were using |
| `Delete` | Remove it from the list |
| `Esc` | Close the list |

In **Teach from last dictation**, press `Enter` in **Write it as** to add the fix, and `Esc` to clear the selected words (or press `Esc` again to close).

## Other buttons

**Getting started…** closes Settings and reopens the one-time walkthrough (microphone meter, shortcuts, test dictation, Teach, bubble visibility, and the update check). Changes save as you make them, and on a step you can try, **Next** stays off until you have tried it. The GitHub mark beside `×` opens the project page on GitHub, **Licenses…** opens third-party notices, and **Diagnostics…** shows recent warnings and errors from this run. Diagnostics never include audio or dictated text, though you should still skim them before sharing. If PrivateType closes by itself, `last-crash.txt` next to your settings file usually says which error did it and where in the code. Check its date: a crash inside the speech engine or a graphics driver leaves no file. It never includes dictated text or the error's own message.

## Settings that aren't in this window

With **Show bubble** set to **Always**, drag the bubble by its icon to move it; PrivateType remembers its relative position on that screen.

Settings and vocabulary live in `%LOCALAPPDATA%\PrivateType\settings.json` (with custom sounds beside it), shared by every copy on your Windows account. A portable copy with an `app\models` folder keeps them in `app\data` instead. The file never holds audio or dictated text and never leaves your PC, though it stores when PrivateType last checked for updates and which version you skipped. Unsupported values reset to defaults on startup, and an unreadable file starts over with defaults. In both cases the next save first keeps the old file as `settings.before-reset-<date>.json` in the same folder, so you can recover your vocabulary from it; delete that copy when you no longer need it. Fields that changed in 2.0 use new keys so older copies still read their own settings intact, and fields from newer versions stay untouched when an older copy saves.

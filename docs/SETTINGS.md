# Settings guide

Open **Settings** from the tray icon or the bubble menu. There are two tabs: [General](#general) and [Vocabulary](#vocabulary). Nothing takes effect until you choose **Save changes**; **Cancel** drops any edits you made since opening the window.

The defaults work for most setups. Usually you only need to pick your **Microphone** if Windows switches devices on you, change **Dictate with** if `Ctrl+Shift+E` clashes with another app, and add words the model keeps getting wrong under **Vocabulary**.

## General

![Settings, General tab, top](images/settings-general-top.png)

### Microphone

**System default** (default) follows whatever input device Windows has selected when you press the shortcut. Pick a named device instead if Windows tends to switch to a webcam or monitor microphone. A headset or a desk mic close to your mouth gives the cleanest results.

### Dictate with

One global shortcut starts dictation, defaulting to `Ctrl+Shift+E`. Click the keys, then press `Ctrl+Shift` plus any letter, number, or function key.

We dropped the language picker and per-language shortcuts because Parakeet TDT 0.6B v3 detects the language itself across 25 European languages.

### Shortcut behavior

- **Hold to talk** (default): hold the shortcut while you speak, then let go to insert the text. Best for short messages.
- **Press to start and stop**: press once to start listening, press again to insert. Better for long dictation where holding keys gets tiring.

### Insert text by

- **Pasting** (default): inserts the whole text in one step, so hitting Enter right after can't send half a sentence. Your previous clipboard is restored afterwards unless you copied something new in the meantime.
- **Typing characters**: sends one character at a time and never touches the clipboard. Use this for apps where `Ctrl+V` doesn't paste, such as Vim or PuTTY.

### Recent dictations

If you switch windows before the text arrives, PrivateType doesn't insert it into the wrong app. Press `Win+Shift+V` (or choose **Recent dictations…** in the bubble menu) to see up to 50 recent dictations, newest first, each showing when it finished (such as "Just now") and a **Not inserted** mark if it wasn't typed.

**Keep dictations** controls how long entries stay in memory: **Until PrivateType exits** (default), **For 1 hour**, **For 15 minutes**, or **Don't keep**. Choosing **Don't keep** turns the list off and leaves the shortcut to Windows and other apps. Entries live in memory only and are never written to disk; pick a shorter window on a shared computer.

**Picker shortcut** sets the key that opens the list (default `Win+Shift+V`). Click the keys, then press `Win`, or two of `Ctrl`, `Alt`, and `Shift`, plus a letter, number, or function key. PrivateType refuses:

- a single modifier such as `Ctrl+V`, which would block typing or pasting,
- `Ctrl+Alt` combinations, which act as AltGr on many keyboards and type characters like ą,
- the same combination as your dictation shortcut.

Some `Win` shortcuts, like `Win+L`, are reserved by Windows and can't be used.

**Show in clipboard history** (off by default, available only with **Pasting**) lets pasted dictations show up in Windows clipboard history (`Win+V`). Windows keeps those entries until you clear them or restart, and other clipboard tools can read them. Cloud clipboard skips dictated text either way.

### Bubble

**Show bubble** decides whether the bubble stays on screen. **Only while dictating** (the default for new installs) keeps nothing on screen at rest: the bubble appears at the bottom centre of the screen you are dictating into, shows what it hears, and hides again once the text is in. **Always** (what settings saved before 2.0 keep) leaves the round bubble where you drag it, ready to right-click. Either way, the tray icon's menu has **Recent dictations…**, **Teach from last dictation…**, **Vocabulary…** and **Settings…**.

![Settings, General tab, bottom](images/settings-general-bottom.png)

### Startup

**Start PrivateType with Windows** (off by default) registers PrivateType for your Windows account only. If you later launch a different version, PrivateType asks whether that version should start with Windows instead.

Only one copy runs at a time. Starting another version while one is running asks which copy to use, and **Use** closes the other one. Versions 1.6.0 and earlier can't be asked to quit politely, so they close right away and lose any dictation in progress.

### Updates

**Check for updates once a day** (on by default) asks GitHub for PrivateType's latest release. The request carries only the name PrivateType; nothing about you, your settings or your dictations is sent. When a newer version exists, a window shows its release notes once you aren't dictating or using another PrivateType window. **Open on GitHub** opens the release's download page on GitHub in your browser, **Later** asks again the next day, and **Skip this version** stops reminders until an even newer version comes out. PrivateType never downloads or installs anything by itself. Copies built from source don't check.

### Model

PrivateType runs one local model, NVIDIA Parakeet TDT 0.6B v3 (about 681 MiB). While you hold the shortcut, a live preview transcribes the latest speech about once a second; the inserted text always comes from one pass over the full recording on release.

**Run model on** chooses which device runs the model:

- **Automatic (fastest available)** (default) uses a dedicated Direct3D 12 graphics card with at least 900 MiB of video memory, and falls back to the processor if none qualifies. It skips integrated graphics because the processor was faster on the machines we measured.
- **Processor** keeps the model on the CPU. Pick this on a laptop if you want to save battery.
- Any graphics adapter listed by name, including integrated graphics, runs the model on that adapter even when **Automatic** would skip it.

The status line under the dropdown shows where the model is running now (for example, `Now running on: NVIDIA GeForce MX450 graphics card`), or where it will run once loaded. If a graphics card was expected but couldn't start, the line turns amber and PrivateType falls back to the processor. Changes apply the next time the model loads.

**Unload model after** frees the model's memory (about 1 GiB, or graphics memory when running on a graphics card) when you aren't dictating. The options are **Each dictation**, **5 minutes**, **10 minutes**, **15 minutes**, and **30 minutes**. New installs default to **Each dictation**; existing settings keep whatever you chose before. With **Each dictation**, the model loads when you press the shortcut and unloads once the text is typed. You can start speaking as soon as you hear the ready sound while the model is still loading, because the recording waits in memory. Pick 15 or 30 minutes if you dictate often and have 8 GB of RAM or more.

**Where the model is stored:** by default, all PrivateType versions on your Windows account share `%LOCALAPPDATA%\PrivateType\models`. For a fully portable copy, create an empty `app\models` folder inside the PrivateType folder before its first launch. There is no delete button in Settings; to remove the model, quit PrivateType and delete `%LOCALAPPDATA%\PrivateType\models` (or `app\models` for a portable copy). Other PrivateType versions share that file and will download it again when needed.

### Sound

The ready sound plays when the microphone starts listening, so you don't clip your first word. Keep a sound on unless you watch the bubble.

- **Ready sound**: **Ping** (default), **Chime**, **Bell**, or **Custom file**. Click **▶** to hear it.
- **Volume**: 0–100%, default 80%. Setting 0% mutes both the ready sound and spoken cues.
- **Custom file**: with **Custom file** picked, click **Browse…** to choose a WAV or MP3. Saving copies it into PrivateType's storage, and only the first 3 seconds play. If the file can't be read later, PrivateType plays Ping instead.
- **Spoken cues**: **Female voice** (default), **Male voice**, or **Off**. Says "Loading model" when you have to wait for the model and "Transcribing" while long text finishes, at the same volume.

When you let go of the shortcut, a soft falling blip means the microphone is off. If the recording will take a moment to transcribe, "Transcribing" plays instead.

### Other copies

Every PrivateType copy on your Windows account shares one settings file, so an update starts with your settings. Copies up to 1.3 kept settings inside their own folder. The first time a newer version starts without shared settings, it checks its own folder, the startup copy, and folders next to it, then asks **Bring over your settings?**

**Import settings** copies your dictation shortcut, microphone, vocabulary and packs, sounds (including a custom sound file), and recent dictation options. Windows startup is asked separately, and the older copy isn't touched. Importing from a 1.x copy converts its first shortcut and merges its vocabulary across languages; it no longer brings over a model choice. **Start fresh** (or **×**) keeps the defaults and doesn't ask again.

**Settings from another copy → Import…** runs the same import at any time for a copy stored somewhere else or a portable copy. Pick the folder you unpacked it into, confirm, and review the values in Settings; nothing changes until you choose **Save changes**.

## Vocabulary

Vocabulary fixes names, acronyms, and technical terms after the model transcribes them. Add a phrase only when the model keeps getting it wrong. One list applies to every language.

![Settings, Vocabulary tab](images/settings-vocabulary.png)

### Your phrases

Type each word or phrase as you want it written. Use **+ Add phrase** to add a row, hover a row and click its bin icon to remove it, or click **Export…** to save your list as a shareable pack file.

The fastest way to add terms is **Teach from last dictation…** in the bubble menu. Click the words the model got wrong, type the right spelling, and choose **Save fix**.

### After dictation

**Fix phrases after dictation** (on by default) rewrites the finished text before inserting it. When the model writes what it hears, like "three D printing" or "fusion three sixty", this step turns them into "3D printing" and "Fusion 360" if those phrases are in your vocabulary. Numbers and letters are recognized in English and Polish.

The **Heard → Write** list holds your own replacements. Teach adds entries here automatically, and you can add, edit, or remove rows yourself with **+ Add correction**. Replacements match whole words only and never cross a full stop or comma. Keep **Fix phrases after dictation** on, since Parakeet doesn't use vocabulary boosting.

### Packs

Packs are named phrase lists you can share, such as product names for a team. Click **Import pack…** to load a `.privatetype-vocabulary.json` file and review its phrases before importing. Each pack has a checkbox to turn it on or off, plus **Edit**, **Export…** (which writes only the phrases you leave ticked), and **Remove…** buttons.

PrivateType never downloads packs on its own. Some examples are in [vocabulary-packs](../vocabulary-packs/).

### Limits

- Up to **1,000 phrases** stored across your phrases and all packs, whether a pack is enabled or not.
- Up to **50 packs**.
- Up to **120 characters** per phrase.
- A pack file holds up to **1,000 phrases** and **512 KB**.

The line under Packs shows your total: `N of 1,000 phrases stored.`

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

In **Teach from last dictation**:

| Key | What it does |
| --- | --- |
| `Enter` (in **Write it as**) | Add the fix |
| `Esc` | Clear the selected words; press again to close |

## Other buttons

**Getting started…** closes Settings and opens the walkthrough PrivateType shows once after the model is ready: pick a microphone and check its meter, change the dictation and picker shortcuts, try a dictation and get it back, fix a misheard word in it with Teach, and choose whether the bubble stays on screen. Each change there is saved as you make it, and a page you can try unlocks **Next** once you have tried it. The GitHub mark beside × opens PrivateType's page on GitHub. **Licenses…** opens the third-party notices. **Diagnostics…** shows recent warnings and errors from this run; it never includes audio or dictated text, though you should still check it before sharing.

## Settings that aren't in this window

With **Show bubble** set to **Always**, drag the bubble by its icon to move it; PrivateType remembers where you left it relative to the screen.

Settings and vocabulary are saved in `%LOCALAPPDATA%\PrivateType\settings.json` (with custom sounds beside it), shared by every copy on your Windows account. A portable copy with an `app\models` folder keeps them in `app\data` instead. The file never holds audio or dictated text and never leaves your computer; it also remembers when PrivateType last checked for updates and which version you skipped. A setting with a value PrivateType doesn't support resets to its default on startup; a file that can't be read at all starts over with default settings. Fields that changed in 2.0 are written under new names, so older copies still find their own settings intact, and settings added by newer versions stay untouched when an older version saves.

# PrivateType roadmap

## Future improvements

- Run a bounded whisper.cpp Polish/English streaming-quality spike before considering an engine/model replacement.
- Platform-native macOS and Linux hosts, parked until test hardware is available; the findings so far are in [issue #1](https://github.com/kkolodziejczak/privatetype/issues/1).
- Ship a single self-unpacking `.exe` next to the ZIP, built on the existing launcher: double-click once, it unpacks per user and starts. The app needs real files, and the model remains a separate download.
- Add a private note-taker mode: when dictation starts without an eligible target window, let the user explicitly save the transcript as a local note instead of inserting it into another app. Define how notes are opened, organized, and deleted without weakening PrivateType's privacy guarantees.
- Add reviewed, public curated packs to [vocabulary-packs](vocabulary-packs/) (none ship yet).
- Verify Settings and dialogs with Windows' "Make text bigger" accessibility setting.
- Allow modifiers other than Ctrl+Shift for the dictation shortcut.

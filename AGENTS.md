# PrivateType agent guide

- Microphone audio, dictated text, settings and diagnostic logs are private. Never copy their contents into documentation, tests or prompts.
- Before you ask the owner to try a change, run `.\Restart-TestBuild.ps1`. It closes the PrivateType they are using, so run it only then.
- After a UI change, look at the pictures the layout probe draws in `%TEMP%\live-dictation-layout-probe`. Its checks can't judge how a window looks.
- Release with `.\Start-Release.ps1 -Version X.Y.Z`. The approval window it opens is the owner's: never type in it.

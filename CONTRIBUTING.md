# Contributing to PrivateType

Thanks for helping improve PrivateType. Small, reproducible changes are easiest
to review and safest for a desktop speech-input tool.

## Before opening an issue

- Check existing [issues](https://github.com/kkolodziejczak/privatetype/issues).
- Describe the Windows version, PrivateType version, and a minimal sequence of
  actions that reproduces the problem.
- Never paste dictated text, raw audio, microphone names, settings files, or
  unreviewed diagnostic reports. Redact screenshots carefully.

## Before opening a pull request

1. Discuss substantial changes in an issue first.
2. Keep the change focused and preserve the local-only privacy model.
3. Run the relevant tests. UI changes also require the layout probe and visual
   inspection of each affected state.
4. Update user-facing documentation and the release checks when behavior,
   packaging, or requirements change.
5. Do not add speech models, generated recordings, credentials, or private
   diagnostic data to the repository.
6. Keep every method at a cyclomatic complexity of 6 or less. The build fails
   above that (rule CA1502, limit in `CodeMetricsConfig.txt`); split the method
   rather than suppressing the rule.
7. Commit the `packages.lock.json` files with any package change. A local
   restore updates them; on GitHub Actions the restore fails (NU1004) when they
   don't match the projects.

The portable release workflow tests the .NET projects, creates the ZIP, and
verifies its required payload. The speech engine is the ParakeetRuntime.Net
NuGet package, restored like any other package, so a checkout needs nothing
else to build. Changes to the pinned package, model handling, or notices require
a fresh release license audit. A build from a checkout never takes over an existing **Start PrivateType
with Windows** entry on its own, because it can disappear with its worktree; only
a portable release does. Settings also shows that option greyed out in a checkout
build, so it cannot change it by hand.

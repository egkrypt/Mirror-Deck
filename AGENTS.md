# Mirror Deck maintenance

Read the current [handoff](docs/HANDOFF-1.1.md), [decisions](docs/DECISIONS.md), [test report](docs/TEST-REPORT-1.1.md) and relevant code before editing. Check `git status -sb` and recent commits to preserve work from other contributors. The [1.1 brief](docs/Codex-1.1-PROMPT.md) records the owner's requirements. Keep these notes and the changelog current.

Keep development assets under this checkout and preserve old releases. Use `scripts/dev-env.ps1` on Windows for local build paths. Keep release work on `release/1.1.0-beta` until agreed otherwise. Obtain the owner's approval before any push, tag, GitHub release action, license change or paid dependency. Test with the owner before release. Never claim a hardware test from a mock or a cross-build.

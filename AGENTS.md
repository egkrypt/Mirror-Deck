# Mirror Deck maintenance

For 1.2 read [the roadmap](docs/dev/ROADMAP_1.2.md), [live handoff](HANDOFF.md) and [hardware checklist](docs/dev/TEST_CHECKLIST.md) first. Read the previous [handoff](docs/HANDOFF-1.1.md), [decisions](docs/DECISIONS.md), [test report](docs/TEST-REPORT-1.1.md) and relevant code before editing. Check `git status -sb` and recent commits to preserve work from other contributors. The [1.1 brief](docs/Codex-1.1-PROMPT.md) records the owner's requirements. Keep these notes and the changelog current.

Keep development assets under this checkout and preserve old releases. Use `scripts/dev-env.ps1` on Windows for local build paths. The owner authorized commits and pushes on `dev/1.2-beta` in the 1.2 roadmap. Follow its release instructions and preserve existing tags and assets. Keep license changes and paid dependencies subject to owner approval. Test with the owner before release. Never claim a hardware test from a mock or a cross-build.

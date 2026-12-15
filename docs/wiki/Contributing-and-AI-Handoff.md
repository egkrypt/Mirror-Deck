# Contributing & AI Handoff

## Branch & Workflow Rules
- **Source of truth for roadmap tasks:** `docs/dev/ROADMAP_1.2.md`.
- **Live session continuity:** `HANDOFF.md` tracks the exact task table (`NOT STARTED` / `PARTIAL` / `DONE (not tested on real device)` / `DONE`), **Resume here**, architectural decisions, **Needs the user**, and reverse-chronological session logs.
- **Per-task discipline:**
  1. Inspect `git status -sb`, `HANDOFF.md`, and relevant source files first.
  2. Implement cleanly without duplicating logic or leaving warnings.
  3. Build and run automated tests (`Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, full `./scripts/run-all-tests.ps1` at milestones, plus `linux-x64` cross-publish).
  4. Update `HANDOFF.md` and `docs/dev/TEST_CHECKLIST.md` after every task before committing and pushing.
- Always open hardware issues with redacted diagnostics (**Fix connection → Copy report**), and submit headset crops via the GitHub headset report template.

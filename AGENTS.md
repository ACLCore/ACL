# Agent instructions

## Agent skills

### Issue tracker

Issues live in this repo's GitHub Issues (`gh` CLI). See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the default five-role vocabulary (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout: root `GLOSSARY.md` + `docs/设计决定/`. See `docs/agents/domain.md`. Do not call these ADRs.

### Business page components

For metadata or custom business list pages, follow `docs/page-component-standards.md`.
Use the shared `PageListView` and `PageToolbar`; do not introduce independent CRUD toolbars, draft tracking, auto-save timers, or direct `vxe-table` usage in business pages.
Keep query/submission logic in the page transport functions and preserve the existing column/command metadata schema.

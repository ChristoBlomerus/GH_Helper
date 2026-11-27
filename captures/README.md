# captures

Raw game captures used to build parsers and test fixtures.

- `raw/` is **git-ignored**. Raw `Player.log` files contain player display names, platform account IDs and a backend title secret. Never commit, upload or paste them into an AI prompt.
- Redacted excerpts for tests go under `tests/**/Fixtures/`. Names become `<P1>`, `<P2>`, `<Me>`; IDs and secrets are removed.

| File | Source | Content |
|---|---|---|
| `raw/2026-06-16-Player.log` | `Player-prev.log` on the gaming PC, copied 2026-11-18 | 3-player online co-op session; the only full-scenario combat log so far |

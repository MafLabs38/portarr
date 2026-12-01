# Portarr: notes for the spec reviewer

- **The powers are a safety statement**: Portarr informs, the operator acts (D-16, D-31). What `CLAUDE.md` (rule 6), the README, `docs/SPEC.md` and the vertical pages say Portarr may write (its catalog, configuration pushed to a tool, mail to the operator, a scan request) must match the code: a claim that is now false, or a write that exists and is not stated, is what matters most.
- **Run and configure**: every `PORTARR__*` variable, command, port and sample file named in the README, `docs/deployment.md`, `docs/companions.md` and `deploy/` must exist and behave as described; the keys of `docs/catalog.md` against the catalog's parser; endpoints, codes and MCP tools with their permissions against the controllers, the DTOs and `Portarr.Mcp`.
- **The spec's status**: the markers of the `D-xx` rows (✅ 🟡 ❓), the `Q-xx` questions, the roadmap, the header's "last updated" and the changelog (§16) of `docs/SPEC.md`; the status line and the acceptance criteria of `docs/verticals/*.md`; the ADR index (`docs/adr/README.md`). A structural decision needs its ADR and its `D-xx` row.
- Documentation is part of the Definition of Done (`docs/IMPLEMENTATION_PLAN.md` §1.1): it belongs in the same pull request as the change.
- English only; no real infrastructure value (rule 2 of `CLAUDE.md`).

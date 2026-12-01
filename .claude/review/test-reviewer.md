# Portarr: notes for the test reviewer

- **The guarantees are the tests that matter most**: a connector only reads (D-31; the exceptions are listed in rule 6 of `CLAUDE.md`), a secret is never returned by the API nor logged, a permission the role does not hold is refused by the API (D-93, D-97), a catalog write that is invalid or stale is refused whole (versioned writes, D-83 to D-86).
- **One capability, one contract** (rule 8 of `CLAUDE.md`): a provider that declares a capability inherits its abstract contract suite (`Portarr.Test.Common/Contracts/`); a new provider without it, or a capability without its suite, is the gap to name.
- The pyramid, the conventions and the gates are in `docs/TESTING.md`: unit tests on fakes, integration tests (`Category=Integration`, Testcontainers and WireMock.Net) for the real tools, Playwright end-to-end against the e2e stack. A fake clock (`FakeTimeProvider`), never a real sleep.
- The acceptance criteria of the vertical page (`docs/verticals/*.md`) and the `D-xx` decisions it cites are what the tests must prove.

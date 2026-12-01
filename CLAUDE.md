# Portarr

> Self-hosted homelab portal (app launcher + operations console) built in the spirit of the *arr suite (Sonarr, Radarr…).

This file is read automatically by Claude Code. It applies to every task in this repository.

## Read before any task

| Document | When |
|---|---|
| [docs/SPEC.md](docs/SPEC.md) | Always: frozen decisions (D-xx), domain model, features (F-xx), open questions (Q-xx) |
| [docs/DESIGN.md](docs/DESIGN.md) | **Before writing any UI code.** *arr patterns and theme tokens, to be followed strictly |
| [docs/TESTING.md](docs/TESTING.md) | Before writing or changing testable code |
| [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) | To know which vertical is being built and its Definition of Done |

## Tech stack

- **Backend**: .NET 10 (LTS), C# 14, ASP.NET Core, SignalR, FluentValidation
- **Data**: SQLite by default, PostgreSQL optional through **Dapper + FluentMigrator** (D-28)
- **Frontend**: React 18, TypeScript (strict), Vite, TanStack Query, zustand, CSS Modules, lucide-react, Chart.js
- **Tests**: xUnit v3 + NSubstitute + AwesomeAssertions (backend, D-29), Vitest + Testing Library + MSW (frontend), Testcontainers + WireMock.Net (integration), Playwright (E2E)
- **Quality**: .NET analyzers, `dotnet format`, ESLint, Prettier, Stylelint, SonarQube, Trivy, gitleaks
- **CI/CD**: GitHub Actions, semantic-release, multi-arch image on GHCR

## Commands

```bash
dotnet build src/Portarr.sln
dotnet test --solution src/Portarr.sln -- --filter-not-trait "Category=Integration" --ignore-exit-code 8   # unit tests
dotnet test --solution src/Portarr.sln -- --filter-trait "Category=Integration" --ignore-exit-code 8       # integration (Docker required from C1)
dotnet format src/Portarr.sln --verify-no-changes
dotnet run --project src/Portarr.Host                           # API on http://localhost:8484
yarn install && yarn start                                      # frontend dev server on :5173, proxies /api
yarn lint && yarn stylelint && yarn format:check && yarn typecheck && yarn test
yarn e2e                                                        # Playwright against a running Portarr (PORTARR_URL)
docker compose -f tests/e2e/stack/docker-compose.yml up -d --build   # the e2e stack
```

Test runner: Microsoft.Testing.Platform (ADR 0005). Exit code 8 = a test project had no test matching the filter (expected).

## Non-negotiable rules

1. **English only** for code, comments, documentation, commits, issues and PRs (D-26). UI text goes through `translate()` with English as the source language.
2. **Public repo, generic product.** Never commit real infrastructure values (domain names, IPs, host names, personal project names, tokens) in code, tests, fixtures, docs or commit messages. Use examples (`homelab.example`, `server-1`, `10.0.0.10`). gitleaks and the private deny-list block offending commits.
3. ***arr patterns first.** Page anatomy, components, prop vocabulary (`kind`, `size`), index / detail / settings / system screens follow Sonarr ([DESIGN.md](docs/DESIGN.md) §1–§5). Portarr is GPL-3.0 like Sonarr (D-27): code adapted from Sonarr/Radarr is allowed, with attribution in the file header.
4. **No hard-coded visual values**: design tokens only ([DESIGN.md](docs/DESIGN.md) §6). **No hard-coded UI strings**: `translate()`.
5. **Orchestrator, not a Swiss army knife** (D-03, D-30): integrate Prometheus, Loki, Docker, Kubernetes… Never store metrics or logs, never compute what a tool can compute (thresholds, aggregations, alert evaluation; D-30 lists the bounded exceptions).
6. **Portarr informs, the operator acts** (D-16, D-31): no action on the infrastructure; the writes allowed are declarative configuration pushed to a tool through its API, Portarr's own catalog (D-122) through its editor, mail to the one configured operator through the shared notification package (D-129), and the request to the image scanner companion to scan an image or a release Portarr names (a read-only pull of layers from a registry, or of one SBOM file from a release, D-131, D-132).
7. **One vertical = one PR**, with green unit, integration and E2E tests and a complete Definition of Done. **Develop in the sandbox first (working tree, hot reload: no commit, push, PR or CI); the PR is opened only once the maintainer has accepted the vertical there**, and then runs the full pipeline ([IMPLEMENTATION_PLAN.md §1.3](docs/IMPLEMENTATION_PLAN.md)).
8. **One capability = one contract**: every provider passes the contract test suite of each capability it declares.
9. **Secure by default**: read-only access (docker-socket-proxy, minimal Kubernetes RBAC), secrets encrypted at rest and never returned by the API.
10. **Never** commit secrets. Use `dotnet user-secrets` locally and GitHub Secrets in CI.
11. **The review agents' green light comes before the maintainer sees a pull request; two rounds, then stop** (the maintainer, 2026-11-30: [ADR 0027](docs/adr/0027-the-review-agents-come-from-review-kit-and-follow-its-rules.md)). The five agents (tests, quality, spec, security, architecture) come from `MafLabs38/review-kit`, at the commit that `.github/workflows/ai-review.yml` pins; they follow its rules (three levels: **blocking** only with a realistic scenario that they tried to refute against [docs/THREAT-MODEL.md](docs/THREAT-MODEL.md) and the existing controls, **to fix**, **nit**; form is never more than a nit; at most five findings) and read the project's notes in `.claude/review/`. They run when a PR is opened or marked ready, and again when the `ai-review` label is added: that second round reviews what changed since the first (each comment says the commit it reviewed). **Round 1** on the whole change, fix; **round 2** on the fixes, fix what is blocking; **then stop**: no third round for a clean report, and a small fix after round 2 needs none. The PR is green from the agents' side when every blocking finding of the last round is fixed or answered by the maintainer (rule 12), and the architecture verdict is not "no". Check `gh pr checks` as well (a red CodeQL is never "all green"). Never ask the maintainer to validate or merge a PR that has not been through these rounds.
12. **Review findings are answered in a register, and a blocking one that is not fixed is the maintainer's** ([ADR 0015](docs/adr/0015-review-findings-are-answered-in-a-register-the-agents-read.md), [ADR 0027](docs/adr/0027-the-review-agents-come-from-review-kit-and-follow-its-rules.md), `docs/review-decisions/`, the `review-triage` skill of review-kit). One file per PR, with an entry for each finding of the agents, CodeQL and SonarQube that is not a nit: *fixed*, *declined* or *deferred* (to fix: the author decides, the reason in one line; blocking: the maintainer's). Rate each finding yourself after checking it in the code: an agent's "blocking" with no realistic scenario is not blocking, and a finding that is truly blocking is never moved down to avoid asking. A blocking finding you would not fix is told to the maintainer **in plain words in the chat** (the problem, what it changes for them, what you propose, what fixing it costs); only once they have answered in the chat, on that named finding, does the assistant write the comment on the PR that quotes their answer and link it in the entry (the `review-decisions` job checks it). With no such answer, it writes none. A failing CodeQL check is never declined by the author alone. The agents are advisers, not commanders: fix what changes something real (security, correctness, behaviour), and take or leave a nit without another round.
13. **Review contract files: the coding agent never merges, auto-merges or approves a pull request that touches them.** They are `CLAUDE.md`, `.claude/` (the project's notes for the review agents, skills, settings), `docs/THREAT-MODEL.md`, `.github/workflows/ai-review.yml` and `review-decisions.yml` (and the commit of `MafLabs38/review-kit` they pin), `.github/review-approvers`, `docs/review-decisions/README.md` and the ADRs 0015 and 0027. The maintainer merges those, whatever their size, so that the author cannot weaken the review that judges it.

## Backend conventions (C#)

### Naming

- **PascalCase**: types, methods, properties, events, namespaces
- **camelCase**: parameters, locals
- **_camelCase**: private fields
- **IPascalCase**: interfaces
- **PascalCase** for constants (.NET convention)

### Architecture

- One assembly per layer: `Portarr.Common`, `Portarr.Core`, `Portarr.Providers.*`, `Portarr.Http`, `Portarr.Api.V1`, `Portarr.Host`.
- Providers follow the *arr `ThingiProvider` pattern: definition + settings class with `[FieldDefinition]` + factory + capability interfaces.
- `TimeProvider` injected everywhere; never `DateTime.Now` in the Core.
- `async`/`await` for all I/O, `CancellationToken` propagated, no `.Result` / `.Wait()`.
- Nullable reference types enabled everywhere, **zero nullable warnings**.
- Parameterized queries only; validate every input (FluentValidation).

### SonarQube rules to watch

S2583/S2589 (always true/false conditions) · S3168 (async void) · S3776 (cognitive complexity ≤ 15) · S1481 (unused variables) · S1854 (dead stores) · S1066 (mergeable ifs).

## Frontend conventions

- One component per file + `*.module.css`; absolute imports from `src`.
- Server data through `useApiQuery` / `useApiMutation` (TanStack Query) only; screen options in zustand stores.
- Icons through `Helpers/Props/icons.ts`; props constants through `Helpers/Props` (`kinds`, `sizes`).

## Quality gates

- SonarQube: 0 bugs, 0 vulnerabilities, 0 critical code smells.
- Coverage: ≥ 70 % overall on Core, **≥ 80 % on new code**.
- All analyzer and lint warnings fixed.
- Details: [docs/TESTING.md](docs/TESTING.md) §6.

## Git workflow

Branches `main` (stable releases) and `develop` (integration) are protected by GitHub Rulesets: **no direct push, ever**, for anyone. Everything goes through pull requests.

- `main`: PR required, 1 approving review (org admins may bypass via PR only).
- `develop`: PR required.

```text
1. git checkout develop && git checkout -b feature/<issue>-<short-description>
2. Commit with Conventional Commits
3. git push origin feature/<issue>-<short-description>
4. gh pr create --base develop      (fill in the PR template, including the DoD checklist)
5. CI green + review → squash merge into develop
6. When develop is stable → release PR develop → main → semantic-release publishes the version
```

| Prefix | Usage | Example |
|---|---|---|
| `feature/` | New feature or vertical | `feature/42-docker-provider` |
| `fix/` | Bug fix | `fix/57-uptime-bar-overflow` |
| `chore/` | Tooling, dependencies, CI | `chore/61-bump-vite` |
| `docs/` | Documentation only | `docs/63-provider-guide` |

Conventional Commits: `feat(docker): …`, `fix(api): …`, `test(k8s): …`, `docs(spec): …`, `refactor(core): …`, `chore(ci): …`, `style(ui): …`.

Forbidden: direct push or force push to `main`/`develop`, merging without a PR.

## Decisions

Every structural decision gets an ADR in `docs/adr/NNNN-title.md` and a `D-xx` row in the spec.

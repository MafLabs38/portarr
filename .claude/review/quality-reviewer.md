# Portarr: notes for the quality reviewer

- The spec is `docs/SPEC.md` (decisions `D-xx`, features `F-xx`), the vertical page the change implements (`docs/verticals/*.md`) and the ADRs. Code that does what the spec forbids matters most: storing metrics or logs (D-03), computing what a tool can compute (D-30), acting on the infrastructure (D-31).
- Layers: Core has no ASP.NET and no provider code; tool-specific code stays in its `Portarr.Providers.*` library (D-35, D-36); controllers stay thin.
- Backend: `TimeProvider` injected (never `DateTime.Now` in Core), `CancellationToken` passed down, no `async void`, no `.Result` or `.Wait()`; analyzers and `dotnet format` own the rest.
- Frontend: `docs/DESIGN.md` is the rule (the *arr page anatomy of Sonarr, design tokens only, never a raw colour or size), every UI string through `translate()`, server data only through `useApiQuery` and `useApiMutation`, a status never told by colour alone.
- No real infrastructure value in this public repository (rule 2 of `CLAUDE.md`).

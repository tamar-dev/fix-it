# CLAUDE.md

סדר בבית: Hebrew, RTL PWA for recurring household tasks. .NET 10 (Clean Architecture) + PostgreSQL + React.
Read `docs/ARCHITECTURE.md` before changing behaviour; its decisions section says what was rejected and why.
Workflow and definition of done: `CONTRIBUTING.md`.

## Commands

```bash
dotnet test                              # all server tests, no database needed
dotnet run --project src/SederBabayit.Api   # http://localhost:5080, needs PostgreSQL (see README)
cd web && npm run dev                    # http://localhost:5173, proxies /api
cd web && npm run build                  # typecheck + build
dotnet tool restore && dotnet ef migrations add <Name> -p src/SederBabayit.Infrastructure -s src/SederBabayit.Api -o Persistence/Migrations
```

## Rules

- Dependencies point inward: Api → Infrastructure → Application → Domain. Domain has no packages.
- `DailyPlanner` stays pure: no database, no clock. Every behaviour change there needs a test that fails without it.
- Domain rules live in the entities (private setters, throw `DomainException` with a Hebrew message), not in endpoints.
- Every query filters by `Caller.HouseholdId`. Another household's resource is a 404.
- "Today" is `Household.Today(clock.GetUtcNow())`. Never use `DateTime.Now`; take `TimeProvider`.
- Next-due dates are computed from completions, never stored.
- A model change ships with a migration. Never edit a migration that is on `main`.
- `web/src/types.ts` mirrors `Dtos.cs` by hand. Change both together. Enums travel as camelCase strings.
- Energy factors exist in `Household.cs` and in `web/src/pages/Today.tsx`. Change both together.
- Mutating `/api` requests need the `X-Seder: 1` header (CSRF guard). Do not add CORS.
- Nothing loads from another origin: no CDN, no Google Fonts, no analytics. Users sit behind content filters.
- UI text is Hebrew, warm and guilt-free: no overdue counts, no red "late" labels, no streaks.
- Use logical CSS properties (`margin-inline-start`), and support light and dark.
- Code and comments are in English; user-facing text and docs are in Hebrew.

# Contributing

Thank you for helping with Fleet. This page explains how to build the project, run the checks and send a change.

## Set up

You need Windows, the .NET SDK version from [global.json](global.json), PostgreSQL 16 or newer for the database and UI tests, and [just](https://github.com/casey/just). Optional tools: [lefthook](https://github.com/evilmartians/lefthook) for the Git hooks (`just hooks`) and [gitleaks](https://github.com/gitleaks/gitleaks) for the secret scan (`just secrets`).

```powershell
git clone https://github.com/gusiniegenitalii/FleetMS.git
cd FleetMS
dotnet tool restore
just types
just test
```

## Run the checks

`just gate` runs the main checks of CI: format, lint, build, docs, criteria and coverage. Run it before you push. `just gate-full` adds the UI tests. CI also runs the mutation tests, the dependency audit and the secret scan. The single steps:

| Command | Check |
| --- | --- |
| `just fmt` | `dotnet format` reports no changes. `just fmt-write` fixes the formatting. |
| `just lint` | Analyzers and the forbidden-pattern check. |
| `just types` | Release build with warnings as errors. |
| `just test` | Unit and integration tests. |
| `just cov` | Tests with the coverage thresholds from `coverage-thresholds.json`. |
| `just docs` | Documentation check. |
| `just criteria` | Every acceptance criterion in `tech.md` has a test. |
| `just mut` | Mutation tests with Stryker. CI runs them, and they take about half an hour. |

The UI tests in `e2e/Fleet.UiTests` start the real application. They need a PostgreSQL database named by `FLEET_TEST_DB`.

## Write commits

Commit messages follow Conventional Commits with a required scope:

```
type(scope): summary
```

- `type` is one of `feat`, `fix`, `test`, `refactor`, `chore`, `docs`.
- `scope` uses lowercase Latin letters, digits and hyphens.
- `summary` is in the imperative mood, starts with a lowercase letter, has no trailing period and stays within 50 characters.
- The body, if any, explains why the change is needed, not what it does.

Examples: `feat(requests): add status filter to list`, `fix(startup): seed default categories`.

Make small commits as you work. Each commit should build.

## Change the code

- Code, comments, commit messages and test names are in English.
- Texts that users see live only in the dictionary `src/Fleet.Presentation/I18n/Messages.ru.cs`. To add one, add a value to `MessageKey` in `MessageKey.cs`, then add its string to `Messages.ru.cs`. A test fails when a key has no string. Use `Translator.T` to read it. Do not put such texts in code or XAML.
- Core rules in `Fleet.Core` do no I/O. Database code stays in `Fleet.Data`.
- Banned APIs are listed in `BannedSymbols.txt`. Raw SQL and string concatenation in queries are not allowed.
- Change the database schema only through a new EF Core migration. When a migration changes or removes existing data, say so under "Before you upgrade" in [CHANGELOG.md](CHANGELOG.md).

## Add a test

Unit tests live in `tests/Fleet.Tests`, UI tests in `e2e/Fleet.UiTests`. Name a test after the behavior it checks, and start the name with the acceptance criterion ID from `tech.md` when it covers one, for example `S1_6_The_first_run_creates_an_administrator_who_signs_in_and_out`. A criterion without a test fails `just criteria`.

## Send a pull request

1. Branch from `main`, for example `fix/seed-default-categories`.
2. Run `just gate`.
3. Open a pull request and fill in the template. CI must pass before the merge.
4. Add a line to [CHANGELOG.md](CHANGELOG.md) when the change is visible to users.

## Release

A maintainer raises the version in `src/Fleet.App/Fleet.App.csproj`, adds a matching entry on top of `CHANGELOG.md`, merges the change into `main` and waits for a green CI run. Then the maintainer pushes the tag `vX.Y.Z` on that commit, and the release workflow builds and publishes the installer.

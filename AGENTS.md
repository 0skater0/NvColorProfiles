# AGENTS.md

NvColorProfiles is a Windows tray app (C#, .NET 10, Avalonia) that applies NVIDIA color profiles (gamma, brightness, contrast, vibrance, hue) per game or on a schedule. Instructions for AI coding tools. [CONTRIBUTING.md](CONTRIBUTING.md) is the source of truth for everything not listed here.

## Layout

- `src/NvColorProfiles.Core/` everything without UI: gamma math, profiles, rules, schedules, config, display backends. Must not reference Avalonia.
- `src/NvColorProfiles/` the Avalonia tray app (`views/`, `localization/`) and Windows-only integration (`app/`, `interop/`, `updates/`).
- `tests/NvColorProfiles.Core.Tests/` xUnit tests, folder layout mirrors the core project.
- `installer/` NSIS script, `build.ps1` portable build.

## Commands

.NET 10 SDK. The solution builds and the tests run on Linux, which is what CI does:

```bash
dotnet test  NvColorProfiles.slnx -c Release   # must pass
dotnet build NvColorProfiles.slnx -c Release   # must pass
```

The app itself only runs on Windows with an NVIDIA GPU. `NvColorProfiles.exe --check` is a non-destructive self-test.

## Code style

Rules are in `.editorconfig` (4 spaces, UTF-8, CRLF, 120 columns, file-scoped namespaces, braces always). `dotnet build` does not enforce them, check them yourself.

- `snake_case` for everything: namespaces, types, methods, properties, fields, parameters, locals, test classes and methods. Constants are `UPPER_SNAKE_CASE`. This is deliberate, do not rename to PascalCase.
- Opening braces on their own line.
- Comments in English, explain why rather than what. No commented-out code, no banners.
- Visible strings are localized: add German and English to the table in `src/NvColorProfiles/localization/i18n.cs`, use `{i18n:tr key}` in XAML or `i18n.t("key")` in code. Never hard-code a visible string.
- Windows-specific code belongs in the app project, not in the core.

## Do not

- Bump `Version` in `Directory.Build.props` or edit `CHANGELOG.md`. Releases are the maintainer's job.
- Enable trimming or AOT for the published executable (NvAPIWrapper.Net is LGPL-3.0, the managed IL must stay intact).
- Add a dependency unless the task needs it. Pin it to an exact version published at least 7 days ago, commit the updated `packages.lock.json` files and update `NOTICE`. Otherwise leave lock files alone.
- Edit build output (`bin/`, `obj/`, `artifacts/`) or `.github/workflows/`.

## Before opening a PR

`dotnet build` and `dotnet test` pass. Add a test next to the code you change in the matching folder of `tests/NvColorProfiles.Core.Tests`. Display and interop changes need real hardware: say in the PR what you checked or that you could not. Branch from `master`, keep the PR small, fill in the template. The description names the AI tool and what it did, see [AI-assisted contributions](CONTRIBUTING.md#ai-assisted-contributions). Write the description and review replies yourself.

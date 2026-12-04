# Contributing to NvColorProfiles

Thanks for considering a contribution. This document covers how to set the project up, what the code is expected to look like and how to get a change merged.

## Code of Conduct

Everyone taking part in this project is expected to follow the [Code of Conduct](https://github.com/0skater0/.github/blob/master/CODE_OF_CONDUCT.md).

## Ways to contribute

- **Bug reports:** use the *Bug report* issue template. The [Reporting bugs](README.md#reporting-bugs) section of the README lists what helps most, including the diagnostic bundle.
- **Feature requests:** use the *Feature request* issue template.
- **Code changes:** see below. For anything larger than a small fix, open an issue first so we can agree on the approach.
- **Translations of the UI:** the app ships German and English, see [Code style](#code-style).

## Development setup

**Requirements:** the [.NET 10 SDK](https://dotnet.microsoft.com/download). Windows is required to *run* the app (it talks to NvAPI and the Windows gamma API), but the solution also builds and the unit tests run on Linux, which is what CI does (`ubuntu-latest`, .NET `10.0.x`).

```bash
git clone https://github.com/0skater0/NvColorProfiles.git
cd NvColorProfiles
dotnet build NvColorProfiles.slnx
dotnet test  NvColorProfiles.slnx
```

Run the tray app (on Windows):

```bash
dotnet run --project src/NvColorProfiles
```

`NvColorProfiles.exe --check` runs a non-destructive self-test (driver and display enumeration) and exits, which is handy for a smoke check.

### Portable build

```powershell
./build.ps1
```

Needs PowerShell 7. Produces the self-contained single-file `artifacts/portable/NvColorProfiles.exe` (no .NET runtime needed on the target) and a zip next to it. The installer is built from that executable with [NSIS](https://nsis.sourceforge.io/) (`installer/nvcolorprofiles-setup.nsi`), CI does that on tag builds.

Don't enable trimming or AOT for the published executable: the bundled NvAPIWrapper.Net is LGPL-3.0 and the managed IL has to stay intact, see [Licensing](#licensing).

## Project structure

- `src/NvColorProfiles.Core`: everything that has no UI. Gamma math, profiles, rules, the schedule engine, config storage, the update check, diagnostics, and the display backends (NvAPI via NvAPIWrapper.Net, gamma ramp, Windows display queries). The Windows-only parts are marked `[SupportedOSPlatform("windows")]` or guarded at run time. Most unit tests target this project.
- `src/NvColorProfiles`: the Avalonia tray app (`views/`, `localization/`) and the Windows-only integration around it (`app/` autostart and foreground watcher, `interop/` global hotkeys and mouse hook, `updates/` toast notifications).
- `tests/NvColorProfiles.Core.Tests`: xUnit tests for the core project, in a folder layout that mirrors it.
- `installer/`: the NSIS script. `docs/`: privacy notes and screenshots.

Keep UI code out of the core: the core must not reference Avalonia. Windows-specific code that has no place in the core's display backends belongs in the app project.

## Code style

The rules are in `.editorconfig` (4 spaces, UTF-8, CRLF line endings, 120 columns, file-scoped namespaces, braces always). Your editor picks them up, `dotnet build` doesn't enforce them, so check them yourself.

- **snake_case for everything**: namespaces, types, methods, properties, fields, parameters and locals. Constants are `UPPER_SNAKE_CASE`. This is deliberate, the SDK's PascalCase naming suggestion (IDE1006) is switched off in `Directory.Build.props`. Test classes and methods follow it too (`app_paths_tests`, `file_names_match_constants`).
- Opening braces go on their own line, as in the existing code.
- Comments in **English**, explaining *why* rather than *what*, kept terse. No commented-out code, no decorative banners.
- User-facing strings are **localized**: add both German and English to the table in `src/NvColorProfiles/localization/i18n.cs` and reference the key via `{i18n:tr key}` in XAML or `i18n.t("key")` in code. Never hard-code a visible string. Developer log messages stay English and are not in the table.
- Nullable reference types and implicit usings are on for all projects (`Directory.Build.props`).
- Pin new dependencies to an exact version and commit the updated `packages.lock.json` files (`RestorePackagesWithLockFile` is on). Use versions that have been published for at least 7 days.

## Licensing

NvColorProfiles' own source is MIT. It bundles NvAPIWrapper.Net (LGPL-3.0) and other third-party components, listed in [NOTICE](NOTICE) with the license texts in `COPYING` and `COPYING.LESSER`. If you add or change a dependency, update `NOTICE` as well. By contributing you agree that your own work is released under the [MIT License](LICENSE).

## Commit conventions

- Write the subject in the imperative mood and keep it short, for example `Fix auto mode not applying when a foreground event is missed`.
- One logical change per commit. Reference an issue in the body or the PR description, for example `Closes #6`.
- Don't bump `Version` in `Directory.Build.props` or edit `CHANGELOG.md` in a contribution. Releases are cut by the maintainer.

## Testing

`dotnet test NvColorProfiles.slnx` runs the xUnit tests, CI runs them on every push and pull request. Pure logic (gamma math, rules, schedules, profile storage) is tested without hardware. Add a test next to the code you change in `tests/NvColorProfiles.Core.Tests`, mirroring the folder of the class under test.

Changes to the display or interop layer can't be covered by unit tests. Try them on real hardware with an NVIDIA GPU, or say in the PR that you couldn't and describe what you checked instead.

## Pull requests

1. Fork the repo and create a branch from `master`.
2. Make your change plus a test where it makes sense.
3. Run `dotnet build` and `dotnet test`, both must pass.
4. Open the PR and fill in the template. Describe *what* changed and *why*, and reference any related issue with `Closes #N`.
5. Keep PRs small and focused, they are easier to review than large ones.

## AI-assisted contributions

AI tools are welcome here. Use whatever helps you write better code, issues or pull requests. Two things matter:

- **You stay responsible.** Only submit what you understand and can explain in your own words. Review and test AI output before you send it.
- **Say when AI did a meaningful part of the work.** A short note in the pull request description is enough, for example which tool you used and for what. It doesn't count against you.

Write issues, pull request descriptions and replies to review comments yourself. Using AI to fix grammar or translate is fine. Pull requests that look like unreviewed AI output will be closed.

## Release process

For maintainers.

1. Bump `Version` in `Directory.Build.props`.
2. Add a section for the version to `CHANGELOG.md`. The heading has to start with the version number, the release workflow uses that section as the release notes.
3. Tag the commit `vX.Y.Z` and push the tag. The release workflow runs the tests, publishes the portable single-file executable, builds the NSIS installer and creates a GitHub release with `NvColorProfiles.exe`, `nvcolorprofiles-setup.exe`, `NOTICE`, `COPYING` and `COPYING.LESSER`.

## Security

Please don't report security problems in a public issue. Use GitHub's private vulnerability reporting on the repository's **Security** tab. The general policy is in the [security policy](https://github.com/0skater0/.github/blob/master/SECURITY.md).

# AGENTS.md

Guidance for coding agents working on RandPlay.

## Project

RandPlay randomly opens a file from a user-selected folder, using the system's default
application. It indexes files that match a video, image, or custom extension set and keeps the
GUI deliberately small: choose a folder, build an index, open a random file, review recently
opened files.

Cross-platform: **Windows** and **Arch Linux (niri, Wayland)**. Stack: **C# / .NET 10 +
Avalonia 12**, MVVM via `CommunityToolkit.Mvvm`.

The Win32 v1 implementation has been deleted from the repository. There is no old tree to
consult: `docs/spec/functional-spec.md` is the only source of truth. If the spec is ambiguous or
incomplete, **fix the spec first, then write code**.

## Documents

| Path | Purpose |
|---|---|
| `docs/spec/functional-spec.md` | Functional spec and the complete zh-CN / en string table — the single source of truth |
| `docs/spec/parity-checklist.md` | Manual verification checklist |
| `docs/spec/legacy-behavior.md`, `docs/spec/legacy-defects.md` | Historical records extracted from v1; the code they cite has been removed, so treat their paths as archival |
| `docs/adr/` | Architecture decision records |
| `docs/research/` | Research archives; the conclusions are adopted in whole or in part by the ADRs and the spec |

## Build and test

```
dotnet build RandPlay.sln -c Release
dotnet test --solution RandPlay.sln
dotnet run --project src/RandPlay.App
```

- `Directory.Build.props` sets `net10.0`, nullable, implicit usings, and
  `TreatWarningsAsErrors`; the build must stay free of compiler and analyzer warnings.
- `AVLN3001` is turned off in `.editorconfig`: the two windows only expose constructors
  that take services and are created in code, so the runtime XAML loader / previewer is
  never used. Do not "fix" it by adding a parameterless constructor.
- `global.json` only opts `dotnet test` into the runner that xUnit v3 requires on the .NET 10
  SDK; it has no `sdk` section and pins nothing — do not remove it.
- `RandPlay.App.Tests` also checks the sources themselves: every locale key referenced from code
  or XAML exists, and both locale files match the spec's string table word for word. Those tests
  need the repository checkout.
- The window backend is decided once at startup: Linux prefers the native Wayland
  backend with X11 fallback (`UsePlatformDetect().UseWaylandWithFallback()`), other platforms
  are untouched (see `docs/adr/0008-native-wayland-backend.md`, updating `0005`). UI code must
  not fork on the backend; forking on the desktop session type (Wayland vs. X11 session), as
  spec FR-4.7 requires, is allowed.
- After code changes, run the build and the tests yourself (the first two commands above) and
  iterate until they pass, warnings included; do not hand unverified code to the user.

## Architecture

```
src/
├── RandPlay.App/       Avalonia UI: App/Program, views, view models, localization,
│                       startup (CLI parsing, paths, service composition), styles
├── RandPlay.Core/      Platform-neutral logic: settings and index JSON, atomic writes,
│                       scanning, random picker, recent files, crash log
└── RandPlay.Platform/  OS glue: launcher (Explorer / xdg-open + FileManager1),
                        console attach, native message box, platform info

tests/
├── RandPlay.App.Tests/  UI/view-model and source-level checks
├── RandPlay.Core.Tests/ Core logic
└── Shared/              Test helpers

packaging/
├── windows/             pack.ps1: framework-dependent single-file zip (needs PowerShell 5.1)
└── arch/                build.sh + PKGBUILD template: pacman package
```

- Data locations: ADR-0002. Settings are `settings.json` under the platform config directory,
  the index is `index.json` under the platform data directory, and portable mode puts both under
  `<exe>/data`. Do not reintroduce v1's `settings.dat` / `index.dat`.
- Localization: JSON catalogs are embedded as `RandPlay.Locale.<code>.json`. Every user-visible
  string comes from the spec's appendix B; code-referenced keys live in
  `Localization/LocKeys.cs`, XAML references them through `{loc:LocExtension Key=...}`.
- Visual language: fixed light Fluent 2 (UI-7). Colors live only in
  `src/RandPlay.App/Styles/Tokens.axaml`; typography and control styles live only in
  `Styles/AppStyles.axaml`; views must not hardcode colors. No manual DPI math (UI-8, UI-9).
- Packaging follows spec §11: both scripts read `<Version>` from `Directory.Build.props` and ship
  `LICENSE` + `THIRD-PARTY-NOTICES.md`. Windows is framework-dependent (ADR-0007); the Arch
  package depends on the system `dotnet-runtime`.

## Conventions

- Comments and XML doc comments are written in Chinese, matching the surrounding code.
  Nullable is enabled and namespaces are file-scoped.
- **Adding or changing a user-visible string**: update the spec's appendix B,
  `Locales/en.json`, `Locales/zh-CN.json`, and `LocKeys.cs` when code references the key. The
  string-table test fails on any mismatch.
- **Adding a file type or extension**: update `Core/ExtensionSet.cs` and the spec.
- **Adding a language**: add `Locales/<code>.json`, register the code in
  `LanguageId` / `LanguageIds`, and add the translations to the spec's string table.
- **UI logic** belongs in a view model; **platform-specific process launching** belongs in
  `RandPlay.Platform`.
- The spec is the contract for behaviour, sizes, colors, and every string; prefer changing the
  spec and the tests together with the code rather than letting them drift.

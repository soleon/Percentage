# Percentage Agent Instructions

Battery Percentage Icon (Percentage) is a public-facing Windows tray application built on WPF. It is distributed through the Microsoft Store as an MSIX package and through GitHub Releases as a portable, self-contained single-exe build, and has a large existing user base. Behavior, identifiers, settings, packaging surface, and minimum supported OS are stable contracts that must not change without an explicit migration plan. These instructions apply to all AI agents performing code reviews, code changes, tests, documentation updates, dependency updates, or repository maintenance in this repository.

The application also references the sibling Codify projects (`..\..\Codify\System.Windows\System.Windows.csproj` and, transitively, `..\..\Codify\System\System.csproj`) as project references. Codify must be checked out as a sibling directory of this repository. Codify's own `AGENTS.md` governs changes made inside those projects; this file governs the Percentage application code only.

## Core Priorities

1. Preserve correctness and expected runtime behavior. Tray crashes and silently broken notifications are invisible to users and erode trust; never trade reliability for cleverness.
2. Maximize performance and minimize memory consumption. The app runs continuously from sign-in, so steady-state memory, GDI/HICON usage, startup cost, and tray refresh throughput are first-class design constraints.
3. Always use the latest stable C# language version, .NET runtime, WPF platform, SDK, tooling, and library features. When the latest stable release of a technology is on a non-LTS track and an LTS track exists, target the latest LTS release of that track instead.
4. Adopt newly stabilized language features, BCL APIs, and framework capabilities as soon as they ship; do not retain older patterns once a cleaner modern equivalent is available.
5. Do not use preview, experimental, deprecated, unsupported, or unstable APIs unless explicitly requested and documented. The Microsoft Store certification process and the public user base raise the bar for stability.
6. Apply best practices for the relevant .NET, WPF, MSIX packaging, and application context whenever possible.
7. Keep code testable by preferring small units, explicit dependencies, deterministic behavior, and clear contracts. When extracting logic into a service-style class, prefer designs that admit unit testing even if no tests exist yet.
8. Prefer manual smoke testing on Windows 11 for user-visible changes (tray icon rendering, notifications, settings persistence, auto-start, single-instance behavior). Add unit tests where they meaningfully reduce risk.

## Backward Compatibility Contract

Unlike a personal library, Percentage has a real public contract. The following surfaces must not change without an explicit, opted-in migration plan:

- **User settings**: any property in `App/Properties/Settings.settings` and the related `Default*` constants on the `App` class. Renaming, removing, or changing the type or format of an existing setting requires extending `MigrateUserSettings` and `TryMigratePreviousUserConfig` in `App/App.xaml.cs` so that users upgrading from older versions retain their preferences. The `RequiresUpgrade` flow and the existing hex-string color migrations are precedents.
- **Battery levels**: the `BatteryLevels` setting holds the global look, the look while charging, and all levels as JSON, written by `App/Services/BatteryLevelSettings.cs`. The property names of `BatteryLook` and `BatteryLevel` and the IDs of the four predefined levels are stored, so do not rename them, and give a new property a default value. While the setting is empty, the levels are created from the fixed settings of version 2.3.0 and older (`Battery*`, `IsAutoBattery*`, `TrayIconFont*`). Keep those settings: users still upgrade from them.
- **Microsoft Store package identity**: `Identity/@Name`, `Identity/@Publisher`, and the resulting Package Family Name in `Pack/Package.appxmanifest`. Changing any of these breaks Store updates for every installed user.
- **Stable identifiers**: the `App.Id` GUID (`f05f920a-c997-4817-84bd-c54d87e40625`) is shared by the single-instance Mutex name in `App/App.xaml.cs` and by `StartupTask/@TaskId` in the appxmanifest. The toast `ToastActivatorCLSID` (`549f9494-b2ef-4e7a-89a4-f36ad71025a0`) and its matching `com:Class/@Id` must also remain stable. Never regenerate these identifiers.
- **Minimum supported OS**: `<SupportedOSPlatformVersion>` in `App/App.csproj` and the `TargetDeviceFamily/@MinVersion` values in `Pack/Package.appxmanifest`. Tightening these cuts off existing users; never raise without explicit instruction. The current floor is `10.0.22000.0` (Windows 11 21H2), which matches `Pack/Pack.wapproj`'s `<TargetPlatformMinVersion>`; all three values must move together.
- **Distribution flavors**: both the MSIX (Microsoft Store) flavor and the portable single-exe (GitHub Releases) flavor are supported. Auto-start uses the MSIX `StartupTask` in the Store flavor and an entry in the user's `Run` registry key in the portable flavor (`App/Services/PortableAutoStart.cs`; every version finds it by the name `Battery Percentage Icon`, so do not rename it). Some users of the portable flavor have a manual shortcut in their Startup folder from older versions. Changes that affect startup behavior must consider both paths.
- **Crash-handling UX**: the three unhandled-exception handlers in `App/App.xaml.cs` (`DispatcherUnhandledException`, `AppDomain.CurrentDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException`), the error report offered by `HandleExceptionAsync`, and the feedback form on the About page are part of the support workflow. Users send errors and feedback from inside the app; do not send them to the public GitHub issues for either. An error before the tray icon works ends the app after the message, because an invisible app would make every new start end at once. Do not remove the handlers or the form without coordinating with project maintenance.
- **Error reports**: `App/Services/ErrorReporter.cs` sends reports to the Cloudflare Worker in `ReportService/`. Never send a report without the user's consent (one report, all unsent reports, or the `SendErrorReports` setting, which must stay off by default). Unsent reports wait in `App/Services/ErrorReportStore.cs`, one JSON file each, until they are sent or the user deletes them. Newer versions read the files of older ones, and delete files that lack a value, so give a new field a default value. The user can review everything that is sent, so `ErrorReport.ToString` must show every value. When the contents of a report change, update `docs/privacy-policy.htm` first. Released versions keep using the address in `ServiceUri` and the current JSON fields, so the service must keep accepting both. Feedback from the About page goes to the same service as `feedback` (the text) and `details` (`AppDetails`, or null when the user turns them off); the page must show every detail that it sends, and the same rules for the privacy policy and the JSON fields apply.
- **Updates of the portable version**: `App/Services/PortableUpdater.cs` in every released version finds the next release and starts its exe, so the repository stays at `soleon/Percentage` (after a rename, someone else could take the old name and send their exe to all users), and a release on GitHub must keep this form: it is marked as the latest one, its tag is `v` and the three numbers of `<Version>`, and its files are named `Percentage.App.x64.exe` and `Percentage.App.arm64.exe`. New versions must understand the arguments `--probe` (within 30 seconds, end with exit code 0 only if the app can start; without the mutex, settings, or windows), `--updated` (wait for the older version to close), and `--silent` (show no window and no notification again). The exe keeps its name and folder, because the settings folder depends on them. The app holds its exe open while it runs (`Hold`), so that the user cannot move it and break the running app; let go of it before renaming it. The next version cleans up the files of this one, so `.update.exe`, `.update.exe.download`, and `.replaced.exe` keep these endings. Never replace the exe before the new one has passed `--probe`, and never start a downloaded file whose checksum differs from the one on GitHub. Never repair a release by deleting it or replacing its files, because PCs may already have it: publish a higher version at once. The Store version must not use GitHub or show the setting.
- **Updates of the Store version**: the Store does not close an app that runs, so its automatic updates always fail for this one (error `0x80073D02`). `App/Services/StoreUpdater.cs` therefore installs them through the Store while no window is open, and only if the user has app updates turned on in the Store. It also registers the app for a restart after an update, with `--silent`. Windows uses the registration of the version that is replaced, so a change there works one release later.

Breaking changes outside this contract (internal types, private helpers, refactors of XAML-only views, code organization) are fine and do not require deprecation cycles.

## Dependency and Platform Policy

- Always use the latest stable version of every NuGet package, .NET runtime, WPF platform, SDK, and tool.
- When a technology has an LTS release track and the latest stable release is not on that track, target the latest LTS release instead. The current targets are `net10.0-windows10.0.26100.0` (latest LTS .NET) for both `App/App.csproj` and `Tests/App.Tests/App.Tests.csproj`.
- Single-target the chosen runtime. Do not multi-target older versions, add compatibility target frameworks, or add package-validation baselines.
- When a newer stable (or newer LTS, where applicable) release of any dependency or platform is available, updating to it is the default expectation, not an opt-in. Confirm builds for all three configured platforms (`AnyCPU`, `x64`, `ARM64`) and that the MSIX package still produces.
- Avoid adding dependencies unless they clearly improve correctness, performance, maintainability, testability, or platform support.
- Do not introduce large dependencies for small utilities. App download size is user-visible.
- When a dependency cannot be updated to the latest stable (or latest LTS) version, document the technical reason blocking the update.
- The Codify project references are load-bearing. Codify must be checked out as a sibling directory; Codify's `AGENTS.md` governs changes inside those projects.

## Performance and Memory Policy

- Treat allocation rate, steady-state memory use, startup cost, UI responsiveness, and tray refresh throughput as first-class design constraints. The app refreshes the tray icon on OS power notifications (no polling timer) and runs for the entire user session.
- Be specifically vigilant about GDI and HICON resource leaks. WPF-UI's tray icon rendering has had recurring HICON leak issues; any code that produces `Icon`, `HICON`, or backing bitmaps must dispose them deterministically.
- Prefer allocation-conscious APIs, efficient data structures, and predictable algorithms.
- Avoid unnecessary LINQ, reflection, boxing, string allocations, repeated enumeration, closure captures, and async overhead on the tray refresh path and in startup code.
- Use spans, memory pooling, caching, compiled expressions, source generators, or specialized collections only when they are appropriate, measurable, and maintainable.
- For performance-sensitive changes, validate with diagnostic measurement (allocation profiler, ETW, or scoped repro) or explain why measurement is not practical.
- Do not trade away correctness or maintainability for speculative micro-optimizations.

## WPF and Application Policy

- Keep UI-thread work minimal and avoid blocking the dispatcher. Battery queries, registry reads, and file I/O must not run synchronously on the dispatcher.
- Preserve WPF binding behavior, dependency property semantics, resource lookup behavior, and design-time usability of XAML pages.
- Prefer nullable-safe, analyzer-friendly, idiomatic modern C#. The project uses `<Nullable>enable</Nullable>` with `<WarningsAsErrors>nullable</WarningsAsErrors>`; do not silence nullable warnings without a clear comment explaining why.
- Internal types, helpers, and view code may change freely; reshape, rename, or remove them whenever doing so produces a cleaner surface. Anything covered by the Backward Compatibility Contract above is excluded.
- Document non-trivial public types and members with XML comments where it aids understanding. Full XML coverage is not required for application-internal code, but it is required in the referenced Codify projects (per Codify's `AGENTS.md`).
- Limit global mutable state. Existing static state on the `App` class is acceptable for application-level coordination (single-instance mutex); justify any new global state.
- Tray applications must never crash silently. All long-running and event-driven entry points must funnel uncaught exceptions back into the existing handlers or surface them through `SetAppError`.

## Microsoft Store Packaging Policy

- The MSIX package is produced by `Pack/Pack.wapproj` and described by `Pack/Package.appxmanifest`. Changes to either require careful review.
- Do not add new capabilities to the manifest unless required. The current capability set is intentionally minimal (`runFullTrust`); broader capabilities raise Microsoft Store certification risk and the user-trust cost.
- Keep `<Version>` in `App/App.csproj` (it also sets the assembly and file version the portable build reports) and `Identity/@Version` in `Pack/Package.appxmanifest` in sync on every release-bearing commit.
- The `Pack/Package.StoreAssociation.xml` file is generated by Visual Studio when associating the project with a Store listing. Do not hand-edit it.
- Asset images under `Pack/Images/` follow the MSIX scale and target-size naming convention (`scale-100/125/150/200/400`, `targetsize-16/24/32/48/256`, `altform-unplated`, `altform-lightunplated`). Replacements must keep all variants present and valid.
- `App/App.csproj` shrinks the self-contained (Store) build by trimming only `Microsoft.Windows.SDK.NET.dll` and dropping the .NET debugger files. WPF does not support trimming, so do not extend it to other assemblies, and do not set `PublishTrimmed` as a project property or re-enable `UseWindowsForms` (about 30 MB). After packaging, check that `Microsoft.Windows.SDK.NET.dll` in the MSIX is under 1 MB (26 MB means trimming was skipped).
- The portable, self-contained single-exe build path that ships through GitHub Releases is built from `App/App.csproj` directly and does not go through the Pack project. Changes that affect startup, file layout, or external resources must be validated under both flavors.

## Testing Policy

- The `Tests/App.Tests/App.Tests.csproj` xUnit.v3 project covers the battery decision logic and the battery level settings in `App/Services/`. It runs against the same `net10.0-windows10.0.26100.0` target as the app and uses `InternalsVisibleTo` to reach the evaluator's `internal` types. Keep tests there as a regression net for the battery decision pipeline.
- `ReportService/worker.test.mjs` covers the error report service. Run `node --test` in `ReportService/`; it needs no packages.
- When extracting logic into testable units (services, helpers, value converters), prefer designs that admit deterministic unit tests and add tests where they reduce real risk. New tests belong alongside `BatteryEvaluatorTests.cs` unless a different scope (e.g. converters) warrants its own test file.
- For all changes that affect user-visible behavior, perform manual smoke testing on Windows 11 covering the relevant subset of: tray icon rendering across light and dark themes and DPI scales; notification flow for "drops to" and "charges to" battery levels; settings persistence and migration from earlier versions of the app; auto-start in both flavors; single-instance behavior; and graceful exit.
- Do not reduce or remove existing tests without documenting the reason.

## Code Review Policy

When reviewing changes, prioritize findings in this order:

1. correctness bugs, crashes, and silent failures in tray rendering, notification dispatch, settings persistence, or startup
2. user-visible behavior regressions, especially settings loss, missing notifications, or tray icon failure
3. performance or memory regressions, with extra weight on GDI and HICON leak risk
4. WPF threading, binding, resource, lifecycle, or dispatcher risks
5. Microsoft Store packaging risks: package identity, manifest schema, capabilities, signing, minimum OS version, asset variants
6. backward-compatibility breaks for existing users (settings format, stable identifiers, distribution-flavor differences)
7. failure to use the latest stable (or latest LTS, where an LTS track exists) version of a relevant runtime, SDK, language feature, or dependency
8. dependency, target framework, SDK, or tooling risks
9. maintainability and best-practice issues

Do not flag the absence of API-level deprecation paths or migration shims for purely internal types as a finding; backward compatibility applies to the user-visible surface defined above, not to internal application code.

Do not prefix review findings with bracketed severity labels such as `[P0]`, `[P1]`, `[P2]`, or `[P3]`.

## Tooling Notes

- Do not run `dotnet build`, `dotnet test`, `dotnet pack`, or `dotnet format` concurrently against the same solution or projects; shared `obj/` outputs can lock and cause transient MSBuild/CSC failures. This applies across the App, Pack, and App.Tests projects in this repository, and across both Percentage and Codify when their builds may overlap.
- Building `Pack/Pack.wapproj` requires Visual Studio's MSIX/Desktop Bridge tooling. A bare `dotnet build` against the wapproj is not always sufficient; prefer a Visual Studio build or `msbuild` with the full Visual Studio targets when validating packaging changes.
- When intentionally deleting a tracked file that already has staged edits, `git rm` may refuse the deletion; after confirming the deletion is intended, use `git rm -f -- <path>`.

## Required Final Checklist

Before claiming work is complete, agents must verify or explicitly state why they could not verify:

- `App/App.csproj` builds for `AnyCPU`, and additionally for `x64` and `ARM64` when the change touches platform-conditional code or native interop
- `Pack/Pack.wapproj` still produces an MSIX package when the change touches the manifest, packaging, identifiers, capabilities, asset variants, or platform configuration
- analyzers and nullable warnings (treated as errors) pass
- the latest stable (or latest LTS, where an LTS track exists) versions of dependencies, runtimes, SDKs, and language features are in use
- performance and memory impact were considered, including any GDI or HICON allocation introduced by the change
- the Backward Compatibility Contract has not been broken (settings format, package identity, stable identifiers, minimum OS version, crash-handling UX)
- manual smoke testing was performed for any user-visible behavior change, or the limitation was stated explicitly
- when Codify projects were edited as part of the change, Codify's own `AGENTS.md` was honored

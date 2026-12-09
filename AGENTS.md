# AGENTS.md - RVZStudio

Guidance for coding agents and contributors working in this repository. It covers the project
layout, build/test/package workflow, logging and bug-reporting contract, release process and the
rules that keep RVZStudio shippable.

## Project overview

RVZStudio is a cross-platform Avalonia desktop application for GameCube and Wii disc images:

- **Convert** ISO, GCM, WBFS, GCZ, WIA, CISO/WBI, TGC, NFS and NKIT.ISO images to RVZ, including
  archives containing them.
- **Verify** RVZ/WIA integrity with the native RVZSharp volume verifier and DolphinTool fallback.
- **Extract** RVZ/WIA back to ISO, WIA, GCZ, WBFS, CISO and TGC.
- **Explore** disc file systems, copy files/folders out and compute SHA-256 hashes.
- **Package** Windows x64/ARM64, Linux x64/ARM64 and macOS Apple Silicon artifacts.

The application targets **.NET 11** and uses **Avalonia 12.2.1**. RVZSharp is the primary engine;
DolphinTool and 7-Zip (`7za`) are optional fallbacks.

## Repository layout

| Path | Contents |
|---|---|
| `RVZStudio/` | The Avalonia application: UI, models, services and bundled helper binaries. |
| `RVZStudio.Tests/` | xUnit tests for models, services and UI helpers. |
| `packaging/` | Native package scripts: Linux `.deb`/`.rpm`/`.AppImage`/`.tar.gz`, macOS DMG, Windows Setup. |
| `docs/` | Documentation source for GitHub Pages and the repository wiki. |
| `.github/workflows/` | CI, release and documentation workflows. |
| `publish.ps1` | Portable Windows ZIP and shared `publish/<rid>/` staging output. |

Do not edit generated folders (`bin/`, `obj/`, `publish/`, `packaging/*/.stage/`).

## Prerequisites

- .NET SDK **11.0** (see `global.json`; it rolls forward to the latest major).
- Windows, Linux or macOS.
- Optional packaging tools:
  - Windows: Inno Setup 6 (`ISCC.exe`) for `*_Setup.exe`.
  - Linux: `dpkg-deb`, `rpmbuild` and `curl`; on Ubuntu/Debian install `rpm`.
  - macOS: Xcode command line tools (`sips`, `iconutil`, `hdiutil`, `codesign`).

## Build and test

```powershell
dotnet restore RVZStudio.sln
dotnet build RVZStudio.sln -c Release
dotnet test RVZStudio.sln -c Release
```

Rules:

- Keep the build at **zero warnings**. Roslynator, Meziantou analyzers and nullable reference types
  are enabled.
- Run `jb inspectcode RVZStudio.sln --output=inspectcode.sarif --format=Sarif --severity=WARNING`
  before shipping a change and keep warning-level findings at zero.
- Add or update tests in `RVZStudio.Tests` for service, model and UI-helper behavior changes.
- Tests must pass on Windows, Linux and macOS.

## Packaging

The release pipeline builds all artifacts into `RVZStudio/bin/Release/`:

| Platform | Artifacts |
|---|---|
| Windows x64/ARM64 | `release_<version>_win-<arch>.zip`, `RVZStudio_<version>_win-<arch>_Setup.exe` |
| Linux x64/ARM64 | `RVZStudio_<version>_linux-<arch>.deb`, `.rpm`, `.AppImage`, `.tar.gz` |
| macOS Apple Silicon | `RVZStudio_<version>_osx-arm64.dmg` |

Commands:

```powershell
# Windows
./publish.ps1 -Rids win-x64,win-arm64
./packaging/windows/package.ps1 -Rid win-x64
./packaging/windows/package.ps1 -Rid win-arm64

# Linux
bash packaging/linux/build.sh linux-x64
bash packaging/linux/build.sh linux-arm64

# macOS Apple Silicon
bash packaging/macos/build.sh osx-arm64
```

Keep `publish.ps1` and the native packaging scripts in sync with the release workflow. Release
builds are framework-dependent: the .NET 11 runtime is required on the target machine.

## Logging and bug-reporting contract

The application uses Serilog with three sinks: the UI log viewer, rolling files and the Bug Report
API.

- **Information** is for expected conditions: corrupt inputs, unsupported formats, missing optional
  tools, output filesystem limits, out-of-memory fallbacks and cancellation.
- **Warning and above** is forwarded to the Bug Report API. Do not log expected user errors or
  recoverable environment limits at these levels.
- Unexpected RVZSharp failures may be logged at **Error** so they are reported.
- Never log at Warning or above from the bug-report service itself; that would create a feedback
  loop.
- Avalonia diagnostics are routed through a non-throwing Serilog delegate. Do not restore
  `.LogToTrace()`; a logging failure on the render/watchdog thread must not terminate the process.

## Async and UI conventions

- Services are asynchronous and accept a `CancellationToken`.
- Never block the UI thread; use `Task.Run` for CPU/IO-bound batch work.
- Marshal service callbacks to the UI with `Dispatcher.UIThread.Post` or `InvokeAsync`.
- Child processes must be killed on cancellation and their output must be drained.
- Use `ProcessHelper` for helper discovery, executable permissions and Windows error-dialog
  suppression.

## Code style

- C# with nullable reference types and implicit usings enabled.
- Prefer file-scoped namespaces and primary constructors where they keep the code clear.
- Add XML documentation for public types and members; keep internal implementation details
  `internal`.
- Avoid broad catches that hide defects. Expected environment failures must be classified
  explicitly (see `RvzSharpService.IsOutputFileSystemLimitException`).
- Do not commit generated files, release bundles, logs or secrets.

## Release workflow

1. Update `AssemblyVersion`/`FileVersion` in `RVZStudio/RVZStudio.csproj` and
   `RVZStudio.Tests/RVZStudio.Tests.csproj`.
2. Add a `## Version <version>` section at the top of `docs/WhatsNew.md` and update `ReadMe.md`,
   `docs/README.md`, `docs/getting-started.md` and `docs/building.md` as needed.
3. Commit and push to `master`; wait for CI to pass.
4. Tag and push:

   ```bash
   git tag v<version>
   git push origin v<version>
   ```

5. The Release workflow builds Windows ZIP + Setup, Linux `.deb`/`.rpm`/`.AppImage`/`.tar.gz` and
   the macOS DMG, creates the GitHub Release using the matching What's New section, then publishes
   Pages and the wiki.

Do not create a release tag before the version bump and What's New section are committed.

## Security

- Follow `SECURITY.md` for vulnerability reporting and disclosure.
- Never commit real secrets, tokens or credentials.
- The bug-report and stats API keys are client-side publishable values; do not reuse them for
  privileged access.
- Treat every byte read from a disc image or archive as hostile: bound allocations, validate
  offsets/sizes and keep archive extraction and FST path traversal defenses intact.
- Keep Dependabot, CodeQL and secret scanning enabled on the repository.

## Documentation pipeline

- `docs/**/*.md` is the source for GitHub Pages (Jekyll) and the GitHub wiki.
- `docs/README.md` becomes `Home.md`; `docs/_Sidebar.md` is the wiki sidebar.
- Update `docs/_Sidebar.md` and `docs/_data/nav.yml` when adding pages.
- Release notes are generated from the matching `## Version <tag>` section in `docs/WhatsNew.md`.

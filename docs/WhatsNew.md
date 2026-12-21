# What's New

## Version 2.8.0

RVZStudio 2.8.0 adds verified automatic updates and fixes a log-viewer out-of-memory crash
reported by users.

### Highlights

- **Verified automatic updates** - when a newer release is available, RVZStudio shows the release
  notes and offers to download, install and restart automatically. Downloads show progress and
  support **Cancel**. Every package is verified against the release's `SHA256SUMS.txt` (size and
  SHA-256) before a detached updater replaces the application files and relaunches it.
- **Platform-aware packages** - Windows portable ZIP or Inno Setup installer, Linux AppImage or
  portable `.tar.gz`, and the macOS `RVZStudio.app` DMG are updated in place. System packages
  (`.deb`/`.rpm`) and read-only locations fall back to the release download page with an
  explanation.
- **Update integrity** - the Release workflow now publishes `SHA256SUMS.txt` next to every
  artifact, and the updater refuses packages missing a trusted checksum entry.

### Fixes

- Fixed an `OutOfMemoryException` crash in the Avalonia/Skia text layout caused by the on-screen
  log viewer growing without limit. The viewer is now a read-only `TextBox` fed by a bounded,
  throttled `LogViewBuffer` (2,000 lines, 1,000 characters per line, 200,000 displayed
  characters, capped pending backlog), so heavy logging cannot exhaust native glyph memory.
- Unobserved task `OutOfMemoryException`s are now classified as expected resource limits instead
  of generating bug reports, and fatal crashes are reported once instead of twice.
- The extraction tab file list now also lists supported archive inputs (`.zip`, `.7z`, `.rar`)
  when a folder is selected, matching the extraction service and drag-and-drop behavior.
- Fixed batch elapsed time resetting to zero/stalling because the operation stats were reset a
  second time after the timer started.
- Hardened the UI log sink against throwing or re-entrant subscribers, and reduced bug-report
  noise for expected environment failures such as an unavailable browser handler.
- Updated dependencies: Avalonia 12.2.2, RVZSharp 1.4.0, Roslynator 5.1.0 and Meziantou 3.0.359.

### Notes

- Release builds remain framework-dependent: install the [.NET 11 runtime](https://dotnet.microsoft.com/download/dotnet/11.0).
- Automatic updates are available for published single-file builds from releases that include
  `SHA256SUMS.txt`; older releases and unsupported installation layouts open the release page.

## Version 2.7.0

RVZStudio 2.7.0 expands the release packaging so every supported platform has a native
installation format.

### Downloads

- **Windows x64 and ARM64** - portable ZIP and an Inno Setup installer (`*_Setup.exe`).
- **Linux x64 and ARM64** - `.deb`, `.rpm`, `.AppImage` and `.tar.gz` packages.
- **macOS Apple Silicon** - a `.dmg` containing `RVZStudio.app`.

### Packaging

- Linux packages install the application under `/opt/rvzstudio`, add a `rvzstudio`
  command and a desktop entry, and include the native `7za` archive fallback.
- The AppImage and DMG bundle the application, helper tools, license, readme and release
  notes in a single portable artifact.
- The Windows installer creates Start Menu and optional desktop shortcuts and can be
  installed per user without administrator rights.
- Release artifacts are built natively on Windows, Linux x64/ARM64 and Apple Silicon
  runners, and the GitHub release description is generated from this What's New section.

### Notes

- Release builds remain framework-dependent: install the [.NET 11 runtime](https://dotnet.microsoft.com/download/dotnet/11.0).
- macOS releases are now published for Apple Silicon (ARM64) only. Intel Mac users can
  still build from source with the `osx-x64` runtime identifier.
- The Linux `.deb`/`.rpm` packages recommend the `dotnet-runtime-11.0` package; install
  the Microsoft .NET 11 runtime from your distribution's package source or the official
  installer.

## Version 2.6.0

RVZStudio 2.6.0 is a platform and stability release. The application now targets **.NET 11**,
uses **Avalonia 12.2.1**, and ships with the **RVZSharp 1.3.0** engine.

### Highlights

- **.NET 11** - the application and test suite target `net11.0` and C# 15. Framework-dependent
  release bundles now require the [.NET 11 runtime](https://dotnet.microsoft.com/download/dotnet/11.0).
- **Updated engine and libraries** - RVZSharp 1.3.0, Avalonia 12.2.1, Serilog 4.4.2,
  Serilog.Sinks.File 8.0.0, SharpCompress 0.50.12, current analyzers and the latest test SDK.
- **CI/CD updated** - the GitHub Actions build, test, publish and release workflows now install
  the .NET 11 SDK, and `global.json` pins a valid `11.0.100` SDK feature band.

### Fixes

- Fixed a rare crash on Windows 11 where Avalonia's WinUI compositor watchdog logged a
  `FileNotFoundException` from `LogToTrace` on its render thread and terminated the process.
  Avalonia diagnostics now go through a non-throwing Serilog delegate.
- Fixed spurious bug reports when the destination filesystem cannot store a large output file
  (for example a dual-layer WBFS image on FAT32). The application now deletes the partial file,
  explains the filesystem limit and falls back to DolphinTool instead of reporting a library
  defect.
- Fixed the documentation workflow so changes under `docs/` deploy to GitHub Pages and the wiki
  automatically, and so the Contributing page renders instead of downloading as raw Markdown.
- Added regression tests for the filesystem-size-limit classification.

## Version 2.5.1

RVZStudio 2.5.1 is a maintenance release that fixes out-of-memory failures when encoding with
the highest Zstd compression levels and updates the built-in **RVZSharp** engine to **1.1.1**.

### Fixes

- Fixed encoding with the maximum **Zstd** level (22) and many parallel workers failing with an
  `OutOfMemoryException`. The engine no longer reserves the level's full compression window per
  worker (up to ~128 MiB each at level 22); the window is now sized to the chunk being encoded.
- Out-of-memory conditions during encoding, decoding or verification are now logged as expected
  resource limits instead of spurious bug reports; the DolphinTool fallback still completes the
  operation when memory is exhausted.

### Packaging and documentation

- Release bundles keep the framework-dependent single-file layout and the
  `release_<version>_<rid>.zip` naming for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`,
  `osx-x64` and `osx-arm64`; they are now written to the `RVZStudio/bin/Release` release path so
  older bundles stay available next to the new one.
- The documentation site and the repository wiki are published from the same `docs/` folder and
  now share a side menu for easier navigation.

## Version 2.5.0

RVZStudio 2.5.0 is the first cross-platform release: the WPF/Windows-only application has been
rebuilt on **Avalonia UI** and now runs on **Windows, Linux and macOS** on both **x64 and ARM64**.

### Highlights

- **Cross-platform UI** — the same application now ships for Windows, Linux and macOS, and
  automatically locates the platform-specific helper executables.
- **Native RVZSharp engine** — the built-in [RVZSharp](https://github.com/purelogiccode/RVZSharp)
  library is now the primary engine for encoding, decoding and verification (100% managed codecs),
  with DolphinTool as an automatic fallback. Input files are pre-validated against their real
  container magic bytes so invalid data is never wrapped into a broken RVZ.
- **Disc Explorer tab** — browse the file system of ISO, RVZ, WIA, GCZ, CISO, WBFS, TGC and NFS
  images without extracting them; copy files/folders out and compute per-file SHA-256 hashes. The
  log viewer is hidden while this tab is active so the tree gets the full width.
- **Archive extraction with 7za fallback** — ZIP, 7Z and RAR archives are extracted with
  SharpCompress first; when SharpCompress cannot read an archive, the bundled **7-Zip `7za`**
  console tool is used as a fallback. 7-Zip 26.04 binaries are bundled for **all six platforms**
  (Windows/Linux/macOS × x64/ARM64).
- **Structured logging** — all logging goes through **Serilog** with an on-screen log viewer,
  rolling daily log files and automatic bug reports for warnings and errors.
- **Update checks, usage statistics and bug reporting** — the application checks GitHub releases on
  startup, sends anonymous launch statistics and reports unexpected errors to the developer.
- **Screenshot capture** — press **F8** to save a PNG of the application window.
- **Donate button** — support development directly from the header.
- **Compact single-file bundles** — release packages are framework-dependent single-file binaries
  (the .NET 10 runtime was required at the time) with the helper tools, license, readme and these
  notes included.

### Improvements

- Smooth overall progress bar, per-file progress, statistics cards and write-speed display.
- Drag and drop files onto the Conversion, Verification or Extraction tab.
- Wii discs with multiple partitions expose a partition selector in the Disc Explorer.
- Native extraction of ISO, WIA, GCZ, WBFS, CISO and TGC without DolphinTool.
- Scrub option zeroes non-game Wii partitions before encoding for smaller RVZ files.
- Verification logs CRC-32, MD5 and SHA-1 of the decoded image for every verified file.

### Fixes

- Fixed a startup error in the tab-selection handler that logged a spurious bug report on every
  launch.
- Fixed message boxes failing when shown from a background thread after a batch operation.
- Fixed cancellation during verification sometimes being reported as a completed batch.
- Fixed temporary extraction folders and orphaned 7za processes being left behind when an archive
  could not be extracted or an operation was cancelled.
- Fixed `.nkit.gcz` files producing a `.nkit.rvz` output name instead of `.rvz`.
- Fixed drag-and-drop of files from several folders refusing to start the operation.
- Fixed "Copy Out" of a folder from a disc image not sanitizing the folder name.
- Fixed fatal error dialogs closing before they could be read.
- Removed stale `Avalonia.Diagnostics` 11.x package that conflicted with Avalonia 12.
- Native SkiaSharp/HarfBuzz debug symbols are no longer shipped in release packages.

### Previous versions

See the [Releases page](https://github.com/purelogiccode/RVZStudio/releases) for older versions.

# Security Policy

## Supported versions

Security fixes are provided for the latest released version.

| Version | Supported |
|---------|-----------|
| 2.7.x | Yes |
| 2.6.x and older | No |

Please upgrade to the latest release before reporting a problem. Release packages are published on
the [Releases page](https://github.com/purelogiccode/RVZStudio/releases).

## Reporting a vulnerability

**Do not open a public issue for a security vulnerability.**

Use GitHub's private vulnerability reporting:

1. Open the [Security Advisories page](https://github.com/purelogiccode/RVZStudio/security/advisories).
2. Click **Report a vulnerability**.
3. Include the details listed below.

If private reporting is unavailable, contact the maintainer through the repository's
[Security page](https://github.com/purelogiccode/RVZStudio/security) and request a private channel.

### What to include

- RVZStudio version (About window or the release tag).
- Operating system, architecture and installation package (ZIP, Setup, `.deb`, `.rpm`, AppImage,
  DMG or source build).
- A description of the issue and its security impact.
- Reproduction steps or a minimal proof of concept.
- Relevant log output. Logs are stored under the platform's `RVZStudio/logs` directory; remove
  personal information before sharing.
- Whether the issue also affects the RVZSharp library or a bundled third-party tool.

Do not attach copyrighted game images. A small synthetic or corrupted sample that reproduces the
problem is sufficient.

## Scope

In scope:

- The RVZStudio application and its services (`RVZStudio/`).
- The release and packaging scripts in `packaging/` and `publish.ps1`.
- The bug-report, statistics and update-check clients.
- The CI and release workflows in `.github/workflows/`.

Out of scope:

- Vulnerabilities in third-party dependencies that are already fixed upstream. Report them to the
  upstream project; Dependabot tracks them here.
- Vulnerabilities in the bundled **DolphinTool** or **7-Zip (`7za`)** binaries. Report them to
  Dolphin and 7-Zip respectively.
- Issues that require an attacker to already control the user's machine or game files with
  arbitrary code execution.
- Denial-of-service caused by intentionally malformed input without a security boundary crossing.
- Social engineering or physical access attacks.

The **RVZSharp** library is maintained in
[purelogiccode/RVZSharp](https://github.com/purelogiccode/RVZSharp); report library-specific issues
there or mention them in the advisory so they can be forwarded.

## Response process

- We aim to acknowledge a report within **5 business days**.
- The report is triaged, reproduced and assigned a severity.
- A fix is prepared privately, reviewed and released as soon as practical.
- A GitHub Security Advisory is published after the fix is available, with credit unless the
  reporter requests anonymity.
- Please allow reasonable time for a fix before public disclosure.

## Security measures

The repository uses:

- **Dependabot alerts** and automated security updates for NuGet dependencies.
- **Weekly Dependabot version updates** for NuGet packages and GitHub Actions.
- **CodeQL** code scanning for C# and GitHub Actions.
- **Secret scanning** with push protection.
- **Private vulnerability reporting** through GitHub Security Advisories.

## Safe harbor

We will not pursue legal action for good-faith security research that:

- follows this policy,
- avoids privacy violations, data destruction and service disruption,
- tests only repositories and services you are authorized to test, and
- reports the issue privately before public disclosure.

## Related documents

- [Contributing](docs/contributing.md)
- [Architecture](docs/architecture.md)
- [Building](docs/building.md)

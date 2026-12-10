# JLCSub SXR

This package keeps the original JLCSub application and starts it through a small
Windows updater. The updater checks public GitHub Releases for the newest
`sxr-vX.Y.Z` release, downloads the matching versioned application, verifies
GitHub's SHA-256 asset digest, and then starts it. If GitHub is unavailable, it
starts the newest copy already installed.

The original application is a compiled .NET Framework executable. Its source
was not included, so the updater runs as the `JLCSub-SXR.exe` launcher beside
the versioned application payload.

## Install

Download and extract `JLCSub-SXR-vX.Y.Z.zip`, then start `JLCSub-SXR.exe`.
Keep the launcher and payload together in the same folder.

## Build a release

Replace `payload/JLCSub.exe` with the new application binary, then run:

```powershell
.\build.ps1 -Version 1.0.1
```

Commit the payload change and push a tag named `sxr-v1.0.1`. GitHub Actions
builds the launcher and publishes the versioned payload and ZIP package.

The installed updater can check the release feed without starting the
application by running:

```powershell
.\JLCSub-SXR.exe --check-updates-only
```

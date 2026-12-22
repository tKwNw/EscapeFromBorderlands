# Building Escape From Borderlands 0.61.5 — SPT 4.1.6 and 4.1.7

This branch contains the complete source code and Legendary item definitions for **SPT 4.1.6 and 4.1.7**. Build once against 4.1.6 and test the same DLLs on both versions. The GitHub Releases page provides compiled, ready-to-install downloads.

## Prerequisites

- Windows PowerShell and the **.NET 10 SDK**.
- Your own installed **SPT 4.1.6** game, including its client, BepInEx, and server reference assemblies.
- Do not copy proprietary EFT/SPT DLLs or optional third-party mod DLLs into this repository.

## Build

From the repository root, run this command using your SPT installation root:

```powershell
.\build.ps1 -GameRoot 'C:\YOUR-SPT-4.1.6-INSTALLATION'
```

The build script produces `output/Client/EscapeFromBorderlands.Client.dll` and `output/Server/EscapeFromBorderlands.Server.dll`. The client targets **.NET Standard 2.1** and the server targets **.NET 10**.

For an installation package, use the SPT-specific paths described in [README.md](README.md), together with `config/config.json`, `LICENSE.txt`, and `THIRD_PARTY_NOTICES.md`.

**Important:** Always build against the correct SPT version. Never reuse binary outputs after switching branches; stale DLLs from another SPT version are not compatible.

The release source contains the gameplay code and inert compatibility interfaces. Private recorders, capture tools and test evidence are excluded. Package only the client and server DLLs, config/config.json for fresh installations, LICENSE.txt and THIRD_PARTY_NOTICES.md. Upgrade packages omit the default config so existing settings can be retained.

## Source formatting

Keep methods, control-flow blocks and switch cases expanded and readable. The repository's `.editorconfig` defines the C# formatting settings. From the repository root:

```powershell
dotnet format whitespace src --folder
dotnet format whitespace src --folder --verify-no-changes
```

Review the diff before building. Formatting must preserve identifiers, comments, string literals and behavior. The build uses standard .NET compilation with no minification, obfuscation, packing or identifier-renaming step. Names such as `GClass...` used by compatibility hooks refer to types in the installed game assemblies.

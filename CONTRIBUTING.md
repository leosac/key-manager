# Contributing to Leosac Key Manager

Leosac Key Manager is an open source project under a Free Software license.
The project is currently leaded by Leosac SAS company but anyone can contribute in several way.

## Bug report

Be sure the bug is not already fixed in develop branch or already reported in current open issues.
Please follow the issue template as close as possible.

## Translation

*   The default and fallback language is *English*
*   Strings should only be translated where they differ from the source language.
*   Resources files (.resx) are the central dictionary reference. There is generally one dedicated resx file per UI project and language.

## Development

Any code contribution / pull request first requires to [sign the CLA](https://cla-assistant.io/leosac/key-manager). You will be invited for signing process by CLA Assitant bot when submiting a PR for the first time.

### Test coverage

Run the existing test projects on Windows with the generated-code exclusions:

```powershell
dotnet test .\KeyManager.Library.Tests\KeyManager.Library.Tests.csproj --collect:"XPlat Code Coverage" --settings .\coverage.runsettings
dotnet test .\KeyManager.Library.KeyStore.NXP_SAM.Tests\KeyManager.Library.KeyStore.NXP_SAM.Tests.csproj --collect:"XPlat Code Coverage" --settings .\coverage.runsettings
```

Each command produces a Cobertura report in its `TestResults` directory. These reports cover only assemblies available to the corresponding test project, not the whole solution. Do not average their percentages: assemblies can appear in both reports and other production projects are not measured at all. A solution-wide percentage requires merging coverage by source line, including all in-scope production assemblies in the denominator, and identifying hardware-dependent code separately. The settings exclude generated files under `obj` and common generated C# filenames; `.resx` files are not executable code.

## *Keys* terminology

## Key Store

## Key Entry
### Key Entry Cryptogram
### Key Entry Link

## Key Variant

## Key Container
A base container for the Key. Allows to define a user-friendly name for it.
### Key Version
Another container which also provides versioning of the Key.

## Key

## Key Material

## Key Link


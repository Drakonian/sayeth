# Building and releasing

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). `global.json` keeps newer major versions from being used.

```powershell
dotnet build
dotnet run --project src/Sayeth.App      # the app
dotnet run --project src/Sayeth.Host     # the console version
```

If the build says a DLL is locked, close Sayeth and build again.

## Qwen3 native library

The Qwen3 engine needs [qwentts.cpp](https://github.com/ServeurpersoCom/qwentts.cpp), which publishes no binaries. Build it once; every other engine works without it.

```powershell
./native/build-qwentts.ps1 -Vulkan
```

This needs Visual Studio's C++ build tools, CMake 3.24 or later, Ninja, and the [Vulkan SDK](https://vulkan.lunarg.com/). Without `-Vulkan` you don't need the SDK, but Qwen3 runs on the processor only. For CUDA and how it works, see [Voice engines](engines.md#qwen3).

## Tests

```powershell
dotnet test                                      # all
dotnet test tests/Sayeth.Core.Tests              # one project
dotnet test --filter "FullyQualifiedName~Quoted" # by name
```

No test needs a game or a downloaded model. Two things to know when writing one:

- GitHub's runner has two slow cores and runs other test projects at the same time. Wait for a result with a generous limit; don't sleep for a fixed time.
- A test that uses a Windows code page must first call `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`.

`.github/workflows/ci.yml` runs all tests on every push to `main` and every pull request. Each run has a report, `test-report.html`, under *Artifacts* at the bottom of its page. `.github/test-report.ps1` makes the same report on your PC.

## Publishing the app

```powershell
dotnet publish src/Sayeth.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

The result is in `src/Sayeth.App/bin/Release/net10.0-windows/win-x64/publish/`. Distribute the whole folder, not just the executable: the third-party licenses require their notices to go with it.

## Releasing

On GitHub, choose *Actions > Release > Run workflow* and which part of the version to raise. The workflow

1. raises the version of the last release (`v0.1.0` + patch = `0.1.1`); the first release takes `<Version>` from `Sayeth.App.csproj`;
2. runs the tests and builds the app;
3. waits for your approval, then [signs](#signing) the app and builds the installer;
4. creates a **draft** release with the installer and, as its notes, the first line of every commit since the last release.

Try the installer, rewrite the notes for players and press *Publish*, which also creates the tag. To discard the release, delete the draft.

The version lives in the release tags, so no file has to be changed for a new one. To make the same installer on your PC, give the version yourself; it ends up in `release/`:

```powershell
./build-release.ps1 -Version 0.2.0
```

The minimum Visual C++ runtime is set in two places that must agree: `src/Sayeth.Runtime/VisualCppRuntime.cs` and `installer/Sayeth.iss`. Raise it when a native dependency was built with a newer compiler.

## Signing

Releases are signed by Volodver LLC, the author's company, through [Azure Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/overview). Always sign with the same identity: Windows warns about files it doesn't know, and only a constant publisher carries trust over to the next version.

`installer/sign-files.ps1` does the signing. It signs every program and library in the app that has no signature yet, then the installer and the uninstaller. To make an unsigned release, for example in a fork, untick *Sign the app and the installer* when starting the workflow.

**Who can sign.** The key never leaves Azure and GitHub holds no password, so there is nothing to steal, only access to misuse. Building runs the code of many packages, any of which could be compromised, so the workflow builds in one job and signs in another, `release`, which runs only our scripts, Inno Setup and Microsoft's tools. Azure trusts nothing but the GitHub environment that job is in. Keep it that way: don't build or test in the `release` job, and don't give another job `id-token: write` or that environment. This can't keep a compromised package from hiding in the app itself, which is signed as it was built.

**The environment.** Create it under *Settings > Environments*, named `release`. On a free plan GitHub offers this only for public repositories. Without these settings, any branch could sign:

- *Required reviewers*: yourself, with *Prevent self-review* off;
- *Allow administrators to bypass configured protection rules*: off;
- *Deployment branches and tags*: only the branch `main`.

**Variables.** The workflow needs these repository variables (*Settings > Secrets and variables > Actions > Variables*). None of them is secret:

| Variable | Value |
|----------|-------|
| `SIGNING_ENDPOINT` | The **Account URI** of the Artifact Signing account, such as `https://eus.codesigning.azure.net` |
| `SIGNING_ACCOUNT` | The name of that account |
| `SIGNING_PROFILE` | The name of its **Public Trust** certificate profile |
| `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` | The app registration the workflow signs in as |

**The app registration** has no password. It needs

- the role **Artifact Signing Certificate Profile Signer** on the certificate profile, and no other;
- a federated credential that trusts the environment. GitHub puts numeric ids in the subject, so take its first part from `gh api repos/Drakonian/sayeth/actions/oidc/customization/sub` and add `:environment:release`.

**On your PC,** give your own account the same role, run `az login`, set the three `SIGNING_` variables and add `-Sign`:

```powershell
./build-release.ps1 -Version 0.2.0 -Sign
```

<#
.SYNOPSIS
Signs files with the certificate in Azure Artifact Signing. Without files, only
checks that signing is set up.

.DESCRIPTION
Called by build-installer.ps1 for the app and by Inno Setup for the installer and
uninstaller. The setup is described in docs/development/building.md.
#>
param([string[]]$Path = @())

$ErrorActionPreference = "Stop"

foreach ($name in "SIGNING_ENDPOINT", "SIGNING_ACCOUNT", "SIGNING_PROFILE") {
    if (-not [Environment]::GetEnvironmentVariable($name)) {
        throw "$name is not set. See Signing in docs/development/building.md"
    }
}

$ClientVersion = "1.0.151"
$ClientSha256 = "35375a4bc4e1102da729fc3d8d9925f774c3baae6b8b7ff6398d948ca9ab0d8a"
$client = Join-Path $PSScriptRoot "tools/artifact-signing-$ClientVersion"
if (-not (Test-Path $client)) {
    New-Item -ItemType Directory -Force (Split-Path $client) | Out-Null
    $package = "$client.zip"
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.artifactsigning.client/$ClientVersion/microsoft.artifactsigning.client.$ClientVersion.nupkg"
    Write-Host "Downloading $url"
    Invoke-WebRequest $url -OutFile $package
    if ((Get-FileHash $package).Hash -ne $ClientSha256) { throw "The checksum of $package is wrong" }
    if (Test-Path "$client.part") { Remove-Item -Recurse -Force "$client.part" }
    Expand-Archive $package "$client.part"
    Move-Item "$client.part" $client
    Remove-Item $package
}

$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $signtool) { throw "signtool.exe not found. Install the Windows SDK" }

az account get-access-token --scope "https://codesigning.azure.net/.default" --output none
if ($LASTEXITCODE -ne 0) { throw "Not signed in to Azure. Run az login" }

if (-not $Path) { return }

$metadata = New-TemporaryFile
try {
    @{
        Endpoint = $env:SIGNING_ENDPOINT
        CodeSigningAccountName = $env:SIGNING_ACCOUNT
        CertificateProfileName = $env:SIGNING_PROFILE
        # Leaves the Azure CLI. GitHub's runners are Azure machines, where the managed
        # identity would be tried first
        ExcludeCredentials = @(
            "EnvironmentCredential", "ManagedIdentityCredential", "WorkloadIdentityCredential",
            "SharedTokenCacheCredential", "VisualStudioCredential", "VisualStudioCodeCredential",
            "AzurePowerShellCredential", "AzureDeveloperCliCredential", "InteractiveBrowserCredential")
    } | ConvertTo-Json | Set-Content $metadata

    # The certificates last three days; the timestamp keeps the signature valid after that
    & $signtool sign /fd SHA256 /tr "http://timestamp.acs.microsoft.com" /td SHA256 `
        /dlib (Join-Path $client "bin/x64/Azure.CodeSigning.Dlib.dll") /dmdf $metadata $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing failed ($LASTEXITCODE)" }
} finally {
    Remove-Item $metadata
}

foreach ($file in $Path) {
    $signature = Get-AuthenticodeSignature $file
    if ($signature.Status -ne "Valid") { throw "The signature of $file is not valid: $($signature.StatusMessage)" }
}

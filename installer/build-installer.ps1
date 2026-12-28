<#
.SYNOPSIS
Builds release/Sayeth-Setup-<version>.exe from a published Sayeth.App.

.DESCRIPTION
Downloads what it needs into installer/tools on first use: Inno Setup, unpacked
there without being installed, and Microsoft's Visual C++ runtime, which the
installer runs on PCs that lack it. Both must carry their publisher's signature.
#>
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [string]$OutputDir = (Join-Path $PSScriptRoot "../release")
)

$ErrorActionPreference = "Stop"

$InnoVersion = "6.7.3"
$tools = Join-Path $PSScriptRoot "tools"
New-Item -ItemType Directory -Force $tools | Out-Null

function Get-SignedFile([string]$Url, [string]$Path, [string]$Signer) {
    if (-not (Test-Path $Path)) {
        Write-Host "Downloading $Url"
        Invoke-WebRequest $Url -OutFile "$Path.part"
        Move-Item "$Path.part" $Path
    }
    $signature = Get-AuthenticodeSignature $Path
    if ($signature.Status -ne "Valid" -or $signature.SignerCertificate.Subject -notmatch $Signer) {
        throw "$Path is not signed by its publisher ($($signature.Status), $($signature.SignerCertificate.Subject))"
    }
}

$vcRedist = Join-Path $tools "vc_redist.x64.exe"
Get-SignedFile "https://aka.ms/vs/17/release/vc_redist.x64.exe" $vcRedist "O=Microsoft Corporation"

$inno = Join-Path $tools "inno-$InnoVersion"
$iscc = Join-Path $inno "ISCC.exe"
if (-not (Test-Path $iscc)) {
    $setup = Join-Path $tools "innosetup-$InnoVersion.exe"
    $release = "is-$($InnoVersion.Replace('.', '_'))"
    Get-SignedFile "https://github.com/jrsoftware/issrc/releases/download/$release/innosetup-$InnoVersion.exe" $setup "O=Pyrsys B\.V\."
    $process = Start-Process $setup -Wait -PassThru -ArgumentList "/PORTABLE=1", "/CURRENTUSER", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/DIR=`"$inno`""
    if ($process.ExitCode -ne 0) { throw "Unpacking Inno Setup failed ($($process.ExitCode))" }
}

$version = (dotnet msbuild (Join-Path $PSScriptRoot "../src/Sayeth.App") -getProperty:Version).Trim()
New-Item -ItemType Directory -Force $OutputDir | Out-Null
& $iscc /Qp "/DAppVersion=$version" "/DSourceDir=$(Resolve-Path $PublishDir)" "/DOutputDir=$(Resolve-Path $OutputDir)" `
    "/DVcRedist=$vcRedist" (Join-Path $PSScriptRoot "Sayeth.iss")
if ($LASTEXITCODE -ne 0) { throw "Building the installer failed" }

Write-Host "Installer: $(Join-Path (Resolve-Path $OutputDir) "Sayeth-Setup-$version.exe")" -ForegroundColor Green

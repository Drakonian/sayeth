# Rebuilds everything a player needs: the standalone Sayeth app with its
# installer and, for each Owlcat game that is installed, its in-game bridge
# modification.
# Close Sayeth and the games before running.
param(
    # Also ship qwentts.cpp's CUDA backend. Off by default: it only loads
    # where NVIDIA's cuBLAS (~500MB) is installed, and Vulkan, which needs
    # just the GPU driver, measured as fast as CUDA on an RTX 4090
    [switch]$QwenCuda
)

$ErrorActionPreference = "Stop"

# The Qwen3 engine's native runtime. Rebuilt whenever the existing build has a
# different commit or backend set, so a developer's local build (CUDA for
# their own GPU only) never ships by accident
Write-Host "=== Qwen3 native runtime (qwentts.cpp) ===" -ForegroundColor Cyan
$nativeArgs = @{ SkipIfCurrent = $true }
$vulkanSdk = if ($env:VULKAN_SDK) { $env:VULKAN_SDK } else { [Environment]::GetEnvironmentVariable("VULKAN_SDK", "Machine") }
if ($vulkanSdk) {
    $env:VULKAN_SDK = $vulkanSdk
    $nativeArgs.Vulkan = $true
} else {
    Write-Host "Vulkan SDK not found: this release runs Qwen3 on the CPU only" -ForegroundColor Yellow
}
if ($QwenCuda) { $nativeArgs.Cuda = $true; $nativeArgs.CudaArchitectures = "75;80;86;89;120" }
& (Join-Path $PSScriptRoot "native/build-qwentts.ps1") @nativeArgs

Write-Host "=== Publishing Sayeth.App (standalone exe) ===" -ForegroundColor Cyan
$publish = Join-Path $PSScriptRoot "src/Sayeth.App/bin/Release/net10.0-windows/win-x64/publish"
# dotnet publish leaves files of earlier builds in place, and the installer would pack them
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish "$PSScriptRoot/src/Sayeth.App" -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o $publish
if ($LASTEXITCODE -ne 0) { throw "App publish failed" }

Write-Host "=== Building the installer ===" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "installer/build-installer.ps1") -PublishDir $publish

# A bridge can only be built against its game's assemblies (each installer
# locates the game itself), so a missing game skips that bridge instead of
# failing the whole release.
# $bridges = @(
   
# )
foreach ($bridge in $bridges) {
    Write-Host "=== Installing $($bridge.Name) bridge modification ===" -ForegroundColor Cyan
    try {
        & (Join-Path $PSScriptRoot $bridge.Script)
    } catch {
        Write-Host "Skipped $($bridge.Name) bridge: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

Write-Host ""
Write-Host "Done. App: $publish\Sayeth.exe" -ForegroundColor Green

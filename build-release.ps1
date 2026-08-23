# Rebuilds everything a player needs: the standalone HearMe app and, for each
# Owlcat game that is installed, its in-game bridge modification.
# Close HearMe.App and the games before running.

$ErrorActionPreference = "Stop"

Write-Host "=== Publishing HearMe.App (standalone exe) ===" -ForegroundColor Cyan
dotnet publish "$PSScriptRoot/src/HearMe.App" -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
if ($LASTEXITCODE -ne 0) { throw "App publish failed" }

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
Write-Host "Done. App: src\HearMe.App\bin\Release\net8.0-windows\win-x64\publish\HearMe.App.exe" -ForegroundColor Green

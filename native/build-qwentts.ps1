<#
.SYNOPSIS
Builds the qwentts.cpp native libraries that Sayeth's Qwen3 engine loads, into
native/qwentts/win-x64 (Sayeth.TTS.Qwen3 copies them next to the app).

.DESCRIPTION
Always builds the CPU backend, once per x86 instruction-set level; ggml picks
the best one for the player's CPU at runtime. GPU backends are optional and
are skipped at runtime when they cannot load, falling back to the CPU:

  -Cuda    NVIDIA. Needs the CUDA toolkit to build, and cuBLAS
           (cublas64_*.dll + cublasLt64_*.dll, ~500MB) at runtime, either on
           PATH via the toolkit or bundled with -BundleCudaRuntime.
  -Vulkan  Any GPU vendor; needs only the GPU driver at runtime. Needs the
           Vulkan SDK to build.

Requires Visual Studio (C++ build tools), CMake 3.24+ and Ninja on PATH.

.EXAMPLE
./native/build-qwentts.ps1 -Cuda
./native/build-qwentts.ps1 -Cuda -CudaArchitectures "75;80;86;89;120" -Vulkan
#>
param(
    [switch]$Cuda,
    # "native" compiles only for the GPU in this machine, which is fastest to
    # build; release builds should list every architecture they support
    [string]$CudaArchitectures = "native",
    [switch]$Vulkan,
    [switch]$BundleCudaRuntime,
    # MSVC toolset to compile with, such as 14.29; the newest one if not given
    [string]$MsvcVersion,
    # Keep an existing build made from the same commit with the same options
    [switch]$SkipIfCurrent
)

$ErrorActionPreference = "Stop"

# Bump together with Qwen3Native.AbiVersion if qwen.h changes
$Repo = "https://github.com/ServeurpersoCom/qwentts.cpp.git"
$Commit = "2edb35f87b709a070b2d5379f77e5c52a1daa585"

$root = Join-Path $PSScriptRoot "qwentts"
$src = Join-Path $root "src"
$build = Join-Path $root "build"
$out = Join-Path $root "win-x64"

$cudaStamp = if ($Cuda) { "$CudaArchitectures$(if ($BundleCudaRuntime) { ' +cuBLAS' })" } else { "off" }
$stamp = "qwentts.cpp $Commit; cuda=$cudaStamp; vulkan=$Vulkan$(if ($MsvcVersion) { "; msvc=$MsvcVersion" })"
$stampFile = Join-Path $out "qwentts-version.txt"
if ($SkipIfCurrent -and (Test-Path (Join-Path $out "qwen.dll")) -and (Test-Path $stampFile) -and
    ((Get-Content $stampFile -Raw).Trim() -eq $stamp)) {
    Write-Host "qwentts.cpp native libraries are up to date ($stamp)"
    return
}

foreach ($tool in "git", "cmake", "ninja") {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool not found on PATH" }
}

$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -sort -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath |
    Where-Object { -not $MsvcVersion -or (Test-Path (Join-Path $_ "VC\Tools\MSVC\$MsvcVersion.*")) } | Select-Object -First 1
if (-not $vs) { throw "Visual Studio C++ build tools $MsvcVersion not found" }

# Import the MSVC x64 environment into this session so cmake/nvcc find cl.exe
$vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvars64.bat"
$toolset = if ($MsvcVersion) { "-vcvars_ver=$MsvcVersion" }
cmd /c "`"$vcvars`" $toolset >nul 2>&1 && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
}
if (-not $env:VCToolsVersion -or $env:VCToolsVersion -notlike "$MsvcVersion*") { throw "$vcvars $toolset failed" }

if (-not (Test-Path (Join-Path $src ".git"))) {
    git clone --quiet $Repo $src
    if ($LASTEXITCODE -ne 0) { throw "git clone failed" }
}
git -C $src fetch --quiet origin $Commit
git -C $src checkout --quiet $Commit
git -C $src submodule update --init --depth 1 --quiet
if ($LASTEXITCODE -ne 0) { throw "Checking out qwentts.cpp $Commit failed" }

$flags = @(
    "-G", "Ninja", "-DCMAKE_BUILD_TYPE=Release",
    # CMake can prefer a gcc on PATH, and GitHub's runners have one
    "-DCMAKE_C_COMPILER=cl", "-DCMAKE_CXX_COMPILER=cl",
    "-DQWEN_SHARED=ON",
    # Backends as separate DLLs loaded at runtime: a missing GPU runtime
    # disables that backend instead of failing to load qwen.dll
    "-DGGML_BACKEND_DL=ON", "-DGGML_CPU_ALL_VARIANTS=ON", "-DGGML_NATIVE=OFF"
)
if ($Cuda) { $flags += "-DGGML_CUDA=ON", "-DCMAKE_CUDA_ARCHITECTURES=$CudaArchitectures" }
if ($Vulkan) { $flags += "-DGGML_VULKAN=ON" }

if (Test-Path $build) { Remove-Item -Recurse -Force $build }
cmake -S $src -B $build @flags
if ($LASTEXITCODE -ne 0) { throw "cmake configure failed" }
cmake --build $build -j $env:NUMBER_OF_PROCESSORS
if ($LASTEXITCODE -ne 0) { throw "cmake build failed" }

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item (Join-Path $build "*.dll") $out

if ($Cuda -and $BundleCudaRuntime) {
    $cudaBin = @("bin\x64", "bin") | ForEach-Object { Join-Path $env:CUDA_PATH $_ } |
        Where-Object { Test-Path (Join-Path $_ "cublas64_*.dll") } | Select-Object -First 1
    if (-not $cudaBin) { throw "cuBLAS DLLs not found under CUDA_PATH ($env:CUDA_PATH)" }
    Copy-Item (Join-Path $cudaBin "cublas64_*.dll"), (Join-Path $cudaBin "cublasLt64_*.dll") $out
}

Set-Content $stampFile $stamp
Write-Host "qwentts.cpp native libraries written to $out" -ForegroundColor Green
Get-ChildItem $out | Format-Table Name, Length -AutoSize

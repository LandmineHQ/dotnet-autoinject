param(
    [Parameter(Mandatory = $true, Position = 0)]
    [int]$TargetPid,

    [Parameter(Position = 1)]
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $MyInvocation.MyCommand.Path

$NativeProject = Join-Path $RootDir "src\HookNativeDll\HookNativeDll.csproj"
$LoaderProject = Join-Path $RootDir "src\HookLoader\HookLoader.csproj"

$ArtifactDir = Join-Path $RootDir "artifact"
$NativeOutDir = Join-Path $ArtifactDir "native\$Configuration"
$RuntimeDir = Join-Path $ArtifactDir "runtime\$Configuration"

New-Item -ItemType Directory -Force -Path $ArtifactDir | Out-Null
New-Item -ItemType Directory -Force -Path $NativeOutDir | Out-Null
New-Item -ItemType Directory -Force -Path $RuntimeDir | Out-Null

Write-Host "Building HookNativeDll..."
dotnet publish $NativeProject `
    -c $Configuration `
    -r win-x64 `
    /p:NativeLib=Shared `
    /p:OutDir="$NativeOutDir\"

$NativeDll = Join-Path $NativeOutDir "HookNativeDll.dll"

if (-not (Test-Path $NativeDll)) {
    throw "Native DLL not found: $NativeDll"
}

$Timestamp = Get-Date -Format "yyyyMMdd_HHmmss_fff"
$RuntimeDll = Join-Path $RuntimeDir "HookNativeDll_$Timestamp.dll"

Copy-Item $NativeDll $RuntimeDll -Force

Write-Host "Runtime DLL:"
Write-Host "  $RuntimeDll"
Write-Host ""

Write-Host "Building HookLoader..."
dotnet build $LoaderProject -c $Configuration

$LoaderExe = Join-Path $ArtifactDir "bin\HookLoader\$Configuration\net10.0\HookLoader.exe"

if (-not (Test-Path $LoaderExe)) {
    throw "HookLoader.exe not found: $LoaderExe"
}

Write-Host ""
Write-Host "Starting HookLoader..."
Write-Host "  PID: $TargetPid"
Write-Host "  DLL: $RuntimeDll"
Write-Host ""

& $LoaderExe $TargetPid $RuntimeDll
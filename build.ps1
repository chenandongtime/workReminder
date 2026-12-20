# Build WorkReminder from source using the C# compiler that ships with Windows/.NET Framework.
# Usage:  powershell -ExecutionPolicy Bypass -File .\build.ps1
param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$tests = Join-Path $root 'tests'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) { throw 'C# compiler (csc.exe) was not found in the .NET Framework directory.' }

# Stop a running instance only when the executable can be replaced.
Get-Process -Name WorkReminder -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "Stopping running WorkReminder (PID $($_.Id)) before rebuilding..."
    Stop-Process -Id $_.Id -Force
}
Start-Sleep -Milliseconds 350

if (-not $SkipTests) {
    Write-Host '== Building core test runner...'
    $testOut = Join-Path $tests 'bin\WorkReminder.Tests.exe'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $testOut) | Out-Null
    $testSources = @(
        (Join-Path $tests 'Program.cs'),
        (Join-Path $src 'Models.cs'),
        (Join-Path $src 'Theme.cs'),
        (Join-Path $src 'TrackingPriority.cs'),
        (Join-Path $src 'TrackingReorder.cs'),
        (Join-Path $src 'ScheduleEngine.cs'),
        (Join-Path $src 'DataStore.cs'),
        (Join-Path $src 'ReminderScheduler.cs')
    )
    & $csc /nologo /target:exe "/out:$testOut" /codepage:65001 /r:System.Web.Extensions.dll /r:System.Core.dll @testSources
    if ($LASTEXITCODE -ne 0) { throw 'Test runner compilation failed.' }
    Write-Host '== Running core tests...'
    & $testOut
    if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
}

Write-Host '== Building WorkReminder.exe...'
$exe = Join-Path $root 'WorkReminder.exe'
$sources = Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName }
& $csc /nologo /target:winexe /main:WorkReminder.Program "/out:$exe" "/win32icon:$(Join-Path $root 'assets\app.ico')" "/win32manifest:$(Join-Path $src 'app.manifest')" /codepage:65001 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll @sources
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }
$info = Get-Item -LiteralPath $exe
Write-Host ("Build succeeded: {0} ({1:N0} bytes)" -f $info.FullName, $info.Length)

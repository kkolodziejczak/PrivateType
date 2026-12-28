# Builds the app, closes the running PrivateType and starts the new build, so nobody tries a stale one.
# Give -Executable to start a finished release folder's PrivateType.exe instead of building.
[CmdletBinding(SupportsShouldProcess)]
param([string] $Executable)

$ErrorActionPreference = 'Stop'

$build = !$Executable
if ($build) { $Executable = Join-Path $PSScriptRoot 'src\PrivateType.App\bin\Debug\net10.0-windows\PrivateType.exe' }

# The running copy closes first: when it is the debug build itself, it locks the files the build replaces.
foreach ($running in @(Get-Process -Name PrivateType -ErrorAction SilentlyContinue)) {
    if ($PSCmdlet.ShouldProcess("$($running.Path) (PID $($running.Id))", 'Close')) {
        Stop-Process -Id $running.Id -Force -Confirm:$false
        $running.WaitForExit(10000) | Out-Null
    }
}

if ($build -and $PSCmdlet.ShouldProcess('PrivateType.App', 'Build')) {
    dotnet build (Join-Path $PSScriptRoot 'src\PrivateType.App\PrivateType.App.csproj') --configuration Debug -nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The build failed; PrivateType was not started.' }
}

if (!$PSCmdlet.ShouldProcess($Executable, 'Start')) { return }
$started = Start-Process -FilePath $Executable -PassThru
Start-Sleep -Seconds 3
if ($started.HasExited) { throw "PrivateType closed right after it started (exit code $($started.ExitCode))." }
Write-Host "Running: $Executable (PID $($started.Id))"

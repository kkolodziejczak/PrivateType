[CmdletBinding()]
param(
    [string] $OutputDirectory,
    [string] $Version = '0.0.0',
    # Leaves the folder unzipped, so its executables can be signed before the ZIP and its hash are made.
    [switch] $SkipArchive
)

$ErrorActionPreference = 'Stop'

$parsedVersion = [Version]::new()
if (![Version]::TryParse($Version, [ref] $parsedVersion)) {
    throw "Release version must be numeric, for example 1.2.3: $Version"
}
$numericVersion = '{0}.{1}.{2}.{3}' -f $parsedVersion.Major, $parsedVersion.Minor, [Math]::Max(0, $parsedVersion.Build), [Math]::Max(0, $parsedVersion.Revision)

function Copy-ReleaseFile {
    param(
        [Parameter(Mandatory)] [string] $SourcePath,
        [Parameter(Mandatory)] [string] $DestinationPath
    )

    if (!(Test-Path -LiteralPath $SourcePath -PathType Leaf)) {
        throw "Required release notice is missing: $SourcePath"
    }

    $destinationDirectory = Split-Path -Parent $DestinationPath
    New-Item -ItemType Directory -Force -Path $destinationDirectory | Out-Null
    Copy-Item -LiteralPath $SourcePath -Destination $DestinationPath
}

# A package licensed by the MIT expression ships no license file, so its text is written from the
# standard MIT terms and the copyright line the package itself declares.
function Write-PackageMitLicense {
    param(
        [Parameter(Mandatory)] [string] $NuspecPath,
        [Parameter(Mandatory)] [string] $DestinationPath
    )

    if (!(Test-Path -LiteralPath $NuspecPath -PathType Leaf)) {
        throw "Required release notice is missing: $NuspecPath"
    }
    $metadata = ([xml](Get-Content -LiteralPath $NuspecPath -Raw -Encoding utf8)).package.metadata
    if ($metadata.license.'#text' -ne 'MIT') {
        throw "$($metadata.id) is no longer MIT-licensed; update Credits.json and its license text."
    }
    if ([string]::IsNullOrWhiteSpace($metadata.copyright)) {
        throw "$($metadata.id) declares no copyright line for its MIT license text."
    }

    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $DestinationPath) | Out-Null
    @(
        'MIT License'
        ''
        $metadata.copyright
        ''
        'Permission is hereby granted, free of charge, to any person obtaining a copy'
        'of this software and associated documentation files (the "Software"), to deal'
        'in the Software without restriction, including without limitation the rights'
        'to use, copy, modify, merge, publish, distribute, sublicense, and/or sell'
        'copies of the Software, and to permit persons to whom the Software is'
        'furnished to do so, subject to the following conditions:'
        ''
        'The above copyright notice and this permission notice shall be included in all'
        'copies or substantial portions of the Software.'
        ''
        'THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR'
        'IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,'
        'FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE'
        'AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER'
        'LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,'
        'OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE'
        'SOFTWARE.'
    ) -join [Environment]::NewLine | Set-Content -LiteralPath $DestinationPath -Encoding utf8
}

# Wraps a notice at 80 columns; a bullet's later lines hang under its text.
function Format-NoticeLines {
    param(
        [Parameter(Mandatory)] [string] $Text,
        [string] $Indent = '  '
    )

    $lines = [System.Collections.Generic.List[string]]::new()
    $line = ''
    foreach ($word in $Text -split ' ') {
        if ($line -and ($line.Length + 1 + $word.Length) -gt 80) {
            $lines.Add($line)
            $line = "$Indent$word"
        } elseif ($line) {
            $line += " $word"
        } else {
            $line = $word
        }
    }
    if ($line) { $lines.Add($line) }
    $lines
}

function Add-ReleaseNotices {
    param(
        [Parameter(Mandatory)] [string] $PublishDirectory
    )

    $licensesDirectory = Join-Path $PublishDirectory 'licenses'
    $packagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $dotnetRoot = Split-Path -Parent (Get-Command dotnet -ErrorAction Stop).Source

    Copy-ReleaseFile (Join-Path $PSScriptRoot 'LICENSE') (Join-Path $PublishDirectory 'LICENSE')
    Copy-ReleaseFile (Join-Path $PSScriptRoot 'LICENSE') (Join-Path $licensesDirectory 'PrivateType-MIT.txt')
    Copy-ReleaseFile (Join-Path $packagesRoot 'naudio\2.2.1\license.txt') (Join-Path $licensesDirectory 'NAudio-MIT.txt')
    $parakeetRuntimePackage = Join-Path $packagesRoot 'parakeetruntime.net\0.5.0'
    Write-PackageMitLicense (Join-Path $parakeetRuntimePackage 'parakeetruntime.net.nuspec') (Join-Path $licensesDirectory 'ParakeetRuntime.Net-MIT.txt')
    Copy-ReleaseFile (Join-Path $parakeetRuntimePackage 'THIRD-PARTY-NOTICES.md') (Join-Path $licensesDirectory 'ParakeetRuntime.Net-THIRD-PARTY-NOTICES.md')
    Write-PackageMitLicense (Join-Path $packagesRoot 'testableio.system.io.abstractions.wrappers\23.0.1\testableio.system.io.abstractions.wrappers.nuspec') (Join-Path $licensesDirectory 'System.IO.Abstractions-MIT.txt')
    Write-PackageMitLicense (Join-Path $packagesRoot 'testably.abstractions.filesystem.interface\11.0.0\testably.abstractions.filesystem.interface.nuspec') (Join-Path $licensesDirectory 'Testably.Abstractions-MIT.txt')
    Copy-ReleaseFile (Join-Path $dotnetRoot 'LICENSE.txt') (Join-Path $licensesDirectory 'dotnet-LICENSE.txt')
    Copy-ReleaseFile (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') (Join-Path $licensesDirectory 'dotnet-THIRD-PARTY-NOTICES.txt')
    Copy-ReleaseFile (Join-Path $PSScriptRoot 'src\PrivateType.App\Licenses\Octicons-MIT.txt') (Join-Path $licensesDirectory 'Octicons-MIT.txt')

    # The components are the app's own Credits.json, which the Licenses window shows, so the two can't drift.
    $credits = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\PrivateType.App\Credits.json') -Raw -Encoding utf8 | ConvertFrom-Json
    $components = foreach ($component in $credits.components) {
        $entry = "* $($component.name)"
        if ($component.maker) { $entry += " $($component.maker)" }
        $entry += ", $($component.release): $($component.license). $($component.role)"
        if ($component.includes) { $entry += " $($component.includes)" }
        if ($component.texts) { $entry += " License texts: $($component.texts)." }
        Format-NoticeLines $entry
    }
    $modelTerms = @($credits.models | ForEach-Object { "$($_.license) ($($_.name))" }) -join ' and '
    $notices = @(
        'PrivateType third-party notices'
        '================================'
        ''
        'PrivateType source and maintainer-owned assets are available under the MIT License'
        'in PrivateType-MIT.txt. Components included in this portable release remain under'
        'their own terms. This folder contains the full texts and notices used for the'
        'shipped build:'
        ''
    ) + $components + @('') + (Format-NoticeLines -Indent '' "The NVIDIA speech model is not included in this ZIP. It is downloaded separately by the user and is governed by its own terms: $modelTerms.")
    $notices -join [Environment]::NewLine | Set-Content -LiteralPath (Join-Path $licensesDirectory 'THIRD-PARTY-NOTICES.txt') -Encoding utf8
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $PSScriptRoot "artifacts\PrivateType-$Version-win-x64"
}

$appProject = Join-Path $PSScriptRoot 'src\PrivateType.App\PrivateType.App.csproj'
$launcherProject = Join-Path $PSScriptRoot 'src\PrivateType.Launcher\PrivateType.Launcher.csproj'

$publishDirectory = Join-Path $OutputDirectory "PrivateType $Version"
$appPublishDirectory = Join-Path $publishDirectory 'app'
$launcherPublishDirectory = Join-Path $OutputDirectory '.launcher-publish'
$archivePath = "$OutputDirectory.zip"

if (Test-Path -LiteralPath $OutputDirectory) {
    throw "Release output already exists and will not be overwritten: $OutputDirectory"
}
if (Test-Path -LiteralPath $archivePath) {
    throw "Archive already exists and will not be overwritten: $archivePath"
}

$outputCreated = $false
$archiveCreated = $false

try {
    New-Item -ItemType Directory -Force -Path $appPublishDirectory | Out-Null
    $outputCreated = $true
    & dotnet publish $appProject --configuration Release --runtime win-x64 --self-contained true --output $appPublishDirectory -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false "-p:Version=$numericVersion" "-p:FileVersion=$numericVersion" "-p:AssemblyVersion=$numericVersion"
    if ($LASTEXITCODE -ne 0) {
        throw "PrivateType application publish failed (exit code $LASTEXITCODE)."
    }

    & dotnet publish $launcherProject --configuration Release --runtime win-x64 --self-contained true --output $launcherPublishDirectory -p:DebugType=None -p:DebugSymbols=false "-p:Version=$numericVersion" "-p:FileVersion=$numericVersion" "-p:AssemblyVersion=$numericVersion"
    if ($LASTEXITCODE -ne 0) {
        throw "PrivateType launcher publish failed (exit code $LASTEXITCODE)."
    }
    Copy-Item -LiteralPath (Join-Path $launcherPublishDirectory 'PrivateType.exe') -Destination (Join-Path $publishDirectory 'PrivateType.exe')
    Remove-Item -LiteralPath $launcherPublishDirectory -Recurse -Force

    Add-ReleaseNotices -PublishDirectory $appPublishDirectory

    @"
PrivateType $Version
===================

Double-click PrivateType.exe to start the application.

Keep this complete folder together. The app folder contains the application,
its speech engine, and open-source license notices. By default, settings and the
verified model are shared by every PrivateType copy on this Windows account, in
%LOCALAPPDATA%\PrivateType; create app\models before first launch to keep both
inside this folder instead.

PrivateType performs speech recognition locally and does not retain audio or
dictated text. The speech model is downloaded and verified on first launch.

Project and release information:
https://github.com/kkolodziejczak/PrivateType
"@ | Set-Content -LiteralPath (Join-Path $publishDirectory 'README - Start here.txt') -Encoding utf8

    if (!(Test-Path -LiteralPath (Join-Path $publishDirectory 'PrivateType.exe'))) {
        throw 'Portable launcher executable was not published.'
    }
    if (!(Test-Path -LiteralPath (Join-Path $appPublishDirectory 'PrivateType.exe'))) {
        throw 'Portable application executable was not published.'
    }
    if (Test-Path -LiteralPath (Join-Path $appPublishDirectory 'models')) {
        throw 'Portable release must not include a downloaded model.'
    }
    $folderBytes = (Get-ChildItem -LiteralPath $publishDirectory -Recurse -File | Measure-Object -Property Length -Sum).Sum
    Write-Host "Folder bytes: $folderBytes"
    if (!$SkipArchive) {
        $archiveCreated = $true
        Compress-Archive -LiteralPath $publishDirectory -DestinationPath $archivePath -CompressionLevel Optimal
        Write-Host "ZIP bytes: $((Get-Item -LiteralPath $archivePath).Length)"
    }
    Write-Host "SUCCESS: $publishDirectory"
}
catch {
    if ($archiveCreated -and (Test-Path -LiteralPath $archivePath)) {
        Remove-Item -LiteralPath $archivePath -Force
    }
    if ($outputCreated -and (Test-Path -LiteralPath $OutputDirectory)) {
        Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
    }
    throw
}

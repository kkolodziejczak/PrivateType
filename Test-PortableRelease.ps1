[CmdletBinding()]
param(
    [string] $ArchivePath,
    [string] $WorkingDirectory,
    [string] $ExpectedVersion = '0.0.0',
    # When given, both PrivateType executables must carry a valid, timestamped signature from this certificate.
    [string] $ExpectedSignerThumbprint
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ArchivePath)) {
    $ArchivePath = Join-Path $PSScriptRoot "artifacts\PrivateType-$ExpectedVersion-win-x64.zip"
}

if ([string]::IsNullOrWhiteSpace($WorkingDirectory)) {
    $WorkingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "private-type-release-smoke-$([Guid]::NewGuid().ToString('N'))"
}

function Assert-ReleaseFile {
    param([Parameter(Mandatory)] [string] $Path)

    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Portable release is missing required file: $Path"
    }
}

if (!(Test-Path -LiteralPath $ArchivePath -PathType Leaf)) {
    throw "Portable release archive was not found: $ArchivePath"
}

if (Test-Path -LiteralPath $WorkingDirectory) {
    throw "Smoke-test directory already exists and will not be overwritten: $WorkingDirectory"
}

$engineFiles = @(
    'ParakeetRuntime.Net.dll',
    'TestableIO.System.IO.Abstractions.Wrappers.dll',
    'Testably.Abstractions.FileSystem.Interface.dll'
)

$noticeFiles = @(
    'LICENSE',
    'licenses\THIRD-PARTY-NOTICES.txt',
    'licenses\PrivateType-MIT.txt',
    'licenses\NAudio-MIT.txt',
    'licenses\ParakeetRuntime.Net-MIT.txt',
    'licenses\ParakeetRuntime.Net-THIRD-PARTY-NOTICES.md',
    'licenses\System.IO.Abstractions-MIT.txt',
    'licenses\Testably.Abstractions-MIT.txt',
    'licenses\dotnet-LICENSE.txt',
    'licenses\dotnet-THIRD-PARTY-NOTICES.txt',
    'licenses\Octicons-MIT.txt'
)

try {
    Expand-Archive -LiteralPath $ArchivePath -DestinationPath $WorkingDirectory -ErrorAction Stop
    $releaseDirectory = Join-Path $WorkingDirectory "PrivateType $ExpectedVersion"

    $launcherPath = Join-Path $releaseDirectory 'PrivateType.exe'
    $startHerePath = Join-Path $releaseDirectory 'README - Start here.txt'
    $executablePath = Join-Path $releaseDirectory 'app\PrivateType.exe'
    Assert-ReleaseFile $launcherPath
    Assert-ReleaseFile $startHerePath
    Assert-ReleaseFile $executablePath
    $unexpectedTopLevelEntries = Get-ChildItem -LiteralPath $releaseDirectory | Where-Object Name -NotIn @('PrivateType.exe', 'README - Start here.txt', 'app')
    if ($unexpectedTopLevelEntries) {
        throw "Portable release has unexpected top-level entries: $($unexpectedTopLevelEntries.Name -join ', ')"
    }
    if (![string]::IsNullOrWhiteSpace($ExpectedVersion)) {
        $expected = [Version]::new()
        $actual = [Version]::new()
        if (![Version]::TryParse($ExpectedVersion, [ref] $expected)) {
            throw "Expected version must be numeric, for example 1.2.3: $ExpectedVersion"
        }
        $expected = [Version]::new($expected.Major, $expected.Minor, [Math]::Max(0, $expected.Build), [Math]::Max(0, $expected.Revision))
        foreach ($versionedExecutable in @($launcherPath, $executablePath)) {
            $actualText = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($versionedExecutable).FileVersion
            if (![Version]::TryParse($actualText, [ref] $actual) -or $actual -ne $expected) {
                throw "Portable executable version mismatch for $versionedExecutable. Expected $expected; actual $actualText."
            }
        }
    }
    if (![string]::IsNullOrWhiteSpace($ExpectedSignerThumbprint)) {
        foreach ($signedExecutable in @($launcherPath, $executablePath)) {
            $signature = Get-AuthenticodeSignature -LiteralPath $signedExecutable
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $ExpectedSignerThumbprint) {
                throw "Portable executable signature for $signedExecutable is '$($signature.Status)' from '$($signature.SignerCertificate.Subject)'; expected certificate $ExpectedSignerThumbprint."
            }
            # Without a timestamp the signature stops validating when the certificate expires.
            if ($null -eq $signature.TimeStamperCertificate) {
                throw "Portable executable signature for $signedExecutable has no timestamp."
            }
        }
    }
    # The speech engine runs inside the app, so its files sit beside the app's own.
    foreach ($engineFile in $engineFiles) {
        Assert-ReleaseFile (Join-Path $releaseDirectory "app\$engineFile")
    }
    if (Test-Path -LiteralPath (Join-Path $releaseDirectory 'app\engine')) {
        throw 'Portable archive still contains the removed engine folder.'
    }
    foreach ($noticeFile in $noticeFiles) {
        Assert-ReleaseFile (Join-Path $releaseDirectory "app\$noticeFile")
    }

    # The Licenses window and the notices list Credits.json, so check it against what the ZIP ships: every package
    # the app was built with is credited at the shipped version, and every license text the credits name is here.
    $credits = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\PrivateType.App\Credits.json') -Raw -Encoding utf8 | ConvertFrom-Json
    $dependencies = Get-Content -LiteralPath (Join-Path $releaseDirectory 'app\PrivateType.deps.json') -Raw -Encoding utf8 | ConvertFrom-Json
    foreach ($library in $dependencies.libraries.PSObject.Properties) {
        $packageId, $packageVersion = $library.Name -split '/'
        $credited = switch ($library.Value.type) {
            'package' {
                $credits.components | Where-Object {
                    ($packageId -eq $_.name -or $packageId.StartsWith("$($_.name).") -or $_.release.Contains($packageId)) -and $_.release -match "(?<![\d.])$([regex]::Escape($packageVersion))(?![\d.])"
                }
            }
            'runtimepack' { $credits.components | Where-Object name -EQ '.NET runtime' }
            default { $true }
        }
        if (!$credited) {
            throw "Portable release ships $($library.Name), which Credits.json does not credit at that version."
        }
    }
    foreach ($component in $credits.components | Where-Object texts) {
        foreach ($licenseText in $component.texts -split ' and ') {
            Assert-ReleaseFile (Join-Path $releaseDirectory "app\licenses\$licenseText")
        }
    }

    if (Test-Path -LiteralPath (Join-Path $releaseDirectory 'app\models')) {
        throw 'Portable archive must not contain a downloaded model.'
    }

    # Curated vocabulary packs are repository-only.
    $repositoryOnly = Get-ChildItem -LiteralPath $releaseDirectory -Recurse -Force |
        Where-Object { $_.Name -like '*.privatetype-vocabulary.json' -or $_.Name -eq 'vocabulary-packs' }
    if ($repositoryOnly) {
        throw "Portable archive must not contain repository-only files: $($repositoryOnly.Name -join ', ')"
    }

    $relocatedRoot = Join-Path $WorkingDirectory 'relocated'
    $relocatedDirectory = Join-Path $relocatedRoot "PrivateType $ExpectedVersion"
    New-Item -ItemType Directory -Path $relocatedRoot | Out-Null
    Move-Item -LiteralPath $releaseDirectory -Destination $relocatedRoot

    Assert-ReleaseFile (Join-Path $relocatedDirectory 'PrivateType.exe')
    Assert-ReleaseFile (Join-Path $relocatedDirectory 'app\PrivateType.exe')
    Assert-ReleaseFile (Join-Path $relocatedDirectory 'app\ParakeetRuntime.Net.dll')
    if (Test-Path -LiteralPath (Join-Path $relocatedDirectory 'app\models')) {
        throw 'Relocated portable archive unexpectedly contains a downloaded model.'
    }

    Write-Host "PASS: clean unpack and whole-folder relocation validated: $relocatedDirectory"
}
finally {
    if (Test-Path -LiteralPath $WorkingDirectory) {
        Remove-Item -LiteralPath $WorkingDirectory -Recurse -Force
    }
}

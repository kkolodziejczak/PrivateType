# Tags the current master as a release and opens the owner's signing approval in a window of its own.
# The approval prompts are the owner's: nothing here, and no agent, answers them.
# If the phone code expires: gh run rerun <run-id> --failed, then this script with -RunId <run-id> opens the approval alone.
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version,
    [ValidatePattern('^\d+$')] [string] $RunId
)

$ErrorActionPreference = 'Stop'
$tag = "v$Version"

function Invoke-Git {
    $output = git -C $PSScriptRoot @args
    if ($LASTEXITCODE -ne 0) { throw "git $args failed." }
    $output
}

function Assert-ReadyToTag {
    Invoke-Git fetch --quiet --tags origin
    if (Invoke-Git status --porcelain) { throw 'Commit or remove local changes before releasing.' }
    if ((Invoke-Git rev-parse HEAD) -ne (Invoke-Git rev-parse origin/master)) { throw 'A release is made from the latest origin/master.' }
    if (Invoke-Git tag --list $tag) { throw "$tag already exists." }

    $notes = Join-Path $PSScriptRoot ".github\release-notes\$tag.md"
    if (!(Test-Path -LiteralPath $notes -PathType Leaf)) { throw "Release notes are required before tagging: $notes" }
    if ((Get-Content -LiteralPath $notes -Raw -Encoding utf8) -notmatch 'Open Source Developer Krzysztof Ko\u0142odziejczak') {
        throw "$notes must name the publisher users see in the file's Digital Signatures."
    }
}

if (!((gh extension list) -match 'release-signing')) {
    throw 'Install the approval command first: gh extension install kkolodziejczak/gh-release-signing'
}
if (!$RunId) {
    Assert-ReadyToTag
    if ($PSCmdlet.ShouldProcess("$tag at origin/master", 'Tag and push')) {
        Invoke-Git tag $tag
        Invoke-Git push origin $tag
    }
}

$approve = "gh release-signing approve -Tag $tag"
if ($RunId) { $approve += " -RunId $RunId" }
if ($PSCmdlet.ShouldProcess($approve, 'Open the approval window')) {
    Start-Process powershell.exe -WorkingDirectory $PSScriptRoot -ArgumentList '-NoExit', '-Command', $approve
    Write-Host 'The approval window is open for the owner.'
}

[CmdletBinding()]
param(
    [string]$ReleaseDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\Release')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$wixVersion = '5.0.2'
$extensions = @('WixToolset.BootstrapperApplications.wixext', 'WixToolset.Util.wixext')
$payloads = @(
    'VietSpell.Probe.dll',
    'VietSpell.Probe.dll.manifest',
    'VietSpell.Probe.vsto',
    'Microsoft.Office.Tools.Common.v4.0.Utilities.dll',
    'lexicon-vi.bin',
    'ngram-vi.bin',
    'LICENSE',
    'DATA-LICENSES.md',
    'NOTICE'
)
$redists = [ordered]@{
    'ndp48-x86-x64-allos-enu.exe' = 'https://go.microsoft.com/fwlink/?linkid=2088631'
    'vstor_redist.exe' = 'https://download.microsoft.com/download/c/0/e/c0e39fdf-68c9-4332-b745-5268ed69cb54/vstor_redist.exe'
}

function Invoke-Checked([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Program failed ($LASTEXITCODE): $($Arguments -join ' ')"
    }
}

function Read-SignedManifest([string]$Path) {
    $doc = New-Object System.Xml.XmlDocument
    $doc.XmlResolver = $null
    $doc.Load($Path)
    if (-not $doc.SelectSingleNode("/*/*[local-name()='Signature' and namespace-uri()='http://www.w3.org/2000/09/xmldsig#']")) {
        throw "No XML signature in $Path. Use the original signed Release output."
    }
    return ,$doc
}

function Assert-MicrosoftExecutable([string]$Path, [long]$MinimumBytes) {
    if ((Get-Item -LiteralPath $Path).Length -lt $MinimumBytes) {
        throw "File is too small to be the expected offline redistributable: $Path"
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(?:^|,\s*)O=Microsoft Corporation(?:,|$)') {
        throw "No valid Microsoft Authenticode signature on $Path (status: $($signature.Status))."
    }
}

$release = (Get-Item -LiteralPath $ReleaseDir).FullName
foreach ($name in $payloads) {
    if (-not (Test-Path -LiteralPath (Join-Path $release $name) -PathType Leaf)) {
        throw "Release input missing: $name in $release (ensure data\lexicon-vi.bin and data\ngram-vi.bin exist before Release build)"
    }
}
$assemblyBytes = [System.IO.File]::ReadAllBytes((Join-Path $release 'VietSpell.Probe.dll'))
$assembly = [System.Reflection.Assembly]::ReflectionOnlyLoad($assemblyBytes)
if ('VietSpell.JournalismRules.tsv' -cnotin $assembly.GetManifestResourceNames()) {
    throw 'VietSpell.Probe.dll does not contain the embedded JournalismRules.tsv. Rebuild VietSpell v6 before packaging.'
}
$deployment = Read-SignedManifest (Join-Path $release 'VietSpell.Probe.vsto')
$application = Read-SignedManifest (Join-Path $release 'VietSpell.Probe.dll.manifest')
if ($deployment.SelectSingleNode("//*[local-name()='deploymentProvider' or local-name()='subscription' or @mapFileExtensions='true']")) {
    throw 'The .vsto uses a ClickOnce provider, automatic updates, or .deploy file mapping; use the local bin/Release output.'
}
$references = $deployment.SelectNodes("//*[local-name()='dependentAssembly' and @codebase]")
if ($references.Count -ne 1 -or $references.Item(0).GetAttribute('codebase') -ne 'VietSpell.Probe.dll.manifest') {
    throw 'The .vsto does not reference the adjacent VietSpell.Probe.dll.manifest.'
}
foreach ($reference in $application.SelectNodes("//*[local-name()='dependentAssembly']/@codebase | //*[local-name()='file']/@name")) {
    if ($reference.Value -notin $payloads) {
        throw "Unexpected application-manifest payload: $($reference.Value). Do not edit the signed manifest."
    }
}

$dotnet = (Get-Command dotnet.exe -CommandType Application).Source
$wix = Join-Path $PSScriptRoot '.tools\wix.exe'
$runtimeDir = Join-Path $PSScriptRoot 'redist'
$outDir = Join-Path $PSScriptRoot 'out'
$staging = Join-Path $PSScriptRoot ('.build-' + [guid]::NewGuid().ToString('N'))
$msi = Join-Path $staging 'VietSpell-Phase2.msi'
$setup = Join-Path $staging 'VietSpell-Phase2-Setup.exe'
$inspect = Join-Path $staging 'extracted'
$inspectBa = Join-Path $staging 'extracted-ba'

Push-Location -LiteralPath $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath $wix -PathType Leaf)) {
        Invoke-Checked $dotnet @('tool', 'install', 'wix', '--version', $wixVersion, '--tool-path', (Split-Path -Parent $wix))
    }
    $reportedVersion = (& $wix --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $reportedVersion -notmatch ('^' + [regex]::Escape($wixVersion) + '(?:\+|$)')) {
        throw "Expected WiX $wixVersion, got '$reportedVersion'. Use .NET SDK 8 x64 or newer and this kit's own .tools folder."
    }
    foreach ($extension in $extensions) {
        $extensionRef = "$extension/$wixVersion"
        $status = (& $wix extension list $extensionRef | Out-String).Trim()
        if ($LASTEXITCODE -ne 0 -or $status -ne "$extension $wixVersion") {
            Invoke-Checked $wix @('extension', 'add', $extensionRef)
        }
    }

    New-Item -ItemType Directory -Force -Path $runtimeDir, $staging | Out-Null
    foreach ($name in $redists.Keys) {
        $file = Join-Path $runtimeDir $name
        $minimumSize = if ($name -like 'ndp48-*') { 100MB } else { 30MB }
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
            $download = Join-Path $staging $name
            Invoke-WebRequest -UseBasicParsing -Uri $redists[$name] -OutFile $download
            Assert-MicrosoftExecutable $download $minimumSize
            Move-Item -LiteralPath $download -Destination $file
        } else {
            Assert-MicrosoftExecutable $file $minimumSize
        }
        Get-FileHash -LiteralPath $file -Algorithm SHA256
    }

    Invoke-Checked $wix @('build', '-arch', 'x64', '-b', $release, '-o', $msi, 'AddIn.wxs')
    # The x86 launcher can display the platform rejection even on x86 Windows.
    Invoke-Checked $wix @('build', '-arch', 'x86', '-ext', "$($extensions[0])/$wixVersion", '-ext', "$($extensions[1])/$wixVersion", '-b', $runtimeDir, '-b', $staging, '-o', $setup, 'Bundle.wxs')
    # In WiX 5, passing -oba alongside -o preserves original payload filenames inside WixAttachedContainer.
    Invoke-Checked $wix @('burn', 'extract', $setup, '-o', $inspect, '-oba', $inspectBa)

    foreach ($original in @($msi; foreach ($name in $redists.Keys) { Join-Path $runtimeDir $name })) {
        $matches = @(Get-ChildItem -LiteralPath $inspect -Recurse -File -Filter (Split-Path -Leaf $original))
        if ($matches.Count -ne 1 -or (Get-FileHash -LiteralPath $matches[0].FullName).Hash -ne (Get-FileHash -LiteralPath $original).Hash) {
            throw "Payload is not embedded byte-for-byte in Setup: $original"
        }
    }

    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $output = Join-Path $outDir 'VietSpell-Phase2-Setup.exe'
    Copy-Item -LiteralPath $setup -Destination $output -Force
    Get-FileHash -LiteralPath $output -Algorithm SHA256
    Write-Host "Setup created: $output"
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $staging -PathType Container) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}

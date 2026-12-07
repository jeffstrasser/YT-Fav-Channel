[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateRange(1, 65534)]
    [int]$ReleaseNumber,
    [string]$ArchiveDirectory,
    [string]$OutputDirectory,
    [string]$CompilerPath,
    [string]$CertificateThumbprint,
    [string]$SignToolPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $ArchiveDirectory) { $ArchiveDirectory = Join-Path $root 'artifacts' }
$ArchiveDirectory = (Resolve-Path $ArchiveDirectory).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "artifacts\installers\$ReleaseNumber" }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path $OutputDirectory) {
    throw "Use a fresh output directory to avoid stale installer contents: $OutputDirectory"
}
if (-not $CompilerPath) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $CompilerPath = $command.Source }
    else {
        $candidates = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        )
        if (${env:ProgramFiles(x86)}) {
            $candidates += Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
        }
        $CompilerPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    }
}
if (-not $CompilerPath -or -not (Test-Path $CompilerPath)) {
    throw 'Install Inno Setup 6.7 or later, or pass -CompilerPath pointing to ISCC.exe.'
}
$CompilerPath = (Resolve-Path $CompilerPath).Path
if ($SignToolPath -and -not $CertificateThumbprint) {
    throw 'CertificateThumbprint is required when SignToolPath is supplied.'
}
if ($CertificateThumbprint) {
    . (Join-Path $PSScriptRoot 'Signing.ps1')
    $certificate = Get-SigningCertificate $CertificateThumbprint
    if (-not $SignToolPath) {
        $tool = Get-Command signtool.exe -ErrorAction SilentlyContinue
        if ($tool) { $SignToolPath = $tool.Source }
    }
    if (-not $SignToolPath) { throw 'Provide -SignToolPath to Windows SDK signtool.exe.' }
    $SignToolPath = (Resolve-Path $SignToolPath).Path
}
$checksums = @{}
foreach ($line in Get-Content (Join-Path $ArchiveDirectory "SHA256SUMS-$ReleaseNumber.txt")) {
    if ($line -notmatch '^([a-fA-F0-9]{64})  ([A-Za-z0-9.-]+)$' -or $checksums.ContainsKey($Matches[2])) {
        throw 'Invalid or duplicate release checksum entry.'
    }
    $checksums[$Matches[2]] = $Matches[1]
}
$architectures = @('x64', 'arm64', 'x86')
foreach ($architecture in $architectures) {
    $name = "cnbc-tv-$ReleaseNumber-win-$architecture.zip"
    if (-not $checksums.ContainsKey($name) -or
        (Get-FileHash (Join-Path $ArchiveDirectory $name) -Algorithm SHA256).Hash -ne $checksums[$name]) {
        throw "Release archive checksum mismatch or missing checksum: $name"
    }
}

function Assert-NativeArchitecture([string]$Path, [int]$Expected) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $offset = [BitConverter]::ToInt32($bytes, 0x3c)
    if ([BitConverter]::ToUInt32($bytes, $offset) -ne 0x4550 -or
        [BitConverter]::ToUInt16($bytes, $offset + 4) -ne $Expected) {
        throw "Incorrect release binary architecture: $Path"
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$machines = @{ x64 = 0x8664; arm64 = 0xAA64; x86 = 0x014c }
foreach ($architecture in $architectures) {
    $stage = Join-Path $OutputDirectory "payload\$architecture"
    [IO.Compression.ZipFile]::ExtractToDirectory(
        (Join-Path $ArchiveDirectory "cnbc-tv-$ReleaseNumber-win-$architecture.zip"), $stage)
    foreach ($file in @('CnbcTv.exe', 'coreclr.dll', 'WebView2Loader.dll',
        'UpdateHelper\CnbcTv.Updater.exe', 'UpdateHelper\coreclr.dll')) {
        Assert-NativeArchitecture (Join-Path $stage $file) $machines[$architecture]
    }
    $version = (Get-Item (Join-Path $stage 'CnbcTv.exe')).VersionInfo
    if ($version.FileVersion -ne "$ReleaseNumber.0.0.0" -or $version.ProductVersion -ne "$ReleaseNumber") {
        throw "Payload version does not match release $ReleaseNumber."
    }
    $runtime = Get-Content (Join-Path $stage 'CnbcTv.runtimeconfig.json') -Raw | ConvertFrom-Json
    if (-not $runtime.runtimeOptions.includedFrameworks -or (Test-Path (Join-Path $stage 'AppxManifest.xml'))) {
        throw 'Installers require self-contained portable release payloads.'
    }
    $helperRuntime = Get-Content (Join-Path $stage 'UpdateHelper\CnbcTv.Updater.runtimeconfig.json') -Raw | ConvertFrom-Json
    if (-not $helperRuntime.runtimeOptions.includedFrameworks) {
        throw 'The update helper must include its own runtime.'
    }
    foreach ($file in @('UpdateHelper\CnbcTv.Updater.exe', 'UpdateHelper\CnbcTv.Updater.dll')) {
        $helperVersion = (Get-Item (Join-Path $stage $file)).VersionInfo
        if ($helperVersion.FileVersion -ne "$ReleaseNumber.0.0.0" -or $helperVersion.ProductVersion -ne "$ReleaseNumber") {
            throw "Update helper version does not match release $ReleaseNumber."
        }
    }
    if ($CertificateThumbprint) {
        foreach ($file in @('CnbcTv.exe', 'CnbcTv.dll',
            'UpdateHelper\CnbcTv.Updater.exe', 'UpdateHelper\CnbcTv.Updater.dll')) {
            Invoke-FileSigning (Join-Path $stage $file) $CertificateThumbprint $SignToolPath
        }
    }
}
$payloadRoot = Join-Path $OutputDirectory 'payload'
$signingArguments = @()
if ($CertificateThumbprint) {
    function Quote-Inno([string]$Value) {
        if ($Value.Contains('"')) { throw 'Quotes in signing tool paths are not supported.' }
        return '$q' + $Value.Replace('$', '$$') + '$q'
    }
    $powershell = Join-Path $PSHOME 'powershell.exe'
    if (-not (Test-Path $powershell)) { $powershell = Join-Path $PSHOME 'pwsh.exe' }
    $command = (Quote-Inno $powershell) + ' -NoProfile -NonInteractive -ExecutionPolicy Bypass -File ' +
        (Quote-Inno (Join-Path $PSScriptRoot 'Sign-File.ps1')) + ' -CertificateThumbprint ' +
        $CertificateThumbprint + ' -SignToolPath ' + (Quote-Inno $SignToolPath) + ' -Path $f'
    $signingArguments = @('/DPrivateSigning', "/SFuzzyDoodle=$command")
}
& $CompilerPath @signingArguments /Qp "/DReleaseNumber=$ReleaseNumber" "/DPayloadDir=$payloadRoot" `
    "/DInstallerOutput=$OutputDirectory" (Join-Path $PSScriptRoot 'CnbcTv.iss')
if ($LASTEXITCODE -ne 0) { throw 'Universal installer compilation failed.' }
$name = "cnbc-tv-$ReleaseNumber-setup.exe"
$installer = Get-Item (Join-Path $OutputDirectory $name)
Assert-NativeArchitecture $installer.FullName 0x014c
if ($installer.VersionInfo.FileVersion.Trim() -ne "$ReleaseNumber.0.0.0" -or
    $installer.VersionInfo.ProductVersion.Trim() -ne "$ReleaseNumber") {
    throw 'Installer version mismatch.'
}
if ($CertificateThumbprint) {
    Assert-FileSignature $installer.FullName $CertificateThumbprint
    Export-Certificate -Cert $certificate -FilePath (Join-Path $OutputDirectory 'FuzzyDoodle-Software.cer') | Out-Null
    $archives = New-Item (Join-Path $OutputDirectory 'signed-archives') -ItemType Directory
    $archiveHashes = foreach ($architecture in $architectures) {
        $archiveName = "cnbc-tv-$ReleaseNumber-win-$architecture.zip"
        $archivePath = Join-Path $archives.FullName $archiveName
        [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $payloadRoot $architecture), $archivePath)
        '{0}  {1}' -f (Get-FileHash $archivePath -Algorithm SHA256).Hash.ToLowerInvariant(), $archiveName
    }
    [IO.File]::WriteAllLines((Join-Path $archives.FullName "SHA256SUMS-$ReleaseNumber.txt"),
        [string[]]$archiveHashes, [Text.UTF8Encoding]::new($false))
}
$hashLine = '{0}  {1}' -f (Get-FileHash $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $name
[IO.File]::WriteAllLines((Join-Path $OutputDirectory "SHA256SUMS-$ReleaseNumber-installer.txt"),
    [string[]]@($hashLine), [Text.UTF8Encoding]::new($false))
$signingState = if ($CertificateThumbprint) { 'Privately signed and timestamped' } else { 'Unsigned' }
Write-Output "$signingState universal per-user installer created: $($installer.FullName)"

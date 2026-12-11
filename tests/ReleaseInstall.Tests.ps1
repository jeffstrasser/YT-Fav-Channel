[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CandidateDirectory,
    [Parameter(Mandatory = $true)][string]$PreviousDirectory,
    [Parameter(Mandatory = $true)][ValidateSet('x64', 'arm64')][string]$Architecture,
    [Parameter(Mandatory = $true)][version]$Version,
    [Parameter(Mandatory = $true)][version]$PreviousVersion
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:DISPOSABLE_RELEASE_VALIDATION -ne 'true') {
    throw 'This destructive installation test is restricted to disposable GitHub-hosted workflow jobs.'
}
if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -ine $Architecture) {
    throw 'The test requires the native operating-system architecture, not process emulation.'
}
$root = Split-Path $PSScriptRoot -Parent
$results = Join-Path $root 'artifacts\validation-results'
[void](New-Item $results -ItemType Directory -Force)
$testRoot = Join-Path $env:RUNNER_TEMP ('FavoriteChannelTV-' + [guid]::NewGuid().ToString('N'))
[void](New-Item $testRoot -ItemType Directory)
$installation = Join-Path $testRoot 'Installed app'
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CnbcTv.Desktop_is1'
if (Test-Path $registration) { throw 'An existing installation must not be overwritten by this test.' }
Add-Type -Path (Join-Path $root 'src\CnbcTv\InstallerSignature.cs') -CompilerOptions '/define:NET8_0_OR_GREATER'
$candidate = (Resolve-Path $CandidateDirectory).Path
$previous = @(Get-ChildItem (Resolve-Path $PreviousDirectory).Path -Filter '*-setup.exe')
if ($previous.Count -ne 1) { throw 'Expected exactly one previous installer.' }
$setup = @(Get-ChildItem $candidate -Filter 'favorite-channel-tv-*-setup.exe')
if ($setup.Count -ne 1) { throw 'Expected exactly one candidate installer.' }
$setup = $setup[0].FullName
$machine = @{ x64 = 0x8664; arm64 = 0xAA64 }[$Architecture]
$checks = [Collections.Generic.List[string]]::new()
$startedApp = $null
$expectedChannelPage = 'https://tv.youtube.com/browse/UCt2MuFmGBgGOB3yPBRekSCg'
$expectedFavoriteName = $null

function Assert-Pe([string]$Path, [int]$Machine) {
    $stream = [IO.File]::OpenRead($Path)
    $reader = [IO.BinaryReader]::new($stream)
    try {
        $stream.Position = 0x3c
        $offset = $reader.ReadInt32()
        $stream.Position = $offset
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne $Machine) {
            throw "Wrong native binary architecture: $Path"
        }
    } finally { $reader.Dispose() }
}

function Assert-SignedVersion([string]$Path, [version]$Expected) {
    [CnbcTv.InstallerSignature]::Verify($Path)
    $actual = [Diagnostics.FileVersionInfo]::GetVersionInfo($Path).FileVersion.Trim()
    if ([version]$actual -ne $Expected) { throw "Wrong version: $Path ($actual)" }
}

function Invoke-Setup([string]$Path, [string]$Name, [switch]$Uninstall) {
    $start = [Diagnostics.ProcessStartInfo]::new($Path)
    $start.UseShellExecute = $false
    foreach ($argument in @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/LOG=$(Join-Path $results ($Name + '.log'))")) {
        $start.ArgumentList.Add($argument)
    }
    if (-not $Uninstall) { $start.ArgumentList.Add("/DIR=$installation") }
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (-not $process.WaitForExit(300000)) {
            Stop-Process -Id $process.Id -Force
            throw "$Name timed out."
        }
        if ($process.ExitCode -ne 0) { throw "$Name failed with exit code $($process.ExitCode)." }
    } finally { $process.Dispose() }
}

function Assert-Settings {
    $settings = Get-Content (Join-Path $settingsDirectory 'settings.json') -Raw | ConvertFrom-Json
    $favorite = $settings.PSObject.Properties['FavoriteChannelName']
    $actualFavoriteName = $null
    if ($null -ne $favorite) { $actualFavoriteName = $favorite.Value }
    if (-not $settings.UserMuted -or $settings.AlwaysOnTop -or $settings.Version -ne 1 -or
        $settings.ChannelPage -ne $expectedChannelPage -or $actualFavoriteName -cne $expectedFavoriteName) {
        throw 'User preferences were not preserved.'
    }
    if ((Get-Content $sentinel -Raw) -ne 'preserve-this-profile') {
        throw 'The existing browser profile marker was not preserved.'
    }
}

function Get-Uninstaller {
    $command = (Get-ItemProperty -LiteralPath $registration -Name UninstallString).UninstallString
    if ($command -notmatch '^"(.+\\unins[0-9]{3}\.exe)"$') { throw 'Unexpected registered uninstall command.' }
    $path = $Matches[1]
    if ([IO.Path]::GetDirectoryName($path) -ine $installation) { throw 'Registered uninstaller is outside the tested installation.' }
    [CnbcTv.InstallerSignature]::Verify($path)
    return $path
}

function Test-App([string]$Path, [string]$ExpectedTitle = '') {
    $start = [Diagnostics.ProcessStartInfo]::new($Path)
    $start.WorkingDirectory = Split-Path $Path -Parent
    $start.UseShellExecute = $false
    $script:startedApp = [Diagnostics.Process]::Start($start)
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    $browser = $false
    do {
        $script:startedApp.Refresh()
        if ($script:startedApp.HasExited) { throw "Application exited during startup: $Path" }
        $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $($script:startedApp.Id)")
        $browser = @($children | Where-Object { $_.Name -ieq 'msedgewebview2.exe' }).Count -gt 0
        if ($script:startedApp.MainWindowHandle -ne [IntPtr]::Zero -and $browser) { break }
        Start-Sleep -Seconds 1
    } while ([DateTime]::UtcNow -lt $deadline)
    if ($script:startedApp.MainWindowHandle -eq [IntPtr]::Zero -or -not $browser) {
        throw 'The application window and WebView2 browser did not initialize.'
    }
    Start-Sleep -Seconds 8
    $script:startedApp.Refresh()
    if ($script:startedApp.HasExited -or -not $script:startedApp.Responding) { throw 'The app failed its startup smoke check.' }
    if ($ExpectedTitle -and $script:startedApp.MainWindowTitle -cne $ExpectedTitle) {
        throw "Unexpected startup title: $($script:startedApp.MainWindowTitle)"
    }
    if (-not $script:startedApp.CloseMainWindow() -or -not $script:startedApp.WaitForExit(30000)) {
        throw 'The application did not close normally.'
    }
    $script:startedApp.Dispose()
    $script:startedApp = $null
}

try {
    foreach ($file in @($setup, $previous[0].FullName)) {
        [CnbcTv.InstallerSignature]::Verify($file)
        Assert-Pe $file 0x014c
    }
    Assert-SignedVersion $setup $Version
    Assert-SignedVersion $previous[0].FullName $PreviousVersion
    $verifiedHashes = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($checksum in @(Get-ChildItem $candidate -Filter 'SHA256SUMS-*.txt')) {
        foreach ($line in Get-Content $checksum.FullName) {
            if ($line -notmatch '^([a-fA-F0-9]{64})  ([A-Za-z0-9.-]+)$') { throw 'Malformed candidate checksum.' }
            $expected = $Matches[1]; $name = $Matches[2]
            $path = Join-Path $candidate $name
            if (Test-Path $path) {
                if (-not $verifiedHashes.Add($name) -or (Get-FileHash $path -Algorithm SHA256).Hash -ine $expected) {
                    throw "Candidate checksum mismatch or duplicate: $name"
                }
            }
        }
    }
    $checks.Add('Candidate and previous installers have the pinned publisher, expected version and x86 bootstrapper.')
    $portable = Join-Path $testRoot 'Portable'
    $archives = @(Get-ChildItem $candidate -Filter "*-win-$Architecture.zip")
    if ($archives.Count -ne 1) { throw 'Missing architecture-specific candidate ZIP.' }
    if (-not $verifiedHashes.Contains([IO.Path]::GetFileName($setup)) -or -not $verifiedHashes.Contains($archives[0].Name)) {
        throw 'Candidate installer or ZIP checksum is missing.'
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($archives[0].FullName, $portable)
    foreach ($name in @('FavoriteChannelTV.exe', 'coreclr.dll', 'WebView2Loader.dll')) {
        Assert-Pe (Join-Path $portable $name) $machine
    }
    foreach ($name in @('FavoriteChannelTV.exe', 'FavoriteChannelTV.dll')) {
        Assert-SignedVersion (Join-Path $portable $name) $Version
    }
    $settingsDirectory = Join-Path $env:LOCALAPPDATA 'CnbcTv'
    [void](New-Item (Join-Path $settingsDirectory 'WebView2Probe') -ItemType Directory -Force)
    $sentinel = Join-Path $settingsDirectory 'WebView2Probe\release-validation-sentinel.txt'
    [IO.File]::WriteAllText($sentinel, 'preserve-this-profile')
    @{ Version = 1; UserMuted = $true; AlwaysOnTop = $false; ChannelPage = $expectedChannelPage; Bounds = $null } |
        ConvertTo-Json | Set-Content (Join-Path $settingsDirectory 'settings.json') -Encoding UTF8

    Invoke-Setup $previous[0].FullName 'install-previous'
    $oldName = if ($PreviousVersion -ge [version]'11.0.0.0') { 'FavoriteChannelTV.exe' } else { 'CnbcTv.exe' }
    $oldApp = Join-Path $installation $oldName
    Assert-Pe $oldApp $machine
    Assert-SignedVersion $oldApp $PreviousVersion
    Test-App $oldApp
    Assert-Settings
    $checks.Add('Previous release installs its native payload, opens a responsive window and initializes WebView2.')

    Invoke-Setup $setup 'upgrade-candidate'
    Assert-Settings
    $app = Join-Path $installation 'FavoriteChannelTV.exe'
    foreach ($name in @('FavoriteChannelTV.exe', 'coreclr.dll', 'WebView2Loader.dll')) {
        Assert-Pe (Join-Path $installation $name) $machine
    }
    foreach ($name in @('FavoriteChannelTV.exe', 'FavoriteChannelTV.dll')) {
        Assert-SignedVersion (Join-Path $installation $name) $Version
        if ((Get-FileHash (Join-Path $installation $name)).Hash -ne (Get-FileHash (Join-Path $portable $name)).Hash) {
            throw 'The installer selected a different payload from the signed native ZIP.'
        }
    }
    if ((Get-ChildItem $installation -Recurse -File | Where-Object { $_.Name -match 'cnbc|updater|\.ps1$' }) -or
        (Test-Path (Join-Path $installation 'UpdateHelper'))) { throw 'Legacy binaries or an update helper remain installed.' }
    $expectedFavoriteName = 'CNBC'
    Test-App $app 'Favorite TV - CNBC'
    Assert-Settings
    $checks.Add('Upgrade preserves settings/profile, installs the exact signed native payload and launches with WebView2.')

    $savedSettings = Get-Content (Join-Path $settingsDirectory 'settings.json') -Raw | ConvertFrom-Json
    $savedSettings | Add-Member -NotePropertyName ChannelPage -NotePropertyValue 'https://tv.youtube.com/browse/UC123' -Force
    $savedSettings | Add-Member -NotePropertyName FavoriteChannelName -NotePropertyValue 'ESPN' -Force
    $savedSettings | Add-Member -NotePropertyName FavoriteChannelNameVersion -NotePropertyValue 1 -Force
    $savedSettings | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $settingsDirectory 'settings.json') -Encoding UTF8
    Test-App $app 'Favorite TV - CNBC'
    Assert-Settings
    $checks.Add('A legacy favorite is replaced by fixed CNBC startup and title while other preferences survive a normal close.')

    Invoke-Setup (Get-Uninstaller) 'uninstall-candidate' -Uninstall
    if ((Test-Path $app) -or (Test-Path $registration)) { throw 'Uninstall left the app executable or registration behind.' }
    Assert-Settings
    $checks.Add('Uninstall removes the app and registration while preserving settings and browser data.')

    $installation = Join-Path $testRoot 'Standalone app'
    $app = Join-Path $installation 'FavoriteChannelTV.exe'
    if (Test-Path $installation) { throw 'The standalone installation must start in a fresh directory.' }
    Invoke-Setup $setup 'install-candidate'
    Assert-Pe $app $machine
    Assert-SignedVersion $app $Version
    Test-App $app 'Favorite TV - CNBC'
    $checks.Add('A standalone candidate installation and native launch succeed.')
    Invoke-Setup (Get-Uninstaller) 'uninstall-standalone' -Uninstall
    if ((Test-Path $app) -or (Test-Path $registration)) { throw 'Standalone uninstall was incomplete.' }
    Assert-Settings
    $checks.Add('Standalone uninstall preserves user data.')
    [ordered]@{
        Architecture = $Architecture; Version = $Version.ToString(4); SourceRevision = $env:GITHUB_SHA
        Success = $true; Checks = $checks.ToArray(); SecuritySettingsChanged = $false
        Limitations = @('No signed-in YouTube TV playback or live meeting UI verification.', 'Hosted-runner security configuration is not the user organization policy.')
    } | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $results 'installation.json') -Encoding UTF8
    $checks | ForEach-Object { Write-Output "PASS: $_" }
}
catch {
    [ordered]@{
        Architecture = $Architecture; Version = $Version.ToString(4); SourceRevision = $env:GITHUB_SHA
        Success = $false; CompletedChecks = $checks.ToArray(); Error = $_.Exception.ToString()
    } | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $results 'installation.json') -Encoding UTF8
    throw
}
finally {
    if ($script:startedApp) {
        $script:startedApp.Refresh()
        if (-not $script:startedApp.HasExited) { Stop-Process -Id $script:startedApp.Id -Force }
        $script:startedApp.Dispose()
    }
}

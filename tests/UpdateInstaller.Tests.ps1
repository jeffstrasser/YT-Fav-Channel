[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SignedInstaller,
    [Parameter(Mandatory = $true)][string]$SignedAppDirectory,
    [Parameter(Mandatory = $true)][version]$Version
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fixture = Join-Path $root ('artifacts\update handoff test ' + [guid]::NewGuid().ToString('N'))
[void](New-Item $fixture -ItemType Directory)
$readyName = 'Local\CnbcTv.UpdateTest.' + [guid]::NewGuid().ToString('N')
$ready = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::ManualReset, $readyName)
$installer = (Resolve-Path $SignedInstaller).Path
$appDirectory = (Resolve-Path $SignedAppDirectory).Path
$testState = [pscustomobject]@{ Parent = $null; SetupCalled = $false; RestartCalled = $false; SetupExitCode = 0 }

# Test the real helper and verifier while intercepting installation and app launch.
function Start-Process {
    param([string]$FilePath, [string]$ArgumentList, [switch]$PassThru, [switch]$Wait, [string]$WorkingDirectory)
    if ($FilePath -eq $installer) {
        $testState.Parent.Refresh()
        if (-not $testState.Parent.HasExited) { throw 'Setup started before the app exited.' }
        if (-not $Wait -or $ArgumentList -notlike '*/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-*') {
            throw 'Setup did not receive the silent, no-reboot handoff.'
        }
        $testState.SetupCalled = $true
        return [pscustomobject]@{ ExitCode = $testState.SetupExitCode }
    }
    if ($FilePath -ne (Join-Path $appDirectory 'CnbcTv.exe') -or -not $testState.SetupCalled) {
        throw 'Unexpected app restart request.'
    }
    $testState.RestartCalled = $true
    return [pscustomobject]@{ Id = 0 }
}

function Get-ItemProperty {
    param([string]$Path)
    if ($Path -ne 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CnbcTv.Desktop_is1') {
        throw 'Unexpected installed-app lookup.'
    }
    return [pscustomobject]@{ InstallLocation = $appDirectory }
}

try {
    Copy-Item (Join-Path $root 'src\CnbcTv\InstallerSignature.cs') $fixture
    Copy-Item (Join-Path $root 'src\CnbcTv\Install-Update.ps1') $fixture
    $command = '$event = [Threading.EventWaitHandle]::OpenExisting("' + $readyName + '"); ' +
        'if (-not $event.WaitOne(90000)) { exit 1 }; $event.Dispose(); Start-Sleep -Seconds 1'
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $testState.Parent = Microsoft.PowerShell.Management\Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') `
        -ArgumentList "-NoProfile -NonInteractive -EncodedCommand $encoded" -PassThru -WindowStyle Hidden
    $hash = (Get-FileHash $installer -Algorithm SHA256).Hash
    & (Join-Path $fixture 'Install-Update.ps1') -ParentId $testState.Parent.Id -InstallerPath $installer `
        -ExpectedHash $hash -ExpectedVersion $Version.ToString(4) -ReadyEvent $readyName -NoErrorDialog
    if (-not $testState.SetupCalled -or -not $testState.RestartCalled -or -not $ready.WaitOne(0)) {
        throw 'The verified handoff, parent wait, installation or restart step did not complete.'
    }
    $testState.SetupCalled = $false
    $testState.RestartCalled = $false
    try {
        & (Join-Path $fixture 'Install-Update.ps1') -ParentId $PID -InstallerPath $installer `
            -ExpectedHash ('0' * 64) -ExpectedVersion $Version.ToString(4) -ReadyEvent $readyName -NoErrorDialog
        throw 'Modified download was accepted.'
    }
    catch {
        if ($_.Exception.Message -notlike '*installer changed before installation*') { throw }
    }
    if ($testState.SetupCalled -or $testState.RestartCalled) { throw 'Rejected download was executed.' }

    $testState.Parent.Dispose()
    [void]$ready.Reset()
    $testState.Parent = Microsoft.PowerShell.Management\Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') `
        -ArgumentList "-NoProfile -NonInteractive -EncodedCommand $encoded" -PassThru -WindowStyle Hidden
    $testState.SetupExitCode = 17
    try {
        & (Join-Path $fixture 'Install-Update.ps1') -ParentId $testState.Parent.Id -InstallerPath $installer `
            -ExpectedHash $hash -ExpectedVersion $Version.ToString(4) -ReadyEvent $readyName -NoErrorDialog
        throw 'Failed Setup was reported as successful.'
    }
    catch {
        if ($_.Exception.Message -notlike '*Setup failed with exit code 17*') { throw }
    }
    if (-not $testState.SetupCalled -or $testState.RestartCalled) { throw 'Failed Setup restarted the app or was not executed.' }
    Write-Output 'Update helper passed: real signature/digest/version checks, parent-exit handshake, silent Setup and restart, changed-download rejection and failed-Setup reporting without restart. Setup and app launch were intercepted; no installation was changed.'
}
finally {
    if ($testState.Parent) {
        $testState.Parent.Refresh()
        if (-not $testState.Parent.HasExited) { Stop-Process -Id $testState.Parent.Id -Force }
        $testState.Parent.Dispose()
    }
    $ready.Dispose()
    foreach ($name in @('InstallerSignature.cs', 'Install-Update.ps1', 'update.log')) {
        $file = Join-Path $fixture $name
        if (Test-Path $file) { Remove-Item -LiteralPath $file }
    }
    if (Test-Path $fixture) { Remove-Item -LiteralPath $fixture }
}

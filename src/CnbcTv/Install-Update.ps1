param(
    [Parameter(Mandatory = $true)][int]$ParentId,
    [Parameter(Mandatory = $true)][string]$InstallerPath,
    [Parameter(Mandatory = $true)][string]$ExpectedHash,
    [Parameter(Mandatory = $true)][string]$ExpectedVersion,
    [Parameter(Mandatory = $true)][string]$ReadyEvent,
    [switch]$NoErrorDialog
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$log = Join-Path $PSScriptRoot 'update.log'
$installerLock = $null
try {
    Add-Type -AssemblyName PresentationFramework
    $verifier = Join-Path $PSScriptRoot 'InstallerSignature.cs'
    if ($PSVersionTable.PSEdition -eq 'Desktop') {
        # Do not let CodeDOM resolve System.dll from a self-contained .NET app folder.
        Add-Type -Path $verifier -ReferencedAssemblies ([IO.InvalidDataException].Assembly.Location)
    }
    else {
        Add-Type -Path $verifier
    }
    $installerLock = [IO.File]::Open($InstallerPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    if ($ExpectedHash -notmatch '^[0-9a-fA-F]{64}$' -or
        (Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256).Hash -ne $ExpectedHash) {
        throw 'The downloaded installer changed before installation.'
    }
    [CnbcTv.InstallerSignature]::Verify($InstallerPath)
    if ([version](Get-Item -LiteralPath $InstallerPath).VersionInfo.FileVersion.Trim() -ne [version]$ExpectedVersion) {
        throw 'The signed installer version does not match the requested update.'
    }
    $parent = $null
    try { $parent = [Diagnostics.Process]::GetProcessById($ParentId) }
    catch [ArgumentException] { throw 'CNBC TV exited before the update handoff was ready. Run Setup manually.' }
    try {
        $ready = [Threading.EventWaitHandle]::OpenExisting($ReadyEvent)
        try { [void]$ready.Set() }
        finally { $ready.Dispose() }
        if (-not $parent.WaitForExit(60000)) {
            throw 'CNBC TV did not close within one minute. No update was installed.'
        }
    }
    finally { $parent.Dispose() }

    $setupLog = Join-Path $PSScriptRoot 'setup.log'
    $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LOG="' + $setupLog + '"'
    $setup = Start-Process -FilePath $InstallerPath -ArgumentList $arguments -PassThru -Wait
    if ($setup.ExitCode -ne 0) {
        throw "Setup failed with exit code $($setup.ExitCode). See $setupLog. Restart CNBC TV manually."
    }
    $registration = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CnbcTv.Desktop_is1'
    $app = Join-Path $registration.InstallLocation 'CnbcTv.exe'
    [CnbcTv.InstallerSignature]::Verify($app)
    if ([version](Get-Item -LiteralPath $app).VersionInfo.FileVersion -ne [version]$ExpectedVersion) {
        throw 'The installed app version does not match the update. Restart CNBC TV manually.'
    }
    [void](Start-Process -FilePath $app -WorkingDirectory $registration.InstallLocation -PassThru)
    'Update completed and the installed app was started.' | Set-Content -LiteralPath $log
}
catch {
    $message = "CNBC TV update failed: $($_.Exception.Message)"
    $message | Set-Content -LiteralPath $log
    if ($NoErrorDialog) { throw $message }
    Add-Type -AssemblyName PresentationFramework
    [void][Windows.MessageBox]::Show("$message`n`nDetails: $log", 'CNBC TV update', 'OK', 'Error')
    exit 1
}
finally {
    if ($installerLock) { $installerLock.Dispose() }
}

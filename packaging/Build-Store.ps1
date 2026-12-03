[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$IdentityName,
    [Parameter(Mandatory = $true)]
    [string]$Publisher,
    [Parameter(Mandatory = $true)]
    [string]$PublisherDisplayName,
    [Parameter(Mandatory = $true)]
    [string]$PackageVersion,
    [string]$DisplayName = 'CNBC TV',
    [string]$WindowsSdkBin,
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

foreach ($value in @($IdentityName, $Publisher, $PublisherDisplayName, $DisplayName)) {
    if ([string]::IsNullOrWhiteSpace($value) -or $value -match 'REPLACE_WITH|[<>]') {
        throw 'Provide real Partner Center identity and display values, not placeholders.'
    }
}
if ($IdentityName -notmatch '^[A-Za-z0-9.-]{3,50}$' -or $IdentityName -match '^(Microsoft|Windows)(\.|$)') {
    throw 'IdentityName must be the 3-50 character package identity assigned by Partner Center.'
}
if ($Publisher -notmatch '^CN=') {
    throw 'Publisher must be the exact CN=... distinguished name assigned by Partner Center.'
}
if ($PackageVersion -notmatch '^[1-9][0-9]*\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.0$') {
    throw 'PackageVersion must have four numeric parts, a positive major version, and a final .0 reserved for the Store.'
}
$parts = $PackageVersion.Split('.')
foreach ($part in $parts) {
    $number = 0
    if (-not [int]::TryParse($part, [ref]$number) -or $number -gt 65534) {
        throw 'Every version component must be between 0 and 65534 to also fit .NET assembly metadata.'
    }
}

if (-not $WindowsSdkBin) {
    $command = Get-Command makeappx.exe -ErrorAction SilentlyContinue
    if ($command) {
        $WindowsSdkBin = Split-Path $command.Source
    }
    else {
        $programFiles = ${env:ProgramFiles(x86)}
        if (-not $programFiles) { $programFiles = $env:ProgramFiles }
        $sdkRoot = Join-Path $programFiles 'Windows Kits\10\bin'
        if (Test-Path $sdkRoot) {
            $toolArchitecture = if ([Environment]::Is64BitOperatingSystem) { 'x64' } else { 'x86' }
            $sdk = Get-ChildItem $sdkRoot -Directory |
                Where-Object { $_.Name -match '^10\.0\.\d+\.0$' } |
                Sort-Object { [version]$_.Name } -Descending |
                Where-Object { Test-Path (Join-Path $_.FullName "$toolArchitecture\makeappx.exe") } |
                Select-Object -First 1
            if ($sdk) {
                $WindowsSdkBin = Join-Path $sdk.FullName $toolArchitecture
            }
        }
    }
}
if (-not $WindowsSdkBin -or -not (Test-Path (Join-Path $WindowsSdkBin 'makeappx.exe'))) {
    throw 'Install Windows SDK packaging tools, or pass -WindowsSdkBin pointing to the directory containing makeappx.exe.'
}
$makeAppx = (Resolve-Path (Join-Path $WindowsSdkBin 'makeappx.exe')).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root "artifacts\store\$PackageVersion"
}
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path $OutputDirectory) {
    throw "Output directory already exists. Use a fresh directory to prevent stale package contents: $OutputDirectory"
}

function Assert-NativeArchitecture([string]$Path, [int]$Expected) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $offset = [BitConverter]::ToInt32($bytes, 0x3c)
    if ([BitConverter]::ToUInt32($bytes, $offset) -ne 0x4550 -or
        [BitConverter]::ToUInt16($bytes, $offset + 4) -ne $Expected) {
        throw "Unexpected native binary architecture: $Path"
    }
}

Add-Type -AssemblyName System.Drawing
$image = [Drawing.Image]::FromFile((Join-Path $root 'src\CnbcTv\Assets\CnbcTv.png'))
try {
    $packages = New-Item (Join-Path $OutputDirectory 'packages') -ItemType Directory -Force
    $assets = New-Item (Join-Path $OutputDirectory 'assets') -ItemType Directory
    $sizes = @{ StoreLogo = 50; Square44x44Logo = 44; Square150x150Logo = 150; StoreListingLogo = 300 }
    foreach ($name in $sizes.Keys) {
        $size = $sizes[$name]
        $bitmap = [Drawing.Bitmap]::new($size, $size)
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($image, 0, 0, $size, $size)
            }
            finally { $graphics.Dispose() }
            $bitmap.Save((Join-Path $assets.FullName "$name.png"), [Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $bitmap.Dispose() }
    }
}
finally { $image.Dispose() }

$project = Join-Path $root 'src\CnbcTv\CnbcTv.csproj'
dotnet test (Join-Path $root 'tests\CnbcTv.Tests\CnbcTv.Tests.csproj') --configuration Release --nologo --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }

$machines = @{ x64 = 0x8664; arm64 = 0xAA64; x86 = 0x014c }
foreach ($architecture in @('x64', 'arm64', 'x86')) {
    $stage = Join-Path $OutputDirectory "staging\$architecture"
    dotnet publish $project --configuration Release --runtime "win-$architecture" --self-contained true `
        --output $stage --nologo --verbosity minimal "-p:Version=$PackageVersion" `
        "-p:AssemblyVersion=$PackageVersion" "-p:FileVersion=$PackageVersion" `
        "-p:InformationalVersion=$PackageVersion" -p:IncludeSourceRevisionInInformationalVersion=false
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $architecture." }

    foreach ($file in @('CnbcTv.exe', 'coreclr.dll', 'WebView2Loader.dll')) {
        Assert-NativeArchitecture (Join-Path $stage $file) $machines[$architecture]
    }
    $version = (Get-Item (Join-Path $stage 'CnbcTv.exe')).VersionInfo
    if ($version.FileVersion -ne $PackageVersion -or $version.ProductVersion -ne $PackageVersion) {
        throw "Executable version does not match package version: $architecture"
    }
    $runtime = Get-Content (Join-Path $stage 'CnbcTv.runtimeconfig.json') -Raw | ConvertFrom-Json
    if (-not $runtime.runtimeOptions.includedFrameworks) {
        throw "Missing self-contained .NET runtime: $architecture"
    }

    $packageAssets = New-Item (Join-Path $stage 'Assets') -ItemType Directory -Force
    foreach ($name in @('StoreLogo', 'Square44x44Logo', 'Square150x150Logo')) {
        Copy-Item (Join-Path $assets.FullName "$name.png") $packageAssets.FullName
    }
    [xml]$manifest = Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw
    $ns = [Xml.XmlNamespaceManager]::new($manifest.NameTable)
    $ns.AddNamespace('m', $manifest.DocumentElement.NamespaceURI)
    $ns.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $identity = $manifest.SelectSingleNode('/m:Package/m:Identity', $ns)
    $identity.SetAttribute('Name', $IdentityName)
    $identity.SetAttribute('Publisher', $Publisher)
    $identity.SetAttribute('Version', $PackageVersion)
    $identity.SetAttribute('ProcessorArchitecture', $architecture)
    $manifest.SelectSingleNode('/m:Package/m:Properties/m:DisplayName', $ns).InnerText = $DisplayName
    $manifest.SelectSingleNode('/m:Package/m:Properties/m:PublisherDisplayName', $ns).InnerText = $PublisherDisplayName
    $manifest.SelectSingleNode('//uap:VisualElements', $ns).SetAttribute('DisplayName', $DisplayName)
    $manifest.Save((Join-Path $stage 'AppxManifest.xml'))

    $package = Join-Path $packages.FullName "CnbcTv-$PackageVersion-$architecture.msix"
    & $makeAppx pack /d $stage /p $package /h SHA256 /no
    if ($LASTEXITCODE -ne 0) { throw "MSIX validation/packaging failed for $architecture." }
}

$bundle = Join-Path $OutputDirectory "CnbcTv-$PackageVersion.msixbundle"
& $makeAppx bundle /d $packages.FullName /p $bundle /bv $PackageVersion /no
if ($LASTEXITCODE -ne 0) { throw 'MSIX bundle validation/packaging failed.' }
$hashLines = foreach ($file in @((Get-Item $bundle)) + @(Get-ChildItem $packages.FullName -Filter '*.msix')) {
    $relative = $file.FullName.Substring($OutputDirectory.Length + 1)
    '{0}  {1}' -f (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $relative
}
[IO.File]::WriteAllLines((Join-Path $OutputDirectory 'SHA256SUMS.txt'), [string[]]$hashLines, [Text.UTF8Encoding]::new($false))
Write-Output "Unsigned Store bundle created: $bundle"
Write-Output 'Not signed, installed, certified, or submitted. Complete packaging\STORE.md before publishing.'

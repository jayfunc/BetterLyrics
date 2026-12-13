<#
.SYNOPSIS
    Builds a BetterLyrics sideload package.

.DESCRIPTION
    Produces the same AppPackages/<name>_Test output as Visual Studio's "Create App Packages"
    sideload flow. The Release channel keeps the release identity. The Dev channel rewrites the
    package identity, display name, version and tile assets so it can be installed side by side
    with the release build for performance comparisons.

    The manifest is patched in place for the build and restored afterwards.

.PARAMETER Channel
    Release or Dev.

.PARAMETER Version
    Four-part MSIX version. The release workflow passes the tag version; the dev workflow
    passes <major>.<minor>.<run_number>.0.

.PARAMETER Platform
    Packaging platform (x64, x86 or ARM64).

.PARAMETER BundlePlatforms
    Architectures inside the bundle, separated by '|'. Defaults to x86|x64|arm64 for Release
    and x64 for Dev.

.PARAMETER PfxPath / PfxPassword
    Certificate used to sign the package. Required unless -SkipSigning is set.

.PARAMETER LastFmApiKey / LastFmSharedSecret
    Built-in Last.fm API credentials compiled into the package. Placeholders are used when omitted.

.PARAMETER OutputDirectory
    Folder that receives the zip, certificate, host manifest (BetterLyrics.WinUI3.deps.json)
    and build-result.json. Relative paths are resolved against the repository root.
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Dev')]
    [string]$Channel = 'Release',

    [Parameter(Mandatory)]
    [string]$Version,

    [ValidateSet('x64', 'x86', 'ARM64')]
    [string]$Platform = 'x64',

    [string]$BundlePlatforms,

    [string]$PfxPath,
    [string]$PfxPassword,

    [switch]$SkipSigning,

    [string]$DiscordAppId,

    [string]$LastFmApiKey,

    [string]$LastFmSharedSecret,

    [string]$OutputDirectory = 'artifacts',

    [string]$MSBuildPath,

    [switch]$SkipRestore
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$packageDir = Join-Path $repoRoot 'src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3 (Package)'
$wapproj = Join-Path $packageDir 'BetterLyrics.WinUI3 (Package).wapproj'
$manifestPath = Join-Path $packageDir 'Package.appxmanifest'

if (-not $BundlePlatforms) {
    $BundlePlatforms = if ($Channel -eq 'Dev') { 'x64' } else { 'x86|x64|arm64' }
}

if (-not [System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot $OutputDirectory
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

if (-not $SkipSigning) {
    if ([string]::IsNullOrWhiteSpace($PfxPath) -or -not (Test-Path -LiteralPath $PfxPath -PathType Leaf)) {
        throw 'PfxPath is required unless -SkipSigning is set.'
    }
    $PfxPath = [System.IO.Path]::GetFullPath($PfxPath)
}

function Normalize-MsixVersion([string]$value) {
    $value = $value.Trim()
    if ($value.StartsWith('v')) { $value = $value.Substring(1) }

    $parts = $value.Split('.')
    if ($parts.Count -lt 1 -or $parts.Count -gt 4) {
        throw "Version '$value' must have one to four numeric parts."
    }

    $numbers = New-Object System.Collections.Generic.List[int]
    foreach ($part in $parts) {
        $number = 0
        if (-not [int]::TryParse($part, [ref]$number) -or $number -lt 0 -or $number -gt 65535) {
            throw "Version part '$part' must be between 0 and 65535."
        }
        $numbers.Add($number)
    }

    while ($numbers.Count -lt 4) { $numbers.Add(0) }
    if (($numbers | Measure-Object -Sum).Sum -eq 0) {
        throw 'Version cannot be 0.0.0.0.'
    }

    return ($numbers -join '.')
}

function Update-AppxManifest([string]$path, [string]$channel, [string]$version) {
    [xml]$document = Get-Content -LiteralPath $path -Raw
    $namespaces = New-Object System.Xml.XmlNamespaceManager $document.NameTable
    $namespaces.AddNamespace('appx', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
    $namespaces.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $namespaces.AddNamespace('uap5', 'http://schemas.microsoft.com/appx/manifest/uap/windows10/5')

    function Get-RequiredNode([string]$xpath) {
        $node = $document.SelectSingleNode($xpath, $namespaces)
        if ($null -eq $node) { throw "Manifest node not found: $xpath" }
        return $node
    }

    $identity = Get-RequiredNode '/appx:Package/appx:Identity'
    $identity.SetAttribute('Version', $version)

    if ($channel -ne 'Dev') {
        $document.Save($path)
        return
    }

    $displayName = 'BetterLyrics (Dev)'
    $identity.SetAttribute('Name', '37412.BetterLyrics.Dev')

    (Get-RequiredNode '/appx:Package/appx:Properties/appx:DisplayName').InnerText = $displayName
    (Get-RequiredNode '/appx:Package/appx:Properties/appx:Logo').InnerText = 'Images\Dev\StoreLogo.png'

    $visualElements = Get-RequiredNode '/appx:Package/appx:Applications/appx:Application/uap:VisualElements'
    $visualElements.SetAttribute('DisplayName', $displayName)
    $visualElements.SetAttribute('Description', $displayName)
    $visualElements.SetAttribute('Square150x150Logo', 'Images\Dev\Square150x150Logo.png')
    $visualElements.SetAttribute('Square44x44Logo', 'Images\Dev\Square44x44Logo.png')

    $defaultTile = Get-RequiredNode '/appx:Package/appx:Applications/appx:Application/uap:VisualElements/uap:DefaultTile'
    $defaultTile.SetAttribute('Wide310x150Logo', 'Images\Dev\Wide310x150Logo.png')
    $defaultTile.SetAttribute('Square71x71Logo', 'Images\Dev\SmallTile.png')
    $defaultTile.SetAttribute('Square310x310Logo', 'Images\Dev\LargeTile.png')

    $splashScreen = Get-RequiredNode '/appx:Package/appx:Applications/appx:Application/uap:VisualElements/uap:SplashScreen'
    $splashScreen.SetAttribute('Image', 'Images\Dev\SplashScreen.png')

    $startupTask = Get-RequiredNode '/appx:Package/appx:Applications/appx:Application/appx:Extensions/uap5:Extension/uap5:StartupTask'
    $startupTask.SetAttribute('DisplayName', $displayName)

    $document.Save($path)
}

function Resolve-MSBuild {
    if ($MSBuildPath) {
        if (-not (Test-Path -LiteralPath $MSBuildPath -PathType Leaf)) {
            throw "MSBuild not found at '$MSBuildPath'."
        }
        return $MSBuildPath
    }

    $command = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $found = & $vswhere -latest -prerelease -requires Microsoft.Component.MSBuild `
            -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($found) { return $found }
    }

    throw 'MSBuild was not found. Install Visual Studio 2026 or pass -MSBuildPath.'
}

$Version = Normalize-MsixVersion $Version
$msbuild = Resolve-MSBuild

Write-Host "Channel: $Channel"
Write-Host "Version: $Version"
Write-Host "Bundle platforms: $BundlePlatforms"
Write-Host "Output: $OutputDirectory"

$storeAssociationPath = Join-Path $packageDir 'Package.StoreAssociation.xml'
$storeAssociationBackupPath = "$storeAssociationPath.dev-backup"
$manifestBackupPath = "$manifestPath.build-backup"

if (Test-Path -LiteralPath $storeAssociationBackupPath -PathType Leaf) {
    Move-Item -LiteralPath $storeAssociationBackupPath -Destination $storeAssociationPath -Force
}

if (Test-Path -LiteralPath $manifestBackupPath -PathType Leaf) {
    Move-Item -LiteralPath $manifestBackupPath -Destination $manifestPath -Force
    Write-Warning 'Restored Package.appxmanifest from an interrupted build.'
}

[xml]$sourceManifest = Get-Content -LiteralPath $manifestPath -Raw
if ($sourceManifest.Package.Identity.Name -like '*.Dev') {
    throw "Package.appxmanifest still has the dev identity from an interrupted build. Restore it with 'git checkout -- `"$manifestPath`"' and run again."
}

$manifestBackup = [System.IO.File]::ReadAllBytes($manifestPath)
[System.IO.File]::WriteAllBytes($manifestBackupPath, $manifestBackup)
$storeAssociationMoved = $false
$discordConstantsCreated = $false
$discordConstantsPath = Join-Path $repoRoot 'src/BetterLyrics.DotNet/BetterLyrics.Core/Constants/Discord.cs'
$lastFmConstantsCreated = $false
$lastFmConstantsPath = Join-Path $repoRoot 'src/BetterLyrics.DotNet/BetterLyrics.Core/Constants/LastFM.cs'

if ($Channel -eq 'Dev' -and (Test-Path -LiteralPath $storeAssociationPath -PathType Leaf)) {
    Move-Item -LiteralPath $storeAssociationPath -Destination $storeAssociationBackupPath -Force
    $storeAssociationMoved = $true
}

try {
    if (-not (Test-Path -LiteralPath $discordConstantsPath -PathType Leaf)) {
        $appId = if ([string]::IsNullOrWhiteSpace($DiscordAppId)) {
            'Your Discord app ID here'
        }
        else {
            $DiscordAppId
        }
        $appId = $appId.Replace('\', '\\').Replace('"', '\"')

        if ([string]::IsNullOrWhiteSpace($DiscordAppId)) {
            Write-Warning 'Discord.cs is missing; generating a placeholder for this build.'
        }

        $content = @"
namespace BetterLyrics.Core.Constants
{
    public class Discord
    {
        public const string AppID = "$appId";
    }
}
"@
        Set-Content -LiteralPath $discordConstantsPath -Value $content -Encoding utf8
        $discordConstantsCreated = $true
    }

    if (-not (Test-Path -LiteralPath $lastFmConstantsPath -PathType Leaf)) {
        $apiKey = if ([string]::IsNullOrWhiteSpace($LastFmApiKey)) {
            'Your api key here'
        }
        else {
            $LastFmApiKey
        }
        $sharedSecret = if ([string]::IsNullOrWhiteSpace($LastFmSharedSecret)) {
            'Your shared secret here'
        }
        else {
            $LastFmSharedSecret
        }
        $apiKey = $apiKey.Replace('\', '\\').Replace('"', '\"')
        $sharedSecret = $sharedSecret.Replace('\', '\\').Replace('"', '\"')

        if ([string]::IsNullOrWhiteSpace($LastFmApiKey) -or [string]::IsNullOrWhiteSpace($LastFmSharedSecret)) {
            Write-Warning 'LastFM.cs is missing; generating a placeholder for this build.'
        }

        $content = @"
namespace BetterLyrics.Core.Constants
{
    public static class LastFM
    {
        public const string ApiKey = "$apiKey";
        public const string SharedSecret = "$sharedSecret";
        public const string UnAuthUrl = "https://www.last.fm/settings/applications";
        public const string SessionKeyCredentialKey = "LastFMSessionKey";
    }
}
"@
        Set-Content -LiteralPath $lastFmConstantsPath -Value $content -Encoding utf8
        $lastFmConstantsCreated = $true
    }

    Update-AppxManifest $manifestPath $Channel $Version

    # The MSIX and the release zip must carry the license notices, and the notices
    # must be generated before the package is built.
    $appProject = Join-Path $repoRoot 'src/BetterLyrics.DotNet/BetterLyrics.WinUI3/BetterLyrics.WinUI3/BetterLyrics.WinUI3.csproj'
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        throw 'Node.js is required to generate THIRD-PARTY-NOTICES.md.'
    }

    Write-Host 'Restoring dependencies for third-party notices...'
    & dotnet restore $appProject "-p:Platform=$Platform" -v:q
    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet restore failed.'
    }

    Write-Host 'Generating third-party notices...'
    & node (Join-Path $repoRoot 'tools/third-party-notices/generate.mjs') '--strict'
    if ($LASTEXITCODE -ne 0) {
        throw 'Third-party notice generation failed.'
    }

    # The package layout caches MakeAppx file maps; a channel switch (Dev <-> Release)
    # otherwise leaves stale entries such as Logo.Dev.ico in the Release map.
    Remove-Item -LiteralPath (Join-Path $packageDir "obj/$Platform/Release") `
        -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $packageDir "bin/$Platform/Release") `
        -Recurse -Force -ErrorAction SilentlyContinue

    $arguments = @(
        $wapproj,
        '-nologo',
        '-v:m',
        '-p:Configuration=Release',
        "-p:Platform=$Platform",
        '-p:UapAppxPackageBuildMode=SideloadOnly',
        '-p:AppxBundle=Always',
        "-p:AppxBundlePlatforms=$BundlePlatforms",
        '-p:AppxAutoIncrementPackageRevision=false',
        '-p:GenerateAppxPackageOnBuild=true',
        '-p:GenerateTemporaryStoreCertificate=false',
        "-p:BetterLyricsChannel=$Channel"
    )

    if (-not $SkipRestore) {
        $arguments += '-restore'
    }

    if ($SkipSigning) {
        $arguments += '-p:AppxPackageSigningEnabled=false'
    }
    else {
        $arguments += '-p:AppxPackageSigningEnabled=true'
        $arguments += "-p:PackageCertificateKeyFile=$PfxPath"
        $arguments += "-p:PackageCertificatePassword=$PfxPassword"
    }

    & $msbuild @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "MSBuild failed with exit code $LASTEXITCODE."
    }
}
finally {
    [System.IO.File]::WriteAllBytes($manifestPath, $manifestBackup)
    Remove-Item -LiteralPath $manifestBackupPath -Force -ErrorAction SilentlyContinue
    if ($discordConstantsCreated) {
        Remove-Item -LiteralPath $discordConstantsPath -Force -ErrorAction SilentlyContinue
    }
    if ($lastFmConstantsCreated) {
        Remove-Item -LiteralPath $lastFmConstantsPath -Force -ErrorAction SilentlyContinue
    }
    if ($storeAssociationMoved) {
        Move-Item -LiteralPath $storeAssociationBackupPath -Destination $storeAssociationPath -Force
    }
}

$appPackagesDir = Join-Path $packageDir 'AppPackages'
$testPackage = Get-ChildItem -LiteralPath $appPackagesDir -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -like "*_${Version}_Test" } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($null -eq $testPackage) {
    throw "No sideload package folder was produced for version $Version."
}

# Plugin repositories resolve the host manifest from the release assets, so publish
# the packaged deps.json next to the zip instead of making them unpack the bundle.
foreach ($assembly in @('System.IO.Compression', 'System.IO.Compression.FileSystem')) {
    try { Add-Type -AssemblyName $assembly -ErrorAction Stop } catch { }
}

$bundle = Get-ChildItem -LiteralPath $testPackage.FullName -Filter '*.msixbundle' | Select-Object -First 1
if ($null -eq $bundle) {
    throw "No .msixbundle was produced for version $Version."
}

$depsJsonPath = Join-Path $OutputDirectory 'BetterLyrics.WinUI3.deps.json'
$tempMsix = Join-Path ([System.IO.Path]::GetTempPath()) ("betterlyrics-$([guid]::NewGuid().ToString('N')).msix")

try {
    $bundleArchive = [System.IO.Compression.ZipFile]::OpenRead($bundle.FullName)
    try {
        $platformEntry = $bundleArchive.Entries |
            Where-Object { $_.FullName -match "_$Platform\.msix$" } |
            Select-Object -First 1
        if ($null -eq $platformEntry) {
            $platformEntry = $bundleArchive.Entries |
                Where-Object { $_.FullName -like '*.msix' } |
                Select-Object -First 1
        }
        if ($null -eq $platformEntry) { throw "No .msix entry found in $($bundle.Name)." }

        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($platformEntry, $tempMsix, $true)
    }
    finally {
        $bundleArchive.Dispose()
    }

    $msixArchive = [System.IO.Compression.ZipFile]::OpenRead($tempMsix)
    try {
        $depsEntry = $msixArchive.Entries |
            Where-Object { $_.Name -eq 'BetterLyrics.WinUI3.deps.json' } |
            Select-Object -First 1
        if ($null -eq $depsEntry) {
            $depsEntry = $msixArchive.Entries |
                Where-Object { $_.Name -eq 'BetterLyrics.deps.json' } |
                Select-Object -First 1
        }
        if ($null -eq $depsEntry) { throw 'No BetterLyrics deps.json was found in the package.' }

        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($depsEntry, $depsJsonPath, $true)

        foreach ($requiredNotice in @('LICENSE', 'THIRD-PARTY-NOTICES.md', 'THIRD-PARTY-NOTICES.json')) {
            $noticeEntry = $msixArchive.Entries |
                Where-Object { $_.Name -eq $requiredNotice } |
                Select-Object -First 1
            if ($null -eq $noticeEntry) {
                throw "The package does not contain $requiredNotice. Check the Content items in BetterLyrics.WinUI3.csproj."
            }
        }
    }
    finally {
        $msixArchive.Dispose()
    }
}
finally {
    Remove-Item -LiteralPath $tempMsix -Force -ErrorAction SilentlyContinue
}

$buildInfo = @(
    "Channel: $Channel",
    "Version: $Version",
    "Configuration: Release",
    "Platform: $Platform",
    "Bundle platforms: $BundlePlatforms",
    "Commit: $env:GITHUB_SHA",
    "Branch: $env:GITHUB_REF_NAME",
    "Run: $env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY/actions/runs/$env:GITHUB_RUN_ID",
    "Built at: $([DateTime]::UtcNow.ToString('u'))",
    "Install: trust the included .cer certificate, then run Add-AppDevPackage.ps1"
)
$buildInfo | Set-Content -LiteralPath (Join-Path $testPackage.FullName 'BUILD_INFO.txt') -Encoding utf8

# Keep the notices next to the MSIX so they are visible before installation too.
foreach ($noticeName in @('LICENSE', 'THIRD-PARTY-NOTICES.md', 'THIRD-PARTY-NOTICES.json')) {
    $noticeSource = Join-Path $repoRoot $noticeName
    if (-not (Test-Path -LiteralPath $noticeSource -PathType Leaf)) {
        throw "Missing $noticeName at the repository root."
    }
    Copy-Item -LiteralPath $noticeSource -Destination $testPackage.FullName -Force
}

$certificatePath = $null
if (-not $SkipSigning) {
    $certificatePath = Join-Path $OutputDirectory 'BetterLyrics_Sideloadly_Cert.cer'
    $certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($PfxPath, $PfxPassword)
    [System.IO.File]::WriteAllBytes($certificatePath, $certificate.Export(
        [System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))

    $certificateInPackage = Get-ChildItem -LiteralPath $testPackage.FullName -Filter '*.cer' |
        Select-Object -First 1
    if ($null -eq $certificateInPackage) {
        Copy-Item -LiteralPath $certificatePath -Destination $testPackage.FullName
    }
}

$zipSuffix = if ($Channel -eq 'Dev') { '_Dev_Test.zip' } else { '_Test.zip' }
$zipPath = Join-Path $OutputDirectory "BetterLyrics.WinUI3.Package._${Version}${zipSuffix}"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

$archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -LiteralPath $testPackage.FullName -Recurse -File) {
        $relative = $file.FullName.Substring($testPackage.FullName.Length + 1).Replace('\', '/')
        $entryName = "$($testPackage.Name)/$relative"
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $file.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal)
    }
}
finally {
    $archive.Dispose()
}

$result = [ordered]@{
    channel = $Channel
    version = $Version
    zip = $zipPath
    certificate = $certificatePath
    depsJson = $depsJsonPath
    packageFolder = $testPackage.FullName
}
$result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'build-result.json') -Encoding utf8

Write-Host ''
Write-Host "Package: $zipPath"
if ($certificatePath) { Write-Host "Certificate: $certificatePath" }

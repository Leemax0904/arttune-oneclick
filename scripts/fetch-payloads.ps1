[CmdletBinding()]
param([string]$Destination = (Join-Path $PSScriptRoot '..\payloads'), [switch]$Refresh, [switch]$Pinned, [switch]$IncludeLeqGui)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$Destination = [IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$headers = @{ 'User-Agent' = 'ArtTuneOneClick-Build/0.1'; 'Accept' = 'application/vnd.github+json' }
if ($Pinned) {
    $manifestPath = Join-Path $Destination 'manifest.json'
    if (!(Test-Path -LiteralPath $manifestPath)) { throw 'Pinned payloads require the tracked payloads/manifest.json.' }
    $pinnedManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($pinnedManifest.schemaVersion -ne 1 -or !$pinnedManifest.packages) { throw 'Unsupported pinned manifest.' }
    $destinationPrefix = $Destination.TrimEnd([char[]]'\/') + [IO.Path]::DirectorySeparatorChar
    $manifestUpdated = $false
    foreach ($pinnedPackage in $pinnedManifest.packages) {
        $target = [IO.Path]::GetFullPath((Join-Path $Destination $pinnedPackage.file))
        if (!$target.StartsWith($destinationPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Pinned payload path escapes its directory.' }
        if ($pinnedPackage.sha256 -notmatch '^[0-9a-fA-F]{64}$' -or $pinnedPackage.size -lt 1) { throw 'Pinned payload metadata is incomplete.' }
        $cached = Test-Path -LiteralPath $target
        if ($cached -and !$Refresh -and (Get-Item -LiteralPath $target).Length -eq $pinnedPackage.size -and (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ieq $pinnedPackage.sha256) { continue }
        $sourceUri = $null
        if (![Uri]::TryCreate($pinnedPackage.source, [UriKind]::Absolute, [ref]$sourceUri) -or $sourceUri.Scheme -ne 'https' -or $sourceUri.UserInfo) { throw 'Pinned payload source must use HTTPS.' }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        $partial = $target + '.partial'
        try {
            Write-Host "Downloading pinned $($pinnedPackage.component) $($pinnedPackage.version)"
            & curl.exe --fail --location --proto '=https' --proto-redir '=https' --retry 3 --connect-timeout 30 --max-time 1200 --silent --show-error --output $partial $pinnedPackage.source
            $downloadResult = $LASTEXITCODE
            if ($downloadResult -ne 0 -and $pinnedPackage.component -in @('eapo','hesuvi')) {
                $fallbackUrl = if ($pinnedPackage.component -eq 'eapo') { 'https://cdn.artiswar.io/other-installers/EqualizerAPO-x64-1.4.2.exe' } else { 'https://cdn.artiswar.io/other-installers/HeSuVi_2.0.0.1.exe' }
                & curl.exe --fail --location --proto '=https' --proto-redir '=https' --retry 3 --connect-timeout 30 --max-time 1200 --silent --show-error --output $partial $fallbackUrl
                $downloadResult = $LASTEXITCODE
            }
            if ($downloadResult -ne 0) { throw "Pinned download failed: $($pinnedPackage.component)" }
            $actualSize = (Get-Item -LiteralPath $partial).Length
            $actualHash = (Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualSize -ne $pinnedPackage.size -or $actualHash -ine $pinnedPackage.sha256) {
                if ($pinnedPackage.component -eq 'vcredist') {
                    $sig = Get-AuthenticodeSignature -LiteralPath $partial
                    if ($sig.Status -eq 'Valid' -and $sig.SignerCertificate.Subject -match 'O=Microsoft Corporation') {
                        Write-Warning "Microsoft updated floating vc_redist.x64.exe; Authenticode signature verified ($($sig.SignerCertificate.Subject)). Updating manifest entry."
                        $pinnedPackage.size = $actualSize
                        $pinnedPackage.sha256 = $actualHash
                        $manifestUpdated = $true
                    } else {
                        throw "Pinned vcredist changed and failed Microsoft Authenticode verification (Status: $($sig.Status))."
                    }
                } else {
                    throw "Pinned payload changed: $($pinnedPackage.component). Preserve the original offline payloads or intentionally update dependencies and rerun QA."
                }
            }
            Move-Item -LiteralPath $partial -Destination $target -Force
        } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force } }
    }
    if ($manifestUpdated) {
        [IO.File]::WriteAllText($manifestPath, ($pinnedManifest | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
        Write-Host "Verified $(@($pinnedManifest.packages).Count) pinned packages; manifest updated for Microsoft-signed vcredist."
    } else {
        Write-Host "Verified $(@($pinnedManifest.packages).Count) pinned packages; manifest unchanged."
    }
    return
}
function Get-Package([string]$Component, [string]$Name, [string]$Url, [string]$Version, [string]$Fallback = '') {
    $folder = Join-Path $Destination $Component
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $target = Join-Path $folder $Name
    if ($Refresh -or !(Test-Path -LiteralPath $target)) {
        Write-Host "Downloading $Component $Version"
        $partial = "$target.partial"
        & curl.exe --fail --location --retry 3 --connect-timeout 30 --max-time 1200 --silent --show-error --output $partial $Url
        if ($LASTEXITCODE -ne 0 -and $Fallback) {
            & curl.exe --fail --location --retry 3 --silent --show-error --output $partial $Fallback
        }
        if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
        $bytes = [IO.File]::ReadAllBytes($partial)
        if ($bytes.Length -lt 1000) { throw "Package too small: $Name" }
        if ($Name.EndsWith('.exe') -and ($bytes[0] -ne 77 -or $bytes[1] -ne 90)) { throw "Not a PE executable: $Name" }
        if ($Name.EndsWith('.zip')) {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $z = [IO.Compression.ZipFile]::OpenRead($partial); $z.Dispose()
        }
        Move-Item -LiteralPath $partial -Destination $target -Force
    }
    [pscustomobject]@{ component=$Component; file="$Component/$Name"; version=$Version; sha256=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant(); size=(Get-Item -LiteralPath $target).Length; source=$Url }
}
$tune = Invoke-RestMethod 'https://api.github.com/repos/ArtIsWar/ArtTuneDB/releases/latest' -Headers $headers
$tuneAsset = @($tune.assets | Where-Object name -match '^ArtTuneDB.*\.zip$')[0]
if (!$tuneAsset) { throw 'No ArtTuneDB release asset found.' }
$packages = @(
    (Get-Package 'vbcable' 'VBCABLE.zip' 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip' '45')
    (Get-Package 'eapo' 'EqualizerAPO.exe' 'https://sourceforge.net/projects/equalizerapo/files/1.4.2/EqualizerAPO-x64-1.4.2.exe/download' '1.4.2' 'https://cdn.artiswar.io/other-installers/EqualizerAPO-x64-1.4.2.exe')
    (Get-Package 'hesuvi' 'HeSuVi.exe' 'https://sourceforge.net/projects/hesuvi/files/HeSuVi_2.0.0.1.exe/download' '2.0.0.1' 'https://cdn.artiswar.io/other-installers/HeSuVi_2.0.0.1.exe')
    (Get-Package 'reaplugs' 'ReaPlugs.exe' 'https://www.reaper.fm/reaplugs/reaplugs236_x64-install.exe' '2.36')
    (Get-Package 'arttunedb' $tuneAsset.name $tuneAsset.browser_download_url $tune.tag_name)
    (Get-Package 'hrir' 'hrir.zip' "https://codeload.github.com/ArtIsWar/ArtTuneDB/zip/refs/tags/$($tune.tag_name)" $tune.tag_name)
    (Get-Package 'hrir-refined48' 'EAC_Refined.wav' 'https://cdn.artiswar.io/HeSuVi/hrir/EAC_Refined.wav' $tune.tag_name)
    (Get-Package 'hrir-refined44' 'EAC_Refined.wav' 'https://cdn.artiswar.io/HeSuVi/hrir/44/EAC_Refined.wav' $tune.tag_name)
    (Get-Package 'vcredist' 'vc_redist.x64.exe' 'https://aka.ms/vs/17/release/vc_redist.x64.exe' '14.x')
    (Get-Package 'tools' '7zr.exe' 'https://github.com/ip7z/7zip/releases/download/26.06/7zr.exe' '26.06')
    (Get-Package 'tools' '7zip.exe' 'https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe' '26.06')
)
if ($IncludeLeqGui) {
    $leq = Invoke-RestMethod 'https://api.github.com/repos/ArtIsWar/LEQControlPanel/releases/latest' -Headers $headers
    $leqAsset = @($leq.assets | Where-Object name -eq 'LEQControlPanel.exe')[0]
    if (!$leqAsset) { throw 'No LEQ executable found.' }
    $packages += (Get-Package 'leq' 'LEQControlPanel.exe' $leqAsset.browser_download_url $leq.tag_name)
}
$manifest = @{ schemaVersion=1; libraryVersion=$tune.tag_name; createdUtc=[DateTime]::UtcNow.ToString('o'); packages=$packages }
$json = $manifest | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText((Join-Path $Destination 'manifest.json'), $json, (New-Object Text.UTF8Encoding $false))
Write-Host "Verified $($packages.Count) packages. Manifest: $Destination\manifest.json"

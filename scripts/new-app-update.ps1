[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$DownloadUrl,
    [string[]]$FallbackDownloadUrls = @(),
    [string]$OutputPath = 'latest.json',
    [string]$ReleaseNotes = ''
)
$ErrorActionPreference = 'Stop'
function Assert-PublicHttps([string]$Url, [string]$Label) {
    $uri = $null
    if (![Uri]::TryCreate($Url, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.Fragment) {
        throw "$Label must be a public HTTPS URL: $Url"
    }
}
Assert-PublicHttps $DownloadUrl 'DownloadUrl'
$allUrls = [System.Collections.Generic.List[string]]::new()
$allUrls.Add($DownloadUrl)
foreach ($fallback in $FallbackDownloadUrls) {
    if ([string]::IsNullOrWhiteSpace($fallback)) { continue }
    Assert-PublicHttps $fallback 'FallbackDownloadUrl'
    if (!$allUrls.Contains($fallback)) { $allUrls.Add($fallback) }
}
$installerFile = Get-Item -LiteralPath $Installer
$releaseVersion = $installerFile.VersionInfo.ProductVersion.Trim()
if ($releaseVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw 'The installer has no supported product version.' }
$manifest = [ordered]@{
    schemaVersion = 1
    product = 'ArtTuneOneClick'
    version = $releaseVersion
    downloadUrl = $DownloadUrl
    downloadUrls = $allUrls.ToArray()
    size = $installerFile.Length
    sha256 = (Get-FileHash -LiteralPath $installerFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    releaseNotes = $ReleaseNotes
}
$manifestPath = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($manifestPath)) | Out-Null
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
Write-Output "Created update manifest: $manifestPath"
Write-Output "Version: $releaseVersion"
Write-Output "Mirrors: $($allUrls.Count)"

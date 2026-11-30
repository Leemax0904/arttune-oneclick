[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$DownloadUrl,
    [string]$OutputPath = 'latest.json',
    [string]$ReleaseNotes = ''
)
$ErrorActionPreference = 'Stop'
$downloadUri = $null
if (![Uri]::TryCreate($DownloadUrl, [UriKind]::Absolute, [ref]$downloadUri) -or $downloadUri.Scheme -ne 'https' -or $downloadUri.UserInfo -or $downloadUri.Fragment) { throw 'DownloadUrl must be a public HTTPS installer URL.' }
$installerFile = Get-Item -LiteralPath $Installer
$releaseVersion = $installerFile.VersionInfo.ProductVersion.Trim()
if ($releaseVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw 'The installer has no supported product version.' }
$manifest = [ordered]@{
    schemaVersion = 1
    product = 'ArtTuneOneClick'
    version = $releaseVersion
    downloadUrl = $DownloadUrl
    size = $installerFile.Length
    sha256 = (Get-FileHash -LiteralPath $installerFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    releaseNotes = $ReleaseNotes
}
$manifestPath = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($manifestPath)) | Out-Null
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Write-Output "Created update manifest: $manifestPath"
Write-Output "Version: $releaseVersion"

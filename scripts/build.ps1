[CmdletBinding()]
param(
    [switch]$SkipFetch,
    [string]$Iscc = '',
    [string]$UpdateManifestUrl = '',
    [string[]]$FallbackUpdateManifestUrls = @()
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$dotnet=(Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (!$dotnet) { $dotnet=Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
Push-Location $root
try {
    if ($UpdateManifestUrl) {
        $manifestUrls = [System.Collections.Generic.List[string]]::new()
        foreach ($candidate in @($UpdateManifestUrl) + $FallbackUpdateManifestUrls) {
            if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
            $channelUri = $null
            if (![Uri]::TryCreate($candidate, [UriKind]::Absolute, [ref]$channelUri) -or $channelUri.Scheme -ne 'https' -or $channelUri.UserInfo -or $channelUri.Fragment) { throw "Update manifest URL must be a public HTTPS JSON URL: $candidate" }
            if (!$manifestUrls.Contains($candidate)) { $manifestUrls.Add($candidate) }
        }
        $channelPayload = [ordered]@{
            manifestUrl = $manifestUrls[0]
            manifestUrls = $manifestUrls.ToArray()
        }
        [IO.File]::WriteAllText((Join-Path $root 'src\ArtTuneOneClick\Resources\Updates\channel.json'), ($channelPayload | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
    }
    if (!$SkipFetch) { & "$PSScriptRoot\fetch-payloads.ps1" }
    & $dotnet test ArtTuneOneClick.sln -c Release --logger 'trx;LogFileName=tests.trx' --results-directory TestResults
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    & $dotnet publish src/ArtTuneOneClick/ArtTuneOneClick.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false -o dist/app
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
    $portable=Join-Path $root 'dist\ArtTuneOneClick-Portable'
    New-Item -ItemType Directory -Force -Path $portable | Out-Null
    Copy-Item -Path 'dist\app\*' -Destination $portable -Recurse -Force
    Copy-Item -LiteralPath payloads -Destination $portable -Recurse -Force
    Copy-Item -LiteralPath README.md,THIRD-PARTY-NOTICES.md,QA-REPORT.md,LICENSE -Destination $portable -Force
    if (!$Iscc) { $Iscc=(Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
    if (!$Iscc) { $Iscc=Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
    if (!(Test-Path -LiteralPath $Iscc)) { throw 'ISCC.exe not found. Pass -Iscc with an Inno Setup 6 compiler path.' }
    & $Iscc installer/ArtTuneOneClick_AllInOne.iss
    if ($LASTEXITCODE -ne 0) { throw 'Inno AllInOne compilation failed' }
    & $Iscc installer/ArtTuneOneClick_AppUpdate.iss
    if ($LASTEXITCODE -ne 0) { throw 'Inno AppUpdate compilation failed' }
    Compress-Archive -Path "$portable\*" -DestinationPath dist/ArtTuneOneClick-Portable.zip -Force
    $artifacts = @(
        'dist/ArtTuneOneClick_AllInOne_Setup.exe',
        'dist/ArtTuneOneClick_AppUpdate_Setup.exe',
        'dist/ArtTuneOneClick-Portable.zip'
    )
    $checksums = Get-FileHash $artifacts -Algorithm SHA256 | ForEach-Object { $_.Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($_.Path) }
    [IO.File]::WriteAllLines((Join-Path $root 'dist\SHA256SUMS.txt'), $checksums, (New-Object Text.UTF8Encoding $false))
    Get-FileHash $artifacts -Algorithm SHA256 | Format-Table -AutoSize
} finally { Pop-Location }

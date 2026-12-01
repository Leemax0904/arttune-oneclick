[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$sources = @(
    @{ Id = 'gadgetry-iems'; Url = 'https://gadgetrytech.squig.link/data/phone_book.json'; Required = $true },
    @{ Id = 'gadgetry-headsets'; Url = 'https://gadgetrytech.squig.link/headsets/data/phone_book.json'; Required = $true },
    @{ Id = 'superreview-iems'; Url = 'https://squig.link/data/phone_book.json'; Required = $false },
    @{ Id = 'hbb-iems'; Url = 'https://hbb.squig.link/data/phone_book.json'; Required = $false },
    @{ Id = 'timmyv-iems'; Url = 'https://timmyv.squig.link/data/phone_book.json'; Required = $false }
)
$rows = New-Object 'Collections.Generic.List[object]'
foreach ($source in $sources) {
    try {
        $brands = (Invoke-WebRequest -UseBasicParsing -TimeoutSec 30 -Uri $source.Url).Content | ConvertFrom-Json
        $countBefore = $rows.Count
        foreach ($brand in $brands) {
            foreach ($phone in $brand.phones) {
                if (!$phone.file) { continue }
                $files = @($phone.file); $suffixes = @($phone.suffix)
                for ($index = 0; $index -lt $files.Count; $index++) {
                    $fileName = [string]$files[$index]
                    if ([string]::IsNullOrWhiteSpace($fileName) -or $fileName.Length -gt 220 -or $fileName.IndexOfAny([char[]]@('/', '\', "`r", "`n", "`0")) -ge 0 -or $fileName.Contains('..')) { continue }
                    $variant = if ($index -lt $suffixes.Count -and $null -ne $suffixes[$index]) { [string]$suffixes[$index] } elseif ($files.Count -gt 1) { $fileName } else { '' }
                    if ($variant.Length -gt 300) { $variant = $variant.Substring(0, 300) }
                    $sha = [Security.Cryptography.SHA256]::Create()
                    try { $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($source.Id + "`n" + $fileName))).Replace('-', '') } finally { $sha.Dispose() }
                    $rows.Add([pscustomobject][ordered]@{ Id = $hash.Substring(0, 24); Brand = [string]$brand.name; Model = [string]$phone.name; Variant = $variant; Source = $source.Id; File = $fileName })
                }
            }
        }
        Write-Output ("Fetched $($rows.Count - $countBefore) entries from $($source.Id)")
    } catch {
        if ($source.Required) { throw }
        Write-Warning "Skipping optional source $($source.Id): $($_.Exception.Message)"
    }
}
$path = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\ArtTuneOneClick\Resources\AutoEq\catalog.json'))
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
$uniqueRows = @($rows | Group-Object Id | ForEach-Object { $_.Group[0] })
if ($uniqueRows.Count -lt 500) { throw "Too few catalog entries fetched: $($uniqueRows.Count)" }
$json = [ordered]@{ UpdatedUtc = [DateTime]::UtcNow.ToString('O'); Items = $uniqueRows } | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText($path, $json, (New-Object Text.UTF8Encoding $false))
Write-Output ('Embedded ' + $uniqueRows.Count + ' unique measurement variants across ' + ($uniqueRows | Select-Object -ExpandProperty Source -Unique).Count + ' sources.')

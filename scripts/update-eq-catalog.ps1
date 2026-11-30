[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$rows = New-Object 'Collections.Generic.List[object]'
foreach ($source in @(@{Id='gadgetry-iems';Url='https://gadgetrytech.squig.link/data/phone_book.json'},@{Id='gadgetry-headsets';Url='https://gadgetrytech.squig.link/headsets/data/phone_book.json'})) {
    $brands = (Invoke-WebRequest -UseBasicParsing -Uri $source.Url).Content | ConvertFrom-Json
    foreach ($brand in $brands) { foreach ($phone in $brand.phones) {
        $files = @($phone.file); $suffixes = @($phone.suffix)
        for ($index = 0; $index -lt $files.Count; $index++) {
            $variant = if ($index -lt $suffixes.Count -and $null -ne $suffixes[$index]) { [string]$suffixes[$index] } elseif ($files.Count -gt 1) { [string]$files[$index] } else { '' }
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($source.Id+"`n"+$files[$index]))).Replace('-','') } finally { $sha.Dispose() }
            $rows.Add([pscustomobject][ordered]@{Id=$hash.Substring(0,24);Brand=[string]$brand.name;Model=[string]$phone.name;Variant=$variant;Source=$source.Id;File=[string]$files[$index]})
        }
    } }
}
$path = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\ArtTuneOneClick\Resources\AutoEq\catalog.json'))
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
$uniqueRows = @($rows | Group-Object Id | ForEach-Object { $_.Group[0] })
$json = [ordered]@{UpdatedUtc=[DateTime]::UtcNow.ToString('O');Items=$uniqueRows} | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText($path, $json, (New-Object Text.UTF8Encoding $false))
Write-Output ('Embedded '+$uniqueRows.Count+' unique measurement variants. Raw measurements are downloaded only for the selected model.')

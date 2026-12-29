# Packages Spoke-Enuntio into release\Spoke-Enuntio-<version>-win-x64.zip, which has .NET in it, and Spoke-Enuntio-<version>-win-x64-net10.zip,
# for Roda, which gives its Spokes one .NET 10 to share; + the source of espeak-ng and SHA256SUMS. Roda's Spokes page reads these files.
# -MaxCpu caps the build's threads (0: no cap).
param([int]$MaxCpu = 0)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$name = "Spoke-Enuntio-$version-win-x64"
if (Test-Path release) { Remove-Item release -Recurse -Force }

$cap = if ($MaxCpu -gt 0) { @("-m:$MaxCpu", '-nr:false', '-p:UseSharedCompilation=false') } else { @() }
foreach ($withDotNet in $true, $false) {
    $zip = if ($withDotNet) { $name } else { "$name-net10" }
    $dir = Join-Path $PSScriptRoot "release\$zip"
    $with = $withDotNet.ToString().ToLowerInvariant()
    & dotnet publish src\Enuntio\Enuntio.csproj -c Release --self-contained $with -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=$with -o $dir @cap
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
    Get-ChildItem $dir -Filter *.pdb | Remove-Item
    Copy-Item LICENSE, THIRD-PARTY-NOTICES.md, README.md, part.json $dir
    Compress-Archive -Path "$dir\*" -DestinationPath "release\$zip.zip"
    Remove-Item $dir -Recurse -Force
}
Copy-Item part.json release   # Roda reads it from the release before it downloads the zip
Copy-Item espeak-ng\out\espeak-ng-*.tar.gz release   # espeak-ng's licence asks that its source is there for who gets the program
$sums = Get-ChildItem release -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)`n" }
[IO.File]::WriteAllText("$PSScriptRoot\release\SHA256SUMS", -join $sums)
Get-ChildItem release

# Checks the packed program before a release, as Roda uses it: starts enuntio.exe, asks it for things whose files are not there,
# and asks its espeak-ng how a word is said. The PC needs no microphone for this.
param([Parameter(Mandatory)][string]$Zip, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'

$dir = Join-Path ([IO.Path]::GetTempPath()) "enuntio-$([guid]::NewGuid().ToString('N'))"
Expand-Archive $Zip $dir
$has = (Get-Item (Join-Path $dir 'enuntio.exe')).VersionInfo.FileVersion
if ($has -ne $Version) { throw "enuntio.exe has version $has, not $Version" }
foreach ($file in 'onnxruntime.dll', 'sherpa-onnx-c-api.dll', 'silero_vad.onnx', 'espeak-ng\COPYING', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'part.json') {
    if (-not (Test-Path (Join-Path $dir $file))) { throw "$file is not in the zip" }
}

# the speech engine is loaded first when somebody speaks, so a file it lacks would not be seen below
foreach ($file in 'onnxruntime.dll', 'sherpa-onnx-c-api.dll') { [void][Runtime.InteropServices.NativeLibrary]::Load((Join-Path $dir $file)) }

$env:ESPEAK_DATA_PATH = Join-Path $dir 'espeak-ng'
foreach ($voice in 'nb', 'en-gb-x-rp') {
    $sounds = 'hus' | & (Join-Path $dir 'espeak-ng\espeak-ng.exe') -q --ipa -v $voice --stdin
    if ($LASTEXITCODE -ne 0 -or -not "$sounds".Trim()) { throw "espeak-ng does not know $voice" }
}

$utf8 = New-Object Text.UTF8Encoding $false
$start = New-Object Diagnostics.ProcessStartInfo (Join-Path $dir 'enuntio.exe'), 'serve --keys'
$start.UseShellExecute = $false
$start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
$start.StandardInputEncoding = $start.StandardOutputEncoding = $start.StandardErrorEncoding = $utf8

function Send($message) { $p.StandardInput.WriteLine((ConvertTo-Json $message -Compress -Depth 5)); $p.StandardInput.Flush() }

# The next message of this kind; other messages are passed over.
function Wait-Event([string]$name) {
    $until = (Get-Date).AddSeconds(30)
    while ($true) {
        if (-not $script:line) { $script:line = $p.StandardOutput.ReadLineAsync() }
        $left = [int]($until - (Get-Date)).TotalMilliseconds
        if ($left -le 0 -or -not $script:line.Wait($left)) { throw "Enuntio did not say '$name' in 30 seconds" }
        $text = $script:line.Result
        $script:line = $null
        if ($null -eq $text) { throw "Enuntio ended before it said '$name'" }
        $said = ConvertFrom-Json $text
        if ($said.event -eq $name) { return $said }
    }
}

$p = [Diagnostics.Process]::Start($start)
$log = $p.StandardError.ReadToEndAsync()
try {
    $ready = Wait-Event 'ready'
    if ($ready.texts -notcontains 'No text is marked') { throw 'Enuntio did not send its texts' }
    Write-Host "Enuntio is ready: keys $($ready.keys)"
    Send @{ op = 'settings'; language = 'no'; voice = 'alba'; speech = $dir; voices = @{} }
    Send @{ op = 'speak' }
    $missing = Wait-Event 'missing'
    if ($missing.part -ne 'speech') { throw "Enuntio missed '$($missing.part)', not the speech model" }
    Write-Host 'It says that the speech model is not there.'
    $p.StandardInput.Close()
    if (-not $p.WaitForExit(10000)) { throw 'Enuntio did not end when its input ended' }
    if ($p.ExitCode -ne 0) { throw "Enuntio ended with code $($p.ExitCode)" }
    Write-Host 'It ended by itself.'
}
finally {
    if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() }
    Write-Host "Enuntio's log:`n$($log.Result)"
}

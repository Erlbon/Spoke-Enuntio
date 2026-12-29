# Builds espeak-ng.exe from its makers' source into .\out, with the C++ files it needs inside it, and with only the languages
# Enuntio reads. The source is not changed. It also stays in .\out as it was fetched, because its licence (GPL-3.0) asks that
# whoever gets the program can get the source.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = '1.52.0'
$sha256 = 'bb4338102ff3b49a81423da8a1a158b420124b055b60fa76cfb4b18677130a23'
$source = "espeak-ng-$version"
$archive = "out\$source.tar.gz"

New-Item -ItemType Directory -Force out | Out-Null
if (-not (Test-Path $archive)) { Invoke-WebRequest "https://codeload.github.com/espeak-ng/espeak-ng/tar.gz/refs/tags/$version" -OutFile $archive -UseBasicParsing }
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $sha256) { throw "$archive is not the file that is expected" }
if (Test-Path work) { Remove-Item work -Recurse -Force }
New-Item -ItemType Directory work | Out-Null
# speak_lib.h is a link to another file in there, and Windows lets only administrators make links: it is copied
& "$env:SystemRoot\System32\tar.exe" -xzf $archive -C work --exclude '*/include/espeak/speak_lib.h'
if ($LASTEXITCODE -ne 0) { throw 'Unpacking the source failed.' }
New-Item -ItemType Directory -Force "work\$source\src\include\espeak" | Out-Null
Copy-Item "work\$source\src\include\espeak-ng\speak_lib.h" "work\$source\src\include\espeak"

$studio = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.CMake.Project -property installationPath
if (-not $studio) { throw 'Visual Studio with C++ and CMake is needed.' }
$cmake = "$studio\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
# sonic (fast speech), mbrola and the sound output are left out: Enuntio only asks espeak-ng how the words are said.
# A name for sonic keeps CMake from fetching it.
$env:CL = "/FI`"$PSScriptRoot\msvc.h`""   # the compiler reads its extra settings here
& $cmake -S "work\$source" -B work\build -A x64 '-DCMAKE_POLICY_DEFAULT_CMP0091=NEW' '-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded' `
    '-DSONIC_LIB=none' '-DSONIC_INC=none' '-DUSE_LIBSONIC=OFF' '-DUSE_MBROLA=OFF' '-DUSE_LIBPCAUDIO=OFF' '-DUSE_ASYNC=OFF' '-DBUILD_SHARED_LIBS=OFF' '-DBUILD_TESTING=OFF'
if ($LASTEXITCODE -ne 0) { throw 'Setting up the build failed.' }
& $cmake --build work\build --config Release --target espeak-ng-bin -- '-m:4' '-nodeReuse:false' '-v:q'
if ($LASTEXITCODE -ne 0) { throw 'Building espeak-ng failed.' }

# The data: the sounds, and the words of English and Norwegian
$exe = (Get-Item work\build\src\Release\espeak-ng.exe).FullName
$dir = "$PSScriptRoot\out\espeak-ng"
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
$data = "$dir\espeak-ng-data"
New-Item -ItemType Directory "$data\lang\gmq", "$data\lang\gmw", "$data\voices" | Out-Null
Copy-Item $exe $dir
Copy-Item "work\$source\COPYING*" $dir
Copy-Item "work\$source\espeak-ng-data\lang\gmq\nb" "$data\lang\gmq"
Copy-Item "work\$source\espeak-ng-data\lang\gmw\en*" "$data\lang\gmw"
$env:ESPEAK_DATA_PATH = "$PSScriptRoot\work\$source"   # it looks for the sources beside its data, so they are compiled there
function Compile($in, $what) {
    Push-Location "work\$source\$in"
    & $exe $what
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { throw "espeak-ng $what failed ($code)" }
}
Compile phsource --compile-intonations
Compile phsource --compile-phonemes
Compile dictsource --compile=en
Compile dictsource --compile=no
'phondata', 'phonindex', 'phontab', 'intonations', 'en_dict', 'no_dict' | ForEach-Object { Copy-Item "work\$source\espeak-ng-data\$_" $data -ErrorAction Stop }
Remove-Item work -Recurse -Force
Get-ChildItem $dir -Recurse -File | Select-Object Length, FullName

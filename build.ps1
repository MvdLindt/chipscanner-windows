# Bouwt Chipscanner als zelfstandige exe-bestanden en zet alles klaar in
# dist\Chipscanner, plus een zip en, als NSIS er is, de installer.
# Nodig: .NET SDK 10. Voor de installer: NSIS (makensis in PATH of in
# Program Files (x86)\NSIS).
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$version = "1.4.5"

# Nederlands OCR-taalbestand ophalen als het er nog niet is.
$tessdata = Join-Path $root "src\Chipscanner\tessdata"
New-Item -ItemType Directory -Force $tessdata | Out-Null
$nld = Join-Path $tessdata "nld.traineddata"
if (-not (Test-Path $nld)) {
    Write-Host "Nederlands OCR-taalbestand downloaden..."
    Invoke-WebRequest "https://github.com/tesseract-ocr/tessdata/raw/main/nld.traineddata" -OutFile $nld
}

$build = Join-Path $root "build"
$dist = Join-Path $root "dist\Chipscanner"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force $dist | Out-Null

Write-Host "Chipscanner bouwen (zelfstandig, een exe-bestand)..."
dotnet publish "$root\src\Chipscanner\Chipscanner.csproj" -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    --source https://api.nuget.org/v3/index.json -o "$build\single"
if ($LASTEXITCODE -ne 0) { throw "Bouwen van Chipscanner mislukt." }

Write-Host "Hulpbestanden ophalen (tessdata, x64, x86)..."
dotnet publish "$root\src\Chipscanner\Chipscanner.csproj" -c Release -r win-x64 `
    --self-contained false --source https://api.nuget.org/v3/index.json `
    -o "$build\framework"
if ($LASTEXITCODE -ne 0) { throw "Ophalen van hulpbestanden mislukt." }

Write-Host "32-bit stemhelper bouwen..."
dotnet publish "$root\src\ChipscannerStem32\ChipscannerStem32.csproj" -c Release `
    -r win-x86 --self-contained true -p:PublishSingleFile=true `
    --source https://api.nuget.org/v3/index.json -o "$build\helper"
if ($LASTEXITCODE -ne 0) { throw "Bouwen van de stemhelper mislukt." }

Copy-Item "$build\single\Chipscanner.exe" $dist
Copy-Item "$build\helper\ChipscannerStem32.exe" $dist
foreach ($map in "tessdata", "x64", "x86") {
    Copy-Item "$build\framework\$map" $dist -Recurse
}

$zip = Join-Path $root "dist\Chipscanner-Windows-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$dist\*" -DestinationPath $zip
Write-Host "Zip klaar: $zip"

$makensisPad = $null
$makensis = Get-Command makensis -ErrorAction SilentlyContinue
if ($makensis) { $makensisPad = $makensis.Source }
if (-not $makensisPad) {
    $kandidaat = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
    if (Test-Path $kandidaat) { $makensisPad = $kandidaat }
}
if ($makensisPad) {
    Write-Host "Installer bouwen met NSIS..."
    & $makensisPad "/DSOURCEDIR=$dist" "$root\installer\Chipscanner.nsi"
    if ($LASTEXITCODE -ne 0) { throw "Installer bouwen mislukt." }
    $installer = Get-ChildItem "$root\installer\Chipscanner-*-installer.exe" |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($installer) {
        Move-Item $installer.FullName (Join-Path $root "dist") -Force
        # Vaste naam erbij, zodat de downloadlink op mvdl.nl nooit hoeft
        # te veranderen: releases/latest/download/Chipscanner-installer.exe
        Copy-Item (Join-Path $root "dist\$($installer.Name)") `
            (Join-Path $root "dist\Chipscanner-installer.exe") -Force
        Write-Host "Installer klaar in dist, ook als Chipscanner-installer.exe."
    }
} else {
    Write-Host "NSIS niet gevonden, installer overgeslagen. De zip is wel klaar."
}

Write-Host "Klaar. Uitvoer staat in $root\dist"

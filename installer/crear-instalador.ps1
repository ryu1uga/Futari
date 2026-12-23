# Genera el instalador de Windows en Releases\. Uso, desde cualquier terminal:
#   powershell -ExecutionPolicy Bypass -File installer/crear-instalador.ps1
# Necesita Inno Setup: winget install --id JRSoftware.InnoSetup.7 -e -s winget

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts\windows'

$folders = @("$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)})
$iscc = foreach ($version in 7, 6) {
    foreach ($folder in $folders) {
        Join-Path $folder "Inno Setup $version\ISCC.exe"
    }
}
$iscc = $iscc | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw 'Falta Inno Setup. Instálalo con: winget install --id JRSoftware.InnoSetup.7 -e -s winget'
}

# Carpeta limpia: así no se cuelan archivos de compilaciones anteriores.
if (Test-Path $output) {
    Remove-Item $output -Recurse -Force
}

dotnet publish (Join-Path $root 'src\Futari.Desktop') -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o $output
if ($LASTEXITCODE -ne 0) {
    throw 'No se pudo compilar Futari.'
}

& $iscc "/DSourceDir=$output" (Join-Path $PSScriptRoot 'futari.iss')
if ($LASTEXITCODE -ne 0) {
    throw 'Inno Setup no pudo crear el instalador.'
}

Write-Host ''
Write-Host 'Listo:'
Get-ChildItem (Join-Path $root 'Releases\Futari-*-instalador.exe') | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName

param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$IsccPath = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\SOK.UI\SOK.UI.csproj"
$script = Join-Path $root "installer\SOK.iss"

# La version del instalador se toma de la unica fuente de verdad del
# producto: la propiedad <Version> del proyecto de interfaz.
[xml]$xml = Get-Content $project
$version = ($xml.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "No se pudo leer la version desde $project."
}

if ([string]::IsNullOrWhiteSpace($IsccPath)) {
    $candidates = @(
        (Join-Path ([Environment]::GetFolderPath("ProgramFilesX86")) "Inno Setup 6\ISCC.exe"),
        (Join-Path ([Environment]::GetFolderPath("ProgramFiles")) "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    $IsccPath = $candidates |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path $_) } |
        Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($IsccPath) -or -not (Test-Path $IsccPath)) {
    throw "No se encontro ISCC.exe. Instale Inno Setup 6 o indique la ruta con -IsccPath."
}

Write-Host "Publicando SOK ($Configuration, $Runtime, self-contained)..." -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "package.ps1") -Configuration $Configuration -Runtime $Runtime -SelfContained

Write-Host "Generando el instalador con Inno Setup ($version)..." -ForegroundColor Cyan
& $IsccPath "/DMyAppVersion=$version" $script | Write-Host

if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup fallo con codigo $LASTEXITCODE."
}

$setup = Join-Path $root "artifacts\installer\SOK-Setup-$version-x64.exe"
if (-not (Test-Path $setup)) {
    throw "No se genero el instalador esperado en $setup."
}

$size = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host "Instalador: $setup ($size MB)" -ForegroundColor Green

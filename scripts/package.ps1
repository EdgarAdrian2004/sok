param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\SOK.UI\SOK.UI.csproj"
$output = Join-Path $root "artifacts\publish"
$selfContainedValue = if ($SelfContained) { "true" } else { "false" }

Write-Host "Publicando SOK ($Configuration, $Runtime, self-contained: $selfContainedValue)..." -ForegroundColor Cyan

# Se limpia la salida para no arrastrar archivos de publicaciones anteriores
# al instalador.
if (Test-Path $output) {
    Remove-Item $output -Recurse -Force
}

dotnet publish $project -c $Configuration -r $Runtime --self-contained $selfContainedValue -o $output --nologo

if ($LASTEXITCODE -ne 0) {
    throw "La publicación falló con código $LASTEXITCODE."
}

Write-Host "Salida: $output" -ForegroundColor Green

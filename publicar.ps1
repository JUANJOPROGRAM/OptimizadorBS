<# Compila, prueba y empaqueta. Con -Subir, publica el lanzamiento en GitHub (necesita gh con la sesión iniciada). #>
param([string]$Version, [string]$Salida = "$PSScriptRoot/Releases", [switch]$Subir)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location $PSScriptRoot
if (-not $Version) { $Version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version }

dotnet test tests/OptimizadorBS.Tests --nologo
if (Test-Path publicado) { Remove-Item publicado -Recurse -Force }
dotnet publish src/OptimizadorBS.App -c Release -o publicado -p:Version=$Version -p:DebugType=none --nologo
if (-not (Test-Path publicado/OptimizadorBS.pri)) { throw 'Falta OptimizadorBS.pri: la app publicada no abriría.' }
# vpk no repite versión: se rehace el paquete local si ya existía.
if (Test-Path $Salida) { Get-ChildItem $Salida -Filter "*-$Version-*.nupkg" | Remove-Item }
dotnet tool restore
dotnet vpk pack --packId OptimizadorBS --packVersion $Version --packDir publicado --mainExe OptimizadorBS.exe `
    --packTitle 'Optimizador BS' --packAuthors JUANJOPROGRAM --icon src/OptimizadorBS.App/Assets/icono.ico --outputDir $Salida

if ($Subir) {
    if (git status --porcelain) { throw 'Hay cambios sin guardar en git.' }
    git push origin HEAD
    $notas = "notas/$Version.md"
    $archivos = Get-ChildItem $Salida -File | Where-Object { $_.Name -match "Setup\.exe$|Portable\.zip$|^(releases|assets)\..*json$|^RELEASES" -or $_.Name -like "*-$Version-*.nupkg" }
    gh release create "v$Version" $archivos.FullName --target (git rev-parse HEAD) --title "Optimizador BS $Version" $(if (Test-Path $notas) { '--notes-file', $notas } else { '--generate-notes' })
}

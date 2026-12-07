# Gera o pacote de release do TANK-G Manager para anexar no GitHub Releases.
# Uso:  powershell -ExecutionPolicy Bypass -File .\Gerar-Release.ps1
# Resultado: release\TANK-G-Manager-v<versao>-win-x64.zip
# O pacote é "self-contained": quem baixar NÃO precisa instalar o .NET.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'TANKGManager.App\TANKGManager.App.csproj'

[xml]$xml = Get-Content $proj
$version = ($xml.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { $version = '1.0.0' }

$out = Join-Path $root 'release'
$stage = Join-Path $out "TANK-G Manager"
$zip = Join-Path $out "TANK-G-Manager-v$version-win-x64.zip"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

Write-Host "Publicando versão $version (Release, win-x64, self-contained)..."
dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou." }

Get-ChildItem $stage -Filter *.pdb | Remove-Item -Force
Copy-Item (Join-Path $root 'README.md') $stage
Copy-Item (Join-Path $root 'README.pt-BR.md') $stage

Compress-Archive -Path $stage -DestinationPath $zip -Force
Write-Host ""
Write-Host "Pronto: $zip" -ForegroundColor Green

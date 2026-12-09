# Gera o pacote de release do TANK-G Manager para anexar no GitHub Releases.
# Uso:  powershell -ExecutionPolicy Bypass -File .\Gerar-Release.ps1
# Resultado: release\TANK-G-Manager-v<versao>-win-x64.zip, com o instalador "setup.exe" dentro
#            (o que o usuário baixa: extrai, dá dois cliques no setup.exe e clica em Avançar).
# O instalador precisa do Inno Setup (6 ou 7) instalado (https://jrsoftware.org/isinfo.php).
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

# Instalador (Inno Setup): Bem-vindo → Avançar → Concluir.
# Procura o compilador do Inno Setup (versão 7 ou 6; instalação para todos ou só para o usuário).
$iscc = foreach ($ver in 7, 6) {
    foreach ($base in ${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs')) {
        if ($base) { Join-Path $base "Inno Setup $ver\ISCC.exe" }
    }
}
$iscc = $iscc | Where-Object { Test-Path $_ } | Select-Object -First 1

$setup = $null
if ($iscc) {
    Write-Host "Gerando o instalador..."
    & $iscc /Q "/DAppVersion=$version" (Join-Path $root 'installer\TANK-G-Manager.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup falhou ao gerar o instalador." }
    $setup = Join-Path $out 'setup.exe'
    Move-Item (Join-Path $out "TANK-G-Manager-Setup-v$version.exe") $setup -Force
} else {
    throw "Inno Setup (6 ou 7) não encontrado: instale em https://jrsoftware.org/isdl.php para gerar o setup.exe."
}

# O zip leva só o setup.exe (a pasta publicada fica em release\ para conferência).
Compress-Archive -Path $setup -DestinationPath $zip -Force

Write-Host ""
Write-Host "Pronto: $zip (contém setup.exe)" -ForegroundColor Green

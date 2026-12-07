<#
  Instala (ou atualiza) o TANK-G Manager neste computador.

  O que faz:
    1. Fecha o app, se estiver aberto (os arquivos não podem ser substituídos em uso).
    2. Gera a versão final ("Release") com dotnet publish.
    3. Copia para %LocalAppData%\Programs\TANK-G Manager (pasta de programas do usuário, sem precisar de administrador).
    4. Cria atalhos na Área de Trabalho e no Menu Iniciar.

  Seus dados (biblioteca, setlists, presets, capas e configurações) ficam em
  %LocalAppData%\TANKGManager e NÃO são tocados: reinstalar não apaga nada.

  Para atualizar depois de mudanças no código: rode de novo (duplo clique em "Instalar TANK-G.cmd").
#>
$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$appProject  = Join-Path $projectRoot 'TANKGManager.App\TANKGManager.App.csproj'
$installDir  = Join-Path $env:LOCALAPPDATA 'Programs\TANK-G Manager'
$exePath     = Join-Path $installDir 'TANKGManager.App.exe'
$appName     = 'TANK-G Manager'

Write-Host "== Instalando $appName ==" -ForegroundColor Cyan

# 1) Fecha o app se estiver aberto
$running = Get-Process -Name 'TANKGManager.App' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host 'Fechando o app aberto...'
    $running | ForEach-Object { $_.CloseMainWindow() | Out-Null }
    Start-Sleep -Seconds 2
    Get-Process -Name 'TANKGManager.App' -ErrorAction SilentlyContinue | Stop-Process -Force
}

# 2) Gera a versão final numa pasta temporária (se falhar, a instalação atual continua intacta)
$staging = Join-Path $env:TEMP "tankg_publish_$([guid]::NewGuid().ToString('N'))"
Write-Host 'Gerando a versão final (pode levar um minuto)...'
dotnet publish $appProject -c Release -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Falha ao gerar a versão final (dotnet publish). Nada foi alterado.' }

# 3) Substitui a instalação anterior
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item -Path (Join-Path $staging '*') -Destination $installDir -Recurse -Force
Remove-Item $staging -Recurse -Force

# 4) Atalhos (Área de Trabalho e Menu Iniciar)
$shell = New-Object -ComObject WScript.Shell
$shortcutDirs = @(
    [Environment]::GetFolderPath('Desktop'),
    (Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs')
)
foreach ($dir in $shortcutDirs) {
    $lnk = $shell.CreateShortcut((Join-Path $dir "$appName.lnk"))
    $lnk.TargetPath       = $exePath
    $lnk.WorkingDirectory = $installDir
    $lnk.IconLocation     = "$exePath,0"
    $lnk.Description      = 'Biblioteca musical e sincronização MIDI para a Valeton TANK-G'
    $lnk.Save()
}

Write-Host ''
Write-Host "Pronto! $appName instalado em:" -ForegroundColor Green
Write-Host "  $installDir"
Write-Host 'Atalhos criados na Área de Trabalho e no Menu Iniciar.'

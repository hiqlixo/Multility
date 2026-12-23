# Instala, usa, atualiza com o app aberto e desinstala, como uma pessoa faria.
param([Parameter(Mandatory)][string]$Instalador)
$ErrorActionPreference = 'Stop'
$pasta = Join-Path $env:LOCALAPPDATA 'Programs\Multility'
$atalho = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Multility.lnk'
$prefs = Join-Path $env:APPDATA 'Multility'
$log = Join-Path $env:RUNNER_TEMP 'instalador.log'

function Instalar {
  $p = Start-Process $Instalador -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"" -PassThru
  if (-not $p.WaitForExit(300000)) { $p.Kill(); Get-Content $log -Tail 40; throw 'O instalador não terminou.' }
  if ($p.ExitCode -ne 0) { Get-Content $log -Tail 40; throw "O instalador devolveu $($p.ExitCode)." }
}
function Conferir($condicao, [string]$texto) { if ($condicao) { "ok: $texto" } else { throw "Falhou: $texto" } }
function Abertos { @(Get-Process Multility -ErrorAction SilentlyContinue).Count }

function MenuDoExplorer {
  [bool](Get-ChildItem 'HKCU:\Software\Classes\SystemFileAssociations' -Recurse -ErrorAction SilentlyContinue | Where-Object Name -match 'Multility' | Select-Object -First 1)
}

Instalar
$exe = Join-Path $pasta 'Multility.exe'
Conferir (Test-Path $exe) 'Multility.exe em %LOCALAPPDATA%\Programs\Multility'
Conferir (Test-Path $atalho) 'atalho no Menu Iniciar'
Conferir ((New-Object -ComObject WScript.Shell).CreateShortcut($atalho).TargetPath -eq $exe) 'o atalho aponta para o programa'
$origem = Get-ChildItem publish -Recurse -File
$faltam = @($origem | Where-Object { -not (Test-Path (Join-Path $pasta ([IO.Path]::GetRelativePath("$PWD\publish", $_.FullName)))) })
Conferir ($faltam.Count -eq 0) "todos os $($origem.Count) arquivos do pacote"

Conferir (MenuDoExplorer) 'menu do botão direito ligado'

# O app fica na bandeja durante os testes: também entra na auditoria de rede.
Start-Process $exe -ArgumentList '--tray'
Start-Sleep 5
Conferir ((Abertos) -eq 1) 'abre na bandeja'
& "$PSScriptRoot\testar-pacote.ps1" -Pasta $pasta
if ($LASTEXITCODE) { exit 1 }

Conferir ((Abertos) -eq 1) 'continua na bandeja'
Instalar
Conferir ((Abertos) -eq 0) 'atualizar fecha o app que estava aberto'
Conferir ((Get-Item $exe).Length -eq (Get-Item publish\Multility.exe).Length) 'programa substituído'

New-Item -ItemType Directory -Force $prefs | Out-Null
'{}' | Out-File (Join-Path $prefs 'teste-ci.json')
Start-Process $exe -ArgumentList '--tray'
Start-Sleep 5
$p = Start-Process (Join-Path $pasta 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
for ($i = 0; $i -lt 30 -and (Test-Path $pasta); $i++) { Start-Sleep 1 } # o desinstalador termina numa cópia no %TEMP%
Conferir ((Abertos) -eq 0) 'desinstalar fecha o app'
if (Test-Path $pasta) { Get-ChildItem $pasta -Recurse | Select-Object -First 20 FullName }
Conferir (-not (Test-Path $pasta)) 'pasta do programa apagada'
Conferir (-not (Test-Path $atalho)) 'atalho apagado'
Conferir (-not (MenuDoExplorer)) 'menu do botão direito desligado'
Conferir (Test-Path (Join-Path $prefs 'teste-ci.json')) 'preferências mantidas'
Remove-Item (Join-Path $prefs 'teste-ci.json')

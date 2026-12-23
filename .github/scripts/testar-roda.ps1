# Teste da roda de formatos com mouse e teclado simulados sobre o Explorer do runner:
#   1. arrastar + Shift + soltar no topo  → converte (foto.png → foto.jpg) sem mexer no original
#   2. arrastar + Shift + Shift           → a roda fecha e nada é convertido
#   3. arrastar + Shift + "Mais opções"   → abre a janela do Multility com os arquivos
#   4. arrastar sem arquivo (seleção na área vazia) + Shift → a roda não fica na tela
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Entrada {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool r);
}
'@
$zero = [UIntPtr]::Zero
New-Item -ItemType Directory -Force $Saida | Out-Null
$Saida = (Resolve-Path $Saida).Path
$pasta = Join-Path $env:RUNNER_TEMP 'Exames médicos'
New-Item -ItemType Directory -Force $pasta | Out-Null
Copy-Item assets\Multility-256.png "$pasta\foto.png"
Copy-Item assets\Multility-256.png "$pasta\Aula de cardiologia 2026.mp4" # só o nome importa: nada converte este arquivo
$original = (Get-FileHash "$pasta\foto.png").Hash
$falhas = @()
function Falha([string]$t) { "::error::$t"; $script:falhas += $t }

function Capturar([string]$nome) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.X, $b.Y, 0, 0, $bmp.Size)
  $bmp.Save("$Saida\$nome.png"); $g.Dispose(); $bmp.Dispose()
}
function RodaVisivel { [Entrada]::IsWindowVisible([Entrada]::FindWindow([NullString]::Value, 'Roda do Multility')) }
function Mover([int]$x, [int]$y, [int]$passos = 12) {
  $de = [System.Windows.Forms.Cursor]::Position
  for ($i = 1; $i -le $passos; $i++) {
    [Entrada]::SetCursorPos($de.X + ($x - $de.X) * $i / $passos, $de.Y + ($y - $de.Y) * $i / $passos) | Out-Null
    [Entrada]::mouse_event(1, 0, 0, 0, $zero)
    Start-Sleep -Milliseconds 25
  }
}
function Apertar { [Entrada]::mouse_event(2, 0, 0, 0, $zero); Start-Sleep -Milliseconds 200 }
function Soltar { [Entrada]::mouse_event(4, 0, 0, 0, $zero); Start-Sleep -Milliseconds 300 }
function TocarShift {
  [Entrada]::keybd_event(0x10, 0x2A, 0, $zero); Start-Sleep -Milliseconds 80
  [Entrada]::keybd_event(0x10, 0x2A, 2, $zero); Start-Sleep -Milliseconds 900
}
# Começa um arrasto a partir de (x, y), leva até o meio da tela e toca a tecla.
$cx = 560; $cy = 400
function AbrirRoda([int]$x, [int]$y) {
  [Entrada]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 300
  Apertar; Mover $cx $cy; Start-Sleep -Milliseconds 200; TocarShift
}

$app = Start-Process $Exe -ArgumentList '--tray' -PassThru
Start-Sleep 6
Start-Process explorer.exe "`"$pasta`""
$ae = [System.Windows.Automation.AutomationElement]
$item = $null
for ($i = 0; $i -lt 30 -and -not $item; $i++) {
  Start-Sleep 1
  $h = [Entrada]::FindWindow('CabinetWClass', [NullString]::Value)
  if ($h -eq [IntPtr]::Zero) { continue }
  [Entrada]::MoveWindow($h, 0, 0, 1000, 700, $true) | Out-Null
  [Entrada]::SetForegroundWindow($h) | Out-Null
  $cond = [System.Windows.Automation.PropertyCondition]::new($ae::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
  $item = $ae::FromHandle($h).FindAll('Descendants', $cond) | Where-Object { $_.Current.Name -like 'foto*' } | Select-Object -First 1
}
if (-not $item) { Capturar 'erro-explorer'; Falha 'Arquivo não encontrado na janela do Explorer'; exit 1 }
Start-Sleep 1
$r = $item.Current.BoundingRectangle
"Item: $($item.Current.Name) $r"
$video = $ae::FromHandle($h).FindAll('Descendants', $cond) | Where-Object { $_.Current.Name -like 'Aula*' } | Select-Object -First 1
$rv = $video.Current.BoundingRectangle
$vx = [int]($rv.X + 40); $vy = [int]($rv.Y + $rv.Height / 2)
$ix = [int]($r.X + [Math]::Min(40, $r.Width / 2)); $iy = [int]($r.Y + $r.Height / 2)

try {
  # 1. Converter
  AbrirRoda $ix $iy
  Capturar '1-roda-aberta'
  if (-not (RodaVisivel)) { Falha 'A roda não abriu durante o arrasto do Explorer' }
  Mover $cx ($cy - 134); Start-Sleep -Milliseconds 300
  Capturar '2-fatia-jpg'
  Soltar
  for ($i = 0; $i -lt 40 -and -not (Test-Path "$pasta\foto.jpg"); $i++) { Start-Sleep -Milliseconds 500 }
  Start-Sleep 1
  Capturar '3-concluido'
  if (-not (Test-Path "$pasta\foto.jpg")) { Falha 'Soltar na fatia não gerou foto.jpg' }
  if (-not (Test-Path "$pasta\foto.png") -or (Get-FileHash "$pasta\foto.png").Hash -ne $original) { Falha 'O original mudou' }
  if (RodaVisivel) { Falha 'A roda continuou na tela depois de soltar' }

  # 2. Fechar com o segundo toque (solta sobre o próprio item, para o Explorer não mover nada)
  $antes = (Get-ChildItem $pasta).Count
  AbrirRoda $ix $iy
  TocarShift
  if (RodaVisivel) { Falha 'O segundo toque não fechou a roda' }
  Mover $ix $iy; Soltar; Start-Sleep 1
  if ((Get-ChildItem $pasta).Count -ne $antes) { Falha 'Fechar a roda não deveria criar arquivos' }

  # 3. Arrasto que não é de arquivo: seleção com o mouse a partir da área vazia
  [Entrada]::SetCursorPos(900, 600) | Out-Null; Start-Sleep -Milliseconds 300
  Apertar; Mover 700 500; TocarShift
  if (RodaVisivel) { Falha 'A roda ficou na tela num arrasto sem arquivos' }
  Capturar '4-sem-arquivo'
  Soltar

  # Só a aparência com vídeo (fatias com complemento e outras cores): abre a roda e cancela no centro
  AbrirRoda $vx $vy
  Mover ($cx + 134) $cy; Start-Sleep -Milliseconds 300
  Capturar '7-roda-video'
  Mover $cx $cy; Soltar; Start-Sleep 1
  if (RodaVisivel) { Falha 'Soltar no centro não fechou a roda' }

  # 4. Mais opções (última fatia, à esquerda do topo)
  AbrirRoda $ix $iy
  Mover ($cx - 95) ($cy - 95); Start-Sleep -Milliseconds 300
  Capturar '5-fatia-mais'
  Soltar; Start-Sleep 3
  Capturar '6-mais-opcoes'
  if (-not [Entrada]::IsWindowVisible([Entrada]::FindWindow([NullString]::Value, 'Multility'))) { Falha '"Mais opções" não abriu a janela' }
}
finally {
  [Entrada]::mouse_event(4, 0, 0, 0, $zero)
  Get-ChildItem $pasta | Format-Table Name, Length
  $log = "$env:LOCALAPPDATA\Multility\erros.log"
  if (Test-Path $log) { Get-Content $log; Falha 'O app registrou erros' }
  if ($app.HasExited) { Falha 'O app fechou durante o teste' } else { Stop-Process -Id $app.Id -Force }
}
if ($falhas) { exit 1 }
'Roda: tudo certo.'

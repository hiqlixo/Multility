# Teste da roda de formatos com mouse e teclado simulados sobre o Explorer do runner:
#   1. arrastar + Shift + soltar no topo  → converte (foto.png → foto.jpg) sem mexer no original;
#      antes de soltar, passeia dentro da fatia e confere que o destaque não pisca
#   2. arrastar + Shift + Shift           → a roda fecha e nada é convertido
#   3. arrastar + Shift + "Mais opções"   → abre a janela do Multility com os arquivos
#   4. arrastar sem arquivo (seleção na área vazia) + Shift → a roda não fica na tela
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
. $PSScriptRoot/arraste.ps1
New-Item -ItemType Directory -Force $Saida | Out-Null
$Saida = (Resolve-Path $Saida).Path
$pasta = Join-Path $env:RUNNER_TEMP 'Relatórios do mês'
New-Item -ItemType Directory -Force $pasta | Out-Null
Copy-Item assets\Multility-256.png "$pasta\foto.png"
Copy-Item assets\Multility-256.png "$pasta\Aula de violão 2026.mp4" # só o nome importa: nada converte este arquivo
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
# Começa um arrasto a partir de (x, y), leva até o meio da tela e toca a tecla.
$cx = 560; $cy = 400
function AbrirRoda([int]$x, [int]$y) {
  [Entrada]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 300
  Apertar; Mover $cx $cy; Start-Sleep -Milliseconds 200; TocarShift
}

$app = Start-Process $Exe -ArgumentList '--tray' -PassThru
Start-Sleep 6
Start-Process explorer.exe "`"$pasta`""
$itens = ItensDoExplorer 'foto*' 0 0 1000 700
$item = $itens | Where-Object { $_.Current.Name -like 'foto*' } | Select-Object -First 1
if (-not $item) { Capturar 'erro-explorer'; Falha 'Arquivo não encontrado na janela do Explorer'; exit 1 }
Start-Sleep 1
$r = $item.Current.BoundingRectangle
"Item: $($item.Current.Name) $r"
$video = $itens | Where-Object { $_.Current.Name -like 'Aula*' } | Select-Object -First 1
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
  # O destaque não pode piscar enquanto o cursor passa sobre o ícone e o texto da mesma fatia.
  $firme = [Entrada]::Cor($cx, $cy - 190); $piscadas = 0; $passos = 0
  foreach ($dy in 165, 157, 149, 141, 133, 125, 117) {
    foreach ($dx in -28, -20, -12, -4, 4, 12, 20, 28) {
      [Entrada]::SetCursorPos($cx + $dx, $cy - $dy) | Out-Null
      [Entrada]::mouse_event(1, 0, 0, 0, $zero)
      $passos++; $piscou = $false; $relogio = [Diagnostics.Stopwatch]::StartNew()
      while ($relogio.ElapsedMilliseconds -lt 60) {
        if ([Entrada]::Cor($cx, $cy - 190) -ne $firme) { $piscou = $true }
        Start-Sleep -Milliseconds 4
      }
      if ($piscou) { $piscadas++ }
    }
  }
  "Destaque da fatia: cor $('{0:X6}' -f $firme), piscou em $piscadas de $passos passos"
  if ($piscadas) { Falha "O destaque da fatia piscou em $piscadas de $passos passos dentro dela" }
  Mover $cx ($cy - 134) 4; Start-Sleep -Milliseconds 200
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

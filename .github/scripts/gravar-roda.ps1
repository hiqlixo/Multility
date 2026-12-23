# Grava o arraste com a roda de formatos (foto PNG → JPG) para o GIF do README: roda.mkv, sem perda, eventos.txt
# com o instante de cada passo e cursor.csv (ms;x;y) com o caminho do mouse, porque o Windows do runner não tem mouse
# e por isso não desenha o cursor: ele entra na montagem do GIF, na posição registrada. As fotos são desenhadas aqui: nada na tela vem de um computador de verdade.
# Rode num usuário sem outra janela do Explorer aberta e com o Multility fechado.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Ffmpeg, [Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
. $PSScriptRoot/arraste.ps1
New-Item -ItemType Directory -Force $Saida | Out-Null
$Saida = (Resolve-Path $Saida).Path

# Extensões à mostra, para se ver o .jpg nascer ao lado do .png, e miniaturas, que o Windows Server desliga.
$avancado = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
Set-ItemProperty $avancado HideFileExt 0 -Type DWord
Set-ItemProperty $avancado IconsOnly 0 -Type DWord
$pasta = "$env:SystemDrive\Fotos\Viagem"
Remove-Item $pasta -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $pasta | Out-Null

function Paisagem([string]$nome, [string]$ceu, [string]$horizonte, [string]$sol, [string]$longe, [string]$perto, [int]$semente) {
  $cor = { param($c) [System.Drawing.ColorTranslator]::FromHtml($c) }
  $w = 1200; $a = 900
  $bmp = [System.Drawing.Bitmap]::new($w, $a)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'
  $area = [System.Drawing.Rectangle]::new(0, 0, $w, $a)
  $g.FillRectangle([System.Drawing.Drawing2D.LinearGradientBrush]::new($area, (& $cor $ceu), (& $cor $horizonte), [single]90), $area)
  $g.FillEllipse([System.Drawing.SolidBrush]::new((& $cor $sol)), 760 - 90 * $semente, 190, 190, 190)
  foreach ($camada in @(@($longe, 540, 110, 210.0), @($perto, 690, 80, 330.0))) {
    $pontos = @([System.Drawing.PointF]::new(0, $a))
    for ($x = 0; $x -le $w; $x += 20) {
      $y = $camada[1] + $camada[2] * [Math]::Sin($x / $camada[3] + $semente * 1.7) + $camada[2] / 3 * [Math]::Sin($x / 70.0 + $semente)
      $pontos += [System.Drawing.PointF]::new($x, $y)
    }
    $pontos += [System.Drawing.PointF]::new($w, $a)
    $g.FillPolygon([System.Drawing.SolidBrush]::new((& $cor $camada[0])), [System.Drawing.PointF[]]$pontos)
  }
  $g.Dispose(); $bmp.Save("$pasta\$nome", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
Paisagem 'dunas.png' '#F7B267' '#FFE8C2' '#FFF6DF' '#E08D4F' '#B8623A' 1
Paisagem 'lago.png' '#5AA9E6' '#D9F0FF' '#FFF3B0' '#3D7EA6' '#1F5673' 2
Paisagem 'serra.png' '#6A4C93' '#FF9F80' '#FFE0A3' '#59407A' '#2E2347' 3

# Movimento com aceleração e freada, como o de uma mão.
$caminho = [System.Collections.Generic.List[string]]::new()
$relogio = [Diagnostics.Stopwatch]::StartNew()
function Deslizar([int]$x, [int]$y, [int]$ms) {
  $de = [System.Windows.Forms.Cursor]::Position
  $t = [Diagnostics.Stopwatch]::StartNew()
  do {
    $p = [Math]::Min(1, $t.ElapsedMilliseconds / $ms)
    $e = $p * $p * (3 - 2 * $p)
    $px = [int]($de.X + ($x - $de.X) * $e); $py = [int]($de.Y + ($y - $de.Y) * $e)
    [Entrada]::SetCursorPos($px, $py) | Out-Null
    $caminho.Add("$($relogio.ElapsedMilliseconds);$px;$py")
    [Entrada]::mouse_event(1, 0, 0, 0, $zero)
    Start-Sleep -Milliseconds 12
  } while ($p -lt 1)
}

$app = Start-Process $Exe -ArgumentList '--tray' -PassThru
$gravador = $null
try {
  Start-Sleep 6
  # Área gravada: 1024×720, a tela do runner sem a barra de tarefas. A janela passa 7 px por causa da borda invisível.
  Start-Process explorer.exe "`"$pasta`""
  $itens = ItensDoExplorer 'lago*' -7 0 1038 727
  if (-not $itens) { throw 'A pasta não abriu no Explorer.' }
  # Ícones grandes, com miniatura.
  $janela = (New-Object -ComObject Shell.Application).Windows() | Where-Object { $_.Document.Folder.Self.Path -eq $pasta } | Select-Object -First 1
  $janela.Document.CurrentViewMode = 1
  $janela.Document.IconSize = 128
  Start-Sleep 2
  $janela.Refresh()
  Start-Sleep 5
  $itens = ItensDoExplorer 'lago*' -7 0 1038 727
  $r = ($itens | Where-Object { $_.Current.Name -like 'lago*' } | Select-Object -First 1).Current.BoundingRectangle
  "Item: $r"
  $ix = [int]($r.X + $r.Width / 2); $iy = [int]($r.Y + $r.Height / 3)
  $cx = 560; $cy = 440
  [Entrada]::SetCursorPos(860, 600) | Out-Null
  Start-Sleep 1

  $relogio.Restart()
  function Marcar([string]$passo) { "$([int]$relogio.ElapsedMilliseconds) $passo" | Tee-Object -Append "$Saida\eventos.txt" }
  Remove-Item "$Saida\eventos.txt" -ErrorAction SilentlyContinue
  $gravador = Start-Process $Ffmpeg -PassThru -NoNewWindow -ArgumentList (
    '-hide_banner -loglevel warning -y -f gdigrab -framerate 25 -draw_mouse 1 -offset_x 0 -offset_y 0 -video_size 1024x720 -i desktop ' +
    "-t 16 -c:v libx264rgb -preset ultrafast -qp 0 `"$Saida\roda.mkv`"")
  Start-Sleep 2
  Marcar 'inicio'
  Deslizar $ix $iy 900; Start-Sleep -Milliseconds 300
  Apertar; Marcar 'arrasta'
  Deslizar $cx $cy 1000; Start-Sleep -Milliseconds 300
  Marcar 'shift'
  TocarShift
  if (-not (RodaVisivel)) { throw 'A roda não abriu.' }
  Deslizar ($cx + 134) $cy 600; Start-Sleep -Milliseconds 550
  Deslizar ($cx + 95) ($cy - 95) 400; Start-Sleep -Milliseconds 450
  Deslizar $cx ($cy - 134) 400; Start-Sleep -Milliseconds 700
  Marcar 'solta'
  Soltar
  for ($i = 0; $i -lt 40 -and -not (Test-Path "$pasta\lago.jpg"); $i++) { Start-Sleep -Milliseconds 100 }
  Marcar 'pronto'
  $caminho | Set-Content "$Saida\cursor.csv"
  Copy-Item "$pasta\lago.png" $Saida # a miniatura que acompanha o cursor no GIF
  if (-not $gravador.WaitForExit(40000)) { throw 'A gravação não terminou.' }
  if (-not (Test-Path "$pasta\lago.jpg")) { throw 'Soltar na fatia não gerou lago.jpg.' }
}
finally {
  [Entrada]::mouse_event(4, 0, 0, 0, $zero)
  if ($gravador -and -not $gravador.HasExited) { Stop-Process -Id $gravador.Id -Force }
  if (-not $app.HasExited) { Stop-Process -Id $app.Id -Force }
}
Get-ChildItem $Saida | Format-Table Name, Length

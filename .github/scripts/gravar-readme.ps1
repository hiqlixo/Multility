# Grava as animações do README com o app de verdade: mouse e teclado simulados sobre a janela do Multility e a do Explorer.
# Cada cena sai em três arquivos, que montar-gifs.py transforma em GIF:
#   <cena>.mkv       vídeo sem perda
#   <cena>.csv       ms;x;y do mouse. O Windows do runner não tem mouse e não desenha o cursor: a montagem o acrescenta ali.
#   <cena>.txt       ms|teclas|legenda
# Fotos, vídeo e PDF são gerados aqui: nada na tela vem de um computador de verdade.
# Só para máquina descartável (runner): mexe no mouse, no teclado, no Explorer e na resolução da tela.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Ferramentas, [Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
. $PSScriptRoot/arraste.ps1
New-Item -ItemType Directory -Force $Saida | Out-Null
$Saida = (Resolve-Path $Saida).Path
$Ferramentas = (Resolve-Path $Ferramentas).Path
$ffmpeg = "$Ferramentas\ffmpeg\ffmpeg.exe"
$falhas = @()

# ---------------------------------------------------------------- arquivos de exemplo

function Paisagem([string]$arquivo, [string]$ceu, [string]$horizonte, [string]$sol, [string]$longe, [string]$perto, [int]$semente) {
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
  $g.Dispose(); $bmp.Save($arquivo, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

$fotos = "$env:SystemDrive\Fotos\Viagem"; $mistos = "$env:SystemDrive\Fotos\Lisboa"
Remove-Item $fotos, $mistos -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $fotos, $mistos | Out-Null
Paisagem "$fotos\dunas.png" '#F7B267' '#FFE8C2' '#FFF6DF' '#E08D4F' '#B8623A' 1
Paisagem "$fotos\lago.png" '#5AA9E6' '#D9F0FF' '#FFF3B0' '#3D7EA6' '#1F5673' 2
Paisagem "$fotos\serra.png" '#6A4C93' '#FF9F80' '#FFE0A3' '#59407A' '#2E2347' 3
Copy-Item "$fotos\serra.png" "$mistos\mirante.png"
& $ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=1280x720:rate=25:duration=6' -f lavfi -i 'sine=frequency=440:duration=6' `
  -c:v libx264 -preset ultrafast -crf 14 -pix_fmt yuv420p -c:a aac -b:a 160k -shortest "$mistos\passeio.mp4"
# Seis páginas: o mapa está deitado, há uma em branco e o roteiro ficou para o fim.
@'
%!PS
<< /PageSize [595 842] >> setpagedevice
/linhas { /y exch def /w exch def 0.80 setgray 9 { 60 y w 12 rectfill /y y 44 sub def /w w 0.93 mul def } repeat } def
/pagina { setrgbcolor 0 672 595 170 rectfill 1 setgray /Helvetica-Bold findfont 76 scalefont setfont 48 725 moveto show 470 590 linhas showpage } def
(Capa) 0.93 0.45 0.25 pagina
(Passeios) 0.20 0.55 0.52 pagina
gsave 595 0 translate 90 rotate
0.86 0.92 0.97 setrgbcolor 0 0 842 595 rectfill
0.35 0.62 0.85 setrgbcolor 0 0 842 170 rectfill
0.98 0.80 0.45 setrgbcolor 420 330 120 0 360 arc fill
0.16 0.32 0.55 setrgbcolor 0 445 842 150 rectfill
1 setgray /Helvetica-Bold findfont 84 scalefont setfont 48 490 moveto (Mapa) show
grestore showpage
showpage
(Roteiro) 0.42 0.33 0.68 pagina
(Hotel) 0.80 0.55 0.15 pagina
'@ | Set-Content "$mistos\p.ps" -Encoding ascii
& "$Ferramentas\ghostscript\gswin64c.exe" -q -dBATCH -dNOPAUSE -dAutoRotatePages=/None -sDEVICE=pdfwrite "-sOutputFile=$mistos\viagem.pdf" "$mistos\p.ps"
Remove-Item "$mistos\p.ps"

# ---------------------------------------------------------------- mouse, teclado e gravação

$caminho = [System.Collections.Generic.List[string]]::new()
$legendas = [System.Collections.Generic.List[string]]::new()
$relogio = [Diagnostics.Stopwatch]::StartNew()
$origem = @(0, 0)

# Movimento com aceleração e freada, como o de uma mão.
function Deslizar([int]$x, [int]$y, [int]$ms) {
  $de = [System.Windows.Forms.Cursor]::Position
  $t = [Diagnostics.Stopwatch]::StartNew()
  do {
    $p = [Math]::Min(1, $t.ElapsedMilliseconds / $ms)
    $e = $p * $p * (3 - 2 * $p)
    $px = [int]($de.X + ($x - $de.X) * $e); $py = [int]($de.Y + ($y - $de.Y) * $e)
    [Entrada]::SetCursorPos($px, $py) | Out-Null
    $caminho.Add("$($relogio.ElapsedMilliseconds);$($px - $origem[0]);$($py - $origem[1])")
    [Entrada]::mouse_event(1, 0, 0, 0, $zero)
    Start-Sleep -Milliseconds 12
  } while ($p -lt 1)
}
function Pausa([int]$ms) { Start-Sleep -Milliseconds $ms }
function Clicar { [Entrada]::mouse_event(2, 0, 0, 0, $zero); Pausa 70; [Entrada]::mouse_event(4, 0, 0, 0, $zero); Pausa 150 }
function Teclas([string]$t) { [System.Windows.Forms.SendKeys]::SendWait($t) }
function Digitar([string]$texto) { foreach ($c in $texto.ToCharArray()) { Teclas $c; Pausa 85 } }
function Legenda([string]$teclas, [string]$texto) { $legendas.Add("$($relogio.ElapsedMilliseconds)|$teclas|$texto") }
function EsperarArquivos([string[]]$arquivos, [int]$segundos = 20) {
  for ($i = 0; $i -lt $segundos * 10; $i++) { if (-not ($arquivos | Where-Object { -not (Test-Path $_) })) { return }; Pausa 100 }
  throw "Não gerou: $($arquivos | Where-Object { -not (Test-Path $_) })"
}

# Grava a área (x, y, l, a) da tela enquanto o roteiro roda.
function Cena([string]$nome, [int[]]$area, [scriptblock]$roteiro) {
  "Cena: $nome"
  $script:origem = $area[0], $area[1]
  $caminho.Clear(); $legendas.Clear()
  $p = [System.Windows.Forms.Cursor]::Position
  $caminho.Add("0;$($p.X - $area[0]);$($p.Y - $area[1])")
  $info = [Diagnostics.ProcessStartInfo]::new($ffmpeg)
  $info.Arguments = '-hide_banner -loglevel warning -y -f gdigrab -framerate 25 -draw_mouse 0 ' +
    "-offset_x $($area[0]) -offset_y $($area[1]) -video_size $($area[2])x$($area[3]) -i desktop " +
    "-t 60 -c:v libx264rgb -preset ultrafast -qp 0 `"$Saida\$nome.mkv`""
  $info.RedirectStandardInput = $true; $info.UseShellExecute = $false
  $relogio.Restart()
  $gravador = [Diagnostics.Process]::Start($info)
  try {
    Pausa 1500
    Legenda '#' 'inicio'
    & $roteiro
    Legenda '#' 'fim'
    Pausa 300
  }
  finally {
    [Entrada]::mouse_event(4, 0, 0, 0, $zero)
    $gravador.StandardInput.Write('q'); $gravador.StandardInput.Close()
    if (-not $gravador.WaitForExit(20000)) { $gravador.Kill() }
    $caminho | Set-Content "$Saida\$nome.csv"
    $legendas | Set-Content "$Saida\$nome.txt"
  }
}
function Tentar([string]$nome, [scriptblock]$bloco) {
  try { & $bloco }
  catch { "::error::Cena ${nome}: $_"; $_.ScriptStackTrace; $script:falhas += $nome }
  finally { Get-Process Multility -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }
}

# Janela do Multility no lugar, pronta para usar.
$janelaApp = 60, 40, 1080, 700
function AbrirApp([string[]]$argumentos) {
  if ($argumentos) { Start-Process $Exe -ArgumentList $argumentos } else { Start-Process $Exe }
  for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep 1
    $h = [Entrada]::FindWindow([NullString]::Value, 'Multility')
    if ($h -ne [IntPtr]::Zero -and [Entrada]::IsWindowVisible($h)) { break }
  }
  Start-Sleep 3
  [Entrada]::MoveWindow($h, $janelaApp[0], $janelaApp[1], $janelaApp[2], $janelaApp[3], $true) | Out-Null
  [Entrada]::SetForegroundWindow($h) | Out-Null
  $script:app = $h
  # Um clique no vazio da barra lateral garante o foco do teclado.
  [Entrada]::SetCursorPos($janelaApp[0] + 120, $janelaApp[1] + 580) | Out-Null; Pausa 200; Clicar
  Start-Sleep 3
}
# Elementos da janela pelo nome (UI Automation, com os textos de dentro dos modelos), na ordem da tela.
$pedido = [System.Windows.Automation.CacheRequest]::new()
$pedido.TreeFilter = [System.Windows.Automation.Automation]::RawViewCondition
function Achar([System.Windows.Automation.AutomationProperty]$propriedade, $valor) {
  $ativo = $pedido.Activate()
  try {
    $cond = [System.Windows.Automation.PropertyCondition]::new($propriedade, $valor)
    $todos = [System.Windows.Automation.AutomationElement]::FromHandle($app).FindAll('Descendants', $cond) |
      ForEach-Object { $_.Current } | Where-Object { -not $_.IsOffscreen -and $_.BoundingRectangle.Width -gt 0 }
    return @($todos)
  }
  finally { $ativo.Dispose() }
}
function Centro($elemento) { $r = $elemento.BoundingRectangle; [int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2) }
$ae = [System.Windows.Automation.AutomationElement]
function ClicarEm([string]$nome, [int]$ms = 700) {
  $e = Achar $ae::NameProperty $nome | Select-Object -First 1
  if (-not $e) { throw "'$nome' não está na tela." }
  $c = Centro $e
  Deslizar $c[0] $c[1] $ms; Pausa 200; Clicar
}

# ---------------------------------------------------------------- cenas

# Roda de formatos: na resolução original do runner (1024×768), em que o aviso do canto cabe na área gravada.
Tentar 'roda' {
  $avancado = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
  Set-ItemProperty $avancado HideFileExt 0 -Type DWord # para se ver o .jpg nascer ao lado do .png
  Set-ItemProperty $avancado IconsOnly 0 -Type DWord   # miniaturas, que o Windows Server desliga
  Start-Process $Exe -ArgumentList '--tray'
  Start-Sleep 6
  # A janela passa 7 px da tela por causa da borda invisível.
  Start-Process explorer.exe "`"$fotos`""
  if (-not (ItensDoExplorer 'lago*' -7 0 1038 727)) { throw 'A pasta não abriu no Explorer.' }
  $janela = (New-Object -ComObject Shell.Application).Windows() | Where-Object { $_.Document.Folder.Self.Path -eq $fotos } | Select-Object -First 1
  $janela.Document.CurrentViewMode = 1
  $janela.Document.IconSize = 128
  Start-Sleep 2
  $janela.Refresh()
  Start-Sleep 5
  $r = (ItensDoExplorer 'lago*' -7 0 1038 727 | Where-Object { $_.Current.Name -like 'lago*' } | Select-Object -First 1).Current.BoundingRectangle
  $cx = 560; $cy = 440
  [Entrada]::SetCursorPos(860, 600) | Out-Null
  Start-Sleep 1
  Cena 'roda' (0, 0, 1024, 720) {
    Legenda '' 'Arraste o arquivo, como sempre'
    Pausa 500
    Deslizar ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 3)) 900; Pausa 300
    Apertar
    Deslizar $cx $cy 1000; Pausa 300
    Legenda 'Shift' 'Um toque, e a roda abre no cursor'
    TocarShift
    if (-not (RodaVisivel)) { throw 'A roda não abriu.' }
    Pausa 500
    Deslizar ($cx + 134) $cy 600; Pausa 550
    Deslizar ($cx + 95) ($cy - 95) 400; Pausa 450
    Legenda '' 'Solte no formato que quiser'
    Deslizar $cx ($cy - 134) 400; Pausa 900
    Soltar
    Legenda '' 'Pronto: o JPG saiu ao lado do original'
    EsperarArquivos "$fotos\lago.jpg"
    Pausa 4200
  }
  $janela.Quit()
}

Set-DisplayResolution -Width 1920 -Height 1080 -Force
Start-Sleep 3

Tentar 'busca' {
  AbrirApp
  [Entrada]::SetCursorPos($janelaApp[0] + 620, $janelaApp[1] + 420) | Out-Null
  Cena 'busca' $janelaApp {
    Legenda 'Ctrl,K' 'Busque o que você quer fazer'
    Pausa 700
    Teclas '^k'; Pausa 700
    Digitar 'juntar pdf'; Pausa 900
    Legenda 'Enter' 'A ferramenta abre na hora'
    Pausa 400
    Teclas '{ENTER}'; Pausa 2000
    Legenda 'Ctrl,K' 'De qualquer tela'
    Pausa 300
    Teclas '^k'; Pausa 600
    Digitar 'senha'; Pausa 900
    Legenda 'Enter' 'Gerador de senhas'
    Pausa 200
    Teclas '{ENTER}'; Pausa 2300
  }
}

Tentar 'conversor' {
  AbrirApp '--open=converter', "$mistos\mirante.png", "$mistos\passeio.mp4", "$mistos\viagem.pdf"
  [Entrada]::SetCursorPos($janelaApp[0] + 420, $janelaApp[1] + 480) | Out-Null
  Cena 'conversor' $janelaApp {
    Legenda '' 'Uma foto, um vídeo e um PDF na mesma fila'
    Pausa 1500
    Legenda '' 'Escolha o formato de cada tipo'
    ClicarEm 'WebP'; Pausa 500
    ClicarEm 'MP3'; Pausa 700
    Legenda '' 'Converta tudo de uma vez'
    ClicarEm 'Converter 3 arquivos'
    EsperarArquivos "$mistos\mirante.webp", "$mistos\passeio.mp3"
    Pausa 1500
    Legenda '' 'Os originais continuam no lugar'
    Pausa 2200
  }
}

Tentar 'organizar' {
  AbrirApp '--open=reorder-pdf', "$mistos\viagem.pdf"
  Start-Sleep 2
  function Paginas {
    Achar $ae::ControlTypeProperty ([System.Windows.Automation.ControlType]::ListItem) | Where-Object { $_.BoundingRectangle.Height -gt 180 }
  }
  # Passa o mouse na miniatura e clica no botão que aparece no canto dela.
  function Acao([int]$pagina, [string]$dica) {
    $c = Centro @(Paginas)[$pagina]
    Deslizar $c[0] $c[1] 800; Pausa 350
    $r = @(Paginas)[$pagina].BoundingRectangle
    $b = Achar $ae::HelpTextProperty $dica | Where-Object { $r.Contains($_.BoundingRectangle) } | Select-Object -First 1
    if (-not $b) { throw "Botão '$dica' não apareceu na página $pagina." }
    $c = Centro $b
    Deslizar $c[0] $c[1] 450; Pausa 250; Clicar
  }
  if (@(Paginas).Count -lt 6) { throw "Só $(@(Paginas).Count) páginas na tela." }
  [Entrada]::SetCursorPos($janelaApp[0] + 620, $janelaApp[1] + 640) | Out-Null
  Cena 'organizar' $janelaApp {
    Legenda '' 'Gire a página que veio deitada'
    Pausa 700
    Acao 2 'Girar 90°'; Pausa 900
    Legenda '' 'Exclua a que está em branco'
    Acao 3 'Excluir página'; Pausa 900
    Legenda '' 'Arraste para mudar a ordem'
    $p = @(Paginas); $de = Centro $p[3]; $r = $p[1].BoundingRectangle
    Deslizar $de[0] $de[1] 600; Pausa 250
    Apertar
    Deslizar ([int]($r.X + $r.Width * 0.25)) ([int]($r.Y + $r.Height / 2)) 1200; Pausa 400
    Soltar; Pausa 900
    Legenda '' 'Salve uma cópia: o original não muda'
    $s = Achar $ae::ControlTypeProperty ([System.Windows.Automation.ControlType]::Button) | Where-Object { $_.Name -like 'Salvar*' } | Select-Object -First 1
    if (-not $s) { throw 'Botão de salvar não encontrado.' }
    $c = Centro $s
    Deslizar $c[0] $c[1] 900; Pausa 250; Clicar
    EsperarArquivos "$mistos\viagem_organizado.pdf"
    Pausa 2600
  }
}

Get-ChildItem $Saida | Format-Table Name, Length
if ($falhas) { "Cenas com falha: $($falhas -join ', ')"; exit 1 }

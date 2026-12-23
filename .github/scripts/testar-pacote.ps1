# Uso: testar-pacote.ps1 -Pasta <pasta com o Multility.exe>
param([Parameter(Mandatory)][string]$Pasta)
# Roda o Multility.exe publicado (single-file) sem as variáveis MULTILITY_*: ele precisa achar FFmpeg, QPDF,
# Ghostscript e Tesseract nas subpastas do pacote e carregar ImageMagick e PDFium. Pasta com espaço e acento
# de propósito (como "Documentos\Relatórios do mês").
Get-ChildItem Env:MULTILITY_* | ForEach-Object { Remove-Item "Env:$($_.Name)" }
$exe = (Resolve-Path (Join-Path $Pasta 'Multility.exe')).Path
$out = Join-Path $env:RUNNER_TEMP 'teste-pacote'
$am = Join-Path $out 'Relatórios do mês'
New-Item -ItemType Directory -Force $am | Out-Null
Copy-Item assets\Multility-256.png "$am\foto1.png"
Copy-Item assets\Multility-256.png "$am\foto2.png"
Copy-Item .github\amostras\escaneado.png "$am\"
Copy-Item .github\amostras-rede\remoto.html "$am\"
& "$Pasta\ffmpeg\ffmpeg.exe" -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=320x240:rate=25:duration=3' `
  -f lavfi -i 'sine=frequency=440:duration=3' -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac -shortest "$am\video.mp4"
# Start-Process junta os argumentos com espaço: caminhos vão entre aspas.
function Q([string]$path) { '"' + $path + '"' }
$runs = @(
  @{ name = 'imagemagick'; args = @('--open=compress-image', '--run', (Q "$am\foto1.png")); out = 'foto1_comprimida.png' },
  @{ name = 'pdfsharp'; args = @('--open=images-to-pdf', '--run', (Q "$am\foto1.png"), (Q "$am\foto2.png")); out = 'foto1_e_outras.pdf' },
  @{ name = 'pdfium'; args = @('--open=pdf-to-images', '--run', (Q "$am\foto1_e_outras.pdf")); out = 'foto1_e_outras_p1.png' },
  @{ name = 'qpdf'; args = @('--open=protect-pdf', '--run', '--password=teste', (Q "$am\foto1_e_outras.pdf")); out = 'foto1_e_outras_protegido.pdf' },
  # Ghostscript: "Já otimizado" também vale (o gs rodou); o que não pode é erro.
  @{ name = 'ghostscript'; args = @('--open=compress-pdf', '--run', (Q "$am\foto1_e_outras.pdf")); out = $null },
  @{ name = 'ffmpeg'; args = @('--open=trim-media', '--run', '--start=0', '--end=2', (Q "$am\video.mp4")); out = 'video_aparado.mp4' },
  @{ name = 'tesseract'; args = @('--open=ocr-pdf', '--run', (Q "$am\escaneado.png")); out = 'escaneado_ocr.pdf' },
  # WebView2 com um documento que tenta sair para a rede (auditar-rede.ps1 confere): o PDF sai, com o aviso.
  @{ name = 'webview2'; args = @('--open=converter', '--mode=markup:markup-pdf', '--run', (Q "$am\remoto.html")); out = 'remoto.pdf'; aviso = 'ficaram de fora' }
)
$failed = $false
foreach ($r in $runs) {
  $a = @("--diag=$(Q $out)", "--name=$($r.name)") + $r.args
  $p = Start-Process -FilePath $exe -ArgumentList $a -PassThru
  if (-not $p.WaitForExit(120000)) { Stop-Process $p -Force; "::error::$($r.name): o app não terminou"; $failed = $true; continue }
  $report = Get-Content "$out\$($r.name).txt" -ErrorAction SilentlyContinue
  $report | Select-String '^(result|resultError|job):' | ForEach-Object { "$($r.name) $($_.Line)" }
  if ($r.aviso) { if (-not ($report -match "^job: .*$($r.aviso)")) { "::error::$($r.name): faltou o aviso"; $failed = $true } }
  elseif (-not ($report -match '^result: \S')) { "::error::$($r.name): sem resultado"; $failed = $true }
  if ($report -match '^resultError: True') { "::error::$($r.name): terminou com erro"; $failed = $true }
  if ($r.out -and -not (Test-Path "$am\$($r.out)")) { "::error::$($r.name): não gerou $($r.out)"; $failed = $true }
}
Get-ChildItem $am | Format-Table Name, Length
if ($failed) { exit 1 }

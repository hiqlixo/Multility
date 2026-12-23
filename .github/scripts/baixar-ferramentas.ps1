# Baixa os programas externos que o Multility usa e os deixa em tools\<nome>\,
# prontos para copiar ao lado do Multility.exe. Também exporta as variáveis MULTILITY_* para os testes.
#   ffmpeg       build GPL do BtbN (áudio e vídeo)
#   qpdf         QPDF oficial, msvc64 (senha de PDF) — Apache-2.0
#   ghostscript  Ghostscript oficial, 64 bits (compressão de PDF) — AGPL-3.0 (o Multility também é)
#   tesseract    Tesseract OCR para Windows (build da UB Mannheim publicado nas releases de tesseract-ocr/tesseract)
#                — Apache-2.0; as DLLs que o acompanham têm licenças próprias (MIT, BSD, LGPL...).
#                Modelos por/eng de tesseract-ocr/tessdata — Apache-2.0.
# A licença de cada um vai junto na subpasta, e tools\versoes.json diz exatamente o que foi baixado: é por ele que
# .github/scripts/reunir-fontes.sh publica o código-fonte correspondente, como a GPL e a AGPL exigem.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Join-Path $PWD 'tools'
$tmp = Join-Path $env:RUNNER_TEMP 'baixar-ferramentas'
New-Item -ItemType Directory -Force $root, $tmp | Out-Null
# Rede do runner às vezes falha no meio: tenta de novo antes de derrubar o build.
$PSDefaultParameterValues['Invoke-WebRequest:MaximumRetryCount'] = 3
$PSDefaultParameterValues['Invoke-WebRequest:RetryIntervalSec'] = 10
$PSDefaultParameterValues['Invoke-RestMethod:MaximumRetryCount'] = 3
$PSDefaultParameterValues['Invoke-RestMethod:RetryIntervalSec'] = 10
$headers = @{ 'User-Agent' = 'multility-ci' }
if ($env:GITHUB_TOKEN) { $headers.Authorization = "Bearer $env:GITHUB_TOKEN" }

$versoes = [ordered]@{}

function Get-LatestAsset([string]$repo, [string]$pattern) {
  $release = Invoke-RestMethod -Headers $headers "https://api.github.com/repos/$repo/releases/latest"
  $asset = $release.assets | Where-Object { $_.name -match $pattern } | Select-Object -First 1
  if (-not $asset) { throw "Nenhum arquivo '$pattern' na última versão de $repo ($($release.tag_name))." }
  "$repo $($release.tag_name): $($asset.name)" | Write-Host
  $versoes[($repo -split '/')[1]] = $release.tag_name
  $file = Join-Path $tmp $asset.name
  Invoke-WebRequest -Headers $headers $asset.browser_download_url -OutFile $file
  return $file
}

# FFmpeg: a versão estável mais nova (ffmpeg-nX.Y-latest-win64-gpl-X.Y.zip) em vez do "master" diário, que pode
# trazer regressões. Se o nome dos arquivos mudar, cai para o master.
$zip = Join-Path $tmp 'ffmpeg.zip'
$ffUrl = 'https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip'
try {
  $ffRelease = Invoke-RestMethod -Headers $headers 'https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/tags/latest'
  $stable = $ffRelease.assets |
    Where-Object { $_.name -match '^ffmpeg-n\d+(\.\d+)+-latest-win64-gpl-[\d.]+\.zip$' } |
    Sort-Object { [version]($_.name -replace '^ffmpeg-n([\d.]+)-latest.*$', '$1') } -Descending |
    Select-Object -First 1
  if ($stable) { $ffUrl = $stable.browser_download_url } else { Write-Warning 'Nenhuma versão estável do FFmpeg encontrada; usando o master.' }
} catch {
  Write-Warning "Não foi possível listar as versões do FFmpeg ($_); usando o master."
}
"FFmpeg: $ffUrl" | Write-Host
Invoke-WebRequest $ffUrl -OutFile $zip
Expand-Archive $zip -DestinationPath (Join-Path $tmp 'ffmpeg') -Force
New-Item -ItemType Directory -Force "$root\ffmpeg" | Out-Null
Copy-Item (Get-ChildItem (Join-Path $tmp 'ffmpeg') -Recurse -Filter ffmpeg.exe | Select-Object -First 1).FullName "$root\ffmpeg\"
Copy-Item (Get-ChildItem (Join-Path $tmp 'ffmpeg') -Recurse -Filter LICENSE.txt | Select-Object -First 1).FullName "$root\ffmpeg\LICENSE-ffmpeg.txt"
# Os scripts de compilação do BtbN dizem o commit de cada biblioteca embutida; a tag "latest" aponta para os deste binário.
$versoes['ffmpeg'] = (& "$root\ffmpeg\ffmpeg.exe" -version | Select-Object -First 1) -replace '^ffmpeg version (\S+).*$', '$1'
$versoes['FFmpeg-Builds'] = (Invoke-RestMethod -Headers $headers 'https://api.github.com/repos/BtbN/FFmpeg-Builds/commits/latest').sha

# QPDF: bin\qpdf.exe + DLLs
$zip = Get-LatestAsset 'qpdf/qpdf' '^qpdf-[\d.]+-msvc64\.zip$'
Expand-Archive $zip -DestinationPath (Join-Path $tmp 'qpdf') -Force
$bin = (Get-ChildItem (Join-Path $tmp 'qpdf') -Recurse -Filter qpdf.exe | Select-Object -First 1).Directory.FullName
New-Item -ItemType Directory -Force "$root\qpdf" | Out-Null
Copy-Item "$bin\*" "$root\qpdf\"

# Ghostscript: instalador NSIS; o 7-Zip extrai sem instalar. Basta o executável de console e a DLL.
$exe = Get-LatestAsset 'ArtifexSoftware/ghostpdl-downloads' '^gs\d+w64\.exe$'
& 7z x $exe "-o$(Join-Path $tmp 'gs')" -y | Out-Null
$gsBin = (Get-ChildItem (Join-Path $tmp 'gs') -Recurse -Filter gswin64c.exe | Select-Object -First 1).Directory.FullName
New-Item -ItemType Directory -Force "$root\ghostscript" | Out-Null
Copy-Item "$gsBin\gswin64c.exe", "$gsBin\gsdll64.dll" "$root\ghostscript\"
Copy-Item (Join-Path (Split-Path $gsBin) 'doc\COPYING') "$root\ghostscript\LICENSE-ghostscript.txt"

# Tesseract: instalador NSIS (64 bits); o 7-Zip extrai sem instalar. Ficam o executável, as DLLs de que ele
# precisa (as do Pango/Cairo/ICU/GLib só servem às ferramentas de treino) e a pasta tessdata com configs e pdf.ttf,
# que o renderizador de PDF usa. Os modelos de idioma não vêm no instalador: baixados à parte.
# Versão fixa: o código-fonte das DLLs GPL/LGPL publicado em cada release (reunir-fontes.sh) precisa ser o desta versão.
# Ao atualizar, confira as versões das DLLs. Lista: https://github.com/UB-Mannheim/tesseract/wiki
$tessTag = '5.5.3'
$exe = Join-Path $tmp 'tesseract-setup.exe'
Invoke-WebRequest -Headers $headers "https://github.com/tesseract-ocr/tesseract/releases/download/$tessTag/tesseract-ocr-w64-setup-5.5.3.20260724.exe" -OutFile $exe
$versoes['tesseract'] = $tessTag
$tessTmp = Join-Path $tmp 'tesseract'
& 7z x $exe "-o$tessTmp" -y | Out-Null
if ($LASTEXITCODE -ne 0) { throw "7-Zip não conseguiu extrair o instalador do Tesseract ($exe)." }
$tessExe = Get-ChildItem $tessTmp -Recurse -Filter tesseract.exe | Select-Object -First 1
if (-not $tessExe) { throw "tesseract.exe não encontrado dentro do instalador ($exe)." }
$tessBin = $tessExe.Directory.FullName
$tessOut = "$root\tesseract"
New-Item -ItemType Directory -Force $tessOut, "$tessOut\tessdata" | Out-Null
Copy-Item $tessExe.FullName "$tessOut\"
$trainingOnly = '^lib(cairo|datrie|ffi|fontconfig|freetype|fribidi|gio|glib|gmodule|gobject|graphite|harfbuzz|icu|pango|pcre2|pixman|thai)'
Get-ChildItem $tessBin -Filter *.dll | Where-Object { $_.Name -notmatch $trainingOnly } | Copy-Item -Destination "$tessOut\"
if (Test-Path "$tessBin\tessdata") {
  Copy-Item "$tessBin\tessdata\*" "$tessOut\tessdata\" -Recurse -Force -Exclude *.jar
}
if (Test-Path "$tessBin\doc\LICENSE") { Copy-Item "$tessBin\doc\LICENSE" "$tessOut\LICENSE-tesseract.txt" }
# Garantia, se um instalador futuro deixar de trazer algum destes: vêm do código-fonte do Tesseract.
foreach ($f in 'pdf.ttf', 'configs/pdf', 'configs/txt') {
  $dest = Join-Path "$tessOut\tessdata" $f
  if (-not (Test-Path $dest)) {
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Invoke-WebRequest -Headers $headers "https://raw.githubusercontent.com/tesseract-ocr/tesseract/main/tessdata/$f" -OutFile $dest
  }
}
# Modelos (tessdata padrão: o mesmo dos pacotes do Linux; melhor que o "fast" e bem mais rápido que o "best").
foreach ($lang in 'por', 'eng') {
  $dest = "$tessOut\tessdata\$lang.traineddata"
  Invoke-WebRequest -Headers $headers "https://raw.githubusercontent.com/tesseract-ocr/tessdata/main/$lang.traineddata" -OutFile $dest
  if ((Get-Item $dest).Length -lt 1MB) { throw "Modelo $lang.traineddata veio incompleto." }
}

& "$root\qpdf\qpdf.exe" --version | Select-Object -First 1
& "$root\ghostscript\gswin64c.exe" --version
& "$tessOut\tesseract.exe" --version
if ($LASTEXITCODE -ne 0) { throw "tesseract.exe não roda (código $LASTEXITCODE; falta alguma DLL?)." }
$langs = & "$tessOut\tesseract.exe" --list-langs --tessdata-dir "$tessOut\tessdata" 2>&1 | Out-String
$langs | Write-Host
if ($langs -notmatch '(?m)^por\s*$' -or $langs -notmatch '(?m)^eng\s*$') { throw "O Tesseract não enxerga os modelos por/eng." }

$versoes | ConvertTo-Json | Out-File "$root\versoes.json" -Encoding utf8NoBOM
Get-Content "$root\versoes.json" | Write-Host

if ($env:GITHUB_ENV) {
  "MULTILITY_FFMPEG=$root\ffmpeg\ffmpeg.exe" | Out-File -Append $env:GITHUB_ENV
  "MULTILITY_QPDF=$root\qpdf\qpdf.exe" | Out-File -Append $env:GITHUB_ENV
  "MULTILITY_GHOSTSCRIPT=$root\ghostscript\gswin64c.exe" | Out-File -Append $env:GITHUB_ENV
  "MULTILITY_TESSERACT=$root\tesseract\tesseract.exe" | Out-File -Append $env:GITHUB_ENV
}

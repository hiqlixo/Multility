# Baixa os programas externos que o Multility usa e os deixa em tools\<nome>\,
# prontos para copiar ao lado do Multility.exe. Também exporta as variáveis MULTILITY_* para os testes.
#   ffmpeg       build GPL do BtbN (áudio e vídeo)
#   qpdf         QPDF oficial, msvc64 (senha de PDF) — Apache-2.0
#   ghostscript  Ghostscript oficial, 64 bits (compressão de PDF) — AGPL; uso pessoal
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Join-Path $PWD 'tools'
$tmp = Join-Path $env:RUNNER_TEMP 'baixar-ferramentas'
New-Item -ItemType Directory -Force $root, $tmp | Out-Null
$headers = @{ 'User-Agent' = 'multility-ci' }
if ($env:GITHUB_TOKEN) { $headers.Authorization = "Bearer $env:GITHUB_TOKEN" }

function Get-LatestAsset([string]$repo, [string]$pattern) {
  $release = Invoke-RestMethod -Headers $headers "https://api.github.com/repos/$repo/releases/latest"
  $asset = $release.assets | Where-Object { $_.name -match $pattern } | Select-Object -First 1
  if (-not $asset) { throw "Nenhum arquivo '$pattern' na última versão de $repo ($($release.tag_name))." }
  "$repo $($release.tag_name): $($asset.name)" | Write-Host
  $file = Join-Path $tmp $asset.name
  Invoke-WebRequest -Headers $headers $asset.browser_download_url -OutFile $file
  return $file
}

# FFmpeg
$zip = Join-Path $tmp 'ffmpeg.zip'
Invoke-WebRequest 'https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip' -OutFile $zip
Expand-Archive $zip -DestinationPath (Join-Path $tmp 'ffmpeg') -Force
New-Item -ItemType Directory -Force "$root\ffmpeg" | Out-Null
Copy-Item (Get-ChildItem (Join-Path $tmp 'ffmpeg') -Recurse -Filter ffmpeg.exe | Select-Object -First 1).FullName "$root\ffmpeg\"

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

& "$root\qpdf\qpdf.exe" --version | Select-Object -First 1
& "$root\ghostscript\gswin64c.exe" --version

if ($env:GITHUB_ENV) {
  "MULTILITY_FFMPEG=$root\ffmpeg\ffmpeg.exe" | Out-File -Append $env:GITHUB_ENV
  "MULTILITY_QPDF=$root\qpdf\qpdf.exe" | Out-File -Append $env:GITHUB_ENV
  "MULTILITY_GHOSTSCRIPT=$root\ghostscript\gswin64c.exe" | Out-File -Append $env:GITHUB_ENV
}

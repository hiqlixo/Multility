# Monta publish\licencas: os avisos do repositório (licencas/) e os que cada pacote NuGet e o .NET trazem.
param([string]$Destino = 'publish')
$ErrorActionPreference = 'Stop'
$out = Join-Path $Destino 'licencas'
Copy-Item licencas $out -Recurse -Force
Copy-Item LICENSE (Join-Path $Destino 'LICENSE.txt')

$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$assets = Get-Content src\Multility.App\obj\project.assets.json -Raw | ConvertFrom-Json -AsHashtable
$packages = @($assets.libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object { $_.Value.path })
# .NET e WPF vão dentro do pacote (self-contained), mas não aparecem entre as bibliotecas do projeto.
foreach ($runtime in 'microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64') {
  $v = Get-ChildItem (Join-Path $cache $runtime) -Directory | Sort-Object { [version]($_.Name -replace '-.*') } | Select-Object -Last 1
  $packages += "$runtime/$($v.Name)"
}
$nuget = New-Item -ItemType Directory -Force (Join-Path $out 'nuget')
foreach ($p in $packages | Where-Object { $_ -notmatch 'linux|macos' }) {
  Get-ChildItem (Join-Path $cache $p) -File | Where-Object { $_.Name -match '^(licen[sc]e|third-?party-?notices|notice)' } |
    ForEach-Object { Copy-Item $_.FullName (Join-Path $nuget ("{0}-{1}.txt" -f ($p -replace '/', '-'), $_.BaseName)) }
}

$expected = 'AVISOS.txt', 'textos\AGPL-3.0.txt', 'textos\GPL-3.0.txt', 'tesseract-bibliotecas.txt', 'pdfium\pdfium.txt'
$missing = @($expected | Where-Object { -not (Test-Path (Join-Path $out $_)) })
foreach ($p in 'magick.net-q8-anycpu-*-Notice.txt', 'microsoft.netcore.app.runtime.win-x64-*', 'microsoft.windowsdesktop.app.runtime.win-x64-*',
               'skiasharp.nativeassets.win32-*', 'microsoft.web.webview2-*') {
  if (-not (Get-ChildItem $nuget -Filter $p)) { $missing += "nuget\$p" }
}
if ($missing) { $missing | ForEach-Object { "::error::Falta a licença: $_" }; exit 1 }
"Licenças: {0} arquivos" -f (Get-ChildItem $out -Recurse -File).Count

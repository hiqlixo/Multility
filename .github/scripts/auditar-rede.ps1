# Prova de que o Multility não acessa a rede: liga a auditoria de conexões do Windows (evento 5156/5157, um por conexão,
# com o programa que a abriu) e, no fim, procura conexões do app, dos programas que ele chama, do WebView2 e do instalador.
# Uso: auditar-rede.ps1 -Iniciar ... testes ... auditar-rede.ps1 -Conferir
param([switch]$Iniciar, [switch]$Conferir)
$ErrorActionPreference = 'Stop'
$marca = Join-Path $env:RUNNER_TEMP 'auditoria-inicio.txt'
$dnsLog = 'Microsoft-Windows-DNS-Client/Operational'

if ($Iniciar) {
  auditpol /set /subcategory:"{0CCE9226-69AE-11D9-BED3-505054503030}" /success:enable /failure:enable | Out-Null
  if ($LASTEXITCODE -ne 0) { throw 'auditpol falhou.' }
  wevtutil sl Security /ms:1073741824
  wevtutil sl $dnsLog /ms:104857600
  wevtutil sl $dnsLog /e:true
  (Get-Date).ToString('o') | Out-File $marca
  return
}

$inicio = [datetime]::Parse((Get-Content $marca))
# Controle: o próprio curl abre uma conexão e pergunta um nome ao DNS; se isso não aparecer, a auditoria não está valendo.
& curl.exe -s -o NUL https://example.com/
Resolve-DnsName 'controle.multility-auditoria.example.com' -ErrorAction SilentlyContinue | Out-Null
Start-Sleep 3

$conexoes = Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 5156, 5157; StartTime = $inicio } | ForEach-Object {
  [pscustomobject]@{ Programa = $_.Properties[1].Value; Destino = $_.Properties[5].Value; Porta = $_.Properties[6].Value }
}
$externas = $conexoes | Where-Object { $_.Destino -notmatch '^(127\.|::1$|0\.0\.0\.0$|::$)' }
"Conexões registradas: $(@($conexoes).Count), para fora da máquina: $(@($externas).Count)"
$externas | Group-Object Programa | Sort-Object Count -Descending | Format-Table Count, Name -AutoSize | Out-String -Width 200
$consultas = @(Get-WinEvent -FilterHashtable @{ LogName = $dnsLog; StartTime = $inicio } -ErrorAction SilentlyContinue |
  ForEach-Object { $_.Message })

if (-not ($externas | Where-Object Programa -like '*\curl.exe')) { '::error::A auditoria não viu a conexão de controle do curl.'; exit 1 }
if (-not ($consultas -match 'controle\.multility-auditoria')) { '::error::A auditoria não viu a consulta DNS de controle.'; exit 1 }

$nossos = '\\multility[^\\]*\\|\\multility[^\\]*\.(exe|tmp)$|\\(msedgewebview2|ffmpeg|qpdf|gswin64c|tesseract)\.exe$'
$vazou = @($externas | Where-Object { $_.Programa -match $nossos -and $_.Programa -notmatch '\\curl\.exe$' })
$dns = @($consultas -match 'remoto\.multility-auditoria')
if ($vazou) { $vazou | Sort-Object Programa, Destino -Unique | ForEach-Object { "::error::Conexão para a rede: $($_.Programa) → $($_.Destino):$($_.Porta)" } }
if ($dns) { "::error::Consulta DNS feita pelo documento de teste ($($dns.Count)): $($dns[0])" }
if ($vazou -or $dns) { exit 1 }
'Nenhuma conexão do Multility, do WebView2, do instalador ou dos programas incluídos.'

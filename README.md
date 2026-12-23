<div align="center">

<img src="assets/Multility-256.png" width="112" alt="Ícone do Multility">

# Multility

**43 ferramentas para arquivos do dia a dia num app só, 100% offline, para Windows 11.**

[![build](https://github.com/hiqlixo/Multility/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/hiqlixo/Multility/actions/workflows/build.yml)

**[Baixar o instalador](https://github.com/hiqlixo/Multility/releases/latest/download/Multility-Setup.exe)** · Windows 11 (64 bits) · gratuito, licença AGPL-3.0

[Roda de formatos](#roda-de-formatos) · [Ferramentas](#ferramentas) · [Formatos](#formatos-do-conversor) · [Instalar](#instalar) · [Privacidade](#privacidade) · [Desenvolvimento](#desenvolvimento)

<img src="docs/imagens/inicio.png" width="860" alt="Tela inicial do Multility: barra lateral com as categorias, área para soltar arquivos e ferramentas agrupadas por categoria">

</div>

Converte, comprime e organiza imagens, PDFs, áudio, vídeo e textos sem enviar nada para a internet: todo o processamento é feito no próprio computador.

## Destaques

- **Solte qualquer arquivo**: o app reconhece o tipo e sugere as ferramentas certas.
- **[Roda de formatos](#roda-de-formatos)**: arraste, toque Shift e solte no formato desejado, sem abrir a janela.
- **Busca universal com Ctrl+K**: digite "comprimir", "senha" ou "juntar pdf" e tecle Enter.
- **Ctrl+V** cola arquivos copiados no Explorer ou um print direto no app.
- **Nunca sobrescreve**: o resultado sai ao lado do original, com sufixo (`contrato_juntado.pdf`, `foto_comprimida.png`).
- **Processamento em lote**, com fila e progresso por arquivo.
- **Botão direito no Explorer**: converta sem abrir o app, em **Converter com o Multility** ([como ligar](docs/ferramentas.md#menu-do-botão-direito-do-explorer)).
- **Favoritos, recentes e ícone na bandeja** para deixar o app sempre à mão.

## Roda de formatos

Com o Multility aberto ou na bandeja, arraste arquivos no Explorer, toque **Shift** e solte no formato desejado.

<div align="center">
<img src="docs/imagens/roda.gif" width="860" alt="Uma foto PNG é arrastada no Explorer; ao tocar Shift, a roda de formatos aparece no cursor; a foto é solta em JPG e o arquivo novo surge ao lado do original">
</div>

- O arquivo convertido sai ao lado do original, que não muda, e um aviso no canto da tela mostra o resultado.
- Os formatos mudam conforme o tipo: imagem, vídeo, áudio, PDF, legenda ou texto.
- **Mais** abre o app com todas as ferramentas que servem para os arquivos.
- Para desistir, solte no centro da roda ou tecle Esc.
- A tecla pode ser Shift, Ctrl ou Alt: clique com o botão direito no ícone da bandeja → **Roda ao arrastar arquivos**.

Mais em [Ferramentas em detalhe](docs/ferramentas.md#roda-de-formatos-ao-arrastar).

## Conversor

Solte arquivos de tipos diferentes na mesma fila. O painel mostra um bloco para cada tipo, só com os formatos possíveis, e tudo é convertido de uma vez.

<div align="center">
<img src="docs/imagens/conversor.png" width="860" alt="Conversor com uma imagem, um vídeo e um PDF na mesma fila, já convertidos, e os formatos de saída à direita">
</div>

## Ferramentas

| Categoria | Ferramentas |
|---|---|
| **Imagens** (8) | Converter, comprimir, redimensionar, recortar, girar e espelhar, remover EXIF/GPS, marca d'água, juntar imagens |
| **PDF** (14) | Juntar, dividir, organizar, excluir e girar páginas, comprimir, imagens → PDF, PDF → imagens, proteger com senha, desbloquear, numerar páginas, marca d'água, juntar frente e verso, OCR |
| **Mídia** (6) | Converter áudio/vídeo, extrair áudio, aparar, comprimir vídeo, vídeo → GIF, volume e normalizar |
| **Texto** (6) | Contador de palavras, limpar texto, maiúsculas e minúsculas, ordenar linhas, comparar textos, editor Markdown |
| **Utilidades** (5) | Conversor, conversor de unidades, datas e idade, QR Code, calculadora científica |
| **Segurança** (4) | Gerador de senhas, hash de arquivo, remover metadados, anonimizar texto |

O comportamento de cada uma, com limites e opções, está em [Ferramentas em detalhe](docs/ferramentas.md).

### PDF, imagens e mídia

<table>
  <tr>
    <td width="50%"><img src="docs/imagens/pdf-juntar.png" alt="Juntar PDF com um PDF e duas imagens na fila"></td>
    <td width="50%"><img src="docs/imagens/pdf-ocr.png" alt="OCR com opções de idioma e qualidade e dois arquivos concluídos"></td>
  </tr>
  <tr>
    <td><b>Juntar PDF</b>: une PDFs e imagens na ordem da fila.</td>
    <td><b>OCR</b>: deixa PDFs escaneados e fotos pesquisáveis, em português e inglês.</td>
  </tr>
  <tr>
    <td><img src="docs/imagens/imagem-marca-dagua.png" alt="Marca d'água em imagem com texto, posição e opacidade"></td>
    <td><img src="docs/imagens/video-comprimir.png" alt="Comprimir vídeo com predefinições e um vídeo 80% menor"></td>
  </tr>
  <tr>
    <td><b>Marca d'água</b>: texto no canto, no centro ou repetido.</td>
    <td><b>Comprimir vídeo</b>: predefinições para WhatsApp e e-mail, ou limite em MB.</td>
  </tr>
</table>

### Texto, utilidades e segurança

<table>
  <tr>
    <td width="50%"><img src="docs/imagens/texto-comparar.png" alt="Comparar textos com as linhas removidas em vermelho e as adicionadas em verde"></td>
    <td width="50%"><img src="docs/imagens/texto-markdown.png" alt="Editor Markdown com o texto à esquerda e a prévia à direita"></td>
  </tr>
  <tr>
    <td><b>Comparar textos</b>: diferenças por linha e por palavra.</td>
    <td><b>Editor Markdown</b>: prévia ao lado e exportação para HTML.</td>
  </tr>
  <tr>
    <td><img src="docs/imagens/qr-code.png" alt="QR Code gerado a partir de um link, com prévia"></td>
    <td><img src="docs/imagens/datas-uteis.png" alt="Cálculo de dias úteis entre duas datas, com os feriados do período"></td>
  </tr>
  <tr>
    <td><b>QR Code</b>: gera e lê links, Wi-Fi, e-mail, telefone e WhatsApp.</td>
    <td><b>Datas e idade</b>: dias úteis com os feriados nacionais.</td>
  </tr>
  <tr>
    <td><img src="docs/imagens/calculadora.png" alt="Calculadora científica com histórico"></td>
    <td><img src="docs/imagens/senhas.png" alt="Gerador de senhas com medidor de força"></td>
  </tr>
  <tr>
    <td><b>Calculadora</b>: científica, com resultado ao vivo e histórico.</td>
    <td><b>Gerador de senhas</b>: senhas ou frases-senha, com a força em bits.</td>
  </tr>
</table>

## Formatos do Conversor

| Tipo | Entrada | Saída |
|---|---|---|
| **Imagem** | JPG, PNG, WebP, HEIC, AVIF, TIFF, BMP, GIF, ICO, SVG, JPEG XL, JPEG 2000, TGA, QOI e RAW de câmera (DNG, CR2, CR3, NEF, ARW e outros) | PNG, JPG, WebP, AVIF, TIFF, BMP, GIF, ICO, PDF, JPEG XL, JPEG 2000, TGA, QOI |
| **Áudio** | MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, WMA, M4R, CAF, ALAC | MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, ALAC, WMA, toque de iPhone (M4R), vídeo MP4 com capa |
| **Vídeo** | MP4, MOV, MKV, WebM, AVI, WMV | MP4 (H.264, HEVC ou AV1), WebM, MOV, MKV, AVI, GIF animado, só o áudio, legendas em SRT |
| **PDF** | PDF | PNG ou JPG por página, texto, PDF/A-2b, tons de cinza |
| **Legenda** | SRT, WebVTT, ASS/SSA | SRT, VTT, ASS |
| **Dados e texto** | CSV, TSV, JSON, TXT, Markdown, HTML | CSV ↔ JSON, TXT em UTF-8 ou ANSI, Markdown/HTML → PDF, Markdown → HTML |

## Instalar

Requer Windows 11 de 64 bits. O instalador já traz tudo de que o app precisa, não pede administrador e não baixa nada da internet.

1. Baixe o **[Multility-Setup.exe](https://github.com/hiqlixo/Multility/releases/latest/download/Multility-Setup.exe)** (não precisa de conta no GitHub).
2. Abra o arquivo. Como ele não é assinado, o Windows pode mostrar "O Windows protegeu o computador": clique em **Mais informações → Executar assim mesmo**.
3. Siga o assistente. O **Multility** aparece no Menu Iniciar.

<details>
<summary><b>Atualizar, desinstalar e versão portátil</b></summary>

- **Atualizar**: o app não procura versões novas, porque não acessa a internet. Quando quiser, baixe o instalador mais recente e abra-o; ele substitui a versão anterior e mantém favoritos e recentes.
- **Abrir com o Windows, já na bandeja**, e **menu do botão direito do Explorer**: são opções do instalador.
- **Desinstalar**: Configurações → Aplicativos → Multility. Os favoritos e recentes ficam em `%APPDATA%\Multility`; apague a pasta se quiser.
- **Portátil**: baixe `Multility-portatil.zip` na [página de versões](https://github.com/hiqlixo/Multility/releases/latest), descompacte numa pasta sua e abra o `Multility.exe`, mantendo os arquivos juntos.

</details>

## Privacidade

- **O Multility não acessa a internet.** Os arquivos são processados no computador e nunca são enviados; não há coleta de dados nem busca de atualizações.
- FFmpeg, ImageMagick, WebView2 e os outros motores rodam com a rede bloqueada. Se um documento HTML ou Markdown citar uma imagem da internet, ela fica de fora do PDF e o app avisa.
- A cada mudança no código, um teste no Windows registra as conexões durante a instalação e o uso, e falha se o Multility ou um dos motores abrir alguma.
- A roda de formatos não usa gancho de teclado: o app consulta o botão do mouse e, só enquanto ele está apertado, a tecla escolhida.
- Links clicados na prévia do editor Markdown abrem no seu navegador, fora do app.
- Preferências ficam em `%APPDATA%\Multility\prefs.json` e erros inesperados, só em `%LOCALAPPDATA%\Multility\erros.log`.

## Desenvolvimento

| Pasta | Conteúdo |
|---|---|
| `src/Multility.Core` | Motor de conversão, multiplataforma e testável |
| `src/Multility.App` | App WPF (.NET 10) para Windows |
| `tests/Multility.Core.Tests` | Testes do motor (xUnit) |

```
dotnet test tests/Multility.Core.Tests
dotnet publish src/Multility.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o publish
```

- **Programas externos**: `.github/scripts/baixar-ferramentas.ps1` baixa FFmpeg, QPDF, Ghostscript e Tesseract. Coloque-os nas subpastas `ffmpeg\`, `qpdf\`, `ghostscript\` e `tesseract\` ao lado do executável (o Tesseract com a pasta `tessdata` e os modelos `por` e `eng`) ou defina `MULTILITY_FFMPEG`, `MULTILITY_QPDF`, `MULTILITY_GHOSTSCRIPT` e `MULTILITY_TESSERACT`.
- **Testes no Linux**: os de OCR usam os pacotes `tesseract-ocr` e `tesseract-ocr-por` e são pulados sem o Tesseract.
- **Instalador**: `installer/Multility.iss` ([Inno Setup](https://jrsoftware.org/isinfo.php)), compilado a partir da pasta `publish`.
- **Workflow `build`**: testa, monta o pacote e o instalador, e no Windows instala, usa, atualiza e desinstala o app com auditoria de conexões.
- **Nova versão**: mude `<Version>` em `src/Multility.App/Multility.App.csproj`, escreva `docs/versoes/<versão>.md` e rode o workflow `build` na `main` com **publicar** marcado. Ele cria o rascunho da Release com o instalador e os códigos-fonte; confira e publique.
- **Workflow `ui-capture`**: abre as telas no Windows e publica as capturas na branch `ci-capturas`. O job `roda` arrasta um arquivo no Explorer, solta na roda e grava o vídeo que `montar-gif-roda.py` transforma no GIF acima. As imagens deste README vêm de lá, recortadas na janela e com dados fictícios.

### Feito com

[Magick.NET](https://github.com/dlemstra/Magick.NET) · [PDFsharp](https://github.com/empira/PDFsharp) · [PDFtoImage](https://github.com/sungaila/PDFtoImage) (PDFium) · [FFmpeg](https://ffmpeg.org/) · [QPDF](https://github.com/qpdf/qpdf) · [Ghostscript](https://ghostscript.com/) · [Tesseract](https://github.com/tesseract-ocr/tesseract) · [QRCoder](https://github.com/codebude/QRCoder) · [ZXing.Net](https://github.com/micjahn/ZXing.Net) · [Markdig](https://github.com/xoofx/markdig) · [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)

## Licença

[GNU AGPL 3.0](LICENSE): use, copie, modifique e distribua, desde que o código das versões distribuídas continue aberto sob a mesma licença. Os programas incluídos têm licenças próprias, listadas em [licencas/AVISOS.txt](licencas/AVISOS.txt); o código-fonte deles acompanha cada versão publicada.

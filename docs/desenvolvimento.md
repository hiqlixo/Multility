# Desenvolver o Multility

Precisa do SDK do .NET 10. O app só roda no Windows; o motor (`Multility.Core`) e os testes rodam também no Linux.

- **Compilar:** `dotnet build Multility.slnx`
- **Testes:** `dotnet test tests/Multility.Core.Tests` (xUnit). No Linux, os de OCR usam os pacotes `tesseract-ocr` e `tesseract-ocr-por` e são pulados sem o Tesseract.
- **Gerar o executável:**

  ```powershell
  dotnet publish src/Multility.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o publish
  ```

- **Programas externos:** `.github/scripts/baixar-ferramentas.ps1` baixa FFmpeg, QPDF, Ghostscript e Tesseract. Coloque-os nas subpastas `ffmpeg\`, `qpdf\`, `ghostscript\` e `tesseract\` ao lado do executável (o Tesseract com a pasta `tessdata` e os modelos `por` e `eng`) ou defina `MULTILITY_FFMPEG`, `MULTILITY_QPDF`, `MULTILITY_GHOSTSCRIPT` e `MULTILITY_TESSERACT`.
- **Instalador:** `installer/Multility.iss` ([Inno Setup](https://jrsoftware.org/isinfo.php)), compilado a partir da pasta `publish`.

## Estrutura

| Pasta | O que tem |
| --- | --- |
| `src/Multility.Core` | Motor de conversão e das ferramentas, sem interface |
| `src/Multility.App` | App WPF: janela, bandeja, roda de formatos e menu do Explorer |
| `tests/Multility.Core.Tests` | Testes automáticos do motor |
| `installer` | Instalador |
| `licencas` | Licenças dos programas e bibliotecas incluídos |
| `docs` | O guia, esta página, as notas de cada versão e as imagens |
| `.github/scripts` | Testes no Windows, downloads e a gravação das animações |

## No GitHub Actions

| Workflow | O que faz |
| --- | --- |
| **Testes no Windows** (`build.yml`) | Testa, monta o pacote e o instalador, e instala, usa, atualiza e desinstala o app com auditoria de conexões |
| **ui-capture** | Abre as telas no Windows, arrasta um arquivo até a roda e publica as capturas na branch `ci-capturas` |
| **Imagens do README** | Grava as animações do README e publica os vídeos na branch `ci-gravacoes` |

### Publicar uma versão

1. Mude `<Version>` em `src/Multility.App/Multility.App.csproj` e escreva `docs/versoes/<versão>.md`.
2. Rode o workflow **Testes no Windows** na `main` com **publicar** marcado. Ele cria o rascunho da versão com o instalador e os códigos-fonte dos programas incluídos.
3. Confira o rascunho e publique.

### Refazer as imagens do README

- **Animações:** o roteiro de cada cena está em `.github/scripts/gravar-readme.ps1`, com fotos, vídeo e PDF de exemplo gerados na hora. Rode o workflow **Imagens do README** e monte os GIFs com o Pillow e o FFmpeg:

  ```
  git fetch origin ci-gravacoes
  git worktree add ../gravacoes FETCH_HEAD
  python .github/scripts/montar-gifs.py ../gravacoes <fonte semibold.ttf> docs/imagens
  ```

- **Capturas:** vêm da branch `ci-capturas`, recortadas na janela, com dados fictícios.
- **Imagem de compartilhamento:** `docs/imagens/social.png` (1280 × 640), usada em Settings → General → Social preview.

## Feito com

[Magick.NET](https://github.com/dlemstra/Magick.NET) · [PDFsharp](https://github.com/empira/PDFsharp) · [PDFtoImage](https://github.com/sungaila/PDFtoImage) (PDFium) · [FFmpeg](https://ffmpeg.org/) · [QPDF](https://github.com/qpdf/qpdf) · [Ghostscript](https://ghostscript.com/) · [Tesseract](https://github.com/tesseract-ocr/tesseract) · [QRCoder](https://github.com/codebude/QRCoder) · [ZXing.Net](https://github.com/micjahn/ZXing.Net) · [Markdig](https://github.com/xoofx/markdig) · [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)

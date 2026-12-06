# Multility

App de multiutilidades **offline** para Windows 11, inspirado no [JellyKit](https://jellykit.site/) (e, na interação de arrastar, no Tangerine para macOS). Uso pessoal.
Nenhum arquivo sai do computador: imagens são processadas pelo ImageMagick embutido (Magick.NET) e áudio/vídeo pelo FFmpeg local.

## O que já faz

- **Painel** com barra lateral (Início, Favoritos, Recentes e 6 categorias), cartões de ferramentas e estrela para favoritar.
- **Busca universal (Ctrl+K)**: digite "comprimir", "pdf", "glicose"… e Enter abre a ferramenta. Busca sem acentos.
- **Área de soltar universal**: solte qualquer arquivo na janela; o Multility detecta o tipo e sugere as ferramentas certas.
- Ferramentas prontas: Converter imagem, Converter áudio/vídeo e Extrair áudio. As demais aparecem como "Em breve".
- Favoritos e recentes ficam em `%APPDATA%\Multility\prefs.json`.

### Conversor
- Janela de lote com efeito vidro (Acrylic do Windows 11; fundo sólido no Windows 10).
- Arraste arquivos ou pastas para a janela, ou use "procure no computador".
- **Imagens:** JPG, PNG, WebP, HEIC, AVIF, TIFF, BMP, GIF, ICO, SVG → PNG, JPG, WebP, AVIF, TIFF, BMP, GIF, ICO, PDF.
- **Áudio:** MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, WMA → MP3, M4A, WAV, FLAC, OGG, Opus (também extrai o áudio de vídeos).
- **Vídeo:** MP4, MOV, MKV, WebM, AVI, WMV → MP4 (H.264/HEVC), WebM, MOV, MKV, GIF animado.
- Controle de qualidade, remoção de metadados (GPS/câmera), saída ao lado do original ou em outra pasta.
- Nunca sobrescreve: gera `arquivo (1).png` se já existir.
- Fica na bandeja do sistema; fechar a janela só a esconde. Clique direito no ícone → Sair.
- Instância única: `Multility.exe arquivo1 arquivo2` envia os arquivos para a janela já aberta.

## Baixar e usar

1. Em **Actions** → último build verde → artefato **Multility-win-x64**.
2. Descompacte em uma pasta (ex.: `C:\Apps\Multility`). Mantenha a subpasta `ffmpeg` ao lado do `Multility.exe`.
3. Abra `Multility.exe`. Opções: `--tray` inicia escondido na bandeja.

O executável não é assinado; na primeira execução o SmartScreen pode pedir "Mais informações → Executar assim mesmo".

## Estrutura

- `src/Multility.Core` — motor de conversão (multiplataforma, testável).
- `src/Multility.App` — app WPF (.NET 10) para Windows: bandeja, janela de lote, tema vidro.
- `tests/Multility.Core.Tests` — testes do motor (xUnit).

## Desenvolvimento

```
dotnet test tests/Multility.Core.Tests
dotnet publish src/Multility.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Para rodar localmente, coloque `ffmpeg.exe` em `ffmpeg\` ao lado do executável ou defina `MULTILITY_FFMPEG`.

## Próximos passos

- Ferramentas da v1: Imagens (comprimir, redimensionar, recortar, remover EXIF/GPS), PDF (juntar, dividir, reordenar, comprimir, imagens → PDF, OCR), Mídia (aparar, vídeo → GIF, comprimir), Texto (contador, limpeza, Markdown), Utilidades (unidades clínicas, conversor de unidades, calculadora, QR Code) e Segurança (gerador de senhas, remover metadados).
- Depois: roda radial ao arrastar com tecla, menu do Explorer, instalador, pastas monitoradas.

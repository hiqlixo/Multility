# HConverter

Conversor multiutilitário **offline** para Windows 11, inspirado no Tangerine (macOS). Uso pessoal.
Nenhum arquivo sai do computador: imagens são processadas pelo ImageMagick embutido (Magick.NET) e áudio/vídeo pelo FFmpeg local.

## O que já faz (passo 2)

- Janela de lote com efeito vidro (Acrylic do Windows 11; fundo sólido no Windows 10).
- Arraste arquivos ou pastas para a janela, ou use "procure no computador".
- **Imagens:** JPG, PNG, WebP, HEIC, AVIF, TIFF, BMP, GIF, ICO, SVG → PNG, JPG, WebP, AVIF, TIFF, BMP, GIF, ICO, PDF.
- **Áudio:** MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, WMA → MP3, M4A, WAV, FLAC, OGG, Opus (também extrai o áudio de vídeos).
- **Vídeo:** MP4, MOV, MKV, WebM, AVI, WMV → MP4 (H.264/HEVC), WebM, MOV, MKV, GIF animado.
- Controle de qualidade, remoção de metadados (GPS/câmera), saída ao lado do original ou em outra pasta.
- Nunca sobrescreve: gera `arquivo (1).png` se já existir.
- Fica na bandeja do sistema; fechar a janela só a esconde. Clique direito no ícone → Sair.
- Instância única: `HConverter.exe arquivo1 arquivo2` envia os arquivos para a janela já aberta.

## Baixar e usar

1. Em **Actions** → último build verde → artefato **HConverter-win-x64**.
2. Descompacte em uma pasta (ex.: `C:\Apps\HConverter`). Mantenha a subpasta `ffmpeg` ao lado do `HConverter.exe`.
3. Abra `HConverter.exe`. Opções: `--tray` inicia escondido na bandeja.

O executável não é assinado; na primeira execução o SmartScreen pode pedir "Mais informações → Executar assim mesmo".

## Estrutura

- `src/HConverter.Core` — motor de conversão (multiplataforma, testável).
- `src/HConverter.App` — app WPF (.NET 10) para Windows: bandeja, janela de lote, tema vidro.
- `tests/HConverter.Core.Tests` — testes do motor (xUnit).

## Desenvolvimento

```
dotnet test tests/HConverter.Core.Tests
dotnet publish src/HConverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Para rodar localmente, coloque `ffmpeg.exe` em `ffmpeg\` ao lado do executável ou defina `HCONVERTER_FFMPEG`.

## Próximos passos

- Passo 3: roda radial ao arrastar + tecla (Shift converter, Ctrl ferramentas, Alt ações), menu "Converter com…" no Explorer, compressão "caber em X MB", ferramentas de PDF, presets.
- Passo 4: instalador, iniciar com o Windows, pastas monitoradas, área de transferência, conversões de unidades médicas.

<div align="center">

<img src="assets/Multility-256.png" alt="" width="96">

# Multility

**43 ferramentas para imagens, PDFs, áudio, vídeo e textos, num app só, no Windows 11.**<br>
Grátis, de código aberto, sem conta e sem nenhuma conexão com a internet.

[![Versão](https://img.shields.io/github/v/release/hiqlixo/Multility?label=vers%C3%A3o&color=E2703A)](https://github.com/hiqlixo/Multility/releases/latest)
[![Testes no Windows](https://github.com/hiqlixo/Multility/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/hiqlixo/Multility/actions/workflows/build.yml)
![Windows 11, 64 bits](https://img.shields.io/badge/Windows%2011-64%20bits-E2703A)
[![Licença AGPL-3.0](https://img.shields.io/badge/licen%C3%A7a-AGPL--3.0-E2703A)](LICENSE)

### [⬇ Baixar para Windows](https://github.com/hiqlixo/Multility/releases/latest/download/Multility-Setup.exe)

[Recursos](#recursos) · [Ferramentas](#as-43-ferramentas) · [Instalar](#instalar) · [Atalhos](#atalhos) · [Privacidade](#privacidade) · [Guia completo](docs/ferramentas.md)

<img src="docs/imagens/roda.gif" alt="Uma foto PNG é arrastada no Explorer; com um toque em Shift, a roda de formatos abre no cursor; a foto é solta em JPG e o arquivo novo aparece ao lado do original" width="840">

</div>

O Multility converte, comprime, junta e organiza os arquivos do dia a dia no próprio computador. Solte um arquivo na janela e ele mostra o que dá para fazer; ou nem abra a janela e converta direto do Explorer. O resultado sai ao lado do original, com outro nome, e nada é sobrescrito.

## Recursos

### Converta sem abrir o app

Arraste arquivos no Explorer, toque **Shift** e solte no formato que quiser, como na animação acima. As opções mudam conforme o tipo do arquivo, e **Mais** abre o app com todas as ferramentas que servem para ele. Quem prefere o botão direito tem o menu **Converter com o Multility**.

### Tipos diferentes na mesma fila

Misture fotos, vídeos, áudios, PDFs e legendas. O Conversor mostra um bloco para cada tipo, só com os formatos possíveis, e converte tudo de uma vez.

![Conversor: uma foto, um vídeo e um PDF na mesma fila, cada um com o seu formato de saída, convertidos juntos](docs/imagens/conversor.gif)

### A ferramenta certa em duas teclas

**Ctrl+K** abre a busca em qualquer tela. Escreva o que quer fazer, com ou sem acento e em qualquer ordem, e tecle Enter.

![Busca: "juntar pdf" abre Juntar PDF, e "senha" abre o gerador de senhas](docs/imagens/busca.gif)

### PDF do jeito que você precisa

Arraste, gire e exclua páginas pelas miniaturas. Também dá para juntar, dividir, comprimir, numerar, pôr marca d'água, proteger com senha e desbloquear.

![Organizar PDF: a página deitada é girada, a em branco é excluída, outra muda de lugar e uma cópia é salva](docs/imagens/organizar.gif)

### Texto de PDFs escaneados e fotos

O OCR lê português e inglês no próprio PC e devolve um PDF igual ao original, em que dá para pesquisar e copiar o texto.

![OCR com opções de idioma e qualidade e dois arquivos concluídos](docs/imagens/pdf-ocr.png)

### Vídeo que cabe na mensagem

Comprima com predefinições para WhatsApp e e-mail ou diga o tamanho máximo em MB. Dá também para aparar, transformar em GIF, extrair o áudio e normalizar o volume.

![Comprimir vídeo com predefinições e um vídeo 80% menor](docs/imagens/video-comprimir.png)

### E mais

- **Comparar textos:** o que mudou entre duas versões, por linha e por palavra.
- **Editor Markdown:** prévia ao lado e exportação para HTML; o Conversor gera o PDF.
- **QR Code:** gera e lê links, Wi-Fi, e-mail, telefone e WhatsApp.
- **Datas e idade:** dias úteis com os feriados nacionais.
- **Remover metadados:** localização, câmera e autor saem de fotos, PDFs e arquivos do Office.
- **Anonimizar texto:** troca nomes, CPF, telefone, e-mail e datas por marcadores.

<table>
  <tr>
    <td width="50%"><img src="docs/imagens/texto-comparar.png" alt="Comparar textos com as linhas removidas em vermelho e as adicionadas em verde"></td>
    <td width="50%"><img src="docs/imagens/texto-markdown.png" alt="Editor Markdown com o texto à esquerda e a prévia à direita"></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/imagens/qr-code.png" alt="QR Code gerado a partir de um link, com prévia"></td>
    <td width="50%"><img src="docs/imagens/datas-uteis.png" alt="Cálculo de dias úteis entre duas datas, com os feriados do período"></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/imagens/calculadora.png" alt="Calculadora científica com histórico"></td>
    <td width="50%"><img src="docs/imagens/senhas.png" alt="Gerador de senhas com medidor de força"></td>
  </tr>
</table>

## As 43 ferramentas

| Categoria | Ferramentas |
|---|---|
| **Imagens** (8) | Converter, comprimir, redimensionar, recortar, girar e espelhar, remover EXIF/GPS, marca d'água, juntar imagens |
| **PDF** (14) | Juntar, dividir, organizar, excluir e girar páginas, comprimir, imagens → PDF, PDF → imagens, proteger com senha, desbloquear, numerar páginas, marca d'água, juntar frente e verso, OCR |
| **Mídia** (6) | Converter áudio/vídeo, extrair áudio, aparar, comprimir vídeo, vídeo → GIF, volume e normalizar |
| **Texto** (6) | Contador de palavras, limpar texto, maiúsculas e minúsculas, ordenar linhas, comparar textos, editor Markdown |
| **Utilidades** (5) | Conversor, conversor de unidades, datas e idade, QR Code, calculadora científica |
| **Segurança** (4) | Gerador de senhas, hash de arquivo, remover metadados, anonimizar texto |

O [guia completo](docs/ferramentas.md) explica cada uma, com limites e opções.

<details>
<summary><b>Formatos do Conversor</b></summary>
<br>

| Tipo | Entrada | Saída |
|---|---|---|
| **Imagem** | JPG, PNG, WebP, HEIC, AVIF, TIFF, BMP, GIF, ICO, SVG, JPEG XL, JPEG 2000, TGA, QOI e RAW de câmera (DNG, CR2, CR3, NEF, ARW e outros) | PNG, JPG, WebP, AVIF, TIFF, BMP, GIF, ICO, PDF, JPEG XL, JPEG 2000, TGA, QOI |
| **Áudio** | MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, WMA, M4R, CAF, ALAC | MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, ALAC, WMA, toque de iPhone (M4R), vídeo MP4 com capa |
| **Vídeo** | MP4, MOV, MKV, WebM, AVI, WMV | MP4 (H.264, HEVC ou AV1), WebM, MOV, MKV, AVI, GIF animado, só o áudio, legendas em SRT |
| **PDF** | PDF | PNG ou JPG por página, texto, PDF/A-2b, tons de cinza |
| **Legenda** | SRT, WebVTT, ASS/SSA | SRT, VTT, ASS |
| **Dados e texto** | CSV, TSV, JSON, TXT, Markdown, HTML | CSV ↔ JSON, TXT em UTF-8 ou ANSI, Markdown/HTML → PDF, Markdown → HTML |

</details>

## Instalar

1. Baixe o **[Multility-Setup.exe](https://github.com/hiqlixo/Multility/releases/latest/download/Multility-Setup.exe)**. Não precisa de conta no GitHub.
2. Abra o arquivo. O Windows avisa "O Windows protegeu o computador", porque o Multility não tem assinatura digital paga: clique em **Mais informações → Executar assim mesmo**.
3. Avance o instalador. Ele não pede senha de administrador, e tudo de que o app precisa já vai junto.
4. O Multility aparece no Menu Iniciar. Fechar a janela o deixa na bandeja, perto do relógio, pronto para a roda de formatos.

**Requisito:** Windows 11 de 64 bits.

<details>
<summary><b>O Windows ou o antivírus bloqueou</b></summary>
<br>

- Um programa novo e sem assinatura pode ser barrado por precaução. O código está todo aqui para conferir, e o SHA-256 de cada arquivo está em `SHA256SUMS.txt`, na [página da versão](https://github.com/hiqlixo/Multility/releases/latest).
- Com o Controle Inteligente de Aplicativos do Windows ligado, o Windows bloqueia o instalador sem dar opção.

</details>

<details>
<summary><b>Atualizar</b></summary>
<br>

O Multility não usa a internet, então não avisa quando sai versão nova. Confira nas [versões](https://github.com/hiqlixo/Multility/releases) quando quiser e rode o instalador novo por cima: favoritos e recentes ficam.

</details>

<details>
<summary><b>Usar sem instalar</b></summary>
<br>

Baixe `Multility-portatil.zip` na [versão mais recente](https://github.com/hiqlixo/Multility/releases/latest), descompacte numa pasta sua e abra o `Multility.exe`, mantendo os arquivos juntos.

</details>

<details>
<summary><b>Desinstalar</b></summary>
<br>

Configurações do Windows → Aplicativos → Multility → Desinstalar. Favoritos e recentes ficam em `%APPDATA%\Multility`; apague a pasta se quiser.

</details>

## Atalhos

| Atalho | O que faz |
| --- | --- |
| <kbd>Shift</kbd> durante um arraste | Abrir a roda de formatos (de novo, fecha) |
| <kbd>Ctrl</kbd> <kbd>K</kbd> | Buscar uma ferramenta |
| <kbd>Ctrl</kbd> <kbd>V</kbd> | Colar arquivos copiados no Explorer ou um print |
| <kbd>Esc</kbd> | Voltar ou fechar a busca |
| <kbd>Delete</kbd> | Excluir as páginas selecionadas, em Organizar PDF |
| <kbd>Ctrl</kbd> <kbd>S</kbd> | Salvar, no editor Markdown |
| <kbd>Shift</kbd> e botão direito, no Explorer | Ir direto ao menu **Converter com o Multility** |

A tecla da roda pode ser Shift, Ctrl ou Alt, ou nenhuma: clique com o botão direito no ícone da bandeja → **Roda ao arrastar arquivos**.

## Privacidade

- **Nenhuma conexão.** O Multility não envia nada, não procura atualizações e não tem telemetria nem conta. A cada mudança no código, um [teste no Windows](.github/scripts/auditar-rede.ps1) instala e usa o app, registra as conexões e reprova se houver alguma.
- **Motores sem rede.** FFmpeg, Ghostscript, Tesseract e os outros rodam com a rede bloqueada. Se um documento HTML ou Markdown citar uma imagem da internet, ela fica de fora do PDF e o app avisa.
- **Sem vigiar o teclado.** A roda não usa gancho de teclado: o app consulta o botão do mouse e, só enquanto ele está apertado, a tecla escolhida.
- **Tudo no seu PC.** Preferências ficam em `%APPDATA%\Multility\prefs.json` e erros inesperados, em `%LOCALAPPDATA%\Multility\erros.log`.
- **Links abrem fora.** Um link clicado na prévia do editor Markdown abre no seu navegador, fora do app.

## Desenvolver

C# e WPF no .NET 10.

```powershell
dotnet build Multility.slnx
dotnet test tests/Multility.Core.Tests
```

A [página de desenvolvimento](docs/desenvolvimento.md) tem a estrutura do código, o instalador, como publicar uma versão e como refazer estas imagens. As animações são o app de verdade, gravado no Windows; só o cursor, a moldura e as legendas são postos depois.

## Licença

[GNU AGPL 3.0](LICENSE): use, copie, modifique e distribua, desde que o código das versões distribuídas continue aberto sob a mesma licença. Os programas incluídos têm licenças próprias, listadas em [licencas/AVISOS.txt](licencas/AVISOS.txt); o código-fonte deles acompanha cada versão publicada.

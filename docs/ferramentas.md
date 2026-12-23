# Guia do Multility

Tudo o que cada ferramenta faz, com limites, padrões e nomes dos arquivos gerados. Para começar, o [README](../README.md) basta.

- [Interface e uso geral](#interface-e-uso-geral)
- [Roda de formatos ao arrastar](#roda-de-formatos-ao-arrastar)
- [Conversor](#conversor)
- [Menu do botão direito do Explorer](#menu-do-botão-direito-do-explorer)
- [Imagens](#imagens)
- [Mídia](#mídia)
- [Texto](#texto)
- [Segurança](#segurança)
- [Utilidades](#utilidades)
- [PDF](#pdf)
- [OCR](#ocr)

## Interface e uso geral

![Tela inicial: barra lateral com as categorias, área para soltar arquivos e ferramentas agrupadas](imagens/inicio.png)

- **Painel** com barra lateral (Início, Conversor, Favoritos, Recentes e as 6 categorias), ferramentas agrupadas por categoria no Início e estrela para favoritar (aparece ao passar o mouse no cartão).
- **Busca universal (Ctrl+K)**: digite "comprimir", "pdf", "senha", "juntar pdf"… e Enter abre a ferramenta. Busca sem acentos e com as palavras em qualquer ordem.
- **Área de soltar universal**: solte arquivos ou pastas na janela; o Multility detecta o tipo e sugere as ferramentas certas. Com uma ferramenta aberta, o que é solto vai para a fila dela.
- **Ctrl+V**: cola arquivos copiados no Explorer ou uma imagem (print, foto). Imagem colada é salva em `Downloads\Multility`.
- **Teclado**: Ctrl+K busca, Esc volta (ou fecha a busca), Tab e Enter navegam pelos cartões e botões.
- Saída sempre **ao lado do original, com sufixo** (`contrato_juntado.pdf`, `foto_comprimida.png`), sem sobrescrever nada.
- Favoritos e recentes ficam em `%APPDATA%\Multility\prefs.json`; erros inesperados são registrados em `%LOCALAPPDATA%\Multility\erros.log` (nada é enviado).

## Roda de formatos ao arrastar
- **Abrir:** comece a arrastar arquivos ou pastas no Explorer (ou na Área de Trabalho) e **toque Shift**, com o botão do mouse apertado. A roda aparece no cursor e fica aberta até você soltar; não precisa segurar a tecla. O Multility precisa estar aberto ou na bandeja.
- **Converter:** solte numa fatia. O arquivo novo sai ao lado do original, que não muda; valem a qualidade, os metadados e a pasta de saída escolhidos na aba Conversor. A janela não abre: um aviso no canto da tela mostra o andamento e o botão "Mostrar na pasta".
- **Mais opções:** a última fatia abre o Multility com todas as ferramentas que servem para os arquivos (comprimir, juntar, OCR…).
- **Cancelar:** solte no miolo, toque a tecla de novo ou tecle Esc. Soltar fora da roda funciona como um arrasto comum.
- **Formatos:** até 7 por tipo, os mais usados; a lista completa fica no Conversor. Imagem e áudio não mostram o formato que o arquivo já tem. Com tipos misturados aparecem só os formatos que servem para todos (vídeo + áudio → MP3, WAV…).
- **Tecla:** clique com o botão direito no ícone da bandeja → **Roda ao arrastar arquivos** → Shift, Ctrl, Alt ou Desligada. Com Shift ou Ctrl apertado, o Explorer também muda entre mover e copiar; basta soltar a tecla antes de soltar o arquivo.
- **Limites:** arraste com o botão principal do mouse. Itens que não são arquivos do disco (anexos do Outlook, conteúdo de um .zip aberto, imagens do navegador) não abrem a roda. O Windows não deixa a roda reagir a programas executados como administrador.

## Conversor

![Conversor com uma imagem, um vídeo e um PDF na mesma fila, já convertidos](imagens/conversor.png)

- **Aba Conversor** (logo abaixo de Início na barra lateral, ou "conversor" no Ctrl+K): solte um ou vários arquivos de qualquer tipo, misturados. O tipo de cada um é reconhecido sozinho e o painel mostra um bloco por tipo presente na fila, só com os formatos possíveis para ele — por exemplo "Imagens · 3 arquivos → PNG, JPG, WebP…", "Vídeo · 1 arquivo → MP4, WebM… / Só o áudio → MP3, M4A…", "PDF · 2 arquivos → PNG, JPG". Cada arquivo é convertido para o formato escolhido no bloco do seu tipo; arquivos de outros tipos ficam na fila como "Formato não suportado". Quando há muitos formatos, aparecem os mais usados; os outros ficam em "Mais formatos".
- Formato inicial de cada tipo: a última escolha (lembrada em `prefs.json`); na primeira vez, imagem → JPG se houver HEIC ou foto RAW, senão PNG; áudio → MP3; vídeo → MP4; PDF → PNG.
- **PDF → PNG/JPG** gera uma imagem por página (`relatorio_p1.png`, `relatorio_p2.png`…, 150 dpi); **imagem → PDF** é uma das saídas de imagem.
- **PDF → Documento** (com o Ghostscript do pacote; sem ele o grupo não aparece): **texto** (`relatorio.txt`, UTF-8 com BOM e CRLF para o Bloco de Notas, páginas separadas por linhas em branco; PDF escaneado sem texto sugere o OCR), **PDF/A-2b** para arquivamento (`relatorio_pdfa.pdf`, fontes embutidas e perfil sRGB) e **tons de cinza** (`relatorio_cinza.pdf`). PDF com senha de abertura: use "Desbloquear PDF" antes.
- **Fotos RAW de câmera** (DNG, CR2, CR3, NEF, NRW, ARW, RAF, ORF, RW2, PEF, SRW) entram no bloco de imagens: revelação pelo LibRaw com o balanço de branco da câmera, em sRGB e 8 bits, na orientação certa; até duas por vez.
- **CSV/JSON:** CSV ou TSV → JSON (lista de objetos com o cabeçalho como chaves; separador `;`, `,` ou tab detectado; aspas, quebras de linha dentro de aspas, BOM e CSV em ANSI do Excel; todo valor fica como texto, para não perder zeros de CPF/CEP nem confundir "1.234"); JSON → CSV para o Excel em português (`;`, UTF-8 com BOM; objetos aninhados viram colunas `a.b`, listas viram JSON na célula, decimais com vírgula); JSON → JSON formatado (`_formatado.json`). JSON inválido diz a linha e a coluna.
- **Texto (.txt):** UTF-8 (com BOM) ou ANSI (Windows-1252), com fim de linha do Windows (`_utf8.txt`, `_ansi.txt`). No ANSI, o que não existe no Windows-1252 vira "?" e o item avisa quantos; se o arquivo já estiver na codificação escolhida, nada é criado.
- **Markdown/HTML → PDF** (A4, margens de 15 mm, Segoe UI 11 pt, tabelas e código sem quebrar entre páginas; imagens relativas funcionam) pelo WebView2 do Windows 11, e **Markdown → HTML**. Sem o WebView2 Runtime, a saída PDF fica indisponível com aviso. Imagens e estilos da internet não são carregados: ficam de fora do PDF e o item avisa. Scripts da página não rodam, então um HTML que se monta por JavaScript sai incompleto.
- "Converter imagem", "Converter áudio/vídeo" e "Extrair áudio" abrem a mesma tela (Extrair áudio já com vídeo → MP3). Ao soltar arquivos convertíveis no Início, o Conversor é a primeira sugestão.
- Janela com efeito vidro (Acrylic do Windows 11; fundo sólido no Windows 10).
- Arraste arquivos ou pastas para a janela, ou use "procure no computador".
- **Imagens:** JPG, PNG, WebP, HEIC, AVIF, TIFF, BMP, GIF, ICO, SVG, JPEG XL, JPEG 2000, TGA, QOI e RAW → PNG, JPG, WebP, AVIF, TIFF, BMP, GIF, ICO, PDF, JPEG XL, JPEG 2000, TGA, QOI (JPEG XL e JPEG 2000 usam a qualidade; 100 = sem perda).
- **Áudio:** MP3, M4A, WAV, FLAC, OGG, Opus, AIFF, WMA → MP3, M4A, WAV, FLAC, OGG, Opus (também extrai o áudio de vídeos).
- **Vídeo:** MP4, MOV, MKV, WebM, AVI, WMV → MP4 (H.264/HEVC), WebM, MOV, MKV, GIF animado.
- **Áudio (novos):** → AIFF, ALAC (M4A sem perda), toque de iPhone M4R (cortado em 40 s, o limite do iPhone, com fade-out de 2 s) e WMA; também lê .m4r, .caf e .alac. ALAC e M4A (AAC) têm a mesma extensão: o segundo do mesmo arquivo sai como `nome (1).m4a`.
- **Áudio → vídeo com capa (MP4):** para postar música ou gravação. Usa a capa embutida no áudio; sem capa, fundo escuro com o nome do arquivo. 1280×720, H.264 + AAC.
- **Vídeo (novos):** → AVI (MPEG-4 Part 2/XviD + MP3, para TVs e players antigos) e MP4 (AV1, SVT-AV1 ou libaom; arquivo menor, mais lento de gerar). Sem codificador AV1 no FFmpeg, avisa.
- **Legendas:** SRT, WebVTT, ASS/SSA → SRT, VTT, ASS (acentos preservados, também de .srt antigo em Windows-1252; sai em UTF-8). De vídeos MKV/MP4, "Legendas → SRT" extrai cada trilha de texto (`filme.por.srt`, `filme.eng.srt`); legendas em imagem (Blu-ray/DVD) não são texto e são recusadas com aviso.
- Controle de qualidade, remoção de metadados (GPS/câmera), saída ao lado do original ou em outra pasta.
- Nunca sobrescreve: gera `arquivo (1).png` se já existir.
- Fica na bandeja do sistema; fechar a janela só a esconde. Clique direito no ícone → Sair (pede confirmação se ainda houver arquivos sendo processados).
- Instância única: `Multility.exe arquivo1 arquivo2` envia os arquivos para a janela já aberta.

## Menu do botão direito do Explorer

- **Ligar ou desligar**: é uma opção do instalador; depois, clique com o botão direito no ícone da bandeja → **Mostrar no botão direito do Explorer**. Vale só para o seu usuário e não pede administrador.
- **Usar**: no arquivo, botão direito → **Mostrar mais opções** → **Converter com o Multility** → formato. **Shift + botão direito** (ou Shift+F10 com o arquivo selecionado) abre direto o menu completo. O Windows 11 só põe no primeiro menu programas com pacote assinado, e o Multility não é assinado.
- O submenu mostra os formatos mais usados do tipo, sem o que o arquivo já tem. **Abrir no Multility** leva o arquivo para a janela, com todos os formatos e ferramentas.
- Converte em segundo plano, com as opções padrão (qualidade 80%, sem metadados), ao lado do original e sem sobrescrever. Um aviso mostra o resultado; clicar nele abre **Conversões rápidas**, com o andamento e o motivo de cada erro (também no menu da bandeja).
- Vários arquivos de uma vez: até 100 (limite do Windows para este tipo de menu). Arquivos selecionados que não aceitam o formato escolhido ficam de fora.
- Se a pasta do Multility mudar de lugar, abra o app uma vez e o menu se corrige.
- Linha de comando: `Multility.exe --convert=jpg "foto.heic"` converte direto; `--register-explorer-menu` e `--unregister-explorer-menu` ligam e desligam o menu (usados pelo instalador).

## Imagens

![Marca d'água em imagem, com texto, posição e opacidade](imagens/imagem-marca-dagua.png)

- **Comprimir imagem** (qualidade, manter formato ou converter para JPG/WebP, reduzir o lado maior; PNG otimizado e com paleta abaixo de 90%). Se não reduzir, nada é criado.
- **Redimensionar** (lado maior, largura ou porcentagem; nunca amplia por medida), **Recortar** em proporção fixa (1:1, 4:3, 3:4, 16:9, 9:16, 3:2, A4), **Girar e espelhar**.
- **Remover metadados** (GPS, câmera, data; aplica a rotação do celular antes e mantém o perfil de cor), **Marca d'água** de texto (canto, centro ou repetida) e **Juntar imagens** lado a lado ou empilhadas.

## Mídia
- **Aparar** áudio ou vídeo: início e fim (ou início e duração) em `1:23`, `01:02:03` ou segundos (`83,5`). Modo rápido copia sem recodificar (corta no quadro-chave); modo preciso recodifica no ponto exato. Mostra a duração do arquivo da fila.
- **Comprimir vídeo**: predefinições WhatsApp/e-mail (720p), Equilibrado (1080p) e Alta qualidade; H.264 (compatível) ou H.265 (menor); qualidade (CRF) ou "caber em X MB"; nunca aumenta a resolução; MP4 com `faststart`. Se não ficar ao menos 3% menor, nada é criado.
- **Vídeo → GIF** com paleta otimizada (ou WebP animado): início, duração (até 30 s), 10/15/20 fps, largura e repetição.
- **Volume e normalizar**: normaliza pela EBU R128 (−16 LUFS para fala, −14 para música) ou ajusta de −20 a +20 dB com limitador; em vídeos só o áudio é recodificado.
- Tudo com o FFmpeg local, com progresso real e cancelamento.

## Texto
- **Contador de palavras** (caracteres, frases, parágrafos, tempo de leitura e de fala), **Limpar texto** (junta linhas quebradas de PDF, desfaz hifenização, espaços e linhas em branco), **Maiúsculas e minúsculas** (inclui Título com "da/de/dos" minúsculos) e **Ordenar linhas** (ordem natural, sem duplicadas ou vazias).
- **Comparar textos**: diferenças por linha e por palavra, ignorando espaços ou maiúsculas se quiser. Textos de vários MB são comparados em segundo plano, sem travar a tela.
- **Editor Markdown** com prévia ao lado, Ctrl+S e exportação para HTML. Sem arquivo aberto, o texto fica como rascunho local; com arquivo alterado, trocar de arquivo, Novo ou sair perguntam se salva.
- Arquivos .txt/.md soltos na janela ou abertos pelo botão são lidos em UTF-8 ou ANSI.

## Segurança
- **Gerador de senhas** (senha ou frase-senha em português; força em bits; a senha copiada fica fora do histórico do Windows e a área de transferência é limpa 30 s depois, ou ao sair).
- **Hash de arquivo** (MD5, SHA-1, SHA-256, SHA-512) com conferência de um hash colado; arquivos grandes mostram a porcentagem e podem ser cancelados.
- **Remover metadados** de fotos, PDFs e Word/Excel/PowerPoint (autor, empresa, GPS, câmera, datas).
- **Anonimizar texto**: nomes (heurística; em textos todo em maiúsculas, a partir de prenomes comuns), CPF (com ou sem pontuação), CNPJ, Cartão SUS, RG, nº de prontuário/registro, telefone (celular e fixo), e-mail, CEP, datas e termos extras. Sempre revise.

## Utilidades
- **Conversor de unidades**: comprimento, massa, volume, área, temperatura, velocidade, tempo, dados (KB/MB em base 1000 e KiB/MiB em 1024), pressão (mmHg, cmH₂O, kPa, atm, bar, psi) e energia (J, cal, kcal, Wh, kWh). Mostra o valor em todas as unidades da categoria; vírgula ou ponto decimal ("1.250" é mil duzentos e cinquenta).
- **Datas e idade**: diferença em anos, meses e dias (e em semanas e dias), idade (com semanas de vida para bebês e próximo aniversário; quem nasceu em 29/02 completa o ano em 01/03 nos anos comuns), somar/subtrair dias, dias úteis, semanas, meses ou anos, e dias úteis entre datas sem fins de semana e feriados nacionais (Páscoa calculada; Consciência Negra desde 2024; Carnaval e Corpus Christi como ponto facultativo, opcional).
- **QR Code**: gera texto/link, Wi-Fi, e-mail, telefone e WhatsApp com prévia ao vivo, nível de correção e tamanho; salva PNG ou SVG e copia a imagem. Lê QR de imagens soltas, abertas ou coladas (Ctrl+V lê direto, sem salvar o print).
- **Calculadora** científica: + − × ÷ ^ %, parênteses, raiz, sin/cos/tan em graus ou radianos, log, ln, fatorial, π, e, `ans`; "200 + 10%" dá 220. Resultado ao vivo, histórico clicável, Enter calcula e Esc limpa.

## PDF

![Juntar PDF com um PDF e duas imagens na fila](imagens/pdf-juntar.png)

- **Juntar PDF** (aceita imagens no meio), **Imagens → PDF** (A4 com margem ou tamanho da imagem; corrige a rotação das fotos) e **Juntar frente e verso** (intercala duas digitalizações). A ordem da fila define a ordem das páginas.
- **Dividir PDF** (cada página, por intervalos, a cada N páginas ou extrair páginas), **Excluir páginas**, **Girar páginas**.
- **Numerar páginas** ("1", "1 de 10" ou "Página 1 de 10"; pode pular a capa) e **Marca d'água** de texto.
- **PDF → imagens** em PNG ou JPG (96, 150 ou 300 dpi).
- **Organizar páginas**: miniaturas para arrastar, girar e excluir (Delete), e salvar como `_organizado.pdf`.
- **Comprimir PDF** com Ghostscript (leve 300 dpi, recomendada 150 dpi, forte 72 dpi). Se não reduzir, nada é criado.
- **Proteger com senha** (AES-256, com opção de bloquear impressão e cópia) e **Desbloquear PDF** com a senha conhecida, via QPDF.
- Páginas no formato `1-3, 5, 8-` (8 até a última). Saída ao lado do original com sufixo (`contrato_juntado.pdf`, `contrato_girado.pdf`), sem sobrescrever.

## OCR
- **OCR: PDF pesquisável** com o Tesseract, em lote: PDFs escaneados e fotos (JPG, PNG, TIFF de várias páginas, HEIC…) viram `_ocr.pdf` com a imagem original e o texto invisível por cima, para pesquisar (Ctrl+F) e copiar. Opcional: `_ocr.txt` com o texto, página a página.
- Idioma: português, inglês ou os dois (padrão). Qualidade: 300 dpi (padrão) ou 200 dpi, mais rápido e menor.
- **Pular páginas que já têm texto** (ligado por padrão): páginas de PDF que já são pesquisáveis ficam como estão; se todas já forem, nada é criado. Fotos são endireitadas pela rotação EXIF antes do reconhecimento.


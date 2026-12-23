#!/bin/bash
# Reúne o código-fonte dos programas GPL/AGPL/LGPL que vão no pacote, nas versões exatas de versoes.json
# (gerado por baixar-ferramentas.ps1). Vira anexo da Release, ao lado do instalador: é o que a GPLv3 e a AGPLv3 pedem
# na seção 6. Precisa de docker (o script do BtbN baixa as ~80 bibliotecas do FFmpeg dentro da imagem dele).
# Uso: reunir-fontes.sh versoes.json pasta-de-saida [pasta-de-cache das bibliotecas do FFmpeg]
set -euo pipefail
versoes="$(realpath "$1")"
mkdir -p "$2"
saida="$(realpath "$2")"
work="$(mktemp -d)"
LIMITE_PARTE="${LIMITE_PARTE:-1500000000}"
v() { jq -re --arg k "$1" '.[$k]' "$versoes"; }
get() { curl -fsSL --retry 5 --retry-all-errors -o "$2" "$1"; }

# ---- FFmpeg: o próprio, os scripts de compilação e cada biblioteca embutida ----
ff="$work/ffmpeg"
mkdir -p "$ff"
# "n8.1-12-gabc1234-20261222" → abc1234; sem commit, a versão é a própria tag ("n8.1-20261222" → n8.1).
versao="$(v ffmpeg)"
if [[ "$versao" =~ -g([0-9a-f]{7,40}) ]]; then ref="${BASH_REMATCH[1]}"; else ref="${versao%%-*}"; fi
get "https://github.com/FFmpeg/FFmpeg/archive/$ref.tar.gz" "$ff/ffmpeg-$versao.tar.gz"
builds="$(v FFmpeg-Builds)"
get "https://github.com/BtbN/FFmpeg-Builds/archive/$builds.tar.gz" "$ff/FFmpeg-Builds-$builds.tar.gz"
mkdir "$work/builds"
tar xzf "$ff/FFmpeg-Builds-$builds.tar.gz" -C "$work/builds" --strip-components=1
# O download.sh não baixa de novo o que já está na pasta com o mesmo hash.
if [[ -n "${3:-}" ]]; then
  mkdir -p "$3" "$work/builds/.cache"
  ln -s "$(realpath "$3")" "$work/builds/.cache/downloads"
fi
(cd "$work/builds" && GITHUB_REPOSITORY=ffmpeg-builds/ffmpeg-builds ./download.sh > "$work/download.log" 2>&1) \
  || { tail -50 "$work/download.log"; exit 1; }
mkdir "$ff/bibliotecas"
# Só o que esta versão usa: os links sem hash apontam para os arquivos atuais (o cache pode ter antigos).
for link in "$work"/builds/.cache/downloads/*.tar.xz; do
  if [[ -L "$link" ]]; then cp "$(realpath "$link")" "$ff/bibliotecas/"; fi
done
n="$(find "$ff/bibliotecas" -type f | wc -l)"
echo "FFmpeg $versao ($ref): $n bibliotecas"
[[ "$n" -ge 50 ]] || { echo "::error::Poucas bibliotecas do FFmpeg ($n)"; exit 1; }
# O GitHub aceita até 2 GB por anexo e o conjunto passa disso: cada parte é um .tar completo, que abre sozinho.
parte=1; soma=0; lista=()
fechar() { tar -C "$work" -cf "$saida/codigo-fonte-ffmpeg-parte$parte.tar" "${lista[@]}"; parte=$((parte + 1)); soma=0; lista=(); }
while IFS= read -r arq; do
  tam="$(stat -c %s "$work/$arq")"
  if (( soma > 0 && soma + tam > LIMITE_PARTE )); then fechar; fi
  soma=$((soma + tam)); lista+=("$arq")
done < <(cd "$work" && find ffmpeg -type f | sort)
fechar

# ---- Ghostscript, Tesseract e QPDF ----
o="$work/outros"
mkdir -p "$o/tesseract-bibliotecas"
gs="$(v ghostpdl-downloads)"                       # gs10081
num="${gs#gs}"; gsv="${num:0:2}.${num:2:2}.${num:4}" # 10.08.1
get "https://github.com/ArtifexSoftware/ghostpdl-downloads/releases/download/$gs/ghostscript-$gsv.tar.xz" "$o/ghostscript-$gsv.tar.xz"
get "https://github.com/tesseract-ocr/tesseract/archive/refs/tags/$(v tesseract).tar.gz" "$o/tesseract-$(v tesseract).tar.gz"
get "https://github.com/qpdf/qpdf/archive/refs/tags/$(v qpdf).tar.gz" "$o/qpdf-$(v qpdf).tar.gz"
# DLLs GPL/LGPL que acompanham o Tesseract 5.5.3, com as receitas e os patches do MSYS2. As versões saíram das próprias DLLs;
# a do gettext (libintl) não está gravada nela: vale a mais nova publicada até a data do instalador (2026-07-24).
msys=https://repo.msys2.org/mingw/sources
get "$msys/" "$work/lista.html"
for p in libiconv-1.19 gettext- libidn2-2.3.8 libunistring-1.4.2 jbigkit-2.1; do
  arq="$(python3 -I - "$work/lista.html" "$p" <<'PY'
import re, sys
from datetime import datetime
from urllib.parse import unquote
best = None
for m in re.finditer(r'href="(?:\./)?(mingw-w64-[^"/]+\.src\.tar\.[a-z]+)".*?(\d{2}-[A-Z][a-z]{2}-\d{4}|\d{4}-\d{2}-\d{2})', open(sys.argv[1], encoding='utf-8').read(), re.S):
    name = unquote(m[1])
    if not re.match(r'mingw-w64-' + re.escape(sys.argv[2]) + (r'\d' if sys.argv[2].endswith('-') else r'-'), name): continue
    day = datetime.strptime(m[2], '%d-%b-%Y' if m[2][2] == '-' else '%Y-%m-%d')
    if day <= datetime(2026, 7, 24) and (best is None or day > best[0]): best = (day, name)
print(best[1] if best else '')
PY
)"
  [[ -n "$arq" ]] || { echo "::error::Fonte do MSYS2 não encontrada: $p"; exit 1; }
  echo "MSYS2: $arq"
  get "$msys/$arq" "$o/tesseract-bibliotecas/$arq"
done
tar -C "$work" --transform 's,^outros,programas,' -cf "$saida/codigo-fonte-ghostscript-tesseract-qpdf.tar" outros
cp "$versoes" "$saida/versoes.json"
ls -la "$saida"
# Limite do GitHub: 2 GB por anexo.
find "$saida" -size +1999M | grep . && { echo "::error::Anexo acima de 2 GB"; exit 1; } || true

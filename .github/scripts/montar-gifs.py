"""Transforma as gravações de gravar-readme.ps1 (branch ci-gravacoes) nos GIFs do README.

Uso: python montar-gifs.py <pasta das gravações> <fonte semibold.ttf> docs/imagens [cena ...]
Precisa do Pillow e do ffmpeg. Põe a gravação numa moldura com a legenda de cada passo e desenha o cursor, que o
Windows do runner não mostra, na posição registrada. O resto da imagem é a tela como foi gravada.
"""
import bisect
import pathlib
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

FPS = 25
MARGEM, RODAPE, RAIO = 28, 62, 10
FUNDO = ((122, 48, 24), (158, 66, 32))  # laranja escuro do ícone, quase liso para não criar faixas em 256 cores
TECLA, TEXTO_TECLA = "#ffb070", "#24160a"

origem, fonte, destino = pathlib.Path(sys.argv[1]), sys.argv[2], pathlib.Path(sys.argv[3])
letra, letra_tecla = ImageFont.truetype(fonte, 23), ImageFont.truetype(fonte, 19)


def linhas(caminho):
    return [linha.strip() for linha in caminho.read_text(encoding="utf-8-sig").splitlines() if linha.strip()]


def desenhar_seta():
    e = 8
    img = Image.new("RGBA", (24 * e, 32 * e))
    d = ImageDraw.Draw(img)
    p = [(x * e, y * e) for x, y in [(2, 2), (2, 22.5), (7, 18), (10.2, 25.4), (13.8, 23.9), (10.6, 16.7), (17, 16.2)]]
    d.polygon(p, fill="white")
    d.line(p + p[:2], fill="black", width=11, joint="curve")
    return img.resize((24, 32), Image.LANCZOS)


def mascara(w, h):
    m = Image.new("L", (w * 4, h * 4))
    ImageDraw.Draw(m).rounded_rectangle((0, 0, w * 4 - 1, h * 4 - 1), RAIO * 4, fill=255)
    return m.resize((w, h), Image.LANCZOS)


def desenhar_moldura(w, h):
    W, H = w + 2 * MARGEM, h + MARGEM + RODAPE
    img = Image.composite(Image.new("RGB", (W, H), FUNDO[1]), Image.new("RGB", (W, H), FUNDO[0]),
                          Image.linear_gradient("L").resize((W, H)))
    sombra = Image.new("L", (W, H))
    ImageDraw.Draw(sombra).rounded_rectangle((MARGEM, MARGEM + 6, MARGEM + w, MARGEM + h + 6), RAIO, fill=120)
    img.paste((30, 10, 4), (0, 0), sombra.filter(ImageFilter.GaussianBlur(12)))
    return img


def com_legenda(moldura, teclas, texto):
    img = moldura.copy()
    d = ImageDraw.Draw(img)
    larguras = [max(34, round(d.textlength(t, font=letra_tecla)) + 22) for t in teclas]
    total = sum(larguras) + 8 * len(teclas) + (6 if teclas else 0) + d.textlength(texto, font=letra)
    x, y = (img.width - total) / 2, img.height - RODAPE / 2 + 2
    for tecla, largura in zip(teclas, larguras):
        d.rounded_rectangle((x, y - 16, x + largura, y + 16), 7, fill=TECLA)
        d.text((x + largura / 2, y), tecla, font=letra_tecla, fill=TEXTO_TECLA, anchor="mm")
        x += largura + 8
    d.text((x + (6 if teclas else 0), y), texto, font=letra, fill="white", anchor="lm")
    return img


def montar(cena):
    eventos = [(int(ms) / 1000, teclas, texto) for ms, teclas, texto in (l.split("|", 2) for l in linhas(origem / f"{cena}.txt"))]
    inicio = next(t for t, k, x in eventos if (k, x) == ("#", "inicio"))
    fim = next(t for t, k, x in eventos if (k, x) == ("#", "fim"))
    legendas = [(t, k.split(",") if k else [], x) for t, k, x in eventos if k != "#"]
    caminho = [tuple(int(v) for v in l.split(";")) for l in linhas(origem / f"{cena}.csv")]
    tempos = [ms / 1000 for ms, _, _ in caminho]

    def cursor(t):
        i = bisect.bisect(tempos, t)
        if i in (0, len(tempos)):
            return caminho[min(i, len(tempos) - 1)][1:]
        (_, x0, y0), (_, x1, y1) = caminho[i - 1], caminho[i]
        intervalo = tempos[i] - tempos[i - 1]
        k = (t - tempos[i - 1]) / intervalo if 0 < intervalo < 0.1 else 0  # intervalo longo = mouse parado
        return x0 + (x1 - x0) * k, y0 + (y1 - y0) * k

    video = origem / f"{cena}.mkv"
    w, h = (int(v) for v in subprocess.run(
        ["ffprobe", "-v", "error", "-select_streams", "v", "-show_entries", "stream=width,height", "-of", "csv=p=0", video],
        capture_output=True, text=True, check=True).stdout.strip().split(","))
    moldura, recorte, seta = desenhar_moldura(w, h), mascara(w, h), desenhar_seta()
    fundos = [(t, com_legenda(moldura, k, x)) for t, k, x in legendas]

    bruto = ["-f", "rawvideo", "-pix_fmt", "rgb24"]
    leitor = subprocess.Popen(["ffmpeg", "-v", "error", "-i", video, *bruto, "-"], stdout=subprocess.PIPE)
    saida = destino / f"{cena}.gif"
    gif = subprocess.Popen(
        ["ffmpeg", "-v", "error", "-y", *bruto, "-s", f"{moldura.width}x{moldura.height}", "-r", str(FPS), "-i", "-",
         "-filter_complex", "split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle",
         "-loop", "0", saida], stdin=subprocess.PIPE)
    n = 0
    while len(quadro := leitor.stdout.read(w * h * 3)) == w * h * 3:
        t = n / FPS
        n += 1
        if not inicio <= t <= fim:
            continue
        tela = Image.frombytes("RGB", (w, h), quadro)
        x, y = cursor(t)
        tela.paste(seta, (round(x) - 2, round(y) - 2), seta)
        img = next((f for quando, f in reversed(fundos) if quando <= t + 0.02), fundos[0][1]).copy()
        img.paste(tela, (MARGEM, MARGEM), recorte)
        gif.stdin.write(img.tobytes())
    gif.stdin.close()
    if leitor.wait() or gif.wait():
        sys.exit(f"{cena}: o ffmpeg falhou.")
    print(f"{saida}: {fim - inicio:.1f} s, {saida.stat().st_size // 1024} KB")


for nome in sys.argv[4:] or sorted(p.stem for p in origem.glob("*.mkv")):
    montar(nome)

"""Monta o GIF do README a partir da gravação de gravar-roda.ps1 (pasta roda/ da branch ci-capturas).

Uso: python montar-gif-roda.py <pasta da gravação> <fonte.ttf> docs/imagens/roda.gif
Precisa do Pillow e do ffmpeg. Acrescenta ao vídeo só o cursor, na posição registrada, e a tecla Shift quando é tocada.
"""
import bisect
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont

pasta, fonte, saida = sys.argv[1:4]
W, H, FPS = 1024, 720, 25
INICIO, FIM = 2.1, 11.0  # segundos do vídeo que entram no GIF

with open(f"{pasta}/eventos.txt", encoding="utf-8-sig") as f:
    eventos = {nome: int(ms) / 1000 for ms, nome in (linha.split() for linha in f)}
with open(f"{pasta}/cursor.csv", encoding="utf-8-sig") as f:
    caminho = [tuple(int(v) for v in linha.split(";")) for linha in f]
tempos = [ms / 1000 for ms, _, _ in caminho]


def posicao(t):
    i = bisect.bisect(tempos, t)
    if i in (0, len(tempos)):
        return caminho[min(i, len(tempos) - 1)][1:]
    (_, x0, y0), (_, x1, y1) = caminho[i - 1], caminho[i]
    intervalo = tempos[i] - tempos[i - 1]
    k = (t - tempos[i - 1]) / intervalo if 0 < intervalo < 0.1 else 0  # intervalo longo = mouse parado
    return x0 + (x1 - x0) * k, y0 + (y1 - y0) * k


def desenhar_seta():
    e = 8
    img = Image.new("RGBA", (24 * e, 32 * e))
    d = ImageDraw.Draw(img)
    p = [(x * e, y * e) for x, y in [(2, 2), (2, 22.5), (7, 18), (10.2, 25.4), (13.8, 23.9), (10.6, 16.7), (17, 16.2)]]
    d.polygon(p, fill="white")
    d.line(p + p[:2], fill="black", width=11, joint="curve")
    return img.resize((24, 32), Image.LANCZOS)


def desenhar_tecla():
    img = Image.new("RGBA", (300, 152))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((4, 12, 296, 148), 22, fill="#11151d")
    d.rounded_rectangle((4, 4, 296, 134), 22, fill="#262d3a", outline="#ffa35c", width=4)
    d.text((150, 69), "Shift", font=ImageFont.truetype(fonte, 52), fill="white", anchor="mm")
    return img.resize((150, 76), Image.LANCZOS)


seta, tecla = desenhar_seta(), desenhar_tecla()
bruto = ["-f", "rawvideo", "-pix_fmt", "rgb24"]
video = subprocess.Popen(["ffmpeg", "-v", "error", "-i", f"{pasta}/roda.mkv", *bruto, "-"], stdout=subprocess.PIPE)
gif = subprocess.Popen(
    ["ffmpeg", "-v", "error", "-y", *bruto, "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-", "-filter_complex",
     "tpad=stop_mode=clone:stop_duration=1.2,split[a][b];[a]palettegen=stats_mode=full[p];"
     "[b][p]paletteuse=dither=none:diff_mode=rectangle", "-loop", "0", saida], stdin=subprocess.PIPE)
n = 0
while len(quadro := video.stdout.read(W * H * 3)) == W * H * 3:
    t = n / FPS
    n += 1
    if not INICIO <= t <= FIM:
        continue
    img = Image.frombytes("RGB", (W, H), quadro)
    if eventos["shift"] - 0.15 < t < eventos["shift"] + 1.1:
        img.paste(tecla, (205, 402), tecla)
    x, y = posicao(t)
    img.paste(seta, (round(x) - 2, round(y) - 2), seta)
    gif.stdin.write(img.tobytes())
gif.stdin.close()
if video.wait() or gif.wait():
    sys.exit("O ffmpeg falhou.")

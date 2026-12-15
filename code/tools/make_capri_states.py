"""Capri（魔蝎/摩羯）桌宠状态贴图生成脚本 —— 美术/角色形象迭代入口
====================================================================
用法（在项目根目录）：
    python tools/make_capri_states.py
依赖：Python 3 + Pillow + numpy。脚本基于官方待机立绘重新生成四张状态贴图，
待机原图 src/Assets/capri-official.png 不改动。

输入 / 输出（全部 250x410 RGBA 透明 PNG，存放在 src/Assets/）：
  * capri-official.png  输入：官网原图（1:1，待机 IDLE），不要覆盖
  * capri-happy.png     单击开心 SMILE：白色爱心眼 + 粉红瞳芯 + 腮红 + 星屑（嘴部保持官方原样）
  * capri-glitch.png    双击入侵 HACK：RGB 色散、横向切片撕裂、故障条、X 形翠绿眼、碎片
  * capri-sleep.png     久无操作 SLEEP：降亮偏冷紫、闭眼弧线、数据微粒（程序叠加 Zzz）
  * capri-alert.png     收到消息 ALERT：翠绿轮廓发光、棋盘 X 瞳孔、警示碎片、脚底扫描条

【美术修改指南】
  · 画布坐标系：x 0..249 从左到右，y 0..409 从上到下；脸/眼约在 (121..142, 156..167)，
    嘴部约在 (124..136, 171..176)。所有像素坐标直接写死在下方各函数中。
  · make_happy()：爱心眼位置在 [(121,162),(135,157)]，腮红、星屑、漂浮小爱心坐标见函数内列表。
    注意：嘴部必须保持官方原图（不要画咧嘴/獠牙/坏笑，这是用户明确要求）。
  · make_alert()：X 瞳矩形中心 [(124,164),(138,159)]，碎片多边形与 sparks 位置可调；轮廓辉光由 MaxFilter(5)+GaussianBlur(1.3)。
  · make_sleep()：用矩形盖住原眼再画闭眼弧线（左右坐标见函数），整体降低亮度并乘冷色偏紫。
  · make_glitch()：随机种子固定 20261215（rng），切片带高 6..26、错位 ±16、故障条 18 条、噪声块 70 个、反转带 y=300..318；
    可改 rng 种子得到不同故障花纹，或调整 channel_split(dx=2)、X 眼与 shards 多边形。
  · 更换整张官方立绘：替换 capri-official.png（同尺寸 250x410 透明底），确认眼/嘴坐标后重跑脚本。
  · 生成后需重新构建打包（见 handoff/docs/BUILD_OPS_GUIDE.md）：dotnet build 会因 PNG 变更自动重新嵌入资源。
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "src" / "Assets"
SRC = ASSETS / "capri-official.png"

PINK = (255, 0, 76)
HOT_PINK = (255, 43, 90)
LIGHT_PINK = (255, 137, 172)
GREEN = (0, 242, 119)
LIME = (43, 255, 122)
MINT = (170, 255, 210)
DARK = (13, 0, 28)
PURPLE = (138, 1, 219)
WHITE = (255, 255, 255)


def load_base():
    return Image.open(SRC).convert("RGBA")


def overlay(base, draw_fn):
    layer = Image.new("RGBA", base.size, (0, 0, 0, 0))
    draw_fn(ImageDraw.Draw(layer))
    return Image.alpha_composite(base, layer)


# ---------------------------------------------------------------- helpers
def heart_points(cx, cy, w=6, h=5):
    """Tiny pixel heart, top-left anchored."""
    rows = [".XX.XX.",
            "XXXXXXX",
            "XXXXXXX",
            ".XXXXX.",
            "..XXX..",
            "...X..."]
    pts = []
    for j, row in enumerate(rows[:h]):
        for i, ch in enumerate(row[:w]):
            if ch == "X":
                pts.append((cx + i, cy + j))
    return pts


def star_points(cx, cy, arm=3):
    pts = []
    for d in range(-arm, arm + 1):
        pts.append((cx + d, cy))
        pts.append((cx, cy + d))
    for d in (-1, 1):
        pts.append((cx + d, cy + d))
    return pts


def draw_pixels(draw, pts, color):
    fill = color if len(color) == 4 else color + (255,)
    for x, y in pts:
        draw.point((x, y), fill=fill)


def tight_bounds(im):
    return im.getbbox()


# ---------------------------------------------------------------- happy
def make_happy():
    base = ImageEnhance.Color(load_base()).enhance(1.16)
    base = ImageEnhance.Brightness(base).enhance(1.06)

    def paint(d):
        white = WHITE + (255,)
        pink = HOT_PINK + (255,)
        pale = (255, 214, 226, 255)
        # heart eyes (left & right eye sockets)
        for cx, cy in [(121, 162), (135, 157)]:
            draw_pixels(d, heart_points(cx, cy), (255, 255, 255, 255))
        # inner pink core of each heart
        for cx, cy in [(121, 162), (135, 157)]:
            for dx, dy in [(2, 1), (3, 1), (2, 2), (3, 2)]:
                d.point((cx + dx, cy + dy), fill=(255, 43, 90, 255))
        # rosy pixel blush beside the eyes
        for pts in [[(116, 168), (117, 168), (118, 169), (117, 169)],
                    [(139, 164), (140, 164), (141, 165), (140, 165)]]:
            draw_pixels(d, pts, (255, 96, 140, 210))
        # mouth stays exactly as the official art (no drawn smirk/fang)
        # sparkles / star dust around the hair, hand and legs
        stars = [(208, 52, 4, (255, 255, 255)), (58, 104, 3, (255, 231, 238)),
                 (198, 200, 3, (170, 255, 210)), (72, 252, 2, (255, 255, 255)),
                 (166, 40, 2, (255, 190, 214)), (92, 176, 2, (255, 255, 255)),
                 (220, 128, 2, (170, 255, 210))]
        for cx, cy, arm, col in stars:
            draw_pixels(d, star_points(cx, cy, arm), col + (235,))
            if arm >= 3:
                d.point((cx, cy), fill=(255, 255, 255, 255))
        # two tiny pixel hearts floating away from the hand
        for cx, cy, col in [(44, 214, (255, 43, 90)), (52, 200, (255, 137, 172)),
                            (200, 82, (255, 43, 90))]:
            for dx, dy in [(0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1),
                           (0, 2), (1, 2), (1, 3)]:
                d.point((cx + dx, cy + dy), fill=col + (240,))
    return overlay(base, paint)


# ---------------------------------------------------------------- alert
def make_alert():
    base = load_base()
    base = ImageEnhance.Contrast(base).enhance(1.12)
    base = ImageEnhance.Brightness(base).enhance(1.08)

    # neon green silhouette glow behind the sprite
    w, h = base.size
    alpha = np.array(base.getchannel("A"), dtype=np.uint8)
    mask = Image.fromarray(alpha)
    halo = mask.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.3))
    glow = Image.new("RGBA", base.size, LIME + (0,))
    glow.putalpha(halo.point(lambda v: int(v * 0.42)))
    canvas = Image.new("RGBA", base.size, (0, 0, 0, 0))
    canvas.alpha_composite(glow)
    canvas.alpha_composite(base)

    def paint(d):
        # wide glaring X-pupils inside bright lime eye sockets
        for cx, cy in [(124, 164), (138, 159)]:
            d.rectangle((cx - 4, cy - 4, cx + 4, cy + 4), fill=LIME + (235,))
            d.rectangle((cx - 3, cy - 3, cx + 3, cy + 3), fill=(8, 32, 22, 255))
            for dx, dy in [(-3, -3), (-2, -2), (-1, -1), (0, 0), (1, 1), (2, 2), (3, 3),
                           (-3, 3), (-2, 2), (-1, 1), (1, -1), (2, -2), (3, -3),
                           (0, -3), (0, 3), (-3, 0), (3, 0)]:
                d.point((cx + dx, cy + dy), fill=(255, 255, 255, 255))
            d.point((cx, cy), fill=(180, 255, 225, 255))
        # alert shards / exclamation marks near the upper right of the hair
        shards = [
            # (polygon, fill)
            ([(228, 20), (236, 22), (227, 56), (220, 52)], (255, 255, 255)),
            ([(226, 62), (234, 62), (234, 70), (226, 70)], (255, 43, 90)),
            ([(205, 28), (209, 28), (199, 58), (194, 56)], LIME),
            ([(240, 42), (243, 44), (236, 68), (232, 66)], LIGHT_PINK),
        ]
        for poly, col in shards:
            d.polygon(poly, fill=col + (245,))
        # tiny pixel sparks
        for cx, cy in [(176, 20), (241, 92), (212, 108), (160, 44)]:
            draw_pixels(d, star_points(cx, cy, 2), WHITE + (235,))
        # thin bright scan tick at the feet
        d.rectangle((116, 404, 154, 405), fill=LIME + (180,))
    return overlay(canvas, paint)


# ---------------------------------------------------------------- sleep
def make_sleep():
    base = load_base()
    arr = np.array(base, dtype=np.float32)
    rgb = arr[..., :3]
    # low-power hologram: dim, cool purple-blue cast, slight fade
    rgb[..., 0] = rgb[..., 0] * 0.58 + 22
    rgb[..., 1] = rgb[..., 1] * 0.56 + 20
    rgb[..., 2] = rgb[..., 2] * 0.72 + 46
    arr[..., 3] *= 0.88
    muted = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")

    def paint(d):
        # close both eyes: paint over the glowing sockets with dimmed face green
        lid_green = (10, 118, 74, 255)
        for (x0, y0, x1, y1) in [(122, 162, 127, 167), (135, 156, 142, 163)]:
            d.rectangle((x0, y0, x1, y1), fill=lid_green)
        # sleeping lash arcs (dim cyan-green) + dark lash line
        left = [(121, 163), (122, 164), (123, 165), (124, 166), (125, 166),
                (126, 165), (127, 164), (128, 163)]
        right = [(133, 158), (134, 159), (135, 160), (136, 161), (137, 161),
                 (138, 161), (139, 161), (140, 160), (141, 159), (142, 158)]
        for x, y in left:
            d.point((x, y), fill=(110, 240, 190, 255))
            d.point((x, y - 1), fill=(8, 60, 42, 255))
        for x, y in right:
            d.point((x, y), fill=(110, 240, 190, 255))
            d.point((x, y - 1), fill=(8, 60, 42, 255))
        # a few slow data motes drifting off the hair
        for cx, cy, col in [(64, 212, (110, 240, 190)), (204, 190, (200, 170, 255)),
                            (58, 232, (200, 170, 255)), (210, 168, (110, 240, 190))]:
            d.point((cx, cy), fill=col + (190,))
    return overlay(muted, paint)


# ---------------------------------------------------------------- glitch
def channel_split(im, dx=3, dy=0):
    arr = np.array(im, dtype=np.int16)
    out = arr.copy()
    r = np.roll(arr[..., 0], dx, axis=1)
    b = np.roll(arr[..., 2], -dx, axis=1)
    g = np.roll(arr[..., 1], dy, axis=0)
    out[..., 0] = np.clip(r, 0, 255)
    out[..., 1] = np.clip(g, 0, 255)
    out[..., 2] = np.clip(b, 0, 255)
    out[..., 3] = arr[..., 3]
    return Image.fromarray(out.astype(np.uint8), "RGBA")


def tinted(im, color, alpha=1.0):
    out = Image.new("RGBA", im.size, color + (0,))
    out.putalpha(im.getchannel("A").point(lambda v: int(v * alpha)))
    return out


def blit(dst, src, x, y):
    """Alpha-composite src onto dst at (x, y), clipping at edges."""
    x0, y0 = max(0, x), max(0, y)
    x1, y1 = min(dst.width, x + src.width), min(dst.height, y + src.height)
    if x1 <= x0 or y1 <= y0:
        return
    part = src.crop((x0 - x, y0 - y, x1 - x, y1 - y))
    dst.alpha_composite(part, (x0, y0))


def make_glitch():
    base = load_base()
    w, h = base.size
    rng = np.random.default_rng(20261215)
    canvas = Image.new("RGBA", base.size, (0, 0, 0, 0))

    # 1) chromatic ghost silhouettes behind
    canvas.alpha_composite(tinted(base, PURPLE, 0.55), (0, 0))
    canvas.alpha_composite(tinted(base, GREEN, 0.50), (0, 0))
    # shifted copies (alpha_composite clips automatically)
    def paste_shift(src, dx, dy):
        tmp = Image.new("RGBA", src.size, (0, 0, 0, 0))
        tmp.alpha_composite(src, (max(0, dx), max(0, dy)),
                            (max(0, -dx), max(0, -dy)))
        return tmp

    canvas = paste_shift(canvas, -4, 1)
    canvas.alpha_composite(tinted(base, (255, 0, 76), 0.55), (-4, -1))
    canvas.alpha_composite(tinted(base, PURPLE, 0.45), (5, 1))
    canvas.alpha_composite(tinted(base, LIME, 0.40), (4, -1))

    # 2) main image with RGB split and torn horizontal slices
    main = channel_split(base, dx=2)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    y = 0
    while y < h:
        band = int(rng.integers(6, 26))
        if y < 40 or y > 395:
            shift = 0
        else:
            roll = rng.random()
            shift = 0 if roll < 0.45 else int(rng.integers(-16, 17))
        piece = main.crop((0, y, w, min(h, y + band)))
        layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        blit(layer, piece, shift, y)
        # torn slice sometimes repeats as a thin tinted echo
        if 60 < y < 330 and rng.random() < 0.35:
            col = (0, 242, 119) if rng.random() < 0.5 else (255, 43, 90)
            ghost = tinted(piece, col, 0.5)
            blit(layer, ghost, shift + int(rng.integers(-22, 23)), y + int(rng.integers(-3, 4)))
        out.alpha_composite(layer)
        y += band
    canvas.alpha_composite(out)

    # 3) horizontal glitch bars + pixel noise inside the silhouette
    arr = np.array(canvas)
    alpha = arr[..., 3].copy()
    for _ in range(18):
        yy = int(rng.integers(30, 395))
        bh = int(rng.integers(1, 4))
        xs = np.where(alpha[yy] > 0)[0]
        if len(xs) == 0:
            continue
        x0 = int(rng.integers(int(xs.min()), int(xs.max()) + 1))
        x1 = min(int(xs.max()) + 1, x0 + int(rng.integers(12, 90)))
        col = [(255, 43, 90), (43, 255, 122), (255, 255, 255), (138, 1, 219),
               (0, 242, 119), (255, 255, 255)][int(rng.integers(0, 6))]
        for ry in range(yy, min(h, yy + bh)):
            for rx in range(max(0, x0), min(w, x1)):
                if alpha[ry, rx] > 0:
                    arr[ry, rx, :3] = col
                    arr[ry, rx, 3] = 255
    # a few thin torn signal lines escaping the silhouette edges
    for _ in range(7):
        yy = int(rng.integers(35, 385))
        xs = np.where(alpha[yy] > 0)[0]
        if len(xs) == 0:
            continue
        edge = int(xs.max()) if rng.random() < 0.5 else int(xs.min())
        direction = 1 if rng.random() < 0.5 else -1
        x0 = max(0, min(w - 1, edge + direction * int(rng.integers(2, 8))))
        x1 = max(0, min(w - 1, x0 + direction * int(rng.integers(8, 26))))
        col = [(255, 43, 90), (43, 255, 122), (255, 255, 255)][int(rng.integers(0, 3))]
        arr[yy:yy + 2, min(x0, x1):max(x0, x1), :3] = col
        arr[yy:yy + 2, min(x0, x1):max(x0, x1), 3] = 200
    # chunky pixel noise blocks in hair region
    for _ in range(70):
        bx = int(rng.integers(35, 215))
        by = int(rng.integers(25, 175))
        if alpha[by, bx] == 0:
            continue
        bw, bh = int(rng.integers(2, 6)), int(rng.integers(1, 3))
        col = [(255, 255, 255), (255, 137, 172), (43, 255, 122), (13, 0, 28)][int(rng.integers(0, 4))]
        arr[by:by + bh, bx:bx + bw, :3] = col
    # one inverted band
    inv = 255 - np.array(base)[..., :3]
    for yy in range(300, 318):
        for xx in range(w):
            if alpha[yy, xx] > 0:
                arr[yy, xx, :3] = (inv[yy, xx] * 0.85 + np.array(base)[yy, xx, :3] * 0.15).astype(np.uint8)
    canvas = Image.fromarray(arr, "RGBA")

    # 4) X eyes + torn shards outside the body
    def paint(d):
        for cx, cy in [(124, 164), (138, 159)]:
            d.rectangle((cx - 4, cy - 4, cx + 4, cy + 4), fill=(6, 18, 14, 255))
            for dx in range(-4, 5):
                for dy in range(-4, 5):
                    if abs(abs(dx) - abs(dy)) <= 1 and abs(dx) + abs(dy) >= 2:
                        d.point((cx + dx, cy + dy), fill=(43, 255, 122, 255))
            d.point((cx, cy), fill=(255, 255, 255, 255))
        # jagged tears / shards around silhouette
        shards = [
            ([(24, 100), (40, 92), (35, 112)], HOT_PINK),
            ([(222, 34), (238, 44), (222, 54)], PURPLE),
            ([(228, 182), (242, 192), (226, 202)], HOT_PINK),
            ([(20, 272), (34, 265), (30, 284)], LIME),
            ([(56, 332), (72, 326), (64, 342)], (255, 137, 172)),
            ([(208, 342), (224, 335), (218, 354)], HOT_PINK),
        ]
        for poly, col in shards:
            d.polygon(poly, fill=col + (235,))
        # scan lines across the eyes area
        for yy, col in [(172, (43, 255, 122)), (186, (255, 43, 90)), (246, (255, 255, 255))]:
            d.rectangle((26, yy, 228, yy), fill=col + (140,))
    return overlay(canvas, paint)


def main():
    states = {
        "capri-happy.png": make_happy,
        "capri-alert.png": make_alert,
        "capri-sleep.png": make_sleep,
        "capri-glitch.png": make_glitch,
    }
    for name, fn in states.items():
        img = fn()
        out = ASSETS / name
        img.save(out)
        print(name, img.size, img.getbbox())


if __name__ == "__main__":
    main()

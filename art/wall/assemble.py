"""art/wall/base의 블록을 이어 쌓아 조립 블록 성벽의 그림을 만든다.

    python art/wall/assemble.py [이어 본 모습을 둘 파일]

- objects/block_wall.png: 홀로 선 성벽 한 칸. 건설 카드와 부서진 조각에 쓴다.
- objects/block_wall_parts.png: 이웃한 성벽과 이어지는 조각들. 가로 13칸은 이어진 모양, 세로 4줄은 블록의 색이다. adapter/View/WallLook.cs가 읽는다.

성벽은 두 단으로 엇갈려 쌓은 앞면과 돌기 달린 윗면, 그 위에 하나씩 솟은 색 블록으로 되어 있다. 아래 칸에도 성벽이 있으면 앞면 대신 윗면이 이어진다.
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

HERE = Path(__file__).resolve().parent

# 한 칸의 픽셀. 블록 하나의 폭과 같다.
CELL = 192
# 조각은 칸보다 위로 이만큼 솟고, 아래로 이어질 때 다음 칸을 이만큼 덮는다.
RISE = 48
SINK = 16
# 줄여 그릴 때 옆 조각의 색이 묻어나지 않게 두는 여백.
GUTTER = 16

# 블록 그림에서 재어 둔 자리.
EDGE = 7      # 옆 테두리의 폭
CREASE = 89   # 윗면과 앞면이 꺾이는 줄의 시작
FACE = 96     # 앞면의 시작
FOOT = 188    # 아래 테두리의 시작
HEIGHT = 195
LIFT = 3      # 뒷줄 돌기가 칸 위로 나온 만큼

ROW = 96      # 아래로 이어지는 윗면에서 블록 하나의 깊이
JOINT = (205, 163, 128, 255)
SHINE = (252, 248, 232, 255)

BLOCKS = {
    "colors": ("red", "navy", "mustard", "olive"),
    "stones": ("cream", "pink", "sand", "rose"),
}
# 줄마다 위 단의 두 벽돌, 아래 단의 가운데 벽돌, 솟은 블록의 색.
PALETTES = (
    ("cream", "navy", "olive", "red"),
    ("sand", "mustard", "pink", "navy"),
    ("cream", "pink", "sand", "mustard"),
    ("red", "cream", "sand", "olive"),
)


def load():
    """블록 여덟 개를 같은 높이로 잘라 온다."""
    blocks = {}
    for name, colors in BLOCKS.items():
        sheet = Image.open(HERE / "base" / f"{name}.png").convert("RGBA")
        for color, (x, y, height) in zip(colors, ((36, 33, 195), (284, 33, 195), (36, 283, 192), (284, 283, 192))):
            block = sheet.crop((x, y, x + CELL, y + height))
            # 아랫줄의 블록은 세 줄 낮게 그려졌다. 앞면 가운데를 늘려 맞춘다.
            while block.height < HEIGHT:
                block = widen(block, 140, 1)
            blocks[color] = block
    return blocks


def widen(block, at, rows):
    """그 줄을 되풀이해 세로로 늘린다."""
    result = Image.new("RGBA", (block.width, block.height + rows))
    result.paste(block.crop((0, 0, block.width, at)), (0, 0))
    for i in range(rows):
        result.paste(block.crop((0, at, block.width, at + 1)), (0, at + i))
    result.paste(block.crop((0, at, block.width, block.height)), (0, at + rows))
    return result


def top(block, left, right, goes_on):
    """윗면. 이어지는 쪽은 테두리 대신 가는 이음매를 둔다. 아래로 이어지면 앞면이 드러나지 않을 만큼 깊게 늘린다."""
    if goes_on:
        block = widen(widen(block, 86, 8), 44, 6)
    face = block.crop((0, 0, CELL, (CREASE + 14 if goes_on else FACE)))
    first = 18  # 돌기를 뺀 윗면이 시작하는 줄
    draw = ImageDraw.Draw(face)
    if left:
        for x in range(12):
            face.paste(face.crop((14, 10, 15, face.height)), (x, 10))
        draw.rectangle((0, first, 2, face.height - 1), fill=SHINE)
    if right:
        for x in range(178, CELL):
            face.paste(face.crop((176, 10, 177, face.height)), (x, 10))
        draw.rectangle((CELL - 3, first, CELL - 1, face.height - 1), fill=JOINT)
    return face


def brick(block, width, height, left, right):
    """앞면의 벽돌 하나. 참인 쪽은 테두리가 없다. 옆 벽돌의 테두리가 이음매가 되거나, 옆 칸으로 이어지는 벽돌이다."""
    face = Image.new("RGBA", (CELL, height))
    face.paste(block.crop((0, CREASE, CELL, CREASE + 6)), (0, 0))
    face.paste(block.crop((0, FACE, CELL, FACE + height - 12)), (0, 6))
    face.paste(block.crop((0, FOOT, CELL, FOOT + 6)), (0, height - 6))
    start = 12 if left else 0
    result = Image.new("RGBA", (width, height))
    if right:
        result.paste(face.crop((start, 0, start + width, height)), (0, 0))
    else:
        result.paste(face.crop((start, 0, start + width - 12, height)), (0, 0))
        result.paste(face.crop((CELL - 13, 0, CELL - 1, height)), (width - 12, 0))
    return result


def merlon(block):
    return block.resize((CELL // 2, HEIGHT // 2), Image.LANCZOS)


def tile(blocks, palette, below, left, right):
    """한 칸의 조각. left와 right는 0이면 끝, 1이면 옆 칸과 이어짐, 2면 옆 칸도 아래로 이어짐이다."""
    first, second, middle, crown = palette
    canvas = Image.new("RGBA", (CELL, RISE + CELL + SINK))
    y = RISE - LIFT
    if below:
        for i, joined in enumerate((1, 2)):
            canvas.alpha_composite(top(blocks["cream"], left >= joined, right >= joined, True), (0, y + i * ROW))
    else:
        canvas.alpha_composite(top(blocks["cream"], left > 0, right > 0, False), (0, y))
        upper = 50
        lower = HEIGHT - CREASE - upper + 2
        canvas.alpha_composite(brick(blocks[first], CELL // 2, upper, left > 0, False), (0, y + CREASE))
        canvas.alpha_composite(brick(blocks[second], CELL // 2, upper, True, False), (CELL // 2, y + CREASE))
        # 아래 단의 양 끝은 옆 칸과 나눠 갖는 벽돌이라 색이 늘 같다.
        canvas.alpha_composite(brick(blocks["cream"], CELL // 4, lower, left > 0, False), (0, y + CREASE + upper - 2))
        canvas.alpha_composite(brick(blocks[middle], CELL // 2, lower, True, False), (CELL // 4, y + CREASE + upper - 2))
        canvas.alpha_composite(brick(blocks["cream"], CELL // 4, lower, True, right > 0), (CELL * 3 // 4, y + CREASE + upper - 2))

    # 솟은 블록과 그 그림자.
    crown = merlon(blocks[crown])
    foot = RISE + (ROW if below else 64)
    x = (CELL - crown.width) // 2
    shade = Image.new("RGBA", canvas.size)
    ImageDraw.Draw(shade).rounded_rectangle((x - 5, foot - 30, x + crown.width + 9, foot + 7), 8, fill=(96, 48, 56, 105))
    shade.putalpha(Image.composite(shade.getchannel("A"), Image.new("L", canvas.size), canvas.getchannel("A")))
    canvas.alpha_composite(shade)
    canvas.alpha_composite(crown, (x, foot - crown.height))
    return canvas


def shapes():
    """조각의 순서: 앞면이 보이는 넷(왼쪽이 먼저 바뀐다), 아래로 이어지는 아홉."""
    return [(False, left, right) for right in range(2) for left in range(2)] + [(True, left, right) for right in range(3) for left in range(3)]


def padded(image, left, right):
    """이어지는 쪽의 여백에는 끝 줄을 되풀이해 둔다."""
    result = Image.new("RGBA", (image.width + GUTTER * 2, image.height + GUTTER * 2))
    result.paste(image, (GUTTER, GUTTER))
    for i in range(GUTTER):
        if left:
            result.paste(image.crop((0, 0, 1, image.height)), (i, GUTTER))
        if right:
            result.paste(image.crop((image.width - 1, 0, image.width, image.height)), (GUTTER + image.width + i, GUTTER))
    return result


def build():
    """성벽의 두 그림. 투명한 곳의 색은 import_sprites.py가 채운다."""
    blocks = load()
    pitch = (CELL + GUTTER * 2, RISE + CELL + SINK + GUTTER * 2)
    sheet = Image.new("RGBA", (pitch[0] * len(shapes()), pitch[1] * len(PALETTES)))
    for row, palette in enumerate(PALETTES):
        for column, (below, left, right) in enumerate(shapes()):
            sheet.paste(padded(tile(blocks, palette, below, left, right), left, right), (column * pitch[0], row * pitch[1]))
    alone = tile(blocks, PALETTES[0], False, 0, 0)
    return {"block_wall": alone.crop(alone.getbbox()), "block_wall_parts": sheet}


def main(preview=None):
    sys.path.insert(0, str(HERE.parent))
    from import_sprites import save_wall

    save_wall()
    if preview:
        show(build()["block_wall_parts"]).save(preview)


def show(sheet):
    """여러 모양으로 이어 본 모습. 게임이 고르는 것과 같은 차례로 고른다."""
    walls = {(1, 1), (1, 2), (2, 2), (4, 1), (5, 1), (6, 1), (8, 1), (9, 1), (9, 2), (11, 1), (11, 2), (11, 3), (1, 4), (3, 4), (4, 4),
             (6, 3), (7, 3), (8, 3), (7, 4), (7, 5), (3, 6), (4, 6), (5, 6), (5, 5), (9, 5), (10, 5), (9, 6), (10, 6), (13, 2), (12, 2), (12, 3), (13, 4), (12, 4), (14, 4)}
    canvas = Image.new("RGBA", (16 * CELL, 8 * CELL))
    draw = ImageDraw.Draw(canvas)
    for y in range(8):
        for x in range(16):
            draw.rectangle((x * CELL, y * CELL, x * CELL + CELL, y * CELL + CELL), fill=(98, 76, 66) if (x + y) % 2 else (88, 68, 60))
    order = shapes()
    for x, y in sorted(walls, key=lambda cell: (cell[1], cell[0])):
        below = (x, y + 1) in walls
        sides = [0 if (x + d, y) not in walls else 2 if below and (x + d, y + 1) in walls else 1 for d in (-1, 1)]
        column, row = order.index((below, *sides)), (x * 3 + y * 5) % 4
        at = (column * (CELL + GUTTER * 2) + GUTTER, row * (RISE + CELL + SINK + GUTTER * 2) + GUTTER)
        canvas.alpha_composite(sheet.crop((*at, at[0] + CELL, at[1] + RISE + CELL + SINK)), (x * CELL, y * CELL - RISE))
    return canvas.resize((16 * 110, 8 * 110), Image.LANCZOS).convert("RGB")


if __name__ == "__main__":
    main(*sys.argv[1:2])

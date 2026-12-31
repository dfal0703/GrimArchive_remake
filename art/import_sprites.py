"""원본 프로젝트(GrimArchive_Prototype)의 그림을 게임이 읽는 모양으로 옮긴다.

    python art/import_sprites.py <GrimArchive_Prototype 폴더>

원본에 있는 그림은 색이나 모양을 바꾸지 않고 그대로 쓴다. 고치는 것은 파일의 형식뿐이다.
- 몸통의 알파가 240 언저리로 저장돼 있어 뒤가 비친다. 255로 펴 준다.
- 투명한 곳의 색을 가까운 색으로 채운다. 그러지 않으면 작게 그릴 때 테두리에 검은 띠가 생긴다.
- 유닛 시트마다 칸의 크기, 발이 닿는 자리, 자세 이름을 JSON으로 적는다.

원본에 그림이 없는 유닛은 art/cast/generate.py가 임시로 그린 art/cast/base의 그림을 쓴다.
조립 블록 성벽만은 원본의 그림을 쓰지 않고 새로 그렸다. art/wall을 본다.
"""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

from wall import assemble

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / "resources" / "sprites"

# 원본 시트의 자세 순서. 칸이 열둘인 시트와 여덟인 시트가 있다.
POSES = {
    12: ["idle", "walk1", "walk2", "ready", "ready2", "ready3", "evade", "fight", "hit", "death"],
    8: ["idle", "walk1", "walk2", "ready", "evade", "fight", "hit", "death"],
}
COLUMNS = 4

UNITS = {
    "tumbler": "Mon_WindupKnight", "signalman": "Mon_BlockSignalman", "nutcracker": "Mon_Nutcracker",
    "ballerina": "Mon_Ballerina", "toy_king": "Mon_ToyKing", "rag_golem": "Mon_RagGolem",
    "archer": "Char_Archer", "fighter": "Char_Fighter", "ninja": "Char_Ninja", "paladin": "Char_Paladin",
    "priest": "Char_Priest", "shaman": "Char_Shaman", "warrior": "Char_Warrior", "mage": "Char_mage",
}
GOLEM_CELL = 512  # 골렘의 원본은 한 칸이 728픽셀이라 텍스처가 지나치게 크다

OBJECTS = {
    "carousel": "f1_carousel", "clock_tower": "f1_clock_tower", "core": "f1_key_core",
    "popup_studio": "f1_popup_studio", "relic": "f1_relic", "trap_book": "f1_trap_book", "trap_box": "f1_trap_box",
    "trap_lego": "f1_trap_lego", "workshop": "f1_workshop",
}
# 도트 그대로 크게 그리는 그림. 손대지 않고 복사한다.
DOTS = {
    "tiles/floor": "FloorSlab", "tiles/wall": "WallAutoTileSheet", "tiles/door_closed": "door_closed", "tiles/door_open": "door_open",
    "tiles/door_frame": "door_frame", "tiles/torch": "new_torch",
    # 원본의 파일 이름과 그림은 반대다.
    "tiles/stairs_down": "stair_up2", "tiles/stairs_up": "stair_down2",
    "vfx/note": "MusicalNote", "vfx/skull": "Skull", "vfx/heal": "Heal", "vfx/arrow": "AI_화살",
    "ui/theme": "ui_theme", "ui/wave_gauge": "KtoDUI_1", "ui/title_art": "그림2",
}
SMOOTH = {"vfx/bullet": "Nutcracker_Bullet", "vfx/shield": "VFX_ShieldArc"}


def solid_alpha(image):
    pixels = np.array(image.convert("RGBA")).astype(np.float32)
    pixels[..., 3] = np.clip((pixels[..., 3] - 10) * 255 / 228, 0, 255)
    return pixels.astype(np.uint8)


def bleed(pixels, rounds=10):
    """투명한 칸의 색을 이웃한 칸의 색으로 채워 나간다."""
    rgb = pixels[..., :3].astype(np.float32)
    known = pixels[..., 3] > 40
    rgb[~known] = 0
    for _ in range(rounds):
        total = np.zeros_like(rgb)
        count = np.zeros(known.shape, np.float32)
        for shift in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1)):
            near = np.roll(known, shift, (0, 1))
            total += np.roll(rgb, shift, (0, 1)) * near[..., None]
            count += near
        fill = ~known & (count > 0)
        rgb[fill] = total[fill] / count[fill][..., None]
        known = known | fill
    rgb[~known] = rgb[known].mean(axis=0) if known.any() else 0
    return np.dstack([rgb.astype(np.uint8), pixels[..., 3]])


def foot_of(pixels, cell):
    """첫 자세의 발끝. 세로는 몸의 가장 아래, 가로는 발치의 가운데다."""
    rows, columns = np.where(pixels[:cell, :cell, 3] > 60)
    bottom = int(rows.max()) + 1
    near_foot = columns[rows > bottom - cell * 0.2]
    return int((near_foot.min() + near_foot.max()) / 2), bottom


def save_sheet(pixels, name, columns, poses):
    cell = pixels.shape[1] // columns
    foot_x, foot_y = foot_of(pixels, cell)
    target = OUT / "units" / f"{name}.png"
    Image.fromarray(bleed(pixels)).save(target, optimize=True)
    target.with_suffix(".json").write_text(json.dumps({
        "columns": columns, "cell": cell, "footX": foot_x, "footY": foot_y,
        "poses": {pose: index for index, pose in enumerate(poses)},
    }, indent=2) + "\n", encoding="utf-8")


def save(pixels, name):
    target = OUT / f"{name}.png"
    target.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(pixels).save(target, optimize=True)


def save_wall():
    for name, picture in assemble.build().items():
        save(bleed(np.array(picture)), f"objects/{name}")


def main(root):
    source = {path.stem: path for path in (Path(root) / "Assets" / "Art" / "Sprites").rglob("*.png")}
    (OUT / "units").mkdir(parents=True, exist_ok=True)

    for name, original in UNITS.items():
        image = Image.open(source[original])
        if name == "rag_golem":
            image = image.resize((GOLEM_CELL * COLUMNS, GOLEM_CELL * 3), Image.LANCZOS)
        cells = COLUMNS * (image.height * COLUMNS // image.width)
        save_sheet(solid_alpha(image), name, COLUMNS, POSES[cells])

    for path in sorted((HERE / "cast" / "base").glob("*.png")):
        save_sheet(solid_alpha(Image.open(path)), path.stem, 1, ["idle"])

    for name, original in OBJECTS.items():
        pixels = solid_alpha(Image.open(source[original]))
        rows, columns = np.where(pixels[..., 3] > 40)
        # 투명한 둘레를 잘라, 그림의 아래 끝이 곧 바닥이 되게 한다.
        save(bleed(pixels[rows.min():rows.max() + 1, columns.min():columns.max() + 1]), f"objects/{name}")
    save_wall()

    for name, original in DOTS.items():
        save(np.array(Image.open(source[original]).convert("RGBA")), name)
    for name, original in SMOOTH.items():
        save(bleed(np.array(Image.open(source[original]).convert("RGBA"))), name)


if __name__ == "__main__":
    main(sys.argv[1])

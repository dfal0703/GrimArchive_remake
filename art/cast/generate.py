"""원본에 그림이 없는 유닛만 PixelLab으로 임시로 그린다.

    PIXELLAB_KEY_FILE=<토큰 파일> python art/cast/generate.py <이름> [후보를 둘 폴더]

원본 유닛 넷을 화풍의 견본으로 넘기고 후보 네 장을 받는다. 고른 한 장을 art/cast/base/<이름>.png로 옮기면 import_sprites.py가 시트로 만든다.
한 번에 생성 횟수 10회가 든다. 이미 base에 있는 유닛은 다시 그리지 않는다.
"""
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import pixellab

UNITS = HERE.parents[1] / "resources" / "sprites" / "units"
SIZE = 128
STYLE = "chibi fantasy toy characters, thick dark brown outline, burgundy, gold, cream and navy palette, soft shading, high detail pixel art"

# 생김새는 1층 캐릭터·오브젝트·인류 유닛 컨셉 기획서의 설명을 옮긴 것이다. 이름: (견본, 설명, 시드)
PROMPTS = {
    "matryoshka": (("tumbler", "nutcracker", "ballerina", "archer"),
                   "a stout wooden matryoshka nesting doll standing upright, facing left in three-quarter view, painted burgundy shawl and "
                   "gold floral pattern, round painted face, a visible seam line around the belly, full body, single character", 21),
    "ambulance": (("tumbler", "nutcracker", "signalman", "toy_king"),
                  "a cute boxy wind-up toy ambulance car seen from the side in three-quarter view, front of the car facing left, tall cream "
                  "colored body with a burgundy stripe, a large adhesive bandage plaster stuck on its side, big round bumper, a gold wind-up "
                  "key on the back, a small red siren lamp on the roof, wooden toy wheels, single toy vehicle, no people", 31),
    "marble_tower": (("tumbler", "nutcracker", "toy_king", "signalman"),
                     "a tall narrow toy marble run tower, a spiral track with colorful glass marbles rolling down around a wooden post, a small "
                     "brass toy cannon mounted at the top pointing left, burgundy and cream base with gold trim, a single tall toy building, no people", 41),
    "little_lord": (("warrior", "paladin", "archer", "priest"),
                    "a small spoiled noble boy, short child body, facing left in three-quarter view, green and gold embroidered noble coat with "
                    "big white ruffled collar, feathered velvet beret, holding a short ornate rapier, haughty expression, full body, single character", 51),
}


def reference(name):
    sheet = Image.open(UNITS / f"{name}.png").convert("RGBA")
    return sheet.crop((0, 0, 256, 256)).resize((SIZE, SIZE), Image.LANCZOS)


def main(name, target):
    if (HERE / "base" / f"{name}.png").exists():
        raise SystemExit(f"{name}은 이미 있다.")
    styles, description, seed = PROMPTS[name]
    before = pixellab.balance()
    job = pixellab.start("/generate-with-style-v2", {
        "style_images": [{"image": pixellab.encode(reference(style)), "width": SIZE, "height": SIZE} for style in styles],
        "description": description, "style_description": STYLE, "no_background": True, "seed": seed})
    Path(target).mkdir(parents=True, exist_ok=True)
    for i, image in enumerate(pixellab.images(pixellab.wait(job))):
        image.save(Path(target) / f"{name}_{i}.png")
    print(name, "쓴 횟수", before - pixellab.balance(), "남은 횟수", pixellab.balance())


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else HERE / "candidates")

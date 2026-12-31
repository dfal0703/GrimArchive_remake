"""조립 블록 성벽을 쌓을 블록을 PixelLab으로 그린다.

    PIXELLAB_KEY_FILE=<토큰 파일> python art/wall/generate.py <이름> "<네 블록의 색>"

원본의 성벽 그림은 성문과 깃발이 달린 작은 성 하나여서, 이어 놓으면 성이 여러 채 쌓인 것처럼 보였다. 그래서 블록만 새로 그려 assemble.py가 이어 쌓는다.
처음의 base/colors.png는 원본 성벽을 견본으로 그린 블록 벽에서 가운데 솟은 블록을 골라, 같은 모양으로 네 색을 그린 것이다.
그 뒤의 묶음은 모두 colors.png를 견본으로 삼는다. 그러면 자리와 모양이 픽셀까지 같아 assemble.py가 그대로 읽는다. 한 번에 생성 횟수 25회쯤 든다.
"""
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import pixellab

STYLE = ("toy kingdom props, chunky toy building blocks with round studs, thick dark brown outline, "
         "cream, burgundy, navy, mustard and olive palette, soft shading, high detail pixel art")
SHAPE = ("four separate square toy building bricks in a two by two grid with empty space between them, exactly the same shape, size and position as in the reference: "
         "front face straight on, top face with four round studs in two rows, straight vertical sides; ")


def main(name, colors):
    style = Image.open(HERE / "base" / "colors.png").convert("RGBA")
    job = pixellab.start("/generate-with-style-v2", {
        "style_images": [{"image": pixellab.encode(style), "width": style.width, "height": style.height}],
        "description": SHAPE + colors, "style_description": STYLE, "no_background": True, "seed": 401})
    pixellab.images(pixellab.wait(job))[0].save(HERE / "base" / f"{name}.png")
    print(name, "남은 횟수", pixellab.balance())


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])

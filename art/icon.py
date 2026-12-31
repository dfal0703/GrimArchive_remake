"""창과 실행 파일의 아이콘을 만든다. 원본 그림의 오뚜기 근위병을 가슴께까지 잘라 쓴다.

    python art/icon.py
"""
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

# 서 있는 자세(왼쪽 위 첫 칸)에서 깃털 끝부터 가슴까지. 작게 줄여도 얼굴이 보인다.
FACE = (44, 0, 212, 168)


def main():
    sheet = Image.open(ROOT / "resources" / "sprites" / "units" / "tumbler.png").convert("RGBA")
    face = sheet.crop(FACE).resize((256, 256), Image.LANCZOS)
    face.save(ROOT / "resources" / "sprites" / "icon.png")
    face.save(ROOT / "adapter" / "icon.ico", sizes=[(s, s) for s in SIZES])


if __name__ == "__main__":
    main()

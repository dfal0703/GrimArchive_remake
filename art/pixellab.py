"""PixelLab(https://www.pixellab.ai) REST API를 부르는 얇은 도구. 다른 스크립트가 불러 쓴다.

토큰은 저장소에 두지 않는다. 토큰만 적힌 텍스트 파일의 자리를 환경 변수 PIXELLAB_KEY_FILE로 알려 준다.
한 번 만든 그림은 art 안에 원본으로 남기고 다시 만들지 않는다. 만들 때마다 계정의 생성 횟수가 줄어든다.
"""
import base64
import io
import json
import os
import time
import urllib.error
import urllib.request

from PIL import Image

API = "https://api.pixellab.ai/v2"


def _token():
    path = os.environ.get("PIXELLAB_KEY_FILE")
    if not path:
        raise SystemExit("PIXELLAB_KEY_FILE에 토큰이 적힌 파일의 자리를 넣어야 한다.")
    with open(path, encoding="utf-8-sig") as file:
        return file.read().strip()


def _call(method, path, body=None):
    token = _token()
    request = urllib.request.Request(
        API + path, method=method, data=None if body is None else json.dumps(body).encode("utf-8"),
        headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json", "User-Agent": "art-script/1.0"})
    for attempt in range(6):
        try:
            with urllib.request.urlopen(request, timeout=180) as response:
                return json.load(response)
        except urllib.error.HTTPError as error:
            text = error.read().decode("utf-8", "replace").replace(token, "***")
            # 한꺼번에 돌릴 수 있는 수를 넘으면 앞의 것이 끝나기를 기다린다.
            if error.code in (429, 529, 503) and attempt < 5:
                time.sleep(20 * (attempt + 1))
                continue
            raise RuntimeError(f"PixelLab {error.code} {path}: {text[:600]}") from None


def balance():
    """남은 생성 횟수."""
    return _call("GET", "/balance")["subscription"]["generations"]


def encode(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return {"type": "base64", "base64": base64.b64encode(buffer.getvalue()).decode("ascii"), "format": "png"}


def decode(data):
    """응답의 그림. PNG이거나, 폭이 적힌 날것의 RGBA다."""
    text = data["base64"].split(",")[-1]
    raw = base64.b64decode(text)
    if raw[:8] == b"\x89PNG\r\n\x1a\n":
        return Image.open(io.BytesIO(raw)).convert("RGBA")
    width = data["width"]
    return Image.frombytes("RGBA", (width, len(raw) // 4 // width), raw)


def start(path, body):
    """작업을 맡기고 번호를 돌려준다."""
    return _call("POST", path, body)["background_job_id"]


def wait(job, limit=900):
    """작업이 끝나기를 기다려 결과를 돌려준다."""
    began = time.time()
    while time.time() - began < limit:
        state = _call("GET", f"/background-jobs/{job}")
        if state["status"] == "completed":
            return state["last_response"]
        if state["status"] in ("failed", "cancelled"):
            raise RuntimeError(f"PixelLab 작업 실패: {json.dumps(state.get('last_response'), ensure_ascii=False)[:600]}")
        time.sleep(6)
    raise TimeoutError(f"PixelLab 작업이 {limit}초 안에 끝나지 않았다: {job}")


def images(response):
    return [decode(item) for item in response.get("images", [])]

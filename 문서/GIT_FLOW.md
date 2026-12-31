# Git Flow 작업 규칙

F=ma의 규칙을 이 저장소에 맞게 옮긴 것이다. PR은 쓰지 않고 로컬에서 직접 머지한다.
막아 주는 장치가 없으므로 헷갈리면 이 문서를 먼저 본다.

## 브랜치

| 브랜치 | 역할 | 만드는 곳 | 합치는 곳 |
|---|---|---|---|
| `main` | **내보낸 버전만.** 머지할 때마다 버전 태그를 붙인다 | - | - |
| `develop` | 개발 통합. 다음 버전에 들어갈 것이 모인다 | `main` | - |
| `feature/<설명>` | 기능, 문서, 밸런스 등 일반 작업 | `develop` | `develop` |
| `release/<버전>` | 내보내기 준비 (버그 수정과 버전 정리만) | `develop` | `main` **과** `develop` |
| `hotfix/<설명>` | 내보낸 버전의 긴급 수정 | `main` | `main` **과** `develop` |

- 설명은 짧은 영문 소문자와 `-`로 쓴다. 예: `feature/second-floor`, `release/0.2.0`, `hotfix/save-crash`
- 버전은 `MAJOR.MINOR.PATCH`, 태그는 `v0.1.0` 형식이다. 정식으로 내기 전까지는 `0.x`를 쓴다.
- 초기 구현까지는 `main`에 직접 커밋했고, 그 끝(`v0.1.0`)에서 `develop`을 나눴다. 아래 철칙은 그다음부터 적용한다.

## 원격 저장소

[dfal0703/GrimArchive_remake](https://github.com/dfal0703/GrimArchive_remake)를 쓴다. 누구나 볼 수 있다.

- 작업을 시작할 때 `git pull`로 받고, 머지한 뒤 `git push`로 올린다. `main`과 `develop`, 버전 태그만 올리고 `feature/` 같은 작업 브랜치는 올리지 않는다.
- 기획 메모(`문서/기획메모`)와 드라이브 원문 사본(`문서/원문사본`)은 올리지 않는다.
- 커밋 기록의 앞부분은 [Unity 판](https://github.com/Noupu03/GrimArchive/tree/ssh.09.15)의 것이고, 그 마지막 커밋 뒤로 이 게임의 기록이 이어진다. 0.3.0을 내보낸 뒤(2027-01-01)에 이어 붙이면서 커밋 번호가 바뀌어, 0.3.0까지의 실행 파일에 적힌 커밋 번호는 이 저장소에 없다.

## 철칙

1. `main`과 `develop`에는 직접 커밋하지 않는다. 머지 커밋만 들어간다.
2. 머지는 항상 `--no-ff`로 해서 브랜치가 있었다는 기록을 남긴다.
3. `main`과 `develop`에는 `push --force`를 쓰지 않는다.
4. 머지가 끝난 브랜치는 지운다.

## 일반 작업 (feature)

```
git switch develop
git switch -c feature/second-floor
# ... 작업, 커밋 ...
git merge develop            # 그 사이 develop이 바뀌었으면 먼저 반영하고, 충돌은 여기서 해결
```

합치기 전에 확인할 것:

- [ ] `git diff develop...HEAD`를 처음부터 끝까지 읽었다
- [ ] `dotnet test`가 통과하고, 직접 실행하거나 `--shots`로 화면을 봤다
- [ ] 유닛의 판단이나 수치를 바꿨으면 `--autoplay`로 몇 판 돌려, 막히거나 멈추는 곳이 없는지 봤다
- [ ] 새 수치의 출처(문서, 원본, 임시)를 JSON 주석에 적었다
- [ ] `TODO.md`와 결정 문서를 같이 고쳤다

```
git switch develop
git merge --no-ff feature/second-floor
git branch -d feature/second-floor
```

## 내보내기 (release)

```
git switch -c release/0.2.0 develop
# 버전 정리(Directory.Build.props, README), 마지막 버그 수정만. 새 기능은 넣지 않는다.
git switch main
git merge --no-ff release/0.2.0
git tag -a v0.2.0 -m "0.2.0"
git switch develop
git merge --no-ff release/0.2.0
git branch -d release/0.2.0
git switch main
dotnet publish adapter       # 배포 파일은 태그를 붙인 main에서 만든다
git push origin main develop v0.2.0
gh release create v0.2.0 dist/GrimArchive-0.2.0-win-x64.zip --verify-tag
```

## 긴급 수정 (hotfix)

내보낸 버전에 문제가 생겼을 때만 쓴다. 일반 버그는 `feature/`로 고친다. 문서만 고칠 때는 버전을 올리지 않고 태그도 붙이지 않는다.

```
git switch -c hotfix/save-crash main
# ... 수정, 커밋 ...
git switch main
git merge --no-ff hotfix/save-crash
git tag -a v0.1.1 -m "0.1.1"
git switch develop
git merge --no-ff hotfix/save-crash
git branch -d hotfix/save-crash
```

## 커밋 메시지

- 한국어로, 무엇을 했는지 한 줄로 쓴다. 한 커밋은 한 가지 일만 담는다.

# 할 일

작업이 끊기면 이 문서부터 본다. 끝낸 것에는 표시를 하고, 새로 알게 된 것은 그 자리에 적는다.

## 지금 상태 (2026-12-31)

`core`는 인류 쪽을 빼고 다 썼지만 **아직 빌드되지 않는다.** 아래 1번의 타입들이 없어서다. 이 타입들이 생겨야 컴파일러가 메서드 안쪽까지 보므로, 그때 오류가 더 나올 수 있다. 시험은 하나도 없고, `adapter` 코드와 `resources/data`도 비어 있다.

이어서 할 일은 이 순서다.

1. `core/Humans/`에 없는 타입을 쓴다.
   - `Party`: Id, Wave, Name, Mission, Quarry, Goal, Done, Members, Leader(승계 10초 동안 null), Squads
   - `Squad`, `SquadStage`: Act → Gather → Rest → Breach → 다음 방 → … → Leave/Withdraw
   - `Nerve`: `Step`, `OnHurt`, `Shake` (정신력 감소, 공황, 도주 확인)
   - `HumanBrain`: `Think`, `LookAround`, `OnSpotted`
   - `Expeditions`: `Step`, `OnKill`, `OnDeath` (파티 지휘, 임무 집계, 귀환 보고)
   - `Invasions`: `Step`, `Disrupt` (1~5차 고정 편성, 6차부터 정규 편성)
   - `HumanMind`에 `Squad`와 `KnowsTrapAt(cell)`을 더한다
2. `core`를 빌드해 오류를 없앤다.
3. `resources/data`의 JSON 일곱 개(skills, units, structures, floor, invasions, research, tuning)와 시험을 쓴다.
4. 봇(`Dev/AutoPilot`), 그다음 `adapter`.

## 첫 목표: 1층(장난감 왕국)을 처음부터 끝까지 플레이할 수 있게 한다

- [x] 저장소 뼈대, 자체 엔진(`engine`)
- [x] 원본 그림과 글꼴 가져오기, 원본에 없는 네 유닛의 임시 그림
- [ ] core: 좌표·난수·데이터 정의와 검증
- [ ] core: 지형, 방, 문, 길찾기, 시야
- [ ] core: 유닛, 이동, 전투(공격·방어·피해·상태), 스킬
- [ ] core: 야생·플레이어 몬스터의 판단, 플레이어 명령
- [ ] core: 방 클리어, 해금, 자원, 생산, 정제, 건설, 함정
- [ ] core: 인류 파티(탐색·집결·문 파괴·입장·전투·후퇴·도주·귀환), 침공
- [ ] core: 인류의 기록과 적응(지도, 이해도, 위험도, 대응 장비)
- [ ] core: 왕, 코어(활성화·파괴·수복), 점령 파티, 승패
- [ ] 데이터(`resources/data`): 유닛, 스킬, 시설, 1층 배치, 침공
- [ ] adapter: 던전 화면, 유닛·이펙트, 조작, HUD와 패널, 타이틀, 결과, 저장
- [ ] adapter: 봇, 화면 캡처
- [ ] 시험: 기획 문서의 검증 사례를 기대값으로 쓴다
- [ ] 화면을 캡처해 눈으로 확인하고 고친다
- [ ] README, 결정 문서, GIT_FLOW

## 이번에 넣지 않은 것

- 진화, 2층 이상, 특수 습격, 최종 침공, 레벨, 퀘스트, 네메시스
- 리더의 세부 명령(집중 공격 등), 장비 상세, 함정 해제, 시설 이동
- 인류 거점: 층이 하나라, 부서진 코어에 장치가 결합되면 곧바로 패배로 끝난다

## 사용자에게 확인할 것

- 첫 목표의 범위(1층까지인지), GitHub 원격을 둘지
- 적 공격 입력: 문서는 좌클릭, 원본은 우클릭이다. 지금은 우클릭으로 쓰고 있다
- 문서에 없는 수치를 원본 구현값으로 채워도 되는지. 지금은 자리표시자로 쓰고 있다

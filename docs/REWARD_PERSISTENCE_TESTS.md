# 보상·저장 책임 분리와 테스트

## 구조

- `ScheduleRewardProcessor`는 스탯, 골드, 완료 횟수, 연속 성장 보너스와 지급 ID 중복 방지 규칙만 처리한다.
- `IScheduleRewardStore`는 저장을 추상화한다. 테스트에서는 실패를 반환하는 가짜 저장소를 넣을 수 있다.
- `CharacterScheduleRewardAdapter`는 `Character`와 순수 보상 상태 사이를 변환한다.
- `CharacterScheduleRewardStore`만 실제 `GameManager.SaveCurrentCharacter()`를 호출한다.
- `JSONManager(string saveDirectory)`는 테스트용 격리 경로를 받는다. 기본 생성자는 기존처럼 실제 저장 경로를 사용한다.

보상 상태와 처리 완료 ID는 같은 캐릭터 저장에 함께 기록된다. 저장이 실패하면 처리기가 체크포인트로 상태를 되돌리므로 재시도할 수 있다. 저장이 성공한 뒤 같은 ID가 다시 들어오면 저장을 다시 호출하지 않고 기존 영수증을 반환한다.

## Unity Test Runner에서 실행

1. Unity에서 **Window > General > Test Runner**를 연다.
2. **EditMode**에서 `HabitLibrary.RewardCore.EditModeTests`와 `HabitLibrary.Persistence.EditModeTests`를 실행한다.
3. **PlayMode**에서 `HabitLibrary.RewardCore.PlayModeTests`를 실행한다.

## 고정한 실패 시나리오

- 같은 지급 ID를 두 번 요청해도 보상과 저장은 한 번만 수행된다.
- 저장 실패 시 모든 규칙 변경이 롤백되고, 재요청 시 한 번만 지급된다.
- 성공적으로 저장한 상태를 다시 읽은 뒤 같은 지급 ID를 재생해도 중복 지급되지 않는다.
- 손상된 JSON 파일은 별도 파일로 백업되고, 빈 유효 데이터로 교체된다.
- 정상 이전 백업이 있으면 빈 데이터 초기화보다 백업 복원을 먼저 수행한다.
- 여러 파일 저장의 중간 종료는 복구 기록을 재반영해 전체 결과를 복원한다.
- Play Mode에서는 UI 호스트 오브젝트가 파괴된 뒤 세션 상태를 복원해도 지급 멱등성이 유지된다.

실제 게임 진입점의 추가 검증과 변경 상세는 `RELEASE_CODE_FIXES_2026-10-01.md`를 참고한다.

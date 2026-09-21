# Habit Library 코드·게임 구조 분석

> 2026-09-16 수정 작업이 적용되었다. 아래 내용은 수정 전 상태의 진단 기록이며, 적용 결과와 남은 범위는 [IMPLEMENTATION_2026-09-16.md](IMPLEMENTATION_2026-09-16.md)에 정리했다.

분석 기준: 2026-09-15, 현재 작업 폴더의 미커밋 변경을 포함한 상태. Unity 2022.3.23f1.

## 범위와 검증 수준

- `Assets`의 C# 38개 전체를 읽고, 4개 빌드 씬과 관련 프리팹·ScriptableObject·JSON·Animator 연결을 조사했다.
- 씬/프리팹의 스크립트 GUID를 Assets 및 설치된 PackageCache의 메타데이터와 대조했다. UI의 영구 콜백과 주요 Inspector 참조도 확인했다.
- 저장 경로, 분류 동점, 투두 편집 인덱스, 성장 종료 조건, 맵 좌표는 원래 코드의 계산을 별도로 재현했다. 이는 Unity 실행 검증이 아니다.
- Unity Play Mode, Android/iOS 빌드, 실기기 조작, Google API의 실제 인증·응답은 검증하지 않았다. 사용자 API 키나 실제 투두를 외부 서비스에 전송하지 않았다.
- 게임 코드·씬·기존 저장 파일은 수정하지 않았다. 현재 프로젝트에는 다수의 기존 수정/미추적 파일이 있으므로 이후 수정에서도 이를 기준으로 작업해야 한다.

판정은 **코드 확정**, **씬 연결 확정**, **실행 확인 필요**, **미구현**을 구분한다. 확정은 소스나 저장된 씬 구성에서 원인을 확인했다는 뜻이며, 모든 증상을 실기기에서 재현했다는 뜻은 아니다.

## 먼저 수정해야 할 문제

### 1. 출시 빌드에 에디터 전용 코드가 포함됨 — 최우선 / 코드 확정

근거: [GameManager.cs:3](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/GameManager.cs:3), [GameManager.cs:90](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/GameManager.cs:90), [ScriptableObjectManager.cs:4](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/ScriptableObjectManager.cs:4).

일반 런타임 스크립트에서 `UnityEditor`, `AssetDatabase`, `EditorUtility`를 조건부 컴파일 없이 사용한다. `ScenarioObject`, `CombatItemObject`, `EndingObject`에도 `using UnityEditor`가 있다. Editor에서 실행되는 것과 별개로 Player 컴파일을 막는 참조다.

수정: 구글 시트 가져오기/에셋 생성/저장 도구를 Editor 전용 영역으로 분리한다. 게임은 검증된 데이터 에셋을 읽도록 한다. 단순히 using만 지우면 실제 에디터 API 호출이 남으므로 해결되지 않는다. [Unity 조건부 컴파일 문서](https://docs.unity3d.com/2022.3/Documentation/Manual/PlatformDependentCompilation.html).

### 2. 신규 설치 저장 실패 및 `.json.json` 생성 — 최우선 / 코드·파일 확정

근거: [JSONManager.cs:47](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/JSONManager.cs:47), [JSONManager.cs:76](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/JSONManager.cs:76).

- 모바일에서 `persistentDataPath/Saves`에 저장하지만 `Directory.CreateDirectory`가 없다. 신규 설치에 Saves 폴더가 없으면 첫 저장부터 실패한다. 시작 시 `LoadItemData`도 빈 파일을 저장하므로 캐릭터 생성 이전에 발생할 수 있다.
- 파일이 없으면 `LoadDataList`가 완성된 경로를 `SaveDataList(filePath, ...)`에 전달한다. 저장 함수가 다시 확장자를 붙여 `CombatItem.json.json`을 만든다. 읽기는 계속 `CombatItem.json`을 찾는다.
- 실제 폴더에 `CombatItem.json.json`, `Ending.json.json`, `Schedule.json.json`이 있다. 앞의 두 정규 파일은 현재 없다.
- 데스크톱 Player에서도 저장 위치가 `Application.dataPath`여서 설치 위치의 쓰기 권한에 의존한다.

수정: 저장 루트를 `persistentDataPath`로 통일하고 폴더를 생성한다. 파일 식별자와 완성된 경로를 분리한다. 기존 잘못된 파일은 내용 검증·백업 후 이관해야 한다.

### 3. 메인 씬의 NLP 싱글턴이 스케줄 오브젝트를 파괴하거나 잘못 유지함 — 높음 / 씬·코드 확정, 순서별 증상 확인 필요

근거: [Main.unity:4904](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scenes/Main.unity:4904), [Main.unity:5931](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scenes/Main.unity:5931), [NLPManager.cs:24](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/NLPManager.cs:24).

`NLPManager`가 Main의 `ScheduleManager`와 Main의 `GameManager` 인스턴스에 각각 붙어 있다. 싱글턴 승자는 자신의 GameObject 전체를 씬 전환 후 유지하고, 중복 인스턴스는 GameObject 전체를 파괴한다.

따라서 스케줄 관리 오브젝트가 파괴될 수 있다. 반대로 스케줄 관리 오브젝트가 살아남으면 이전 씬의 UI 참조를 가진 채 다음 씬으로 이동한다. Main 재진입 때 새 스케줄 관리 오브젝트가 중복으로 제거되는 경로도 있다. Title에서 살아남은 GameManager와 Main의 중복 GameManager가 겹치는 점 때문에 시작 씬/Awake 순서에 따른 추가 불안정성도 있다.

수정: NLP는 UI 참조가 없는 서비스 오브젝트 한 곳에만 배치한다. `ScheduleManager`는 씬 수명으로 관리한다. Title → Main → Exploration → Main 왕복을 필수 검증한다.

### 4. 투두 완료가 네트워크 실패에 막힘 — 높음 / 코드 확정

근거: [NLPManager.cs:58](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/NLPManager.cs:58), [NLPManager.cs:71](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/NLPManager.cs:71), [ScheduleItem.cs:32](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleItem.cs:32).

완료/실패 기록, 스탯 저장, UI 삭제가 모두 API 성공 콜백 안에 있다. 오프라인·인증 실패·빈 토큰 응답에서는 콜백이 호출되지 않고 로그만 남으므로 투두를 처리할 수 없다. 요청 JSON도 문자열 연결로 만들어 `"`·역슬래시·줄바꿈을 포함한 정상 입력에서 깨질 수 있다.

수정: JSON 직렬화기로 요청을 만들고, 실패 결과도 반드시 반환한다. 로컬 키워드 분류 또는 기본 보상 규칙으로 완료를 처리할 수 있게 한다. 분류 지연/오류를 UI에 표시하고 재시도 상태를 정의한다.

Google의 현재 구문 분석 지원 목록에는 한국어가 있다. 언어 자체가 미지원이라고 판단할 근거는 없으며, 실제 키의 활성화·제한·응답은 별도 확인 대상이다. [Google 언어 지원](https://docs.cloud.google.com/natural-language/docs/languages).

### 5. API 키가 클라이언트 소스에 포함됨 — 높음 / 코드 확정

근거: [NLPManager.cs:13](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/NLPManager.cs:13).

키 값은 이 문서에 복사하지 않았다. 배포할 클라이언트에 키를 포함하는 구조이며 키의 유효성/제한 설정은 확인하지 않았다. 유효한 키라면 교체·사용 제한을 점검하고, 호출을 서버에서 중계하거나 로컬 분류로 전환해야 한다. 단순히 별도 설정 파일로 옮기는 것만으로 클라이언트 노출은 해결되지 않는다. NLP 응답 전문을 Debug.Log로 남기는 부분도 사용자의 투두 내용이 기록될 수 있으므로 제거 또는 비식별화해야 한다.

### 6. 투두를 삭제/완료한 뒤 편집하면 다른 항목이 바뀜 — 높음 / 계산 재현

근거: [ScheduleManager.cs:114](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleManager.cs:114), [ScheduleManager.cs:189](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleManager.cs:189), [ScheduleManager.cs:222](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleManager.cs:222).

편집 버튼이 생성 당시 리스트 인덱스를 기억한다. A/B/C를 등록하고 A를 완료하면 리스트는 B/C가 된다. 기존 B 버튼이 기억한 인덱스 1은 이제 C다. 마지막 항목에서는 범위 밖 접근도 발생한다.

추가로 편집 InputField에 `textComponent`를 지정하지 않고 버튼 텍스트의 폰트/레이아웃도 구성하지 않는다. 입력·저장 UI로 완성된 구성이 아니다.

수정: 편집·완료·실패 모두 불변 ID로 대상을 찾고, 준비된 편집 프리팹 또는 기존 `EditPanel`을 사용한다. ID도 초 단위 시간 문자열 대신 충돌하지 않는 방식으로 생성한다. 빈 내용 입력을 차단한다.

### 7. 한 투두의 중복 처리와 부분 저장을 방지하지 못함 — 높음 / 코드 확정

근거: [ScheduleItem.cs:24](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleItem.cs:24), [ScheduleManager.cs:168](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Schedule/ScheduleManager.cs:168).

통신 대기 중 완료/실패 버튼을 잠그지 않고, 상태 전이 여부를 보상 직전에 검사하지 않는다. 한 항목으로 여러 요청을 시작할 수 있으며 같은 프레임에 여러 콜백이 처리되면 보상이 중복될 여지가 있다. 첫 콜백 뒤 오브젝트 파괴로 나머지 코루틴이 중단되는 경우도 있으므로 중복 발생 빈도는 실행 확인이 필요하다.

또한 캐릭터 저장 → 로그 저장 → 진행 목록 삭제/저장이 별개다. 중간 예외·앱 종료가 발생하면 보상은 받았는데 투두는 미완료인 상태 등이 남을 수 있다.

수정: UI 잠금에 더해 ID별 완료 여부를 데이터 계층에서 검사한다. 보상과 진행 상태를 하나의 저장 단위로 처리하거나 복구 가능한 거래 기록을 둔다. 임시 파일 후 교체와 백업도 필요하다.

### 8. 성장 시각을 저장할 수 없고, 성장 경계 계산도 불완전함 — 높음 / 코드·저장 파일 확정

근거: [Character.cs:18](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/Character.cs:18), [GrowUp.cs:26](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:26), [Character.json](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Saves/Character.json).

`DateTime lastGrowUpTime`을 JsonUtility로 그대로 저장한다. 현재 저장 JSON에도 해당 값이 없다. 재실행 시 이전 성장 시각을 복원할 수 없어 날짜를 건넌 성장 판정의 기준이 사라진다. 누락 필드의 실제 초기화 결과에 따라 증상은 달라질 수 있으므로 '항상 재접속 즉시 성장'으로 단정하지 않는다. [Unity 직렬화 규칙](https://docs.unity3d.com/2022.3/Documentation/Manual/script-Serialization.html).

시각 저장을 고쳐도 마지막 시각의 무조건 다음 날 06시만 계산하므로 오전 06시 이전에 접속한 경우의 당일 경계와 맞지 않는다. 여러 날이 지났어도 `IncreaseMonth`를 한 번만 호출한다. 장기 미접속 성장을 누적할지 제한할지는 기획 결정이 필요하다.

수정: UTC 타임스탬프 또는 명시적 날짜 문자열을 저장하고, 기존 세이브에 대한 초기 기준 시각을 정의한다. 06시 기준 일자와 누적/상한 정책을 하나의 함수로 계산한다.

### 9. 오전 06시 타이머에서 Unity API를 다른 스레드로 호출함 — 높음 / 코드 확정

근거: [GrowUp.cs:51](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:51), [GrowUp.cs:55](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:55).

`System.Threading.Timer` 콜백에서 `IncreaseMonth`를 호출한다. 이 경로는 외형 변경의 `GetComponent`·Sprite 변경, 엔딩의 씬 전환 코루틴 등 메인 스레드에서 실행해야 하는 작업에 도달한다. 장시간 실행 시 성장/엔딩 시점 오류의 원인이 된다. [Unity .NET 및 스레드 안전성](https://docs.unity3d.com/2022.3/Documentation/Manual/overview-of-dot-net-in-unity.html).

GrowUp이 Main의 Character에만 붙어 있어 탐험 중에는 이 타이머가 없다. 모바일 복귀 시 별도 재계산도 없다. 수정: 앱 시작·포커스 복귀·시간 경계에서 동일 성장 함수를 메인 스레드로 실행한다.

### 10. 엔딩 조건이 10세에 고정되어 다른 시작 나이는 종료되지 않음 — 높음 / 계산 재현

근거: [GrowUp.cs:13](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:13), [GrowUp.cs:87](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:87).

캐릭터 생성은 10~19세를 허용하는데 종료 조건은 정확히 `age == 10 && month == 3`이다. 10세는 세 번째 성장에 엔딩을 보고, 11~19세는 계속 나이가 증가해도 이 조건에 도달하지 않는다. 외형은 20세까지만 대응하므로 이후에는 오류 로그와 어린 외형 폴백도 발생한다.

수정: 종료 나이/육성 기간을 기획값으로 분리하고 경계 이상 조건을 사용한다. 현재 Main에는 `IncreaseMonth`를 직접 호출하는 `Button_AddMonth`도 연결되어 있다. 출시에서 노출할 기능인지 개발용 버튼인지 정리해야 한다.

### 11. 엔딩을 봐도 엔딩 도감에 등록되지 않음 — 높음 / 미구현

근거: [GrowUp.cs:107](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Character/GrowUp.cs:107), [EndingManager.cs:19](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Ending/EndingManager.cs:19), [EndingBook.cs:18](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/CollectBook/EndingBook.cs:18).

엔딩 처리는 캐릭터의 `endingAchieved = true`와 씬 전환뿐이다. `EndingManager`는 고정 문구·고정 이미지를 재생하고 Title로 돌아간다. `EndingDatas`에 획득 엔딩 ID를 추가하거나 저장하는 코드가 없다. 엔딩 데이터 모델에도 ID와 이름만 있고 조건은 없다.

수정: 엔딩 판정 → 엔딩 ID 확정 → 획득 기록 저장 → 해당 엔딩 연출의 순서를 만든다. 스탯 엔딩/관계 엔딩/기본 엔딩 간 우선순위도 명시한다.

### 12. 모바일 스와이프 이동이 같은 프레임에서 취소됨 — 높음 / 코드 확정

근거: [Explore.cs:39](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/Explore.cs:39), [Explore.cs:80](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/Explore.cs:80).

터치 종료 시 `MoveCharacter()`가 속도를 설정한 뒤, 같은 Update의 PC 입력 처리가 속도를 다시 설정한다. 키보드를 누르지 않은 모바일에서는 로컬 `moveDirection`이 0이어서 스와이프 속도가 곧바로 0으로 덮인다. 터치 애니메이션에는 `Verical` 오타도 있다.

수정: 터치/키보드가 공통 입력 상태를 갱신하고 이동 계산은 한 곳에서 실행하도록 한다. UI 터치를 이동 입력에서 제외한다.

### 13. 맵 좌표·충돌이 실제 탐험 규칙과 맞지 않음 — 높음 / 코드·씬 확정

근거: [CreateMap.cs:68](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/CreateMap.cs:68), [CreateMap.cs:172](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/CreateMap.cs:172), [CreateMap.cs:274](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/CreateMap.cs:274), [Exploration.unity:731](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scenes/Exploration.unity:731).

- 길 배치에는 `scaleFactor`를 곱하지만 플레이어 시작 위치에는 곱하지 않고 별도 반 칸 보정을 쓴다. '같은 길 셀'을 골라도 실제 위치가 일치하지 않는다.
- 산/나무는 SpriteRenderer만 생성하고 Collider를 만들지 않는다. 이동 코드도 maze의 이동 가능 셀을 검사하지 않는다. Player의 Collider도 Trigger다. 즉 그림으로 보이는 미로가 통행을 제한하지 않는다.
- 길은 자신이 붙은 RectTransform 좌표로 계산하지만 장애물은 Inspector의 `mapRect`로 역변환한다. 현재 씬은 이 필드에 상위 Maze를 지정하므로 좌표 기준도 다르다.
- `DetermineSprite`에서 교차로/끝점은 이전 스프라이트로 대체한다. 길 연결 모양을 정확하게 표현하지 못한다.
- MazeMovement는 한 Maze 오브젝트에 붙어 있지만 다른 RectTransform을 움직이도록 연결되어 있다. FollowPlayer 카메라 추적도 함께 사용한다. 실제 표시와 물리 좌표의 일치는 Play Mode에서 확인해야 한다.

수정: 셀→월드 좌표 함수를 공통화한다. Tilemap/셀 판정/물리 충돌 중 통행 규칙을 정하고 동일 지도 데이터로 렌더링·시작점·이벤트·도착점을 구성한다. 현재 MazeParent 프리팹 원본은 새 `roadSprites` 대신 예전 필드가 남아 있고 player/mapRect가 비어 있으며, Exploration의 override에 의존한다. 원본도 갱신해야 다른 씬에서 재사용할 수 있다.

### 14. 이벤트가 열리자마자 이동 제한을 해제하고 대사를 건너뜀 — 높음 / 코드 확정

근거: [EventPanel.cs:10](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/Exploration/EventPanel.cs:10), [TypingText.cs:30](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/TypingText.cs:30).

`OpenEventPanel()`에서 바로 `EndEvent()`를 호출하므로 대화 중에도 이동이 다시 허용된다. 이벤트 시작 때 Rigidbody 속도를 명시적으로 0으로 만들지도 않는다.

TypingText는 타이핑 시작 시 인덱스를 증가시킨 뒤 스킵에서 그 증가된 인덱스로 대사를 표시하고 다시 증가시킨다. 현재 줄을 완성하는 대신 다음 줄로 넘어간다. 마지막 줄에서는 바깥의 Count 검사로 스킵이 안 된다. 대화 종료/재진입 시 인덱스 초기화도 없다.

수정: 이벤트 시작·대사 표시·선택·결과·종료의 상태를 분리한다. 현재 대사 인덱스는 줄이 끝나고 다음 줄로 진행할 때만 증가시킨다. 이벤트 종료에서 이동을 복구한다.

### 15. 탐험 하단 버튼 일부는 연결되지 않음 — 높음 / 씬 연결 확정

근거: [Exploration.unity:2610](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scenes/Exploration.unity:2610), [Exploration.unity:4399](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scenes/Exploration.unity:4399).

투두 버튼은 BottonBar를 호출하지만 `SchedulePanel`이 0이라 NullReference 경로다. 도감 버튼의 `OpenCollectBook` 대상도 0이고, 스탯 버튼의 `SetActive` 대상 역시 0이다. 같은 버튼이 Main에서 작동하더라도 탐험에서는 작동하지 않는다.

수정: 탐험에 패널을 실제 배치/연결하거나, 메인 복귀 후 해당 패널을 여는 방식으로 기능을 완성한다.

### 16. 구글 시트 다운로드 실패가 데이터 에셋을 오염시킬 수 있음 — 높음 / 코드 확정

근거: [GameManager.cs:48](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/GameManager.cs:48), [SpreadSheetManager.cs:80](C:/Users/roskf/Desktop/UnityGames/HabitLibrary/Assets/Scripts/System/SpreadSheetManager.cs:80).

모든 GameManager 초기화에서 원격 시트 3개를 새로 가져온다. HTTP 성공 여부 대신 요청 객체가 null인지 확인하므로 오류 응답/HTML/빈 응답도 데이터로 파싱한다. 파싱 오류를 잡아도 기본값 객체를 반환하고, 각 Object의 dataList를 교체한 뒤 에디터 에셋 저장 대상으로 만든다.

UI는 이 작업을 기다리지 않고 Start에서 기존 리스트를 가져간다. 다운로드 후 리스트 객체를 교체하므로 먼저 초기화된 UI는 예전 리스트를 계속 참조할 수 있다. 중복 GameManager도 `InitializeSingleton`만 return하고 Awake는 `InitializeGameData`를 계속 실행해 다운로드를 반복한다.

수정: 에디터 가져오기 도구로 분리하고 응답·행 수·열 수·ID 중복·필수값을 검증한 뒤에만 교체한다. 런타임 갱신이 필요하다면 명시적 로딩 상태와 캐시·실패 폴백을 둔다. 임의 필드 순서 기반 reflection, CRLF/빈 행 처리도 정리한다.

## 그다음 수정할 기능 문제

| 문제 | 근거와 영향 | 수정 방향 |
|---|---|---|
| 키워드 미검출도 체력 보상 | `NLPManager.IncreaseStatBasedOnTotalScores`는 `[0,0,0]`의 첫 항목 hp를 선택한다. `ScheduleItem`은 score를 사용하지 않으므로 아무 키워드가 없어도 체력 1~10 보상. default 분기는 현재 반환값으로 도달하지 않는다. | 미분류·동점 규칙을 분리하고 분류 근거를 표시한다. |
| 스탯 화면 갱신 누락 | `CharacterStat`은 Start에서만 갱신한다. 투두 보상 후 호출·변경 이벤트가 없고 패널 재오픈에도 Start가 다시 실행되지 않는다. | 스탯 변경 이벤트와 OnEnable 갱신. |
| 실패로 스탯 음수 가능 | 실패는 -10~-1을 더하며 하한 처리가 없다. | 의도한 벌점인지 결정하고 값 범위를 보장한다. |
| 상점 무료 구매·재실행 유실 | `StoreItem.BuyStoreItem`은 보유 수량만 올린다. 잔액 검사·골드 차감·아이템 저장이 없다. | 가격 검사, 차감, 지급, 저장을 함께 처리한다. |
| 상품 9개 미만에서 무한 반복 | `GetRandomIndices`가 서로 다른 9개를 모을 때까지 반복. 현재 에셋은 11개라 정상 데이터에서는 이 조건에 걸리지 않으나, 오류 다운로드/콘텐츠 축소 시 발생한다. | `Min(9, Count)`개를 셔플에서 선택하고 빈 상점을 처리한다. |
| 인벤토리 아이콘과 이름 불일치 | `CombatItemBook.SetItemContent`는 이름은 아이템 ID로, 아이콘은 보유 리스트 순서로 찾는다. 습득 순서가 달라지면 이미지가 틀린다. | 같은 ID 기반 정의에서 이름/아이콘을 얻는다. |
| 도감 오브젝트 누적 | 두 도감 모두 이전 항목을 비활성화만 하고 새 항목을 Instantiate한다. 열기/페이지 이동을 반복하면 비활성 오브젝트가 계속 쌓인다. | 고정 슬롯 재사용 또는 기존 항목 제거. |
| 도감 이전 페이지 계산 불안정 | 페이지 번호 대신 표시를 끝낸 curIndex에서 12를 뺀다. 예를 들어 13개 데이터의 마지막 부분 페이지에서 이전 이동 시 첫 페이지의 index 1로 돌아간다. 현재 10개 엔딩에서는 가려지는 확장 시 버그다. | pageIndex와 pageSize로 시작 인덱스를 계산한다. |
| 성별/나이에 맞는 애니메이션 미연결 | Main Character와 Exploration Player 모두 FBigController를 사용. 외형 코드는 Sprite 한 장만 교체하고 Animator는 m_Sprite를 다시 쓴다. 탐험에는 CharacterAppearence도 없다. | 외형 단계별 AnimatorOverrideController 또는 공통 외형 바인딩 적용. 실제 프레임 확인 필요. |
| 대기 애니메이션 코루틴 누적 | CharacterAnimation은 isActing이 켜지기 전 10초 대기 동안 반복적으로 새 코루틴을 시작할 수 있다. 시작은 IEnumerator, 정지는 문자열로 혼용한다. | Coroutine 핸들 하나를 유지하고 상태 전환 시 중지한다. |
| 빈 캐릭터 목록에서 예외 | GameManager와 CharacterManager는 파일 존재만으로 마지막 항목 접근. `datalist: []`나 잘못된 JSON이면 시작을 복구하지 못한다. | 파일 파싱·스키마·목록 유효성 검사와 신규 생성/복구 경로. |
| 공용 프리팹의 Missing Script | GameManager.prefab:100의 GUID `f4561d72274bc1443a452ee58b8666dc`가 Assets/Packages/PackageCache에 없다. 4개 씬에서 쓰는 프리팹이다. | 삭제된 기능인지 식별해 복원하거나 잔여 컴포넌트를 제거한다. 원래 역할은 현재 자료로 확정할 수 없다. |
| 스케줄 보드 높이 계산 시점 | Destroy 직후 같은 프레임에 childCount로 계산해 삭제 예정 항목도 포함한다. 완료 시에는 항목 삭제 전 높이를 계산한다. | 레이아웃 시스템에 맡기거나 실제 목록 변경/삭제가 반영된 뒤 계산한다. |
| 씬 전환 중 중복 입력 | SceneChange의 중복 호출 방지가 없고 FadeImage는 raycastTarget=false이다. | 전환 플래그와 입력 잠금 적용. |
| 상점 연출 후 내용이 사라짐 | Main Panel_Store에 TestStore가 붙어 있다. Start 시 정해진 연출에서 상품 부모(event2Object)를 7초 뒤 비활성화하고 두 연출 오브젝트를 모두 끈다. 패널 재오픈은 Start를 다시 실행하지 않는다. | 상점 진입 연출과 실제 상점 표시 상태를 분리하고 재진입 경로 점검. |

## 현재 게임의 구조

### 씬과 책임

| 씬 | 현재 구현과 담당 코드 |
|---|---|
| Title | MovingStars 연출, CharacterManager의 기존 캐릭터 이어하기/이름·성별·나이 선택 및 생성 |
| Main | ScheduleManager/ScheduleItem의 투두 CRUD·완료/실패, NLPManager 분류, CharacterStat/Appearence/Animation/GrowUp의 육성 표현·시간 성장, 상점·도감 |
| Exploration | CreateMap의 무작위 길 생성, Explore의 이동·Event 트리거, FollowPlayer/MazeMovement의 표시, EventPanel/TypingText의 순차 대사 |
| Ending | EndingManager의 고정 텍스트·이미지 연출 후 Title 복귀 |

GameManager는 DontDestroyOnLoad 싱글턴으로 현재 캐릭터, 전체 캐릭터 목록, 보유 아이템과 획득 엔딩 목록, 마스터 데이터 에셋, JSON 저장기, 씬 전환기를 보유한다. 여러 씬에 같은 프리팹을 배치하여 초기화하는 구조다.

### 현재 연결된 데이터 흐름

```mermaid
flowchart TD
    T[Title: 캐릭터 생성·불러오기] --> M[Main: 육성 화면]
    M --> S[투두 입력·저장]
    S --> C[완료 또는 실패 선택]
    C --> N[Google 구문 분석 + 로컬 키워드 비교]
    N --> R[hp·mp·지능 중 하나 증감]
    R --> J[캐릭터 저장 + 투두 로그 이동]
    M --> G[시간 경계 또는 성장 버튼]
    G --> E[나이 조건 → 고정 엔딩 연출]
    M --> X[Exploration: 무작위 맵·이동]
    X --> D[고정 Event 트리거 → 순차 대사]
    D -. 미구현 .-> Q[NPC 관계 변화·이벤트 보상]
    Q -. 미구현 .-> L[호감도 기반 연애 엔딩]
```

투두 판정은 '문장의 의미를 AI가 스탯으로 직접 분류'하는 방식이 아니다. Google에서 구문 토큰과 품사를 받은 뒤 명사/동사를 대상으로 로컬 사전의 부분 문자열을 비교한다. 가장 점수가 높은 카테고리를 선택하고, 실제 변화량은 점수와 관계없이 성공 1~10/실패 -10~-1의 난수다. 사전에는 strength/intelligence/magic, 캐릭터 필드에는 hp/intelligence/mp를 사용한다.

### 데이터 모델

| 데이터 | 현재 내용 | 저장/공급 방식 |
|---|---|---|
| Character | id, 이름, 성별, 나이, month, hp, mp, intelligence, stress, gold, endingAchieved, lastGrowUpTime | Character.json의 목록. 마지막 항목이 현재 캐릭터 |
| Schedule | id, 내용, 작성 date/time, InProgress/Successful/Failed | 진행 목록 Schedule.json, 처리 이력 ScheduleLog.json |
| ItemData | id, count | CombatItem/Ending 보유 목록 |
| CombatItem | id, 이름, 설명, 가격 | 구글 시트 → ScriptableObject |
| Ending | id, 이름 | 구글 시트 → ScriptableObject. 판정 조건 없음 |
| Scenario | id, content | 구글 시트 → ScriptableObject. NPC/선택지/효과 필드 없음 |
| keywords | strength/intelligence/magic 문자열 목록 | Resources/Data/keywords.json |

투두 데이터는 캐릭터 ID에 묶여 있지 않다. 새 캐릭터를 만들었을 때 이전 투두를 유지할지, 계정 단위 현실 일정으로 공유할지 기획적으로 명시해야 한다. 작성일은 있지만 마감일·반복·일자별 필터·자정 갱신은 현재 구현되지 않았다.

## 기획과 현재 구현 사이의 차이

| 의도한 기능 | 현재 판정 |
|---|---|
| 현실 투두 작성과 완료 | 기본 구현 있음. 저장·씬 수명·실패 처리·편집 버그 수정 필요 |
| 키워드에 따른 캐릭터 스탯 성장 | 기본 구현 있음. 미분류/동점/보상량 정책 불완전 |
| 날짜에 따른 캐릭터 육성 | 기본 구현 있음. 시각 저장·스레드·종료 조건 수정 필요 |
| 무작위 맵 탐험 | 생성·이동의 원형 있음. 이동 가능 영역·시작점·표시 정합성 수정 필요 |
| 로그라이크 진행 | 런 상태, 층/도착 목표, 이벤트 배치, 진행 조건, 실패/귀환/정산, 시드·중단 복구 등의 체계가 없음 |
| 탐험 이벤트로 스탯 상승 | 이벤트 진입→스탯 변경/보상 지급 코드 없음 |
| NPC 만남 | 필립 관련 시나리오 텍스트와 연출은 있음. NPC별 상태·이벤트 선택 구조는 없음 |
| NPC 호감도 축적 | 관계 데이터, 증감, 저장 모두 없음 |
| 연애 엔딩 | 관계 조건 판정·분기 연출·획득 저장 없음 |
| 성장한 스탯의 탐험 활용 | 현재 이동/맵/대사 진행은 캐릭터 hp/mp/intelligence를 판정에 사용하지 않음 |
| 아이템 활용 | 구매·도감 틀은 있으나 장착/소비/전투 효과 데이터와 실행 로직 없음 |

지금은 **투두 육성 부분과 탐험 대화 부분의 프로토타입이 있고, 이를 관계·보상·엔딩으로 연결하는 핵심 진행 구조가 필요한 상태**다. 대사와 그림이 있다는 사실과 해당 게임 규칙이 구현되었다는 사실은 구분해야 한다.

## 수정 순서와 권장 구조

1. **실행·저장 기반 복구:** 에디터 코드 분리, 저장 루트/파일명/빈 세이브 처리, GameManager/NLP 수명 정리, Missing Script 해소. 신규 설치 → 캐릭터 생성 → 재접속 → 씬 왕복이 안정적으로 가능해야 한다.
2. **투두 핵심 흐름 완성:** ID 기반 CRUD, 입력 검증, 실패 폴백, 중복 보상 방지, 일관된 저장, 스탯 UI 갱신. 실제 투두 1개가 정확히 한 번 보상으로 연결되어야 한다.
3. **육성·엔딩 연결 복구:** 저장 가능한 시각, 메인 스레드 성장, 기간/연령 정책, 외형/Animator, 엔딩 ID 판정 및 도감 기록.
4. **탐험 최소 완성본:** 공통 지도 좌표·통행 규칙·모바일 조작·시작점/도착점·이벤트 배치, 대화 중 이동 잠금, 이벤트 결과 저장·귀환 정산.
5. **NPC 한 명의 관계 엔딩 완주:** 만남 → 선택 → 호감도 증가 → 저장/재접속 유지 → 조건 충족 → 연애 엔딩 → 도감 등록. 이 수직 흐름을 만든 뒤 NPC와 이벤트 수를 늘린다.
6. **출시 준비:** 앱 식별자/표시명, 대상 플랫폼 빌드, 해상도·안전 영역·모바일 복귀·오프라인·강제 종료 검증. 현재 PlayerSettings는 DefaultCompany/HabitHouse 및 템플릿 Android 식별자를 사용한다. 스토어의 최신 요구 조건은 출시 플랫폼을 확정한 뒤 별도 검토한다.

코드 구조는 전면 재작성보다 책임을 점진적으로 분리하는 편이 적합하다.

- UI는 사용자 입력과 표시를 담당하고, 스탯·보상·완료 여부를 직접 저장하지 않도록 한다.
- ScheduleService는 투두 CRUD와 완료의 중복 방지를 담당한다.
- StatClassifier는 네트워크 여부와 무관한 분류 결과/실패 결과를 반환한다.
- CharacterService는 스탯 변경·날짜 성장·범위 검증을 담당한다.
- SaveService는 버전이 있는 저장 데이터, 원자적 쓰기, 백업/복구/이관을 담당한다.
- ExplorationRun은 지도 시드, 현재 위치, 소비한 이벤트, 획득 보상, 종료 상태를 관리한다.
- EventDefinition에는 발생 조건, NPC ID, 대사/선택지, 스탯·관계 효과, 다음 이벤트를 둔다.
- RelationshipState와 EndingResolver는 NPC별 관계 저장 및 엔딩 선택을 담당한다.
- GameManager는 초기화와 서비스 연결을 맡고, 영구 서비스가 씬 UI를 직접 참조하지 않게 한다.

NPC 호감도/아이템 도감 같은 프로필 공통 데이터와 한 캐릭터의 나이·관계·엔딩 진행을 어디까지 공유할지도 먼저 정해야 한다. 현실의 투두와 특정 캐릭터의 생애는 수명이 다르기 때문이다.

## 이후 수정의 완료 기준

아래는 아직 실행하지 않은 회귀 검증 목록이다. 각 수정이 완료된 뒤 해당 범위에서 검증한다.

| 검증 상황 | 기대 결과 |
|---|---|
| 저장 폴더 없는 신규 설치, 빈/손상 세이브 | 예외 없이 초기화 또는 안전한 복구. 정규 .json만 생성 |
| Title → Main → Exploration → Main 반복 | 싱글턴 각 1개, 스케줄 UI·버튼 정상, MissingReference 없음 |
| 투두 A/B/C에서 A 완료 후 B 편집 | B만 변경. C/마지막 항목도 편집 가능 |
| 같은 투두 완료 연타·완료/실패 교차·느린 응답 | 보상과 로그가 정확히 1번 기록 |
| 오프라인, API 오류, 따옴표/역슬래시/줄바꿈 입력 | 완료 처리 정책대로 동작하고 사용자에게 결과 표시 |
| 키워드 없음·동점·여러 카테고리 | 정해진 규칙에 맞는 분류와 설명 |
| 보상 저장 중 앱 종료 후 재실행 | 보상만 중복되거나 투두만 사라지는 상태 없음 |
| 05:59→06:00, 앱 일시정지/복귀, 장기 미접속 | 정책에 맞는 성장 횟수와 중복 방지 |
| 10/11/19세로 시작하여 종료 경계 통과 | 의도한 시점에 엔딩 1회, 엔딩 기록 유지 |
| 소년/소녀 및 각 연령 단계, 씬 이동 | 정지/이동/행동 외형이 모두 일치 |
| 모바일 스와이프, UI 터치, 산/나무/맵 경계 | 의도한 조작과 통행 제한 |
| 대화 중 이동·빠른 다음·마지막 줄·재진입 | 이동 제한과 대사/결과가 정확히 진행 |
| 상점 0/1/8/9개 상품, 돈 부족, 구매 후 재시작 | 멈춤 없음, 가격/보유량/저장 일치 |
| 도감 반복 열기, 6/7/12/13개 데이터 페이지 이동 | 아이콘/이름/페이지 정확, 오브젝트 무한 누적 없음 |
| NPC 이벤트→호감도→앱 재시작→연애 엔딩 | 관계 유지, 해당 엔딩 연출과 도감 등록 |

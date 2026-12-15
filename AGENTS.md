# InToTheRabbitHole 프로젝트 지침

공통 프로젝트 지침은 [InToTheRabbitHoleSB/AGENTS.md](../InToTheRabbitHoleSB/AGENTS.md)에 있다. 이 Unity 프로젝트에서 작업을 시작할 때 해당 파일을 읽고 C#·휴머노이드 애니메이션 규칙을 적용한다.

기획·구현·검토 또는 프로젝트 질문을 처리할 때는 [Second Brain 인덱스](../InToTheRabbitHoleSB/SecondBrain/index.md)에서 관련 wiki 페이지를 찾는다. 원문 확인이 필요하면 해당 페이지의 출처를 따라간다.

## Unity UI 제작

- 고정 UI는 씬의 Canvas 아래에 미리 배치해 플레이 모드 밖에서도 수정할 수 있게 한다. 평소 숨겨지는 패널과 툴팁도 포함한다.
- 런타임에 생성해야 하는 UI는 `Assets/Prefab/UI/`에 편집 가능한 프리팹으로 저장하고 인스턴스화한다.
- 위치 추적, 데이터 표시, 상태 변화에 필요한 부분만 코드에서 갱신한다. Inspector에서 설정한 크기, 배치, 서식을 초기화 코드로 덮어쓰지 않는다.

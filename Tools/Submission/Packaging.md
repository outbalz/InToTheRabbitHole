# Windows 데모 포장

PowerShell 7에서 프로젝트 루트를 연다. Unity Windows x64 일반 빌드를 먼저 만들고 빌드 보고서의 대상 씬, 오류, 개발용 옵션을 확인한다. 이 절차는 빌드를 다시 만들지 않는다.

## 실행

화면 모드 수정본을 포장할 때

```powershell
./Tools/Submission/Package.ps1
```

다른 빌드를 포장할 때는 실제 빌드 폴더와 해당 버전을 지정한다.

```powershell
./Tools/Submission/Package.ps1 -Player 'Builds/Release/Player' -Version '0.1.0'
```

경로는 프로젝트 루트 기준이다. 버전을 생략하면 현재 프로젝트의 bundleVersion을 사용한다. 안내문은 같은 폴더의 README.txt에서 수정하고 {{VERSION}} 자리는 유지한다.

## 검증과 제출

1. 스크립트는 Windows Mono 빌드 구성, 두 씬, 고지문, 화면 모드 테스트 코드 잔존 여부를 확인한다. 실행 파일과 필수 폴더만 골라 안내문을 추가한다.
2. Builds/Submission 아래에 시각과 빌드 GUID 앞 8자리로 구분한 폴더를 만든다. ZIP을 새로 풀어 원본과 파일 수 및 각 파일의 SHA-256을 비교한다. 검증에 실패하면 .partial 파일은 제출하지 않는다.
3. 성공한 폴더의 Extracted/InToTheRabbitHole.exe를 실행해 시작과 종료를 확인한다. 최초 안내, 전투 진입, 완주와 재시작은 따로 확인한다.
4. 제출할 파일은 .zip 하나다. verification.json, files.sha256, .zip.sha256, 실행 로그와 Extracted 폴더는 내부 검증용이다. ZIP 안의 파일을 수정하면 다시 포장하고 확인한다.

# External Crosshair Overlay

Windows x64용 WPF 크로스헤어입니다. [gmastergreatee의 원본](https://github.com/gmastergreatee/ExternalCrosshairOverlay)을 기반으로 한 colaH16 포크입니다. .NET Framework 4.8 이상이 필요합니다.

## 빌드 확인

설정 창 제목에 EXE 버전과 빌드 정보가 표시됩니다. 예를 들어 `v1.0.2.0 · 빌드 #11.1 · a1b2c3d`는 파일 버전 1.0.2.0, GitHub Actions 실행 11번의 첫 번째 시도, 커밋 앞 7자리를 뜻합니다. 직접 빌드하면 `로컬 빌드`로 표시됩니다.

## 시작하기

1. 압축을 쓰기 가능한 폴더에 풀고 `ExternalCrosshairOverlay.exe`를 실행합니다.
2. 목록 위 **저장된 게임**에서 기본 설정이나 게임을 골라 **편집**하면 기존 창 연결을 해제하고 미리보기로 편집합니다. 게임을 실행하지 않아도 됩니다. 게임 화면에 표시하려면 **새로 고침**을 누른 뒤 아래 **실행 중인 창**에서 창을 골라 **연결**합니다. 실행 중인 저장 게임은 양쪽에 보입니다.
3. **설정 저장**을 누르면 현재 프로필이 저장됩니다. 같은 실행 파일의 편집과 연결 사이에는 수정값이 유지됩니다. 다른 프로필로 바꾸거나 종료할 때 변경 사항이 있으면 저장, 버리기 또는 취소를 선택합니다.

게임 화면 중앙을 기준으로 표시합니다. **모니터 끝까지**는 선택한 게임이 있는 모니터의 네 변까지 선을 연장합니다. 창 밖으로 선이 나가는 걸 원치 않으면 **게임 화면 끝까지**를 선택하세요. **직접 지정**에서는 한쪽 선의 길이를 1–4096 px로 조절합니다. 숫자 입력 후 Tab을 누르면 적용됩니다.

- 초기값은 바이올렛 `#C020FF`, 선 두께 2 px, 점 4 px, 여백 6 px, 검정 외곽선 1 px, 불투명도 85%입니다.
- **십자선**과 **중앙 점**의 내부 색, 외곽선 색은 각각 팔레트에서 고르거나 #RRGGBB로 입력합니다. 선 내부 두께는 1–24 px, 점 내부 크기는 0–32 px입니다. 외곽선 두께는 각각 한쪽당 0–12 px이며 0이면 꺼집니다.
- **십자선과 점 색상 통일**을 켜면 점의 내부색과 외곽색이 각각 십자선의 내부색과 외곽색을 따라갑니다. 점 색상 입력만 잠기고 두께, 크기, 외곽 표시 여부는 그대로입니다.
- **설정 저장**을 누르면 연동 여부와 기존 점 색 두 가지가 게임별로 함께 저장됩니다. 다시 실행한 뒤에도 체크를 풀면 원래 점 색으로 돌아갑니다. 기존 설정 파일에서는 연동이 꺼져 있습니다.
- 검정 점만 쓰려면 연동을 끄고 점 내부색을 블랙으로 설정하세요. 외곽선을 끄고 내부 크기를 4 px로 지정하거나 내부 2 px에 검정 외곽선 1 px를 더하면 총 4 px가 됩니다.
- 이전 버전의 .conf는 기존 색을 선과 점 양쪽에 적용하며 검정 외곽선 설정을 유지합니다.
- 두께는 외곽선을 제외한 색상 부분입니다. 가운데 점은 0 px로 끌 수 있습니다. 여백은 점 가장자리부터 선 시작점까지이며 외곽선이 일부를 차지합니다.
- 두께와 점을 짝수로 맞추면 3440×1440에서 중심 경계 양쪽에 같은 수의 픽셀이 놓입니다. 홀수는 오른쪽과 아래쪽에 한 픽셀이 더 놓입니다.
- 미리보기에는 위치 오프셋이 적용되지 않습니다. 사용자 이미지 모드에서는 배율과 불투명도를 조절합니다.
- 일반 창 또는 테두리 없는 창에서 사용하세요. 독점 전체 화면이나 게임이 외부 오버레이를 차단하는 환경에서는 보이지 않을 수 있습니다. 게임별 사용 규정을 확인하세요.

## 입력과 위치

**모양 → 보조 프리셋 사용**을 켜면 처음 한 번 기본 모양이 복사됩니다. **편집할 모양**으로 기본과 보조를 따로 조정합니다. 예를 들어 기본에는 점과 작은 여백을, 보조에는 점 크기 0 px와 큰 여백을 지정하세요.

**입력 → 오른쪽 → 누르는 동안 보조 사용**으로 지정하고 **설정 저장**을 누릅니다. 연결한 게임에서 우클릭을 유지하면 보조가 표시되고 놓으면 기본으로 돌아옵니다. **기본 / 보조 전환**은 클릭할 때마다 전환합니다. 편집할 모양을 고르는 것과 게임에서 사용할 모양을 전환하는 것은 별개입니다.

왼쪽·오른쪽·휠 클릭·마우스 4·5번에 각각 동작을 지정할 수 있습니다. 초기에는 오른쪽과 4·5번을 누르는 동안 숨깁니다. 이전 파일에서 우클릭 숨김을 해제했다면 사용 안 함으로 읽습니다. 숨김 사유가 하나라도 남아 있으면 조준선은 나타나지 않습니다.

게임에 포커스가 있을 때 `=`는 표시 전환, `-`는 위치 조정 모드입니다. 조정 중에는 방향키로 1 px, WASD로 10 px씩 이동합니다. 다시 `-`를 눌러 종료하세요. 이 키들은 게임으로도 전달됩니다.

입력은 Windows Raw Input으로 받습니다. 게임 창의 위치와 최소화 여부를 확인하는 100 ms 타이머는 클릭을 처리하지 않습니다. 이 앱은 게임 프로세스에 코드를 삽입하지 않습니다.

## 설정 파일

- 일반 실행 시 EXE 옆에 같은 이름의 `.conf` 파일이 만들어집니다. 예를 들어 `ECO.exe`로 이름을 바꾸면 `ECO.conf`를 사용합니다.
- `ExternalCrosshairOverlay.exe --documents`로 실행하면 Windows 문서 폴더의 `CrosshairOverlay` 하위 폴더를 사용합니다. OneDrive에서 문서 폴더를 백업하는 경우 이 파일도 동기화됩니다. 두 위치는 독립적이며 실행할 때마다 같은 옵션을 사용해야 합니다.
- 파일은 XML이며 기본 설정과 게임 EXE 이름별 프로필을 함께 보관합니다. 실제 경로는 설정 창 하단에 표시됩니다. 이미지 파일은 경로만 저장합니다.
- 이전 버전의 `%APPDATA%\CrosshairOverlay\*.eoc`는 읽거나 삭제하지 않습니다. 처음에는 새 프로필을 저장하세요.

## Build and test

With Visual Studio 2022 Build Tools, the .NET desktop build workload and the .NET Framework 4.8 targeting pack, run these commands from Developer PowerShell at the repository root.

```powershell
msbuild CrossHair_Overlay_Test.sln /p:Configuration=Release /p:Platform=x64
./tests/windows.ps1
```

The executable is in `CrossHair_Overlay_Test/bin/x64/Release/`. GitHub Actions packages the application, this guide and the MIT license. Tests cover input state, geometry, profile persistence, WPF startup, overlay positioning and 3440×1440 rasterization. Actual game compatibility and input-to-display latency require hardware testing.

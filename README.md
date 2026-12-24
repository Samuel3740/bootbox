# BootBox

Windows PC 포맷 직후, 별도 런타임이나 사전 환경 설정 없이 실행 파일 하나로 **필수 프로그램 · 원격 개발 도구 · AI 코딩 CLI · C/C++/Python · Unity 게임 개발 환경**을 일괄 설치해 주는 네이티브 Windows GUI 설치기입니다.

---

## 주요 특징

- **단일 설치 · 제거 파일 (`BootBox_Setup.exe`, ~160 KB)**: 포맷 전 이 파일 하나만 USB/클라우드 또는 이 저장소에서 내려받아 실행하면 설치, 업데이트/재설치, 제거(Uninstall)를 모두 처리할 수 있습니다.
- **정식 Windows 앱 설치 · 제거 경험**:
  - 기본 설치 경로: `C:\Program Files\BootBox` (관리자 보호 영역 · 보안을 위해 Program Files 안에서만 경로 변경 가능)
  - Windows **시작 메뉴 · 검색 바로가기 필수 기본 등록** 및 설치 시 **바탕화면 바로가기 생성**, **설치 후 바로 실행** 옵션 선택 가능
  - `BootBox_Setup.exe`의 **[제거 (Uninstall)]** 버튼, Windows **설정 > 앱 > 설치된 앱**, 또는 설치 폴더 내 `Uninstall.exe` 어디서든 깔끔하게 제거 가능
- **ORCA 스타일 다크 모노톤 네이티브 UI & 실시간 한/영(`KO` · `EN`) 전환**:
  - Windows 10 / 11 기본 내장 `.NET Framework 4.x WPF` 런타임만 사용하여 포맷 직후 추가 설치 없이 즉시 실행되며, 뒤쪽에 콘솔 창이 뜨지 않습니다.
  - 매트 차콜(`#2A2A2A` / `#292C33` / `#171717`) & 오프화이트(`#E5E5E5`) 모노톤 디자인과 전용 다크 아이콘을 적용했습니다.
  - **설치 마법사(`BootBox_Setup.exe`), 본 프로그램(`BootBox.exe`), 목록 편집 팝업** 어디서든 **`🌐 한국어 ▾` / `🌐 English ▾` 언어 선택 드롭다운**을 열어 원하는 언어(`한국어` / `English`)를 즉시 선택·전환할 수 있으며(**기본값: English**), Setup에서 선택한 언어가 설치 후 본 프로그램까지 자동 연동됩니다.
  - **2계층(4대 상위 범주 · 9개 하위 범주) 카테고리 내비게이션 & 사이드바 접기·늘리기(`◧` / `190px ~ 380px`)**: 상위 범주 전체 모아보기 및 섹션별 접기(`▾`/`▸`)를 지원하며, **메일 시스템 스타일 단일 3-상태(`□` / `—` / `☑`) 전체 선택·해제 체크박스**, **`winget 지원` / `winget 미지원(수동·웹)` / `패키지·확장` + `미설치만 보기 (N)` 상단 원클릭 필터 칩**, 실시간 검색, 접이식 상세 로그 패널 및 단일 인스턴스 중복 실행 방지(`Mutex`)를 제공합니다.
- **통합 멀티 설치 엔진 · 스마트 감지 · 작업 중지 대비 4중 안전장치**:
  - `winget`, `Visual Studio Installer (setup.exe modify 워크로드 추가)`, `MSYS2 pacman`, `Python pip`, `VS Code 확장`, `로컬 설치파일/공식 다운로드 링크`를 단일 체크박스 UI에서 순서대로 자동 처리합니다.
  - `vswhere.exe`를 통해 Visual Studio Community의 **C++ 데스크톱 워크로드**와 **Unity 게임 개발 워크로드** 설치 여부를 각각 독립적으로 감지하고, 기존 Visual Studio가 설치되어 있으면 `setup.exe modify`로 누락된 워크로드만 정확히 추가합니다.
  - 창 실행 시 현재 PC의 설치 상태를 자동 스캔하며, 상단 **[미설치만 보기 (N)]** 필터 칩과 마스터 체크박스로 빠진 항목만 한눈에 모아 선택·설치할 수 있습니다.
  - **작업 중지 대비 보호 및 사용자 선택형 이어하기**:
    1. 설치 진행 중 **Windows 절전 모드 자동 진입 방지**(`SetThreadExecutionState`)
    2. 설치 진행 중 **실수 창 닫기(`[X]`) 확인 가드**
    3. **2단계 중단 제어**: 1회 클릭 시 현재 항목 완료 후 안전하게 멈추는 **안전 중단 예약**, 하위 설치기가 먹통일 때 2차 클릭으로 프로세스를 즉시 종료하는 **[강제 중단]**
    4. **체크포인트 자동 저장 & 사용자 선택형 복구 배너**: 매 항목 진행 상태를 `logs\last_session.json`에 실시간 기록하며, 중단·재부팅 후 다시 실행했을 때 자동 실행하지 않고 상단 복구 배너(**[이어서 설치]** / **[항목만 체크]** / **[무시]**)를 통해 사용자가 직접 이어하기 방식을 선택할 수 있습니다.
  - 새 런타임 설치 직후 세션 `PATH`를 자동 갱신하고, `MSYS2 MinGW-w64`, `CMake`, `LLVM`, `agy` 등의 경로를 사용자 `PATH`에 영구 등록합니다.

---

## 기본 포함 설치 목록 (4대 상위 범주 · 9개 하위 범주 · 총 32종)

| 상위 범주 | 하위 범주 | 항목 | 설치 방식 |
| :--- | :--- | :--- | :--- |
| **시스템 · 인프라** | **필수 런타임 · 유틸리티** | Microsoft Visual C++ 통합 런타임 (x64 / x86) | `winget` |
| | | Google Chrome | `winget` |
| | | 반디집 (Bandizip) | `winget` |
| | | 카카오톡 (KakaoTalk) | `winget` |
| | **원격 · 네트워크 · 가상화** | Tailscale *(메인 데스크톱 ORCA / Penpot / SSH 원격 연결)* | `winget` |
| | | Wireshark *(패킷 분석, 실시간 캡처 시 [Npcap](https://npcap.com) 참고)* | `winget` |
| | | VMware Workstation Pro *(가상머신 · Windows ISO 별도 준비)* | `installers\` 로컬 실행 / [공식 사이트](https://www.vmware.com/products/desktop-hypervisor/workstation-and-fusion) |
| **언어 · 빌드 환경** | **버전 관리 · 핵심 런타임** | Git | `winget` |
| | | Git LFS *(Unity 3D/텍스처/오디오 대용량 에셋 관리 + `git lfs install` 자동 초기화)* | `winget` |
| | | Python 3.12 | `winget` |
| | | uv *(초고속 Python 가상환경 · 패키지 매니저)* | `winget` |
| | | Node.js (LTS) | `winget` |
| | | .NET SDK 8 (LTS) *(C# · Unity 스크립트 분석기 및 빌드 SDK)* | `winget` |
| | **Python 패키지 번들** | Python 개발 기본 패키지 (`pytest`, `ruff`, `mypy`, `ipython`, `virtualenv`) | `pip` |
| | | Python 엔지니어링·데이터 패키지 (`numpy`, `scipy`, `matplotlib`, `pandas`, `pyserial`, `requests`) | `pip` |
| | **C / C++ 컴파일러 · 빌드** | MSYS2 + MinGW-w64 UCRT64 (`gcc`, `g++`, `gdb`, `make` + PATH 등록) | `winget` + `pacman` |
| | | CMake + Ninja | `winget` |
| | | LLVM / Clang (`clang`, `clangd`, `clang-format` + PATH 등록) | `winget` |
| | | Visual Studio Community — C++ 데스크톱 워크로드 (`NativeDesktop`) | `winget` / `vs modify` |
| **AI 코딩 · 에디터** | **코드 에디터 · AI IDE** | Visual Studio Code | `winget` |
| | | VS Code 필수 확장 7종 (`Remote-SSH`, `C/C++ Extension Pack`, `CMake Tools`, `Python`, `Pylance`, `Claude Code`, `Gemini Code Assist`) | `code --install-extension` |
| | | Google Antigravity | `winget` |
| | | Orca (Stably AI) | `winget` |
| | **AI 코딩 · Git CLI** | Antigravity CLI (`agy`) | `winget` *(공식 스크립트 폴백)* |
| | | Claude Code CLI (`claude`) | `winget` *(`npm` 폴백)* |
| | | GitHub Copilot CLI (`copilot`) | `winget` *(`npm` 폴백)* |
| | | GitHub CLI (`gh`) | `winget` |
| **게임 개발 · 전공 툴** | **게임 개발 · Unity** | Unity Hub *(계정·라이선스 인증 및 Unity 6.3 LTS + Universal 3D 템플릿·모듈 관리)* | `winget` |
| | | Unity 6.3 LTS 에디터 (`6000.3` · Universal 3D / URP 지원) | `winget` |
| | | Visual Studio Community — Unity 게임 개발 워크로드 (`ManagedGame`, 메인 IDE 플러그인) | `winget` / `vs modify` |
| | | VS Code Unity 보조 플러그인 팩 (`C#`, `C# Dev Kit`, `Unity for VS Code`) | `code --install-extension` |
| | **임베디드 · 하드웨어** | easyDSP *(MCU 디버깅 툴)* | `installers\` 로컬 실행 / [공식 사이트](https://www.easydsp.com) |

---

## 빠른 사용 방법

### 1) 다운로드 및 설치
1. 이 저장소의 [`dist/BootBox_Setup.exe`](dist/BootBox_Setup.exe) 파일을 내려받아 실행합니다.
2. 설치 마법사에서 설치 위치(기본값: `C:\Program Files\BootBox`)와 **바탕화면 바로가기 / 설치 후 바로 실행 여부**를 확인한 뒤 **[설치]**를 누릅니다 *(시작 메뉴 바로가기는 자동 등록됩니다)*.
3. 설치가 끝나면 **BootBox**를 실행하고, 필요한 항목을 확인한 뒤 **[선택 항목 설치 시작]**을 클릭합니다.

### 2) 설치 완료 후 초기 인증 명령어 (새 터미널)
```powershell
gh auth login   # GitHub CLI 인증
agy             # Antigravity CLI 로그인
claude          # Claude Code CLI 로그인
copilot         # GitHub Copilot CLI 실행 후 /login
```

### 3) 목록 커스터마이징 & `winget` 지원 여부 확인 (`apps.json`)
- BootBox 좌측 하단의 **[✎ 목록 편집 · winget 확인]** 버튼을 누르면 **winget 공식 저장소 지원 여부 확인 팝업**이 열립니다.
  - 추가하려는 프로그램 이름을 검색해 **`winget` 지원 여부와 정확한 패키지 ID**를 즉시 조회하고, **[winget용 JSON 복사]** 또는 **[미지원(installers)용 JSON 복사]**로 템플릿을 복사해 `apps.json`에 붙여넣은 뒤 **[↻ 저장한 목록 즉시 반영]**으로 재시작 없이 바로 적용할 수 있습니다.
- 메인 화면 상단의 **지원 분류 필터(`전체` / `✓ winget 지원` / `⚠ winget 미지원 · 수동/웹` / `패키지 · 확장 자동`)**와 각 카드의 컬러 배지를 통해 전체 항목의 `winget` 지원 여부를 한눈에 분류·관측할 수 있습니다.
- `defaultChecked` 값을 `true` / `false`로 변경하여 기본 체크 여부를 조절할 수 있습니다. 기본 제공 목록은 모두 `false`라서, 프로그램은 아무것도 선택하지 않은 상태로 시작합니다.
- `winget` 미지원 프로그램(예: `easyDSP`, `VMware Workstation Pro`)의 설치 파일(`.exe` / `.msi`)을 **[installers]** 버튼으로 열리는 폴더에 넣어두면 체크 시 **디지털 서명(Authenticode) 및 SHA-256 해시 확인 팝업**을 거쳐 안전하게 실행합니다.

---

## 직접 빌드 방법 (소스 수정 시)

별도의 Visual Studio나 외부 빌드 도구 없이, Windows 10/11 기본 내장 `.NET Framework` C# 컴파일러(`csc.exe`)만으로 빌드할 수 있습니다.

```powershell
# dist\BootBox_Setup.exe 빌드
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 빌드 + 자동 추출 및 셀프 테스트 검증까지 실행
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests
```

---

## 프로젝트 구조

```text
bootbox/
├── src/
│   ├── BootBoxApp.cs        # BootBox.exe 모던 WPF GUI 및 설치 엔진 소스
│   ├── Installer.cs         # BootBox_Setup.exe 모던 WPF 설치·제거 마법사 소스
│   ├── Uninstaller.cs       # Uninstall.exe 제어판 연동 제거 프로그램 소스
│   └── app.manifest         # High-DPI 및 Common Controls v6 매니페스트
├── config/
│   └── apps.json            # 설치 프로그램 및 개발 패키지 정의 파일
├── assets/
│   └── bootbox.ico          # 멀티 해상도(16~256px) 전용 아이콘
├── scripts/
│   ├── build.ps1            # 원클릭 빌드 및 셀프 테스트 스크립트
│   └── generate_icon.ps1    # 아이콘 재생성 스크립트
├── dist/
│   └── BootBox_Setup.exe    # 배포용 단일 설치 실행 파일
├── LICENSE                  # MIT License
└── README.md
```

---

## 제거 방법

아래 세 가지 방법 중 편한 방식으로 깔끔하게 제거할 수 있습니다(프로그램 파일, 바탕화면/시작 메뉴 바로가기, 레지스트리 등록 정보 일괄 정리):

- `BootBox_Setup.exe`를 실행하고 하단의 **[제거 (Uninstall)]** 버튼 클릭
- Windows **설정 > 앱 > 설치된 앱**에서 **BootBox** 선택 후 제거
- 설치 폴더(`C:\Program Files\BootBox`) 내 `Uninstall.exe` 실행

직접 넣은 설치 파일(`installers`), 로그, 편집한 `apps.json`은 기본적으로 남기며, 제거 중에 "모두 삭제"를 선택할 수 있습니다. 편집한 `apps.json`은 다시 설치할 때 `apps.json.bak-날짜`로 백업됩니다.

---

## License

This project is licensed under the [MIT License](LICENSE).

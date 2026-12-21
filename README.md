# BootBox

Windows PC 포맷 직후, 별도 런타임이나 사전 환경 설정 없이 실행 파일 하나로 **필수 프로그램 · 원격 개발 도구 · AI 코딩 CLI · C/C++ · Python 개발 환경**을 일괄 설치해 주는 네이티브 Windows GUI 설치기입니다.

---

## 주요 특징

- **단일 설치 파일 (`BootBox_Setup.exe`, ~93 KB)**: 포맷 전 이 파일 하나만 USB/클라우드 또는 이 저장소에서 내려받아 실행하면 됩니다.
- **정식 Windows 앱 설치 경험**:
  - 기본 설치 경로: `%LOCALAPPDATA%\Programs\BootBox` (설치 시 `C:\Program Files\BootBox` 등으로 변경 가능)
  - 설치 시 **바탕화면 바로가기**, **시작 메뉴 바로가기**, **설치 후 바로 실행** 옵션 선택 가능
  - Windows **설정 > 앱 > 설치된 앱** 정식 등록 및 `Uninstall.exe` 깔끔한 제거 지원
- **순수 네이티브 Windows GUI (`.NET Framework 4.x WinForms`)**:
  - Windows 10 / 11 기본 내장 런타임만 사용하여 포맷 직후 추가 설치 없이 즉시 실행됩니다.
  - 뒤쪽에 PowerShell / CMD 콘솔 창이 뜨지 않으며, High-DPI 배율(125%/150% 등)과 창 크기 조절에 맞춰 반응형으로 표시됩니다.
- **통합 멀티 설치 엔진 & 스마트 감지**:
  - `winget`, `MSYS2 pacman`, `Python pip`, `VS Code 확장`, `로컬 설치파일/공식 다운로드 링크`를 단일 체크박스 UI에서 순서대로 자동 처리합니다.
  - 창 실행 시 현재 PC의 설치 상태를 자동 스캔하며, **[미설치 항목만 선택]** 버튼으로 중간 재시작 시에도 빠진 항목만 이어 설치할 수 있습니다.
  - 새 런타임 설치 직후 세션 `PATH`를 자동 갱신하고, `MSYS2 MinGW-w64`, `CMake`, `LLVM`, `agy` 등의 경로를 사용자 `PATH`에 영구 등록합니다.

---

## 기본 포함 설치 목록 (총 25종)

| 카테고리 | 항목 | 설치 방식 |
| :--- | :--- | :--- |
| **1. 필수 런타임 · 기본 유틸리티** | Microsoft Visual C++ 통합 런타임 (x64 / x86) | `winget` |
| | Google Chrome | `winget` |
| | 반디집 (Bandizip) | `winget` |
| | 카카오톡 (KakaoTalk) | `winget` |
| **2. 원격 접속 · 네트워크** | Tailscale *(메인 데스크톱 ORCA / Penpot / SSH 원격 연결)* | `winget` |
| | Wireshark *(패킷 분석, 실시간 캡처 시 [Npcap](https://npcap.com) 참고)* | `winget` |
| **3. 핵심 개발 언어 · Git** | Git | `winget` |
| | Python 3.12 | `winget` |
| | uv *(초고속 Python 가상환경 · 패키지 매니저)* | `winget` |
| | Node.js (LTS) | `winget` |
| **4. C / C++ 컴파일러 · 빌드 도구** | MSYS2 + MinGW-w64 UCRT64 (`gcc`, `g++`, `gdb`, `make` + PATH 등록) | `winget` + `pacman` |
| | CMake + Ninja | `winget` |
| | LLVM / Clang (`clang`, `clangd`, `clang-format` + PATH 등록) | `winget` |
| | Visual Studio Community *(C++ 데스크톱 개발 워크로드 자동 포함)* | `winget` (`--override`) |
| **5. AI 코딩 IDE · 에디터** | Visual Studio Code | `winget` |
| | Google Antigravity | `winget` |
| | Orca (Stably AI) | `winget` |
| **6. AI 코딩 CLI 도구** | Antigravity CLI (`agy`) | `winget` *(공식 스크립트 폴백)* |
| | Claude Code CLI (`claude`) | `winget` *(`npm` 폴백)* |
| | GitHub Copilot CLI (`copilot`) | `winget` *(`npm` 폴백)* |
| | GitHub CLI (`gh`) | `winget` |
| **7. 개발 패키지 · 확장 · 전공 툴** | Python 개발 기본 패키지 (`pytest`, `ruff`, `mypy`, `ipython`, `virtualenv`) | `pip` |
| | Python 엔지니어링·데이터 패키지 (`numpy`, `scipy`, `matplotlib`, `pandas`, `pyserial`, `requests`) | `pip` |
| | VS Code 필수 확장 7종 (`Remote-SSH`, `C/C++ Extension Pack`, `CMake Tools`, `Python`, `Pylance`, `Claude Code`, `Gemini Code Assist`) | `code --install-extension` |
| | easyDSP *(MCU 디버깅 툴)* | `installers\` 로컬 실행 / [공식 사이트](https://www.easydsp.com) |

---

## 빠른 사용 방법

### 1) 다운로드 및 설치
1. 이 저장소의 [`dist/BootBox_Setup.exe`](dist/BootBox_Setup.exe) 파일을 내려받아 실행합니다.
2. 설치 마법사에서 설치 위치(기본값: `%LOCALAPPDATA%\Programs\BootBox`)와 **바탕화면 / 시작 메뉴 바로가기 생성 여부**를 선택한 뒤 **[설치]**를 누릅니다.
3. 설치가 끝나면 **BootBox**를 실행하고, 필요한 항목을 확인한 뒤 **[선택 항목 자동 설치 시작]**을 클릭합니다.

### 2) 설치 완료 후 초기 인증 명령어 (새 터미널)
```powershell
gh auth login   # GitHub CLI 인증
agy             # Antigravity CLI 로그인
claude          # Claude Code CLI 로그인
copilot         # GitHub Copilot CLI 실행 후 /login
```

### 3) 목록 커스터마이징 (`apps.json`)
- BootBox 상단의 **[목록(apps.json) 편집]** 버튼을 누르거나 설치 폴더의 `apps.json`을 열어 프로그램·패키지를 자유롭게 추가/삭제할 수 있습니다.
- `defaultChecked` 값을 `true` / `false`로 변경하여 기본 체크 여부를 조절할 수 있습니다.
- `winget` 미지원 프로그램(예: `easyDSP`)의 설치 파일(`.exe` / `.msi`)을 **[installers 폴더 열기]**로 열리는 폴더에 넣어두면 체크 시 자동으로 해당 설치기를 실행합니다.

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
│   ├── BootBoxApp.cs        # BootBox.exe 메인 GUI 및 설치 엔진 소스
│   ├── Installer.cs         # BootBox_Setup.exe 단일 파일 설치 마법사 소스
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

- Windows **설정 > 앱 > 설치된 앱**에서 **BootBox**를 선택해 제거하거나,
- 설치 폴더(`%LOCALAPPDATA%\Programs\BootBox`)의 `Uninstall.exe`를 실행하면 프로그램 파일, 바탕화면/시작 메뉴 바로가기, 레지스트리 항목이 모두 정리됩니다.

---

## License

This project is licensed under the [MIT License](LICENSE).

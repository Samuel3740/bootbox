<p align="right"><a href="README.md">English</a> | <b>한국어</b></p>

<h1 align="center">BootBox</h1>

<p align="center">포맷한 Windows PC를 창 하나에서 세팅하는 프로그램입니다.<br>
필수 프로그램, 개발 도구, AI 코딩 CLI, C/C++·Python 환경, Unity 환경을 설치합니다.<br>
필요한 항목을 고르고 한 번 누르면 순서대로 설치합니다.</p>

<p align="center">
  <a href="https://github.com/Samuel3740/bootbox/releases/latest/download/BootBox_Setup.exe"><img src="https://img.shields.io/badge/%EB%8B%A4%EC%9A%B4%EB%A1%9C%EB%93%9C-BootBox__Setup.exe-2ea44f?style=for-the-badge" alt="BootBox_Setup.exe 다운로드"></a>
</p>

<p align="center">64비트 Windows 10 / 11 · 아직 코드 서명 없음: <a href="#windows-경고가-뜰-수-있습니다">Windows 경고 안내</a> · <a href="#다운로드한-파일-확인">파일 확인 방법</a></p>

<p align="center"><img src="assets/screenshots/main-ko.png" alt="BootBox 메인 화면"></p>

## 주요 기능

- **미리 설치할 것이 없습니다.** 1MB가 안 되는 설치 파일 하나이며, Windows 10·11에 들어 있는 .NET Framework로 실행됩니다.
- **여러 설치 방식을 한 목록에서 처리합니다.** `winget`, Visual Studio 워크로드, MSYS2 `pacman`, `pip`, VS Code 확장, 로컬 설치 파일을 지원합니다.
- **이미 설치된 것을 알아봅니다.** 시작할 때 PC를 검사하고, **미설치만 보기**로 빠진 항목만 모아 볼 수 있습니다.
- **중간에 멈춰도 됩니다.** 항목마다 진행 상황을 저장해 중단하거나 재부팅한 뒤에도 이어서 설치합니다. 설치 중에는 절전 모드로 들어가지 않습니다.
- **영어와 한국어를 지원합니다.** 언어 메뉴에서 언제든 바꿀 수 있으며 기본값은 영어입니다.
- **목록을 편집할 수 있습니다.** 앱 안에서 winget을 검색해 원하는 프로그램을 추가합니다.

## 필요한 것

- 64비트 Windows 10 또는 11
- 인터넷 연결
- 관리자 권한 승인 (프로그램을 대신 설치하기 때문입니다)
- `winget`(앱 설치 관리자). 없으면 BootBox가 Microsoft Store 페이지를 열어 줍니다.

## 설치

1. [`BootBox_Setup.exe`](https://github.com/Samuel3740/bootbox/releases/latest/download/BootBox_Setup.exe)를 내려받습니다.
2. 실행해서 옵션을 확인하고 **설치**를 누릅니다.
3. BootBox에서 원하는 항목을 고르고 **선택 항목 설치 시작**을 누릅니다. 처음에는 아무것도 선택되어 있지 않습니다.

BootBox는 관리자 권한으로 실행되므로 `Program Files` 안에만 설치할 수 있습니다. 다른 프로그램이 BootBox 파일을 바꿔치기하지 못하게 하기 위해서입니다.

### Windows 경고가 뜰 수 있습니다

BootBox는 초기 릴리스이며 **아직 코드 서명이 없습니다.**

- **SmartScreen**이 "Windows의 PC 보호" 창을 띄울 수 있습니다. 아래 방법으로 파일을 확인한 뒤, 신뢰할 수 있으면 **추가 정보 > 실행**을 누르세요.
- Windows 11의 **스마트 앱 컨트롤**이 켜져 있으면 실행이 완전히 차단될 수 있습니다. Windows에는 앱 하나만 허용하는 방법이 없습니다.

### 다운로드한 파일 확인

```powershell
Get-FileHash .\BootBox_Setup.exe -Algorithm SHA256
```

결과를 [`SHA256SUMS.txt`](https://github.com/Samuel3740/bootbox/releases/latest/download/SHA256SUMS.txt)과 비교하세요. 다르면 실행하지 마세요. [직접 빌드](#직접-빌드)할 수도 있습니다.

## 설치할 수 있는 프로그램

4개 그룹, 32개 항목입니다. 따로 표시하지 않은 항목은 `winget`으로 설치합니다.

| 그룹 | 분류 | 항목 |
| :--- | :--- | :--- |
| **시스템 · 인프라** | 필수 런타임 · 유틸리티 | Visual C++ 통합 런타임 (x64 / x86), Google Chrome, 반디집, 카카오톡 |
| | 원격 · 네트워크 · 가상화 | Tailscale, Wireshark, VMware Workstation Pro ¹ |
| **언어 · 빌드 환경** | 버전 관리 · 핵심 런타임 | Git, Git LFS, Python 3.12, uv, Node.js LTS, .NET SDK 8 |
| | Python 패키지 번들 | 개발 기본 (`pytest`, `ruff`, `mypy`, `ipython`, `virtualenv`) ², 엔지니어링·데이터 (`numpy`, `scipy`, `matplotlib`, `pandas`, `pyserial`, `requests`) ² |
| | C / C++ 컴파일러 · 빌드 | MSYS2 + MinGW-w64 ³, CMake + Ninja, LLVM / Clang, Visual Studio Community (C++ 데스크톱) |
| **AI 코딩 · 에디터** | 코드 에디터 · AI IDE | VS Code, VS Code 확장 7종 ⁴, Google Antigravity, Orca |
| | AI 코딩 · Git CLI | Antigravity CLI, Claude Code, GitHub Copilot CLI, GitHub CLI |
| **게임 개발 · 전공 툴** | Unity | Unity Hub, Unity 6.3 LTS 에디터, Visual Studio Community (Unity), VS Code Unity 확장 ⁴ |
| | 임베디드 · 하드웨어 | easyDSP ¹ |

¹ 수동: `installers` 폴더에 넣어 둔 설치 파일을 실행하거나 공식 다운로드 페이지를 엽니다. 설치는 직접 마쳐야 합니다.
² `pip` ³ `winget` 설치 후 `pacman` ⁴ VS Code 명령줄

각 프로그램에는 자체 라이선스와 약관이 적용됩니다. BootBox는 설치 프로그램을 내려받아 실행할 뿐이며, 각 제작사와 관련이 없습니다.

### 설치 후 로그인

바뀐 `PATH`가 적용되도록 새 터미널을 열고, 설치한 도구만 실행하세요.

```powershell
gh auth login   # GitHub CLI
agy             # Antigravity CLI
claude          # Claude Code
copilot         # GitHub Copilot CLI, 실행 후 /login 입력
```

## 목록 편집

왼쪽 아래 **목록 편집 · winget 확인**을 누릅니다.

1. 프로그램을 검색해 winget에서 지원하는지 확인합니다.
2. **winget용 JSON 복사**를 누릅니다. winget에 없으면 **미지원(installers)용 JSON 복사**를 누릅니다.
3. `apps.json`에 붙여 넣고 저장한 뒤 **저장한 목록 즉시 반영**을 누릅니다.

- `defaultChecked`를 `true`로 바꾸면 시작할 때 선택된 상태가 됩니다.
- 수동 항목은 `.exe`나 `.msi`를 `installers` 폴더에 넣으세요. 실행하기 전에 디지털 서명과 SHA-256 해시를 보여 주고 확인을 받습니다.

## 설치 중단

- **중단**: 현재 항목을 마친 뒤 나머지를 저장하고 멈춥니다.
- **강제 중단**(한 번 더 클릭): 현재 설치 프로그램을 바로 종료합니다. 설치가 멈춰 버렸을 때만 쓰세요.
- 다음에 실행하면 **이어서 설치**, **항목만 체크**, **무시** 중에서 고를 수 있습니다.

## 제거

**Windows 설정 > 앱 > 설치된 앱** 또는 `BootBox_Setup.exe`의 **제거** 버튼을 사용합니다. BootBox만 제거되고, BootBox로 설치한 프로그램은 그대로 남습니다.

직접 넣은 설치 파일, 로그, 편집한 `apps.json`은 삭제를 선택하지 않으면 남습니다. 다시 설치하면 편집한 `apps.json`을 `apps.json.bak-날짜`로 백업합니다.

## 직접 빌드

Visual Studio 없이 Windows에 들어 있는 C# 컴파일러로 빌드합니다.

```powershell
# dist\BootBox_Setup.exe 빌드
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 빌드 후 설치, 셀프 테스트, 제거까지 확인
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests
```

| 경로 | 내용 |
| :--- | :--- |
| `src/` | 본 프로그램, 설치 마법사, 제거 프로그램 소스 |
| `config/apps.json` | 프로그램 목록 |
| `scripts/build.ps1` | 빌드 및 테스트 스크립트 |
| `dist/` | 빌드된 설치 파일과 체크섬 |

## 기여하기

버그 신고, 프로그램 추가 요청, PR을 한국어와 영어로 받습니다. [CONTRIBUTING.md](CONTRIBUTING.md)를 참고하세요. 보안 문제는 [SECURITY.md](SECURITY.md)에 적힌 방법으로 비공개로 알려 주세요.

## 정책

- [코드 서명 정책 (Code signing policy)](CODE_SIGNING.md)
- [개인정보 처리방침 (Privacy policy)](PRIVACY.md): BootBox는 개인정보를 수집하지 않으며 사용 통계도 보내지 않습니다.

## 라이선스

[MIT](LICENSE)

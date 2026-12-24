<p align="right"><b>English</b> | <a href="README.ko.md">한국어</a></p>

<h1 align="center">BootBox</h1>

<p align="center">Set up a freshly formatted Windows PC from one window.<br>
BootBox installs everyday apps, dev tools, AI coding CLIs, C/C++ and Python toolchains, and a Unity environment.<br>
Pick what you need, click once, and it works through the list.</p>

<p align="center">
  <a href="https://github.com/Samuel3740/bootbox/releases/latest/download/BootBox_Setup.exe"><img src="https://img.shields.io/badge/Download-BootBox__Setup.exe-2ea44f?style=for-the-badge" alt="Download BootBox_Setup.exe"></a>
</p>

<p align="center">64-bit Windows 10 / 11 · Not code-signed yet: <a href="#windows-may-warn-you">Windows may warn you</a> · <a href="#verify-the-download">Verify the download</a></p>

<p align="center"><img src="assets/screenshots/main-en.png" alt="BootBox main window"></p>

## Features

- **Nothing to install first.** A single setup file under 1 MB that runs on the .NET Framework built into Windows 10 and 11.
- **One list, many installers.** Handles `winget`, Visual Studio workloads, MSYS2 `pacman`, `pip`, VS Code extensions, and local installer files.
- **Knows what you already have.** Scans the PC at startup. **Missing Only** shows just the items that are not installed.
- **Safe to interrupt.** Progress is saved after every item, so you can resume after a stop or reboot. Windows will not go to sleep during an install.
- **English and Korean.** Switch at any time from the language menu. English is the default.
- **Editable list.** Search winget from inside the app and add your own programs.

## Requirements

- 64-bit Windows 10 or 11
- Internet connection
- Administrator approval (BootBox installs software for you)
- `winget` (App Installer). If it is missing, BootBox opens its Microsoft Store page.

## Install

1. Download [`BootBox_Setup.exe`](https://github.com/Samuel3740/bootbox/releases/latest/download/BootBox_Setup.exe).
2. Run it, check the options, and click **Install**.
3. In BootBox, select the items you want and click **Install Selected**. Nothing is selected by default.

BootBox runs as administrator, so it can only be installed inside `Program Files`. This stops other programs from replacing its files.

### Windows may warn you

BootBox is an early release and is **not code-signed yet**.

- **SmartScreen** may show "Windows protected your PC". Verify the file as shown below, then choose **More info > Run anyway** if you trust it.
- **Smart App Control** (Windows 11), when turned on, may block BootBox completely. Windows has no way to allow a single app.

### Verify the download

```powershell
Get-FileHash .\BootBox_Setup.exe -Algorithm SHA256
```

Compare the result with [`SHA256SUMS.txt`](https://github.com/Samuel3740/bootbox/releases/latest/download/SHA256SUMS.txt). If they differ, do not run the file. You can also [build it yourself](#build-from-source).

## What it can install

32 items in 4 groups. Everything uses `winget` unless noted.

| Group | Category | Items |
| :--- | :--- | :--- |
| **System & Infra** | Core Runtimes & Utilities | Visual C++ Redistributable (x64 / x86), Google Chrome, Bandizip, KakaoTalk |
| | Remote, Network & VM | Tailscale, Wireshark, VMware Workstation Pro ¹ |
| **Languages & Build** | Git & Core Runtimes | Git, Git LFS, Python 3.12, uv, Node.js LTS, .NET SDK 8 |
| | Python pip Bundles | Dev tools (`pytest`, `ruff`, `mypy`, `ipython`, `virtualenv`) ², data and engineering (`numpy`, `scipy`, `matplotlib`, `pandas`, `pyserial`, `requests`) ² |
| | C / C++ Toolchain | MSYS2 + MinGW-w64 ³, CMake + Ninja, LLVM / Clang, Visual Studio Community (C++ desktop) |
| **AI Coding & Editors** | Editors & AI IDEs | VS Code, 7 VS Code extensions ⁴, Google Antigravity, Orca |
| | AI & Git CLIs | Antigravity CLI, Claude Code, GitHub Copilot CLI, GitHub CLI |
| **Game Dev & Specialized** | Unity | Unity Hub, Unity 6.3 LTS Editor, Visual Studio Community (Unity), VS Code Unity extensions ⁴ |
| | Embedded | easyDSP ¹ |

¹ Manual: runs an installer you placed in the `installers` folder, or opens the official download page. You finish the setup yourself.
² `pip` ³ `winget`, then `pacman` ⁴ VS Code command line

Each program has its own license and terms. BootBox only downloads and starts the installers. It is not affiliated with their publishers.

### Sign in afterwards

Open a new terminal so the updated `PATH` applies, then run the ones you installed:

```powershell
gh auth login   # GitHub CLI
agy             # Antigravity CLI
claude          # Claude Code
copilot         # GitHub Copilot CLI, then type /login
```

## Customize the list

Click **Edit List · Check winget** at the bottom left.

1. Search for a program to see whether winget supports it.
2. Copy the entry with **Copy winget JSON**, or **Copy Manual JSON** if winget does not have it.
3. Paste it into `apps.json`, save, and click **Reload Saved List**.

- Set `defaultChecked` to `true` to have an item selected at startup.
- For manual items, put the `.exe` or `.msi` in the `installers` folder. BootBox shows its digital signature and SHA-256 hash and asks before running it.

## Stopping an install

- **Stop** finishes the current item, saves the rest, and stops.
- **Force Stop** (click again) ends the current installer right away. Use it only when an installer is frozen.
- Next time, a banner offers **Resume Install**, **Select Only**, or **Dismiss**.

## Uninstall

Use **Windows Settings > Apps > Installed apps**, or the **Uninstall** button in `BootBox_Setup.exe`. This removes BootBox only, not the programs you installed with it.

Your installer files, logs, and edited `apps.json` are kept unless you choose to delete them. When you reinstall, an edited `apps.json` is backed up as `apps.json.bak-<date>`.

## Build from source

No Visual Studio needed. The build uses the C# compiler that comes with Windows.

```powershell
# Build dist\BootBox_Setup.exe
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

# Build, then run the install, self-test and uninstall checks
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests
```

| Path | Contents |
| :--- | :--- |
| `src/` | App, setup wizard, and uninstaller source |
| `config/apps.json` | The program list |
| `scripts/build.ps1` | Build and test script |
| `dist/` | Built setup file and its checksum |

## Contributing

Bug reports, app suggestions, and pull requests are welcome in English or Korean. See [CONTRIBUTING.md](CONTRIBUTING.md). Report security problems privately as described in [SECURITY.md](SECURITY.md).

## Policies

- [Code signing policy](CODE_SIGNING.md)
- [Privacy policy](PRIVACY.md): BootBox collects no personal data and has no telemetry.

## License

[MIT](LICENSE)

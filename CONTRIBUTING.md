# Contributing to BootBox

Bug reports, app suggestions, and pull requests are welcome in **English or Korean**. 한국어 이슈와 PR도 환영합니다.

Found a security problem? Do not open a public issue. Follow [SECURITY.md](SECURITY.md) instead.

## Before you start

- **Small fixes:** open a pull request directly.
- **New features or large changes:** open an issue first so we can agree on the approach.
- **New apps:** use the **App request** issue form, or add the app yourself as described below.

## Build and test

You need 64-bit Windows 10 or 11. Visual Studio is not required.

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests
```

This builds the setup file, installs it into `build\`, runs the self-test, and uninstalls it. It does not install any app from the list. A successful run prints `SELFTEST_OK` and `UNINSTALL_TEST_OK`.

The tests change the saved BootBox language on your PC to Korean. You can switch it back from the language menu.

The build uses the C# compiler included with Windows, which supports **C# 5 only**. Newer syntax such as `$"..."` or `?.` does not compile.

To try the app without installing anything, run a dry run:

```powershell
.\build\payload\BootBox.exe --no-elevate --dry-run
```

## Add an app

Add an entry to [`config/apps.json`](config/apps.json):

```json
{
  "id": "7zip",
  "group": "시스템 · 인프라",
  "groupEn": "System & Infra",
  "category": "필수 런타임 · 유틸리티",
  "categoryEn": "Core Runtimes & Utilities",
  "name": "7-Zip",
  "nameEn": "7-Zip",
  "description": "오픈소스 압축 프로그램",
  "descriptionEn": "Open-source file archiver",
  "defaultChecked": false,
  "sizeMB": 100,
  "type": "winget",
  "wingetIds": ["7zip.7zip"],
  "detectPaths": ["%ProgramFiles%\\7-Zip\\7zFM.exe"]
}
```

- Use a unique `id` that never changes. BootBox uses it to resume an interrupted install.
- Copy the `group` and `category` names exactly from an existing entry.
- Write both the Korean and English text. If you only know one language, say so in the pull request and we will help.
- Keep `defaultChecked` set to `false`.
- `sizeMB` is the approximate installed size in MB, used for the size estimate.
- Confirm the package ID with `winget show --exact --id <package ID> --source winget`.
- Add at least one detection rule (`detectPaths`, `detectCommands`, or `detectRegistryPattern`). Otherwise BootBox cannot show the app as installed. One matching rule is enough; add `"detectAll": true` when every rule must match, for example for an item that installs two programs.
- If winget does not have the app, use the `local-or-url` type with an official `https://` page. See `easydsp` for an example.
- Update the item count and table in both `README.md` and `README.ko.md`.

Please suggest apps that come from their official publisher and are useful on a new PC. Cracked, bundled-adware, and unofficial builds are not accepted.

## Pull requests

1. Fork the repository and create a branch.
2. Make one focused change.
3. Run the build with `-RunTests`.
4. Open the pull request and describe what changed and how you tested it. Add a screenshot for interface changes.

Please also follow these rules:

- **Do not commit `dist/`.** The build changes those files, but only the maintainer updates them for a release. Undo them with `git restore dist`.
- Every message shown to users needs Korean and English text: `AppLang.T("한국어", "English")` in the app, or `SetupLang.T(...)` in the setup wizard.
- BootBox runs as administrator. Do not download and run scripts, turn off certificate checks, or loosen the validation of `apps.json`.
- Tools in folders that ordinary programs can change (`pip`, `npm`, VS Code, MSYS2) must run through `RunAsStandardUser`, not as administrator.
- Do not add telemetry.

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE).

# Privacy policy

**BootBox does not collect any personal data.** It has no accounts, ads, analytics, or telemetry, and the project runs no servers that receive data from it.

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

## When BootBox uses the internet

Checking which apps are installed happens only on your PC. BootBox connects to the internet when you do the following:

| Your action | What happens |
| :--- | :--- |
| Install selected items | `winget`, `pip`, `npm`, `pacman`, Git LFS, Visual Studio, or VS Code contacts its own servers to download the items |
| Search in **Edit List** | `winget` receives your search text |
| Install a manual item without a local installer | Your browser opens the official download page |
| Run a local installer from the `installers` folder | Windows may contact the certificate issuer to check whether the signature was revoked |
| Open the App Installer page when `winget` is missing | Microsoft Store opens |

These services and the apps you install have their own privacy policies. Some of them, including Microsoft tools, may collect usage data. For winget, see the [Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement).

When you install a `winget` item, BootBox accepts the package and source agreements for you. Searching winget also accepts the source agreement. Review an app's terms first if they matter to you.

## What stays on your PC

- **Language setting:** in the Windows registry under `HKEY_CURRENT_USER\Software\BootBox`
- **Install logs and progress:** in the BootBox folder. They can include your Windows user name in file paths. If you run BootBox without administrator rights, they are in `%LOCALAPPDATA%\BootBox\logs` instead, and you delete them yourself.
- **App list and installer files:** in the BootBox folder

BootBox never uploads these. Uninstalling keeps your logs, edited list, and installer files unless you choose to delete them.

If you attach a log to a public issue, check it for personal information first.

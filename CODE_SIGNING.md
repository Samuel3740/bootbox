# Code signing policy

## Current status

**BootBox is not code-signed yet.** We plan to apply to [SignPath Foundation](https://signpath.org), which provides free code signing for open source projects. This page will be updated if the project is accepted.

Until then, check the download against `SHA256SUMS.txt` on the [release page](https://github.com/Samuel3740/bootbox/releases/latest), or [build it yourself](README.md#build-from-source).

## What will be signed

Only files built from the source code in this repository:

- `BootBox.exe`
- `Uninstall.exe`
- `BootBox_Setup.exe`

BootBox does not include or sign the apps it installs. All three files carry the product name `BootBox` and the release version.

## Roles

| Role | Member |
| :--- | :--- |
| Author and committer | [Samuel3740](https://github.com/Samuel3740) |
| Reviewer | [Samuel3740](https://github.com/Samuel3740) |
| Approver | [Samuel3740](https://github.com/Samuel3740) |

- Changes from anyone else go through a pull request and are reviewed before they are merged.
- Each release must be approved manually before it is signed.
- Everyone with a role must use multi-factor authentication on GitHub and on the signing service.

## Privacy

See the [privacy policy](PRIVACY.md).

## Report a problem

If a signed file looks suspicious, follow [SECURITY.md](SECURITY.md).

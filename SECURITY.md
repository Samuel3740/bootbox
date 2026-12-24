# Security policy

BootBox runs as administrator, so security reports are taken seriously.

## Supported versions

Only the [latest release](https://github.com/Samuel3740/bootbox/releases/latest) receives security fixes.

## Report a vulnerability

**Do not open a public issue.** Report it privately on GitHub:

1. Open the repository's **Security** tab.
2. Click [**Report a vulnerability**](https://github.com/Samuel3740/bootbox/security/advisories/new).
3. Describe the problem, the BootBox version, and the steps to reproduce it.

English and Korean are both fine. BootBox is maintained by one person in spare time, so replies may take several days. Please allow time for a fix before sharing details publicly.

## Examples of what to report

- Another program or a standard user can use BootBox to gain administrator rights
- An `apps.json` entry gets past validation and runs an unexpected command
- BootBox shows a tampered or revoked installer as safe
- A published setup file does not match its checksum

## Not covered here

- Vulnerabilities in the apps that BootBox installs. Report those to their publishers.
- SmartScreen or Smart App Control warnings. BootBox is [not code-signed yet](CODE_SIGNING.md).

# Security policy

Abbrevo installs a system-wide keyboard hook, so security matters.

## Design guarantees
- No telemetry or analytics. The only network code is the optional updater in `src/Abbrevo/Win/Updater.cs`; CI fails
  any build that uses network APIs anywhere else. The updater is off by default. When turned on (or when you press
  *Check now*) it asks `api.github.com` for the latest release of this repository, over HTTPS, sending only a generic
  user agent. It downloads the installer only after you agree, only from GitHub hosts, checks it against the release's
  `SHA256SUMS.txt`, and asks again before running it. Builds are not code-signed yet, so an update is only as trustworthy
  as this repository's releases. Administrators can turn update checks off for everyone with the registry value
  `HKLM\Software\Policies\Abbrevo` `DisableUpdates` = 1 (DWORD).
- Keystrokes are kept only in a 64-character in-memory buffer used for matching. They are never logged or written to disk.
- The buffer is cleared on mouse clicks, window switches, navigation keys and shortcuts.
- Abbrevo never tracks keys in excluded apps (password managers by default) or in its own windows.
- Snippets can be encrypted at rest with Windows DPAPI (current user).
- Clipboard pastes are marked to stay out of clipboard history, cloud clipboard and clipboard managers.
- Clipboard history is local and per user. It skips content apps mark as private (password managers, Windows clipboard-history flags), excluded apps, and text that looks like a password or key. It is kept in memory unless *remember after restart* is on, and then it is DPAPI-encrypted.
- Runs without admin rights.

## Reporting a vulnerability
Please use GitHub's **private vulnerability reporting** (Security tab → *Report a vulnerability*) rather than a public issue. Expect a reply within a week.

# Security policy

Abbrevo installs a system-wide keyboard hook, so security matters.

## Design guarantees
- No network code, telemetry, analytics or auto-update. CI checks that nothing references `System.Net`.
- Keystrokes are kept only in a 64-character in-memory buffer used for matching. They are never logged or written to disk.
- The buffer is cleared on mouse clicks, window switches, navigation keys and shortcuts.
- Abbrevo never tracks keys in excluded apps (password managers by default) or in its own windows.
- Snippets can be encrypted at rest with Windows DPAPI (current user).
- Clipboard pastes are marked to stay out of clipboard history, cloud clipboard and clipboard managers.
- Clipboard history is local and per user. It skips content apps mark as private (password managers, Windows clipboard-history flags), excluded apps, and text that looks like a password or key. It is kept in memory unless *remember after restart* is on, and then it is DPAPI-encrypted.
- Runs without admin rights.

## Reporting a vulnerability
Please use GitHub's **private vulnerability reporting** (Security tab → *Report a vulnerability*) rather than a public issue. Expect a reply within a week.

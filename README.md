<p align="center"><img src="assets/abbrevo.png" width="96" alt="Abbrevo icon"></p>

# Abbrevo

A lightweight, private **text expander and clipboard manager for Windows**. Type a short abbreviation and Abbrevo replaces it with your snippet: phrases, signatures, dates, templates, wrapped clipboard text. Press a hotkey to search and paste anything you copied earlier.

- Tiny: one ~200 KB `.exe` (or a standalone build that needs no .NET install)
- Fast: native Windows keyboard hook on its own thread
- Private: no network, no telemetry, optional encryption
- Free for personal and other noncommercial use; source available ([license](LICENSE.md))

## Install
Download from **Releases**:
- `Abbrevo-<version>-setup.exe` (recommended): asks whether to install **just for you** (no admin rights,
  `%LOCALAPPDATA%\Programs\Abbrevo`) or **for everyone** on the PC (Program Files, needs admin), lets you pick the folder,
  and adds Start menu and optional desktop shortcuts and start-with-Windows for that same choice. Running a newer setup
  upgrades in place: it closes Abbrevo, keeps your folder, choices, snippets and settings, and starts it again.
  Uninstall from Windows Settings → Apps; your snippets stay in `%APPDATA%\Abbrevo`.
- `Abbrevo-win-x64.zip`: small portable exe, needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64)
- `Abbrevo-win-x64-standalone.zip`: larger portable exe, needs nothing else

**Portable mode**: put an empty file named `portable` next to `Abbrevo.exe` (e.g. on a USB stick) and all data and
backups are kept in `Data` and `Backups` folders beside it instead of your Windows profile.

From a zip: unzip and run `Abbrevo.exe`. The quill icon appears in the tray; double-click it to manage snippets.
Windows SmartScreen may warn because the exe isn't code-signed: *More info → Run anyway*. Check the download against `SHA256SUMS.txt`.

## Use
Type an abbreviation, then an ending key (space, Enter, Tab, `. , ; : ! ? ) ] } ' "`).
**Instant** snippets expand as soon as the last character is typed (good for `;sig`-style triggers).
**Wizard…** walks you through building a snippet with a live preview.

| Variable | Result |
|---|---|
| `{date}` `{time}` `{datetime}` | Current date/time (system format) |
| `{date:yyyy-MM-dd}` `{time:HH:mm}` | Custom [.NET date/time format](https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings) |
| `{clipboard}` | Clipboard text |
| `{cursor}` | Where the caret ends up |
| `{enter}` `{tab}` | Enter / Tab key |
| `{date+3d}` `{date-1w:dd/MM}` `{time+2h}` | Date maths: `min` `h` `d` `w` `m` `y` |
| `{date@mon}` … `{date@sun}`, `{date@som}` `{date@eom}` | Next weekday, start/end of month |
| `{input:Name}` `{input:Name=default}` `{text:Message}` | Ask for text before expanding (fill-in form) |
| `{choice:Size=S/M/L}` `{check:Urgent=URGENT: }` `{pickdate:Due=d MMM}` | List, tick box, date picker |
| `{key:Ctrl+S}` `{key:Down 3}` `{delay:500}` `{delay:2s}` | Press keys, pause (typed, never pasted) |
| `{snippet:sig}` | Insert another snippet (nested up to 5 deep) |
| `{calc:12*3+1}` `{calc:100/3\|0.00}` | Calculator: `+ - * / % ^ ( )`, optional format |
| `{random:1-100}` `{random:yes\|no\|maybe}` | Random number or pick |
| `{open:https://example.com}` `{run:notepad.exe\|notes.txt}` | Open a web page, file, folder or program (asks first) |
| `{{` | Literal `{` |

**Same abbreviation twice?** You pick which one with 1–9 when you type it.
**More options** per snippet: keep the space/punctuation, expand inside words, keep the abbreviation,
match your capitals (`brb` / `Brb` / `BRB`), ask before expanding, plain text (no variables).

**Folders** group snippets (`Work/Email`). Turn a whole folder off, or limit it to some apps, under ⋯ → Folders.
**Works in** limits a snippet to (or away from) apps by process name or a word in the window title
(e.g. `outlook`, `Gmail`), so one abbreviation can mean different things in different apps.

**Search and insert** (Ctrl+Alt+Space by default): a searchable list of the snippets that work in the current app.

**Formatted snippets**: switch on *Formatted* above the text for bold, italic, underline, colours, bullets and links.
They are pasted with formatting (plain text where the app doesn't support it); variables and fill-in fields still work.

**Hotkey per snippet** (More options): insert a snippet from any app with its own key combo.

**Tidy up**: the folder filter has *Most used*, *Not used in 90 days* and *Duplicates*. Usage counts stay on this PC.

**Undo mistakes**: deleted snippets go to the recycle bin for 30 days, and the last 10 versions of each snippet are kept
(⋯ → Recycle bin / Version history).

**Team library** (Settings): point Abbrevo at a shared read-only CSV/TXT/JSON file, e.g. on a network share.
Team snippets are marked "team", reload when the file changes, and your own snippet with the same abbreviation wins.

**Suggestions** (Settings, off by default): when you type the same sentence 3 times, Abbrevo offers to make it a snippet.
Typed text is held only in memory and never saved.

**Typing helpers** (Settings, all off by default): fix about 150 common typos (`teh` → `the`, keeps your capitals),
and finish long words you've typed before (a small hint shows the word; press Tab to accept, changeable under Shortcuts).

**Launching** (`{open:…}`, `{run:…}`): Abbrevo always asks before opening anything, showing exactly what will open.
Tick *Don't ask again* to trust that snippet; changing what it opens asks again.

**Import / export** under ⋯: CSV, JSON, or a text file with one `abbreviation<Tab>text` (or `abbr = text`) per line.
Print or save the list as a web page.

Each snippet has an on/off switch in the list (or select it and press Space) so you can disable it without deleting it.

Tray menu: Snippets, Clipboard history, Insert snippet, Pause, Open data folder, Exit.

## Clipboard manager
Abbrevo keeps a history of text you copy. Press **Ctrl+Alt+V** (configurable) in any app to open the picker:

| Key | Action |
|---|---|
| Type | Search |
| Enter / click | Paste into the app you were using |
| Ctrl+1 … Ctrl+9 | Paste that item |
| Ctrl+P | Pin / unpin (pinned items never age out) |
| Ctrl+Delete | Remove |
| Esc | Close |

(Default keys shown; quick paste, pin and remove can be changed.) Each item is tagged *link*, *email*, *path* or *number*;
search `link:` or `email:` to filter. **Save as snippet…** turns a clip into a snippet.
**Ctrl+Alt+Shift+V** pastes the clipboard as plain text in any app.

## Shortcuts
Settings → Shortcuts: click a shortcut and press the new keys, turn it off, or reset it. Abbrevo warns about clashes.
Global (work in any app): clipboard picker, search and insert, pause/resume, open the window (last two off by default).
In-app: save, new, search, toggle, delete, and the clipboard picker keys.

The Clipboard tab shows the full history with a preview, plus options: keep history on/off, how many items, skip passwords and keys, and *remember after restart* (off by default; when on, the history is stored encrypted with DPAPI).

Never recorded: copies from password managers and other apps that mark content as private (Windows clipboard-history flags), copies in excluded apps, and (by default) text that looks like a password or API key. Pause in the tray menu also pauses clipboard history.

## Backups
Settings → Backup: automatic backups **after every change** (default), **daily** or **weekly** to `Documents\Abbrevo Backups` or any folder you choose (e.g. a synced OneDrive folder). The newest 30 are kept. You can also back up now, or restore from a backup; your current snippets are backed up before a restore.

## Security & privacy
See [SECURITY.md](SECURITY.md). In short: no network code; keystrokes only live in a 64-character in-memory buffer; snippets in `%APPDATA%\Abbrevo` with optional DPAPI encryption; password managers excluded by default; clipboard pastes kept out of clipboard history. Like any non-admin app, Abbrevo can't type into windows running as administrator.

## Shared PCs, Terminal Server, Citrix
Abbrevo is per-user and per-session, so it works on shared PCs and Remote Desktop Services hosts:
- Each signed-in user runs their own copy (one per session); users never see each other's snippets.
- Snippets, settings and window layout live in the user's `%APPDATA%\Abbrevo` (roams with roaming profiles / FSLogix). DPAPI encryption also follows the user.
- Backups go to the user's own Documents folder by default. Avoid pointing them at a shared folder unless encryption is on.
- No services or drivers. Admins can run the setup **for everyone** (Program Files, Start menu for all users, optional start-with-Windows for everyone via `HKLM\...\Run`), or place `Abbrevo.exe` in any read-only folder; it never writes next to the exe (unless portable mode is on). Without that, each user ticks *Start with Windows* (per-user `HKCU\...\Run`).
- Works inside an RDP/Citrix session. Install it on the machine where you type into the apps (the remote host for published desktops; on your local PC it would only expand into local apps).

## Command-line terminals
Expansion works in Windows Terminal, PowerShell, Command Prompt and WSL consoles. Tips: `{enter}` runs the command, so leave it out of snippets you want to review first. Terminals running as administrator can only be reached if Abbrevo also runs as administrator.

## Troubleshooting
- **Characters missing or out of order** in some apps: raise *Delay between typed keys* in Settings.
- **Nothing expands**: check the tray icon isn't grey (paused) and the app isn't in the excluded list.

## Build
```
dotnet build Abbrevo.sln
dotnet test Abbrevo.sln
dotnet publish src/Abbrevo -c Release -o out
```
Works with the .NET 8 SDK on Windows or Linux. Tagging `vX.Y.Z` builds and publishes a GitHub release via Actions.

## Layout
- `src/Abbrevo/Core`: platform-neutral matcher, variables, storage, backups (unit-tested)
- `src/Abbrevo/Win`: keyboard/mouse hooks, SendInput, DPAPI, autostart
- `src/Abbrevo/UI`: tray, snippet manager, wizard
- `assets`: icons

## License
[PolyForm Noncommercial 1.0.0](LICENSE.md). Free for personal and noncommercial use, and you may read, modify and share the code for those purposes.
**Commercial use requires permission**: see [COMMERCIAL.md](COMMERCIAL.md).

Abbrevo is *source-available*, not OSI "open source", because it restricts commercial use.

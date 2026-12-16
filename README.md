<p align="center"><img src="assets/abbrevo.png" width="96" alt="Abbrevo icon"></p>

<h1 align="center">Abbrevo</h1>

<p align="center">
<b>Type less. Abbrevo turns short abbreviations into full text, anywhere in Windows.</b><br>
Free for personal use · Private (works offline, collects nothing) · Small and fast
</p>

<p align="center">
<a href="https://github.com/rahuman/Abbrevo/releases/latest"><b>⬇ Download the latest version</b></a>
</p>

---

## What it does

You type `brb` and it becomes **be right back**. You type `;addr` and your full address appears.
It works in any app: email, Word, browsers, chat, forms, terminals.

Abbrevo also remembers what you copy, so you can paste something from earlier with **Ctrl+Alt+V**.

## Get started

1. **[Download the latest version](https://github.com/rahuman/Abbrevo/releases/latest)**. Pick `Abbrevo-…-setup.exe`.
2. Run it. Choose **Just me** (no admin needed) or **Everyone on this PC**.
   If Windows shows "Windows protected your PC", click **More info → Run anyway**. This appears because the app isn't code-signed yet.
3. Look for the quill icon in the system tray (bottom right). **Double-click it** to open Abbrevo.
4. Click **+** to add a snippet: an abbreviation (e.g. `;sig`) and the text it becomes. Click **Save**.
5. Type your abbreviation in any app, then press space. Done.

To update, run the newer setup, or turn on **Settings → Updates** and Abbrevo will offer new versions itself
(off by default; it always asks first). Your snippets and settings are kept.

<details>
<summary>Other downloads (no installer)</summary>

- `Abbrevo-win-x64-standalone.zip`: unzip and run `Abbrevo.exe`. Needs nothing else.
- `Abbrevo-win-x64.zip`: smaller, but needs the free [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).
- **Portable (USB stick):** unzip, then create an empty file called `portable` next to `Abbrevo.exe`.
  Everything is then saved beside the app instead of on the PC.

Each release has a `SHA256SUMS.txt` file so you can check your download.
</details>

## Everyday use

| To… | Do this |
|---|---|
| Expand a snippet | Type the abbreviation, then space, Enter or punctuation |
| Expand without pressing space | Turn on **Instant** for that snippet (good for `;sig` style) |
| Find a snippet you forgot | Press **Ctrl+Alt+Space** and search |
| Paste something you copied earlier | Press **Ctrl+Alt+V**, pick it, press Enter |
| Paste without formatting | Press **Ctrl+Alt+Shift+V** |
| Pause Abbrevo | Right-click the tray icon → **Pause** |
| Build a snippet step by step | Click the wizard button under the list |

All shortcuts can be changed in **Settings → Shortcuts**.

## Make snippets smarter

Put these in a snippet's text. The **Insert variable** menu adds them for you.

| Write | You get |
|---|---|
| `{date}` `{time}` | Today's date or the time |
| `{date:dd/MM/yyyy}` | The date in your own [format](https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings) |
| `{date+3d}` `{date+1w}` `{date@mon}` `{date@eom}` | 3 days from now, next week, next Monday, end of month |
| `{clipboard}` | Whatever you last copied |
| `{cursor}` | Where the cursor ends up afterwards |
| `{enter}` `{tab}` | A new line or a Tab |
| `{input:Name}` | Asks you for a name before inserting |
| `{choice:Size=S/M/L}` `{check:Urgent=URGENT }` `{pickdate:Due}` | Asks you to pick from a list, tick a box, or choose a date |
| `{snippet:sig}` | Another snippet inside this one |
| `{calc:12*3}` `{random:1-100}` | A calculation, or a random number |
| `{key:Ctrl+S}` `{delay:500}` | Presses keys, or waits half a second |
| `{open:https://example.com}` | Opens a website, file, folder or program (always asks first) |
| `{{` | A plain `{` |

**Formatted text:** turn on **Formatted** above the text box for bold, italic, colours and bullets.

## Organise

- **Folders:** type a folder name on a snippet (e.g. `Work` or `Work/Email`). Turn a whole folder off under **⋯ → Folders**.
- **Only in some apps:** set **Works in** so a snippet only works in, say, Outlook, or everywhere except it.
- **Same abbreviation twice:** Abbrevo asks which one you want.
- **On/off switch:** every snippet has one in the list, so you can disable it without deleting it.
- **Hotkey per snippet:** under **More options**.
- **Tidy up:** the filter above the list shows *Most used*, *Not used in 90 days* and *Duplicates*.
- **Oops:** deleted snippets wait in **⋯ → Recycle bin** for 30 days. **⋯ → Version history** brings back earlier wording.
- **Import / export / print:** under **⋯**. Works with CSV, JSON or a simple text file.

## Optional helpers

All off until you turn them on in **Settings**:

- **Fix typos:** about 150 common mistakes (`teh` → `the`), keeping your capitals.
- **Finish words:** after you've typed a long word twice, a small hint offers it. Press Tab to accept.
- **Snippet suggestions:** if you type the same sentence 3 times, Abbrevo offers to save it.
- **Team library:** point everyone at one shared snippet file (e.g. on a network drive). It's read-only, and your own snippets win.

## Your privacy

- **Offline by default.** Abbrevo never goes online unless you turn on update checks (Settings → Updates). Even then it
  only asks GitHub for the latest version number, and downloads an update only after you say yes. Nothing you type is ever sent.
- **Nothing is recorded.** It only remembers the last few characters you typed (in memory) to spot abbreviations.
- **Passwords are skipped.** Password managers are ignored, and copied text that looks like a password isn't kept.
- **Your data stays yours.** Snippets are saved in your Windows profile. In Settings → General you can lock them
  to **your Windows account** (nothing to remember) or a **master password** (AES-256; works on any PC, e.g. with
  portable mode, but can't be recovered if forgotten). Backups and the saved clipboard are locked the same way.
- **Automatic backups** go to `Documents\Abbrevo Backups` after every change (or daily or weekly).

Details: [SECURITY.md](SECURITY.md).

## For IT: shared PCs, Terminal Server, Citrix

- Install with **Everyone on this PC**. Each person who signs in gets their own snippets and settings.
- Data lives in each user's `%APPDATA%\Abbrevo`, so it roams with roaming profiles and FSLogix.
- The installer can set Abbrevo to start for everyone. Silent install: `Abbrevo-…-setup.exe /VERYSILENT /ALLUSERS`.
- Upgrades happen in place. Running the newer setup closes Abbrevo and keeps everyone's data.
- Install it where people type, which for remote desktops is the remote server.
- Like any normal app, Abbrevo can't type into programs running as administrator.
- To stop update checks for everyone, set `HKLM\Software\Policies\Abbrevo` → `DisableUpdates` = 1 (DWORD).

## Something not working?

- **Letters go missing or arrive in the wrong order** in one app: slow down typing with **Typing speed** in the tray menu, or set the exact delay (0 to 200 ms) in Settings → Typing.
- **Nothing expands:** check the tray icon isn't grey (paused), and the app isn't listed under Settings → General → excluded apps.
- **A hotkey does nothing:** another app may own it. Settings → Shortcuts shows a warning; pick a different key.
- Still stuck? [Open an issue](https://github.com/rahuman/Abbrevo/issues).

## For developers

```
dotnet build Abbrevo.sln
dotnet test Abbrevo.sln
dotnet publish src/Abbrevo -c Release -o out
```

Needs the .NET 8 SDK (Windows or Linux). Code layout:
`src/Abbrevo/Core` is the tested, platform-neutral logic; `Win` holds the Windows keyboard and clipboard code;
`UI` holds the windows; `installer` holds the Inno Setup script. Publishing a `vX.Y.Z` release on GitHub builds the
installer and zips automatically. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Free for personal and other non-commercial use ([PolyForm Noncommercial 1.0.0](LICENSE.md)).
**Using it in a business needs permission.** See [COMMERCIAL.md](COMMERCIAL.md) for how to ask.

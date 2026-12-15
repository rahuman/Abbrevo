# Contributing

1. Install the .NET 8 SDK.
2. `dotnet build Abbrevo.sln` and `dotnet test Abbrevo.sln` (tests run on Windows, macOS or Linux).
3. Keep `src/Abbrevo/Core` free of Win32/WinForms so it stays unit-testable. Add tests for any logic you change.
4. Do not add network access, telemetry or new dependencies without discussing it in an issue first. All network code
   stays in `src/Abbrevo/Win/Updater.cs`; CI rejects it anywhere else.

Bug reports: say which app you were typing in, your keyboard layout, and the snippet that misbehaved.

## Licensing of contributions
Abbrevo is licensed under PolyForm Noncommercial 1.0.0, and the author also offers commercial licenses (see COMMERCIAL.md).
By submitting a pull request you agree that your contribution is licensed to the project under the same terms, and that the author may also license it commercially as part of Abbrevo.

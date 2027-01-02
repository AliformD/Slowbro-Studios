# Slowbro Studios launcher source

This C# code was recovered from the published 0.1.2 app, because the original source could not be found.
The original comments are gone, and some variable names were invented by the recovery tool.

- `SelfUpdate.cs` is new. It finds, tests and installs launcher updates.
- `Studio.cs` has small changes: the update button, the restart, and the safety checks at startup.
- `tests` checks the update rules. Run `dotnet run --project tests -- tests/releases-sample.json`.
- Build with the .NET 11 SDK. `dotnet publish "Slowbro Studios.csproj" -c Release` makes the single `.exe`. The settings it needs are in the project file.

- `windows-tests` runs a real update on Windows: it swaps the files while the old launcher is open, then checks the restart, the saves and the way back.
- `.github/workflows/launcher.yml` runs all the tests and builds the ZIP for every pull request that changes this folder. It never publishes a release.

Discover (changed after 0.1.2):

- `Listing.cs` is one game from catalog.json. `Releases.cs` picks the newest release from that game's own repository. `Project.cs` downloads and installs it.
- Set `Owner` for repositories outside AliformD. Together, `Owner` and `Id` identify the existing installation. Put the cover in `Backdrops/<Id>.png`. A player's custom image takes priority.
- Betas count, and the newest release must have a ZIP attached. `Tag`, `Version`, `Sha256` and `Notes` in catalog.json are only read by launcher 0.1.2 and older.
- `discover-tests` checks this. Copy catalog.json into an empty folder and run the built tests from there. Add `live` to also install every game from GitHub.

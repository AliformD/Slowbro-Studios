# Slowbro Studios

A portable game library for Windows x64.

[Download Slowbro Studios for Windows](https://github.com/AliformD/Slowbro-Studios/releases/latest/download/Slowbro-Studios-Windows-x64.zip)

1. Choose **Extract all** and pick a writable folder you want to keep.
2. Open **Slowbro Studios.exe**. The app is unsigned, so Windows may show a warning. Verify the source before opening it.
3. Select a game in **Discover**, choose **Install**, then **Play**. Browser games use Microsoft Edge and run on localhost. You do not need GitHub, Git or a developer account for catalog games.

## Managing games

**Library** contains your installations and personal shortcuts. Use **Add game** to add a Steam or Battle.net game, a local program, a folder with a launch command, or a public GitHub project. Only add software and commands you trust. Third-party projects may require their own development tools.

Use the **folder button** beside Play to open the active project directory in File Explorer.

- **… → Remove from library** stops update checks and keeps the files. Choose **Settings → Restore removed project** to bring it back. External shortcuts can be removed and added again.
- **… → Move installation** moves a managed game and its versions to a new parent folder. Close the game and outside tools first. The launcher keeps backup and location records in Saves. Steam and Battle.net manage their own game locations.
- **… → Uninstall** requests removal of the whole managed installation through the Windows Recycle Bin. Windows may permanently delete large folders. Back up important files first. The launcher keeps recognized save backups in Saves.

**Check for updates** refreshes the catalog and checks installed games. To allow automatic game updates, enable them in Settings and select the games you trust. Close running games before updating. Steam and Battle.net manage their own updates.

The launcher keeps games, settings and recognized saves beside the executable. Keep the entire folder together. Save locations vary by game. Keep separate backups of important progress. To update the launcher itself, close it and extract the new launcher ZIP over the same folder.

## About the catalog

This repository distributes the launcher and approved playable builds. New catalog entries appear after a refresh. Coming soon means there is no playable download yet. Game packages are checked against the SHA-256 values in [catalog.json](catalog.json) before installation.

For the launcher, use the Windows ZIP linked above. GitHub's automatic source archives contain the source code, not a playable app.

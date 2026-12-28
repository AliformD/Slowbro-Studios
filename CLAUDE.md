# Rules for changing Slowbro Studios

People's installed launchers read this repository directly, so a mistake here reaches them.

## What reaches people, and when

- **`catalog.json` on `main`** reaches every launcher at its next refresh. Treat merging it as publishing.
- **A launcher release** (tag `v0.1.2`) changes the launcher itself. Pushing code or merging a pull request does not.
- Launcher 0.1.2 and older cannot update themselves. People extract the new ZIP over their old folder.

## Never touch people's files

The launcher keeps these beside its `.exe`. They belong to the player:

- `Library/` and `Saves/`
- `studio-settings.json`, `favorites.txt` and `catalog.cache.json`

A launcher ZIP must never contain any of them, because extracting it would overwrite the player's copy.
It may contain only `Slowbro Studios.exe`, `catalog.json` and `Backdrops/*.png`, inside one `Slowbro Studios` folder.
Never rename or move the player's files, or change their format, without code that still reads the old version.

## Releasing the launcher

- Tag it `v` plus three numbers, always higher than the last one, such as `v0.1.3`. The app's own version must match.
- Name the file exactly `Slowbro-Studios-Windows-x64.zip`. The README download link depends on it.
- Test on Windows first, by extracting over a copy of an older install that has a game and a save. Check both survive.
- Do not delete the previous release. It is the way back if the new one is bad.
- Do not replace the file in a published release. Publish a higher version.

## Releasing a game

- Always mark a game release as a **pre-release**. Otherwise GitHub can treat it as "latest", and the launcher download link in the README breaks.
- Use a new tag for each build. Name the file `<Id>.zip`, using the game's `Id` from `catalog.json`.
- Upload the release first. Then update `Tag`, `Version`, `Sha256` and `Notes` in `catalog.json` together.
- Add 1 to `Revision` every time `catalog.json` changes. Launchers ignore a catalog whose number has not gone up.
- Do not change a game's `Id`. The launcher uses it to find the installed game and its saves.

# Rules for changing Slowbro Studios

People's installed launchers read this repository directly, so a mistake here reaches them.

## What reaches people, and when

- **`catalog.json` on `main`** reaches every launcher at its next refresh. Treat merging it as publishing.
- **A game release** in the game's own repository reaches launcher 0.1.3 and newer at their next update check.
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
- The source is in `launcher/`. The "Launcher" check on GitHub tests it on Windows and builds the ZIP. It must pass first.
- Keep the `--self-check` and `--after-update` options in `Studio.cs`. The launcher people already have uses them to install the next one.
- Test on Windows first, by extracting over a copy of an older install that has a game and a save. Check both survive.
- Do not delete the previous release. It is the way back if the new one is bad.
- Do not replace the file in a published release. Publish a higher version.

## Releasing a game

From launcher 0.1.3, Discover takes each game from the newest release in **that game's own repository**, betas included.

- Publish the release in the game's own repository, with the game ZIP attached. Do not add new game copies here.
- The game's repository must be public. The launcher does not sign in to GitHub.
- The ZIP must contain the file named in the game's `Entry` in `catalog.json`, at the top or inside a folder.
- Attach the ZIP before publishing. If the newest release has no ZIP, the launcher cannot install the game.

## Changing `catalog.json`

- It lists which games Discover recommends. Change it only when a game is added, removed or renamed.
- Add 1 to `Revision` every time. Launchers ignore a catalog whose number has not gone up.
- Do not change a game's `Id`. It is the game's repository name, and the launcher uses it to find the installed game and its saves.

## Keep launcher 0.1.2 working

Launcher 0.1.2 and older still download games from the releases in this repository. Until people have moved to a newer launcher:

- Keep `Tag`, `Version`, `Sha256` and `Notes` in `catalog.json`, and keep the old game releases here.
- Keep those game releases marked as **pre-release**. Otherwise GitHub can treat one as "latest", and the launcher download link in the README breaks.

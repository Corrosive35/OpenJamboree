# OpenJamboree desktop launcher

One file to double-click: `OpenJamboree.exe` on Windows, `OpenJamboree-x86_64.AppImage` on Linux and Steam Deck. It asks
for your base game .nsp, its update .nsp and your prod.keys, builds the game with the project's own setup step, starts it
and keeps itself up to date. Ten languages: the system's, or the one picked
in the window.

Downloads: the [latest release](https://github.com/Corrosive35/OpenJamboree/releases/latest). The Windows file isn't signed, so
SmartScreen may warn the first time (More info, Run anyway).

The game can't be built in advance: it is compiled on the player's PC from their own dump. What is built for every release
is the launcher with that release's package inside.

## How it follows the main project

`.github/workflows/launcher.yml` looks at the latest release of `Fulixts/OpenJamboree` every hour. A release that has no
launcher yet is checked out at its tag, packaged with its own `launcher/make_release.*`, tested and published here as
`launcher-v<upstream version>.<build>`. This repository's branch doesn't have to be synced for that, and a merge conflict
can't hold an update back. It also means the game code always comes from the main project: changes made to it in this fork
are not in the launcher unless `UPSTREAM` in the workflow points here.

Installed launchers look at those releases when they start, offer the new one, check its SHA-256, replace themselves and
rebuild what changed. Saves, settings and the unpacked dump stay.

The .nsp files and prod.keys are only needed once. Upstream's setup step asks for them on every update, but the first setup
unpacked the whole game into `data/dump`, where the built game reads it, and a rebuild needs nothing else. When the files
are gone, `prepare_launcher.py` runs that step on the unpacked data instead, after checking it: the folders and files the
game needs are there, and its code is the one that was set up and one this release supports. Otherwise (damaged or deleted
data, a release that needs a newer update of the game) the launcher asks for the files again.

The launcher reads the package's `recomplauncher.json` (files to ask for, setup command, program to start, settings), so an
upstream change there needs no change here. When something does break, the made-up game test fails, nothing is published
and the workflow is tried again once a day.

## On Linux

A Steam Deck has no compiler and no X11 headers, so the AppImage brings Python, SDL2 and the release's runtime already
built, and downloads the GCC that `tool/get_deps.py` pins. `prepare_launcher.py` makes those two changes around
upstream's `launcher/prepare.py`; everything else in the setup is upstream's. It also escapes the install folder in that
GCC's `specs` file, or linking fails when the folder's name has a space. Needs glibc 2.35 or newer (Ubuntu 22.04).

## Languages

One file per language in `lang/`, named by its language tag: English, French, German, Spanish, Italian, Dutch, Brazilian
Portuguese, Japanese, Korean and Simplified Chinese. All but English and French still need a native speaker's read.

To add one, copy `lang/en.json` to `lang/<tag>.json` (`pl.json`, `zh-Hant.json`), translate the right-hand side and keep the
`{0}` and `{1}`. Nothing else lists the languages. `LanguageName` is the name in the list; `Font` is only needed for a script
Inter doesn't draw. `dotnet test desktop/tests/Unit` then checks the file and that every screen fits the smallest window.

- A text missing from a file shows in English, so a new text only has to go into `en.json` and `Strings.cs`.
- The setup step speaks English. The `Phase...` and `Error...` texts replace the messages `Strings.UpstreamTexts`
  recognizes; any other, and the log under Details, stays in English.
- The game's own language is separate: Esc menu, Game language.

## Where things go

| | Windows | Linux |
| --- | --- | --- |
| Game, dump, saves (can be changed in the launcher) | `%LOCALAPPDATA%\OpenJamboree` | `~/.local/share/OpenJamboree` |
| The launcher's settings (paths and language) | `%LOCALAPPDATA%\OpenJamboree Launcher` | `~/.config/openjamboree-launcher` |

Options: `--play` starts the game right away when it is built (for a Steam shortcut), `--setup --input game=... --input
update=... --input keys=...` does the setup without a window (an update needs no `--input`), `--install-dir` picks the folder,
`--update` installs the newest launcher, if there is one, and opens it.

## Building it

Needs the .NET 10 SDK, Python and git, and a checkout of the release to package:

```
git clone --branch v0.4.18 https://github.com/Fulixts/OpenJamboree.git ../upstream
powershell -ExecutionPolicy Bypass -File desktop/build_windows.ps1 -Source ../upstream -Upstream 0.4.18   # OpenJamboree.exe
desktop/build_appimage.sh ../upstream 0.4.18                                                              # the AppImage
```

Both write to `desktop/out/`. Tests:

- `dotnet test desktop/tests/Unit`: the logic, and the window drawn without a desktop (`SCREENSHOTS=<folder>` keeps the pictures).
- `python desktop/tests/e2e.py --launcher ... --payload desktop/out/payload.zip --fake-extract ...`: the whole setup,
  updates with and without the files, damaged data and a wrong file, on a one-function program made by `tests/FakeExtract`
  in the place of the game. No Nintendo data; the built program is never started.
- `python desktop/tests/update.py --launcher ... --other <any program>`: a copy of the launcher updates itself from a local
  server and starts what it downloaded. It needs the packed launcher: the unit tests can't see what a single-file `.exe` does.

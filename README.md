# Funky Launcher

**Funky Launcher** is a free launcher that installs, runs, updates and repairs FunkyPlay modlists for PC games.
You pick a game, the launcher checks your PC, installs the modlist step by step and starts the game with one
**PLAY** button. Mods live in their own folder, the game folder gets only a few small loader files, and
"Restore clean game" takes them out again.

**Funky Launcher** это бесплатный лаунчер: ставит, запускает, обновляет и чинит сборки модов FunkyPlay для игр на ПК.
Выбираете игру, лаунчер проверяет ПК, ставит сборку по шагам и запускает игру одной кнопкой **«Играть»**. Моды
живут в отдельной папке, в папку игры попадает только несколько маленьких файлов-загрузчиков, а кнопка
«Вернуть чистую игру» убирает их.

## Modlists / Сборки

| Game / Игра | Modlist / Сборка | Game version / Версия игры |
|---|---|---|
| Cyberpunk 2077 + Phantom Liberty | **Neon Nights** | 2.5 |
| Starfield + Shattered Space | **Nova Nights** | 1.16.244 |
| Fallout 4 + all 6 DLC | **Atomic Nights** | 1.11.240 |
| Grand Theft Auto V Enhanced | beta / бета | 1.0.1158.16 |

## Download / Скачать

**[Latest release / последний выпуск](https://github.com/FunkyPlay/FunkyLauncher/releases/latest)**: `FunkyLauncher.exe`, no install needed (.NET is built in).

Support / поддержка: Telegram [@FunkyLauncherBot](https://t.me/FunkyLauncherBot) · News / новости: [@FunkyPlayTV](https://t.me/FunkyPlayTV)

## What it does

- Checks the PC: the game (Steam / GOG / Epic), its version and expansions, free space, the Nexus Mods login.
- Starfield and Fallout 4: the modlist is a list of Nexus Mods files with checksums. The launcher downloads each file from its author's Nexus Mods page under your own Nexus login (with the official `wabbajack-cli` for Premium accounts, through the built-in browser for free accounts), checks it and builds the modlist in a Mod Organizer 2 folder. Nothing is re-uploaded.
- Cyberpunk 2077: the modlist is installed from a `.wabbajack` file with the official [Wabbajack](https://github.com/wabbajack-tools/wabbajack), downloaded from its GitHub releases; mods also come from their authors' Nexus Mods pages.
- Free Nexus accounts: a built-in browser opens each mod page, and the launcher saves the file you download.
- GTA V (beta): mods go straight into the game folder; every file the launcher writes or replaces is listed and backed up, so "Restore clean game" puts the folder back exactly.
- You choose: turn single mods of the modlist on or off, pick the graphics level for your PC, see the keys and settings of the mods ("How to play").
- Starts the game with one **PLAY** button, watches for crashes and offers repair or going back to the previous modlist version.
- Russian and English.

## Privacy / Конфиденциальность

The launcher collects no personal data and has no telemetry. It goes online only for: GitHub (the modlist catalog,
launcher updates, Mod Organizer 2 and Wabbajack downloads), Telegram (public news of @FunkyPlayTV), and, when you
install or log in, Nexus Mods. News and catalog updates can be turned off in **Settings**. Details: **[PRIVACY.md](PRIVACY.md)**.

Лаунчер не собирает личные данные и не отправляет статистику. Подробности в [PRIVACY.md](PRIVACY.md).

## Uninstall / Удаление

The launcher has no installer and does not change Windows settings.

1. In the launcher: Library → **Restore clean game** for each game (takes the mod loaders out of the game folder).
2. Delete `FunkyLauncher.exe`.
3. Delete the modlist folders (by default `C:\Games\NeonNights`, `C:\Games\FunkyPlay-Starfield`, `C:\Games\FunkyPlay-Fallout4`).
4. Delete the launcher data: `%LOCALAPPDATA%\FunkyLauncher` (settings, built-in browser profile, Wabbajack copy).
5. Optional: Wabbajack's own data `%LOCALAPPDATA%\Wabbajack` (its Nexus login).

Удаление: в лаунчере «Библиотека» → «Вернуть чистую игру» для каждой игры (убирает загрузчики из папки игры),
затем удалите `FunkyLauncher.exe`, папки сборок (по умолчанию `C:\Games\NeonNights`, `C:\Games\FunkyPlay-Starfield`,
`C:\Games\FunkyPlay-Fallout4`) и папку `%LOCALAPPDATA%\FunkyLauncher`.

## Code signing policy

We have applied for free code signing by SignPath Foundation. Once approved, Windows releases are signed:
*Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).*

- Only `FunkyLauncher.exe` built from this repository by GitHub Actions ([workflow](.github/workflows/release.yml)) is signed. Wabbajack, Mod Organizer 2 and mods are not signed by us: they come from their own authors.
- **Team roles** (members of the [FunkyPlay](https://github.com/FunkyPlay) organization):
  - Committers and reviewers: [Funky (@funkyzayka-maker)](https://github.com/funkyzayka-maker)
  - Approvers (approve every signing request by hand): [Funky (@funkyzayka-maker)](https://github.com/funkyzayka-maker)
- Privacy: see [PRIVACY.md](PRIVACY.md).

## Build

Requires the .NET 10 SDK on Windows.

```
dotnet build src/FunkyLauncher/FunkyLauncher.csproj -c Release
```

Releases are built by [GitHub Actions](.github/workflows/release.yml) from a version tag.

## Contributing / Участие

Outside code contributions (pull requests) are not accepted for now. Found a bug or have an idea? Open an
[issue](https://github.com/FunkyPlay/FunkyLauncher/issues) or write to [@FunkyLauncherBot](https://t.me/FunkyLauncherBot).

Правки кода со стороны (pull requests) пока не принимаются. Нашли ошибку или есть идея? Откройте
[issue](https://github.com/FunkyPlay/FunkyLauncher/issues) или напишите в [@FunkyLauncherBot](https://t.me/FunkyLauncherBot).

## Disclaimer / Отказ от связи

Funky Launcher is an independent, unofficial app. It is not affiliated with or endorsed by any game publisher or
developer, Nexus Mods or Wabbajack. All game names and trademarks belong to their respective owners. Mods belong to
their authors and are downloaded from their own pages.

Funky Launcher это независимая неофициальная программа. Она не связана с издателями и разработчиками игр, с Nexus Mods
и Wabbajack и не одобрена ими. Названия игр и товарные знаки принадлежат их владельцам. Моды принадлежат их авторам
и скачиваются с их страниц.

## License

GPL-3.0-or-later, see [LICENSE](LICENSE). Third-party components: [licenses/THIRD-PARTY-NOTICES.txt](licenses/THIRD-PARTY-NOTICES.txt). FunkyPatcher (src/FunkyPatcher, uses Mutagen) is a separate GPL-3.0 program run as its own process. The names “Funky Launcher”, “FunkyPlay”, “Neon Nights”, “Nova Nights” and “Atomic Nights” are not covered by the license.

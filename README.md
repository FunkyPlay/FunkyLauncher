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
| Cyberpunk 2077 + Phantom Liberty | **Runner Nights** | 2.51 |
| Starfield + Shattered Space | **Nova Nights** | 1.16.244 |
| Fallout 4 + all 6 DLC | **Atomic Nights** | 1.11.240 |
| Grand Theft Auto V Enhanced | Funky's modlist / Сборка Funky | 1.0.1158.16 |

## Download / Скачать

**[Latest release / последний выпуск](https://github.com/FunkyPlay/FunkyLauncher/releases/latest)**: `FunkyLauncher.exe`, no install needed (.NET is built in).

Support / поддержка: Telegram [@FunkyLauncherBot](https://t.me/FunkyLauncherBot) · News / новости: [@FunkyPlayTV](https://t.me/FunkyPlayTV)

## What it does

- Checks the PC: the game (Steam / GOG / Epic), its version and expansions, free space, the Nexus Mods login.
- Starfield, Fallout 4 and Runner Nights: the modlist is a list of files with checksums. Most mods are downloaded from their authors' pages, mainly on Nexus Mods; the rest, including my own, come with the launcher. Files from Nexus are downloaded under your own Nexus login (with the official `wabbajack-cli` for Premium accounts, through the built-in browser for free accounts), checked, and the modlist is built in a Mod Organizer 2 folder.
- Cyberpunk 2077 (Neon Nights): the modlist is installed from a `.wabbajack` file with the official [Wabbajack](https://github.com/wabbajack-tools/wabbajack), downloaded from its GitHub releases; mods also come from their authors' Nexus Mods pages.
- Free Nexus accounts: a built-in browser opens each mod page, and the launcher saves the file you download.
- GTA V: mods go straight into the game folder; every file the launcher writes or replaces is listed and backed up, so "Restore clean game" puts the folder back exactly.
- You choose: turn single mods of the modlist on or off, see the keys and settings of the mods ("How to play").
- "Match to my PC": on the first card of a modlist page, "Recommended", the launcher checks your hardware and picks the mods. You turn on the rest yourself as your game allows.
- Starts the game with one **PLAY** button, watches for crashes and offers repair or going back to the previous modlist version.
- Russian and English.

## Privacy / Конфиденциальность

The launcher collects no name, email or accounts. Statistics are not sent until you allow it: it sends them without your name or email, and you can switch them off in **Settings**. On start it goes online for GitHub (the modlist catalog, a new launcher version) and our site funkylauncher.com (the news). When you install or log in, it uses GitHub and Nexus Mods. Our server is contacted when you use an online feature (support, “Report a flaw”, voting, “Mod authors”) and, if you allowed it, for statistics. Measurements for matching mods to PCs are a separate choice: while you play, the launcher measures the load on your PC, and after the game it sends one summary (the load, your hardware group, mod details and whether the game crashed) only if you allowed it. No name, email or files. You can turn it off in **Settings**. News and catalog updates can be turned off in **Settings**. Details: **[PRIVACY.md](PRIVACY.md)**.

Лаунчер не собирает имя, почту и аккаунты. Пока не разрешишь, статистика не отправляется; выключить её можно в «Настройках». Замеры для подбора модов разрешаются отдельно: пока ты играешь, лаунчер замеряет нагрузку на компьютер, а после игры отправляет один итог (нагрузку, группу железа, сведения о модах и был ли вылет), только если ты разрешил. Без имени, почты и файлов. Выключить можно в «Настройках». Подробности в [PRIVACY.md](PRIVACY.md).

## Uninstall / Удаление

The launcher has no installer and does not change Windows settings.

1. In the launcher: Library → **Restore clean game** for each game (takes the mod loaders out of the game folder).
2. Delete `FunkyLauncher.exe`.
3. Delete the modlist folders (by default `C:\Games\NeonNights`, `C:\Games\RunnerNights`, `C:\Games\FunkyPlay-Starfield`, `C:\Games\FunkyPlay-Fallout4`, `C:\Games\FunkyPlay-GTA5`).
4. Delete the launcher data: `%LOCALAPPDATA%\FunkyLauncher` (settings, built-in browser profile, Wabbajack copy).
5. Optional: Wabbajack's own data `%LOCALAPPDATA%\Wabbajack` (its Nexus login).

Удаление: в лаунчере «Библиотека» → «Вернуть чистую игру» для каждой игры (убирает загрузчики из папки игры),
затем удалите `FunkyLauncher.exe`, папки сборок (по умолчанию `C:\Games\NeonNights`, `C:\Games\RunnerNights`, `C:\Games\FunkyPlay-Starfield`,
`C:\Games\FunkyPlay-Fallout4`, `C:\Games\FunkyPlay-GTA5`) и папку `%LOCALAPPDATA%\FunkyLauncher`.

## Code signing

Windows releases are not code signed yet, so Windows may show a warning before the first start. The releases are built from this repository by GitHub Actions ([workflow](.github/workflows/release.yml)), and each exe on the release page has a `.sha256` file to check the download.

Выпуски для Windows пока без подписи, поэтому перед первым запуском Windows может показать предупреждение. Они собираются из этого репозитория через GitHub Actions, рядом с каждым exe лежит файл `.sha256` для проверки.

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

## License

GPL-3.0-or-later, see [LICENSE](LICENSE). Third-party components: [licenses/THIRD-PARTY-NOTICES.txt](licenses/THIRD-PARTY-NOTICES.txt). FunkyPatcher (src/FunkyPatcher, uses Mutagen) is a separate GPL-3.0 program run as its own process. My own FunkyPlay mods are free to use and are not covered by the launcher's GPL-3.0 license.

## Names and logo / Названия и логотип

The code of Funky Launcher is free software under GPL-3.0-or-later. The license does not give you rights to the names FunkyPlay, Funky Launcher, Neon Nights, Runner Nights, Nova Nights and Atomic Nights, or to the Funky Launcher logo.
You can write that your program is based on Funky Launcher and link to funkylauncher.com.
If you publish a changed version, give it its own name and icon and say that FunkyPlay does not make or support it. Do not present it as Funky Launcher or as a release of FunkyPlay.
Questions: support@funkylauncher.com

Код Funky Launcher свободный, лицензия GPL-3.0-or-later. Лицензия не даёт прав на названия FunkyPlay, Funky Launcher, Neon Nights, Runner Nights, Nova Nights, Atomic Nights и на логотип Funky Launcher.
Можно писать, что ваша программа основана на Funky Launcher, и ссылаться на funkylauncher.com.
Если вы выпускаете изменённую версию, дайте ей своё название и значок и напишите, что FunkyPlay её не делает и не поддерживает. Не выдавайте её за Funky Launcher или за выпуск FunkyPlay.
Вопросы: support@funkylauncher.com

An independent, unofficial project. Независимый неофициальный проект.

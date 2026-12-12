// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Developer tool (11.12, the English "Players' chat" opened Telegram: the address came from the catalog and is not seen on
/// the screen): every address the launcher opens for the player, in the current language, with the catalog as loaded.
/// Written by the shots mode as links-&lt;lang&gt;.txt ("where | what | address"). Nothing is opened, clicked or checked online.
/// Where a button's visibility is a simple rule it is computed here; otherwise the line says "условие не вычислено".
/// </summary>
public static class LinkReport
{
    private enum Show { Yes, Hidden, Unknown, Dead }

    private sealed record Row(string Where, string What, string Url, Show State, string Note, bool Download = false);

    public static string Build(Settings s, string catalogWait = "")
    {
        var en = Loc.Lang == "en";
        var nx = AppConfig.NexusEdition;
        var rows = new List<Row>();
        void Add(string where, string what, string url, bool visible, string note = "") => rows.Add(new Row(where, what, url, visible ? Show.Yes : Show.Hidden, note));
        void Maybe(string where, string what, string url, string why) => rows.Add(new Row(where, what, url, Show.Unknown, why));
        void Dead(string where, string what, string url, string why) => rows.Add(new Row(where, what, url, Show.Dead, why));
        void Load(string where, string what, string url, string note = "") => rows.Add(new Row(where, what, url, Show.Yes, note, Download: true));

        // ---- the side column and the top bar (MainWindow)
        Dead("Боковая колонка", "Сайт (кнопка вверху)", SiteLinks.Home, "SiteSide_Click ни к одной кнопке не привязан (кнопка ушла 11.12, сайт теперь значком на Главной)");
        Add("Боковая колонка", en ? "Players' chat" : "Чат игроков", Empty(Catalog.Social.PlayersChat), !nx && Catalog.Social.PlayersChat.StartsWith("https://"),
            "Catalog.Social.playersChat" + (en ? "En" : "Ru"));
        Add("Боковая колонка", "Браузер (встроенное окно лаунчера)", AppConfig.BrowserHome, !nx, "открывается внутри лаунчера");
        Maybe("Встроенный браузер, адресная строка", "Поиск (текст не адресом)", "https://www.google.com/search?q=<текст>", "только если игрок ввёл в адресную строку текст с пробелом или без точки");

        // ---- Home: the header buttons
        Add("Главная, кнопки вверху", "Сайт", SiteLinks.Home, !nx);
        Add("Главная, кнопки вверху", "Telegram", en ? AppConfig.TelegramEnUrl : AppConfig.TelegramUrl, !nx && !(en && Catalog.DiscordOn));
        Add("Главная, кнопки вверху", "Discord", Empty(Catalog.Social.DiscordEn), !nx && en && Catalog.DiscordOn, "Catalog.Social.discordEn");
        Add("Главная, кнопки вверху", "YouTube", Catalog.YouTube, !nx);
        Add("Главная, кнопки вверху", "Instagram", Empty(Catalog.Social.Instagram), !nx && en && Catalog.Social.Instagram.Length > 0);
        Add("Главная, кнопки вверху", "TikTok", Empty(Catalog.Social.TikTok), !nx && en && Catalog.Social.TikTok.Length > 0);
        Add("Главная, кнопки вверху", "GitHub", AppConfig.GitHubUrl + "/tree/" + AppConfig.SourceBranch, !nx);
        // ---- Home: the news block (Russian only)
        var news = !en && !nx;
        Add("Главная, новости", en ? "All news" : "Все новости", en ? Catalog.Community : Catalog.TelegramRu, news);
        Add("Главная, новости", "Подписаться", Catalog.TelegramRu, news);
        Add("Главная, новости", "Карточка поста (адрес из ленты)", "https://t.me/" + AppConfig.TelegramChannel + "/<номер поста>", news && s.LoadNews,
            s.LoadNews ? "" : "новости выключены в настройках");
        Maybe("Главная, полоса обновления", "Обновить (нет данных о выпуске)", LauncherUpdate.DownloadUrl, "видна, только когда вышла новая версия");
        Dead("Главная, плитки", "Видео (плитка)", Catalog.YouTube, "код после return в RenderTiles, плитка не рисуется");
        // ---- Home: "We keep in touch" (the Follow block: only platforms with a mark; Discord has its official mark since 11.12)
        foreach (var (id, name, url) in Views.BrandIcons.Channels())
            Add("Главная, «Будь на связи»", name, Empty(url), !nx && Views.BrandIcons.Has(id), Views.BrandIcons.Has(id) ? "" : "нет значка, на Главной не рисуется");
        Add("Главная, «Будь на связи»", en ? "Website" : "Сайт", SiteLinks.Home, !nx);
        Add("Главная, «Будь на связи»", "GitHub", AppConfig.GitHubUrl, !nx);
        Add("Главная, «Будь на связи»", "Отправить клип (окно согласия → бот)", Views.AboutView.ClipUrl, !nx && Views.AboutView.ClipsOn);
        Add("Главная, «Будь на связи»", "Политика (клипы)", en ? "https://funkylauncher.com/legal.html#clips-en" : "https://funkylauncher.com/legal.html#clips", !nx && Views.AboutView.ClipsOn);

        // ---- About (not in the Nexus version)
        foreach (var (id, name, url) in Views.BrandIcons.Channels())
            Add("О проекте, квест 1", name, Empty(url), !nx && (Views.BrandIcons.Has(id) || id == "discord"));
        Add("О проекте, квест 1", en ? "Website" : "Сайт", SiteLinks.Home, !nx);
        Add("О проекте, квест 1", "GitHub", AppConfig.GitHubUrl, !nx);
        foreach (var (name, url) in Views.AboutView.Rates)
            Add("О проекте, квест 2 «Страница сборки»", name, url, !nx);
        Add("О проекте, квест 3", "Отправить клип (окно согласия → бот)", Views.AboutView.ClipUrl, !nx && Views.AboutView.ClipsOn);
        Add("О проекте, квест 3 «Условия»", "Подробнее: политика", en ? "https://funkylauncher.com/legal.html#clips-en" : "https://funkylauncher.com/legal.html#clips",
            !nx && Views.AboutView.ClipsOn, "видна после нажатия «Условия»");

        // ---- Mod authors (not in the Nexus version)
        Add("Авторы модов", "Политика (для авторов)", SiteLinks.AuthorsPrivacy, !nx);
        Maybe("Авторы модов", "Страница автора", "https://www.nexusmods.com/users/<id автора>", "только у авторов с id из данных сборки");
        Maybe("Авторы модов", "Поддержать (ссылка автора)", "<Boosty / Ko-Fi / Patreon / PayPal от сервера>", "только у проверенных авторов, приходит с сервера, не вычислено");

        // ---- Library: the modlist page
        foreach (var m in Catalog.Items)
            if (SiteLinks.Modlist(m.Title) is { } page)
            {
                Add("Библиотека, «Подробнее» (" + m.Id + ")", "Страница сборки на сайте", page, !nx);
                var installed = m.IsReleased && s.IsInstalled(m);
                Add("Библиотека, «Как установить» (" + m.Id + ")", "Страница сборки на сайте", page, !nx && m.IsReleased && !installed,
                    !m.IsReleased ? "сборка ещё не вышла" : installed ? "сборка установлена" : "");
            }

        // ---- Setup page (the modlist's composition)
        foreach (var m in Catalog.Items)
        {
            if (m.VoiceLink.StartsWith("https://"))
                Maybe("Установка (" + m.Id + ")", "Русская озвучка", m.VoiceLink, "видна, если выбран русский язык сборки (условие не вычислено)");
            try
            {
                if (TranslationService.Spec(m) is { } spec)
                    foreach (var c in spec.Credits.Where(c => c.Url.StartsWith("https://")))
                        Maybe("Установка (" + m.Id + "), русские названия", c.Mod + " · " + c.Author, c.Url, "видна, если выбран русский язык сборки (условие не вычислено)");
                foreach (var (kind, pack) in Addons.Extras(m.Id))
                    foreach (var v in pack.Mods.Where(x => x.Author is { Length: > 0 } && x.Support is { } sup && sup.StartsWith("https://")))
                        Maybe("Установка (" + m.Id + "), пакет " + kind, "Автор " + v.Author, v.Support!, "условие не вычислено (пакет этой версии сборки)");
            }
            catch (Exception e) { Maybe("Установка (" + m.Id + ")", "ошибка чтения пакетов", "-", e.Message); }
        }
        Add("Установка, после установки", "@FunkyPlayTV", Catalog.TelegramRu, !en && !nx);
        Add("Окно «Подпишись» (после первой установки)", "YouTube", Catalog.YouTube, !nx && en);
        Add("Окно «Подпишись» (после первой установки)", "Instagram", Empty(Catalog.Social.Instagram), !nx && en && Catalog.Social.Instagram.Length > 0);
        Add("Окно «Подпишись» (после первой установки)", "Подписаться (Telegram)", Catalog.TelegramRu, !nx && !en);
        Maybe("Установка, ручная загрузка", "Страница файла на Nexus", "https://www.nexusmods.com/<игра>/mods/<id>?tab=files&file_id=<id> (или адрес из списка Wabbajack)", "список строится при установке");
        Maybe("Вход в Nexus (Wabbajack)", "Страница входа", "https://users.nexusmods.com/oauth/authorize?… (из журнала Wabbajack)", "только если Wabbajack сам не открыл браузер");

        // ---- Software page (not in the Nexus version)
        foreach (var x in Catalog.Software)
        {
            var why = x.Id == "funkydiscount" || x.Url == FunkyLauncher.Services.Build.Wishlist.Bot ? "перенесён в Инструменты"
                : en && x.Url.StartsWith("https://t.me/") ? "t.me в EN не показывается"
                : !(x.Langs.Count == 0 || x.Langs.Contains(Loc.Lang)) ? "не для этого языка (langs)"
                : nx ? "нет страницы Программы в версии Nexus" : "";
            Add("Программы", x.Shown, x.Url, why.Length == 0, why);
        }
        Add("Программы, строка внизу", "@FunkyPlayTV", AppConfig.TelegramUrl, !en && !nx);

        // ---- Tools
        Add("Инструменты", en ? "Discounts bot" : "Бот скидок", FunkyLauncher.Services.Build.Wishlist.Bot, !nx && !en);
        Add("Инструменты, режим игры", "Игровой режим Windows", "ms-settings:gaming-gamemode", true);
        Add("Инструменты, режим игры", "Не беспокоить", "ms-settings:notifications", true);
        if (Catalog.Software.FirstOrDefault(x => x.Id == "wiztree") is { } wiz)
            Maybe("Инструменты, проверка ПК", "Открыть " + wiz.Name, wiz.Url, "только если на диске мало места");
        var wishOn = FunkyLauncher.Services.Build.BuildTools.List.Any(t => t.Id == "wish");
        var wishCount = FunkyLauncher.Services.Build.BuildData.Current.Wish.Count;
        Add("Список желаний", en ? "Discounts in Telegram" : "Скидки в Telegram", FunkyLauncher.Services.Build.Wishlist.Bot + "?start=s<steam id>", !en && wishOn && wishCount > 0,
            "у каждой игры из списка (игр в списке: " + wishCount + ")");
        Add("Список желаний, кнопка вверху", en ? "Discounts in Telegram" : "Скидки в Telegram", FunkyLauncher.Services.Build.Wishlist.Bot, !en && wishOn && wishCount == 0,
            "только при пустом списке");

        // ---- Settings
        Add("Настройки, «О лаунчере»", "Сайт", SiteLinks.Home, !nx);
        Add("Настройки, «О лаунчере»", en && Catalog.DiscordOn ? "Discord" : "Telegram", Empty(en && Catalog.DiscordOn ? Catalog.Social.DiscordEn : SiteLinks.Telegram), !nx && !(en && !Catalog.DiscordOn),
            en && !Catalog.DiscordOn ? "Telegram в EN пропускается" : "");
        Add("Настройки, «О лаунчере»", "YouTube", SiteLinks.YouTube, !nx, "SiteLinks.YouTube, не Catalog.YouTube");
        Add("Настройки, приватность", "Политика конфиденциальности", AppConfig.PrivacyUrl, true);
        Add("Настройки, лицензии", "Исходный код этой версии", Views.LicensesWindow.SourceUrl, true);

        // ---- windows
        Add("Окно чата поддержки", en ? "Telegram" : "Открыть в Telegram", AppConfig.SupportBotUrl, !nx && !en);
        Dead("PlayService.OpenSupportChat(text)", "Бот поддержки с текстом", "tg://resolve?domain=" + AppConfig.SupportBotName + " / " + AppConfig.SupportBotUrl + "?text=…", "этот вариант нигде не вызывается");
        Add("Окно «Сообщить о недочёте»", "funkylauncher.com/legal", "https://funkylauncher.com/legal", !nx);
        Maybe("Окно дополнения (18+)", "Настройки Nexus (блокировка контента)", Views.AddonWindow.NexusSettingsUrl, "условие не вычислено");
        Maybe("Встроенный браузер не запустился", "Скачать WebView2", WebProfile.RuntimeUrl, "только при ошибке встроенного браузера");
        Maybe("Встроенный браузер не запустился", "Страница WebView2 / та же страница снаружи", WebProfile.RuntimePage, "только при ошибке встроенного браузера");
        Maybe("Окно «Новая версия»", "Скачать вручную", LauncherUpdate.DownloadUrl, "только когда вышла новая версия");
        Maybe("Окно «Новая версия»", "Обновить (самообновление недоступно)", LauncherUpdate.DownloadUrl, "только когда вышла новая версия, а у выпуска нет exe/sha или лаунчер не может обновить себя сам");

        // ---- GTA V window: the author pages of the steps the player does himself
        if (Catalog.Items.Any(m => m.Installer == "gta"))
        {
            var seenGta = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in new[] { "main", "high", "heavy" })
                foreach (var x in GtaInstallService.LoadPack(k)?.Mods ?? new())
                    if (x.Install.Page.Length > 0 && seenGta.Add(x.Install.Page))
                        Maybe("Окно GTA V, шаги (" + k + ")", x.DisplayName.Length > 0 ? x.DisplayName : x.Id, x.Install.Page, "шаг виден по плану установки (условие не вычислено)");
        }

        // ---- what the launcher downloads itself (not opened for the player)
        Load("Загрузка", "Каталог", OnlineData.CatalogUrl(OnlineData.Branch));
        Load("Загрузка", "Пакеты и addons", OnlineData.AddonsUrl);
        Load("Загрузка", "Новый выпуск лаунчера (API)", LauncherUpdate.LatestApi);
        Load("Загрузка", "Чат поддержки (сервер)", Catalog.SupportApi ?? AppConfig.SupportApi);
        if (!en && !nx && s.LoadNews) Load("Загрузка", "Лента новостей", "https://t.me/s/" + AppConfig.TelegramChannel, "только RU");
#if !NEXUS
        if (Catalog.RemoteHelp is { } rh) Load("Загрузка", "Funky Help (RustDesk)", rh.Url, "сервер " + rh.Host);
#endif
        if (Catalog.PlayerEngine is { } pe)
            foreach (var (n, f) in new[] { ("7-Zip", pe.SevenZip), ("mpv", pe.Mpv), ("FFmpeg", pe.Ffmpeg) })
                if (f.Url.Length > 0) Load("Загрузка", "Плеер: " + n, f.Url);
        if (Catalog.Mo2 is { } mo2) Load("Загрузка", "Mod Organizer 2", mo2.Url);
        Load("Загрузка", "Wabbajack (API выпусков)", AppConfig.WabbajackReleasesApi);
        foreach (var m in Catalog.Items.Where(m => (m.WabbajackUrl ?? "").Length > 0))
            Load("Загрузка", "Файл сборки " + m.Id, m.WabbajackUrl!);

        // ---- mod pages (Mods of the modlist, Mod authors, How to play): many, one block
        var mods = new List<Row>();
        var seenMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Catalog.Items)
        {
            try
            {
                foreach (var i in ModChoices.Items(s, m))
                    if (i.Url.Length > 0 && seenMods.Add(i.Url)) mods.Add(new Row("Моды сборки / Авторы (" + m.Id + ")", i.Name, i.Url, Show.Yes, ""));
                foreach (var g in Views.GuideWindow.Entries(s, m))
                    if (g.Page.Length > 0 && seenMods.Add(g.Page)) mods.Add(new Row("Как играть (" + m.Id + ")", g.Name, g.Page, Show.Yes, ""));
            }
            catch (Exception e) { mods.Add(new Row("Моды сборки (" + m.Id + ")", "ошибка чтения", "-", Show.Unknown, e.Message)); }
        }

        // ---- the text
        var sb = new StringBuilder();
        sb.AppendLine($"Funky Launcher {AppConfig.Version} · язык {Loc.Lang} · {(nx ? "версия Nexus" : "обычная версия")} · {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"Каталог: источник {Catalog.Source}, ветка {OnlineData.Branch}, обновление каталога {(s.UpdateCatalog ? "включено" : "выключено")}, папка данных {AppConfig.DataDir}" + (catalogWait.Length > 0 ? ", " + catalogWait : ""));
        sb.AppendLine("Discord EN " + (Catalog.DiscordOn ? "включён" : "выключен") + " · формат: где | что | адрес | пометка");
        sb.AppendLine();
        var errors = new List<string>();
        string Line(Row r)
        {
            var mark = r.State switch { Show.Hidden => "скрыта", Show.Unknown => "условие не вычислено", Show.Dead => "не показывается", _ => "" };
            if (r.State == Show.Yes && nx && !r.Download && PlayService.IsOwnLink(r.Url)) mark = "не откроется: версия Nexus";
            var parts = new List<string> { r.Where, r.What, r.Url };
            var tail = string.Join("; ", new[] { mark, r.Note }.Where(x => x.Length > 0));
            if (en && !r.Download && IsTelegram(r.Url) && r.State is Show.Yes or Show.Unknown)
            {
                var err = r.State == Show.Yes ? "ОШИБКА: t.me в EN" : "ОШИБКА?: t.me в EN (условие не вычислено)";
                tail = err + (tail.Length > 0 ? "; " + tail : "");
                errors.Add($"{r.Where} | {r.What} | {r.Url}");
            }
            if (tail.Length > 0) parts.Add(tail);
            return string.Join(" | ", parts);
        }
        sb.AppendLine("== Что открывает лаунчер ==");
        foreach (var r in rows.Where(r => !r.Download)) sb.AppendLine(Line(r));
        sb.AppendLine();
        sb.AppendLine("== Что лаунчер скачивает сам (игроку не открывается) ==");
        foreach (var r in rows.Where(r => r.Download)) sb.AppendLine(Line(r));
        sb.AppendLine();
        sb.AppendLine($"== Страницы модов ({mods.Count}) ==");
        foreach (var r in mods) sb.AppendLine(Line(r));
        sb.AppendLine();

        var open = rows.Where(r => !r.Download).ToList();
        var all = open.Concat(mods).ToList();
        sb.AppendLine("== Сводка ==");
        sb.AppendLine($"Адресов, которые открывает лаунчер: {open.Count} (видны: {open.Count(r => r.State == Show.Yes)}, скрыты: {open.Count(r => r.State == Show.Hidden)}, условие не вычислено: {open.Count(r => r.State == Show.Unknown)}, не показываются: {open.Count(r => r.State == Show.Dead)})");
        sb.AppendLine($"Страниц модов: {mods.Count}; скачиваемых адресов: {rows.Count(r => r.Download)}");
        sb.AppendLine($"t.me и tg: среди открываемых: {all.Count(r => IsTelegram(r.Url))}, из них видны или не вычислено: {all.Count(r => IsTelegram(r.Url) && r.State is Show.Yes or Show.Unknown)}");
        if (en)
        {
            sb.AppendLine(errors.Count == 0 ? "EN: t.me на виду нет." : $"EN: ОШИБКА, t.me на виду или без вычисленного условия: {errors.Count}");
            foreach (var e in errors) sb.AppendLine("  ОШИБКА: t.me в EN · " + e);
        }
        return sb.ToString();
    }

    private static string Empty(string url) => url.Length > 0 ? url : "(пусто)";

    private static bool IsTelegram(string url)
    {
        var u = url.ToLowerInvariant();
        return u.Contains("t.me/") || u.StartsWith("tg:") || u.Contains("telegram.me/");
    }
}

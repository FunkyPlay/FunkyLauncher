// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services.Build;

namespace FunkyLauncher.Views;

/// <summary>27.11 (Funky, Nexus rules): the "Modlist" tools — profiles, own mods, space, moving… — free, as tabs.</summary>
public partial class ToolsView
{
    private static string T(string ru, string en) => Loc.Lang == "en" ? en : ru;
    private static string BuildCardTitle => T("Сборка", "Modlist");
    private static string BuildCardText => T("Профили, свои моды, место на диске, перенос и что изменилось после обновления.", "Profiles, your own mods, disk space, moving and what changed after an update.");

    public void ShowBuild(string? id = null) { _tool = id == null ? "build" : "build:" + id; Refresh(); }
    public void ShowCommunity(string? id = null) { _tool = id == null ? "community" : "community:" + id; Refresh(); }
    private static string CommunityCardTitle => T("Сообщество", "Community");
    private static string CommunityCardText => T("Список желаемых игр со скидками и голосование: что Funky сделает дальше.", "A wishlist with discounts and a vote on what Funky makes next.");

    /// <summary>
    /// The tools of one group as tabs (a row of buttons, the picked tool's text and panel). Used by Tools → Modlist and,
    /// since the 28.11 layout, by the modlist page (Mods / Saves).
    /// </summary>
    public static FrameworkElement ToolTabs(FrameworkElement owner, string group, string? current, Action<string> pick, UIElement? top = null)
    {
        var tools = BuildTools.Group(group);
        var box = new StackPanel();
        if (top != null) box.Children.Add(top);
        if (tools.Count == 0) return box;
        var panel = tools.FirstOrDefault(p => p.Id == current) ?? tools[0];
        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        foreach (var p in tools)
        {
            var b = new Button { Content = p.Icon + " " + p.Title, Height = 34, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 8), FontSize = 13,
                Style = (Style)owner.FindResource(p == panel ? "PrimaryButton" : "SecondaryButton") };
            var id = p.Id;
            b.Click += (_, _) => pick(id);
            tabs.Children.Add(b);
        }
        FrameworkElement el;
        try { el = panel.Create(); }
        catch (Exception ex) { el = new TextBlock { Text = ex.Message, TextWrapping = TextWrapping.Wrap }; }
        if (tools.Count > 1) box.Children.Add(tabs); // one tool (Gallery): no row of tabs
        box.Children.Add(new TextBlock { Text = panel.Text, FontSize = 13, Foreground = (Brush)owner.FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        box.Children.Add(el);
        return box;
    }

    private void RefreshBuild()
    {
        if (_tool.StartsWith("community")) // 28.11: wishlist and voting — not about one modlist
        {
            BuildTitle.Text = CommunityCardTitle;
            BuildInfo.Text = CommunityCardText;
            BuildHost.Content = ToolTabs(this, "community", _tool.StartsWith("community:") ? _tool[10..] : null, id => { _tool = "community:" + id; Refresh(); });
            return;
        }
        BuildTitle.Text = BuildCardTitle;
        var m = BuildTools.SelectedModlist;
        BuildInfo.Text = BuildTools.Selected != null
            ? T($"Для сборки «{m!.Title}» — её выбирают в Библиотеке.", $"For \"{m!.Title}\" — pick the modlist in Library.")
            : T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library.");
        BuildHost.Content = BuildTools.Group("build").Count == 0 ? null
            : ToolTabs(this, "build", _tool.StartsWith("build:") ? _tool[6..] : null, id => { _tool = "build:" + id; Refresh(); });
    }
}

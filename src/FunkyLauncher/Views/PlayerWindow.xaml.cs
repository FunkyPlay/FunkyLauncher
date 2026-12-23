// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>Funky Player: plays any video, steps frame by frame, saves frames, cuts clips. The source video is never changed.</summary>
public partial class PlayerWindow : Window
{
    private Mpv? _mpv;
    private VideoHost? _host;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _dragging;
    // after a seek mpv still reports the old time for a moment: the bar keeps the target meanwhile
    private double? _seekTo;
    private DateTime _seekUntil;
    private double? _in, _out;
    private string? _file;
    private string? _lastFolder;
    private readonly string? _startFile;

    public PlayerWindow(string? file = null)
    {
        InitializeComponent();
        _startFile = file;
        ApplyTexts();
        LoadList();
        _timer.Tick += (_, _) => Tick();
        // A click on the bar (not on the thumb) is handled by the Slider itself (IsMoveToPointEnabled), so a handler
        // set in XAML never ran: the bar was not marked as held, the timer put the old time back before the button went
        // up, and the seek went to the old place.
        Timeline.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(Timeline_Down), true);
        Loaded += (_, _) => { if (PlayerEngine.Ready) StartEngine(); else ShowSetup(); };
    }

    private void ApplyTexts()
    {
        ListTitle.Text = Loc.T("player.list");
        ListHint.Text = Loc.T("player.list.hint");
        OpenButton.Content = Loc.T("player.open");
        InButton.Content = Loc.T("player.in");
        OutButton.Content = Loc.T("player.out");
        FrameButton.Content = Loc.T("player.frame");
        CopyButton.Content = Loc.T("player.copy");
        AudioButton.Content = Loc.T("player.audio");
        FastButton.Content = Loc.T("player.fast");
        ExactButton.Content = Loc.T("player.exact");
        MuteCheck.Content = Loc.T("player.mute");
        ShortsButton.Content = Loc.T(_framing ? "player.shorts.save" : "player.shorts");
        ShortsPadButton.Content = Loc.T("player.shorts.pad");
        ShortsCancelButton.Content = Loc.T("player.shorts.cancel");
        InLabel.Text = Loc.T("player.in.box");
        OutLabel.Text = Loc.T("player.out.box");
        InBox.ToolTip = OutBox.ToolTip = Loc.T("player.time.hint");
        FolderButton.Content = Loc.T("player.folder");
        SetupTitle.Text = Loc.T("player.setup.title");
        SetupText.Text = Loc.T("player.setup.text");
        SetupButton.Content = Loc.T("player.setup.button");
        ShowMarks();
    }

    // ---------- engine ----------

    private void ShowSetup()
    {
        SetupPanel.Visibility = Visibility.Visible;
        SetControls(false);
    }

    private async void Setup_Click(object sender, RoutedEventArgs e)
    {
        SetupButton.IsEnabled = false;
        SetupProgress.Visibility = Visibility.Visible;
        try
        {
            await PlayerEngine.EnsureAsync(new UiProgress<(string Step, int Percent)>(p =>
            {
                SetupStatus.Text = p.Step + (p.Percent is > 0 and < 100 ? $": {p.Percent}%" : "");
                SetupProgress.Value = p.Percent;
            }), CancellationToken.None);
            SetupPanel.Visibility = Visibility.Collapsed;
            StartEngine();
        }
        catch (Exception ex)
        {
            SetupStatus.Text = Loc.F("player.setup.error", FunkyLauncher.Core.PlayerError.Reason(ex));
            SetupButton.IsEnabled = true;
        }
    }

    private void StartEngine()
    {
        try
        {
            _host = new VideoHost();
            VideoBorder.Child = _host;
            _host.Ready += () =>
            {
                try
                {
                    _mpv = new Mpv(_host.Handle);
                    _mpv.Volume = 80;
                    SetControls(true);
                    _timer.Start();
                    var first = _startFile ?? (Files.Items.Count > 0 ? ((FileInfo)((ListBoxItem)Files.Items[0]).Tag).FullName : null);
                    if (_startFile != null) OpenFile(_startFile);
                    else if (first != null) Message.Text = Loc.T("player.pick");
                }
                catch (Exception ex) { Message.Text = Loc.F("player.setup.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
            };
        }
        catch (Exception ex) { Message.Text = Loc.F("player.setup.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
    }

    private void SetControls(bool on)
    {
        foreach (var c in new Control[] { BackButton, PlayButton, NextButton, InButton, OutButton, FrameButton, CopyButton, AudioButton, FastButton, ExactButton, ShortsButton, ShortsPadButton, Timeline, OpenButton, Files, InBox, OutBox })
            c.IsEnabled = on;
    }

    // ---------- list ----------

    private void LoadList()
    {
        Files.Items.Clear();
        foreach (var f in Clipper.Recordings())
        {
            var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            panel.Children.Add(new TextBlock { Text = f.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(new TextBlock { Text = $"{ToolsView.When(f.LastWriteTime)} · {ToolsView.Size(f.Length)} · {Clipper.FolderLabel(f.Directory)}", FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("Muted") });
            Files.Items.Add(new ListBoxItem { Content = panel, Tag = f, ToolTip = f.FullName, Foreground = (System.Windows.Media.Brush)FindResource("Text") });
        }
        if (Files.Items.Count == 0) Files.Items.Add(new ListBoxItem { Content = Loc.T("player.list.empty"), IsEnabled = false, Foreground = (System.Windows.Media.Brush)FindResource("Muted") });
    }

    private void Files_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Files.SelectedItem is ListBoxItem { Tag: FileInfo f }) OpenFile(f.FullName);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.T("player.filter") + "|" + string.Join(";", Clipper.VideoExt.Select(x => "*" + x)) + "|*.*|*.*" };
        if (dlg.ShowDialog(this) == true) OpenFile(dlg.FileName);
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) OpenFile(files[0]);
    }

    private void OpenFile(string file)
    {
        if (_mpv == null) return;
        _file = file;
        _in = _out = null;
        StopFraming();
        _mpv.Load(file);
        _mpv.SetPause(false);
        Title = "Funky Player: " + Path.GetFileName(file);
        Message.Text = "";
        FolderButton.Visibility = Visibility.Collapsed;
        ShowMarks();
    }

    // ---------- playback ----------

    private void Tick()
    {
        if (_mpv == null) return;
        var dur = _mpv.Duration;
        var pos = _mpv.Position;
        if (dur > 0 && !_dragging)
        {
            Timeline.Maximum = dur;
            if (_seekTo is { } to && DateTime.Now < _seekUntil && Math.Abs(pos - to) > 0.5) { /* the seek is still on its way */ }
            else { _seekTo = null; Timeline.Value = Math.Min(pos, dur); }
        }
        TimeText.Text = $"{Clipper.Stamp(pos)} / {Clipper.Stamp(dur)}";
        PlayButton.Content = _mpv.Paused ? "▶" : "❚❚";
    }

    private void Timeline_Down(object sender, MouseButtonEventArgs e) => _dragging = true;

    private void Timeline_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        // the bar is already at the click point (moved on the button press) or where the thumb was dropped
        _seekTo = Timeline.Value;
        _seekUntil = DateTime.Now.AddSeconds(1.5);
        _mpv?.SeekAbsolute(Timeline.Value);
        _dragging = false;
    }

    private void Play_Click(object sender, RoutedEventArgs e) => _mpv?.TogglePause();
    private void Back_Click(object sender, RoutedEventArgs e) => Step(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => Step(1);

    // the frame the quick presses are heading to (mpv has not shown it yet)
    private double? _stepTo;
    private DateTime _stepUntil;

    /// <summary>One frame back or forward, also when pressed fast: mpv drops a frame step that comes while the
    /// previous one is still working (5 quick presses gave 2 frames), so steps that come quickly add up here and go
    /// as one exact seek to the frame they lead to.</summary>
    private void Step(int dir)
    {
        if (_mpv == null) return;
        if (!_mpv.Paused) _mpv.SetPause(true);
        var pending = _stepTo.HasValue && DateTime.Now < _stepUntil;
        var fps = _mpv.Fps is > 1 and < 1000 ? _mpv.Fps : 30;
        var index = Math.Max(0, Math.Round((pending ? _stepTo!.Value : _mpv.Position) * fps) + dir);
        _stepTo = index / fps;
        _stepUntil = DateTime.Now.AddMilliseconds(700);
        // a single step forward is mpv's own (quick); the rest is an exact seek a quarter frame into the frame wanted
        if (dir > 0 && !pending) _mpv.FrameStep();
        else _mpv.SeekAbsolute(_stepTo.Value + 0.25 / fps);
    }
    private void Audio_Click(object sender, RoutedEventArgs e) => _mpv?.CycleAudio();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_mpv == null) return;
        if (Keyboard.FocusedElement is TextBox) return; // typing the start / end time: the keys are letters and the caret
        if (e.Key == Key.Escape && _framing) { StopFraming(); e.Handled = true; return; }
        var handled = true;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        // the window sees the keys first, so the bar and the buttons do not take the arrows:
        // every press (and every repeat while held) is one frame, playing or not; Shift = 5 s
        switch (e.Key)
        {
            case Key.Space: _mpv.TogglePause(); break;
            case Key.Left when shift: _mpv.SeekRelative(-5); break;
            case Key.Right when shift: _mpv.SeekRelative(5); break;
            case Key.Left: Step(-1); break;
            case Key.Right: Step(1); break;
            case Key.I: In_Click(this, e); break;
            case Key.O: Out_Click(this, e); break;
            case Key.S: Frame_Click(this, e); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    // ---------- marks and clips ----------

    private void In_Click(object sender, RoutedEventArgs e)
    {
        if (_mpv == null || _file == null) return;
        _in = _mpv.Position;
        if (_out <= _in) _out = null;
        _mpv.ShowText(Loc.F("player.in.set", Clipper.Stamp(_in.Value)));
        ShowMarks();
    }

    private void Out_Click(object sender, RoutedEventArgs e)
    {
        if (_mpv == null || _file == null) return;
        _out = _mpv.Position;
        if (_in >= _out) _in = null;
        _mpv.ShowText(Loc.F("player.out.set", Clipper.Stamp(_out.Value)));
        ShowMarks();
    }

    private void ShowMarks()
    {
        // the fields and the buttons show the same marks; a field being typed in is left alone
        if (!InBox.IsKeyboardFocusWithin) InBox.Text = _in.HasValue ? Clipper.Stamp(_in.Value) : "";
        if (!OutBox.IsKeyboardFocusWithin) OutBox.Text = _out.HasValue ? Clipper.Stamp(_out.Value) : "";
        MarksText.Text = _in.HasValue && _out.HasValue ? Loc.F("player.len.box", (_out.Value - _in.Value).ToString("0.0", Loc.Num)) : "";
        FastButton.IsEnabled = ExactButton.IsEnabled = ShortsButton.IsEnabled = ShortsPadButton.IsEnabled = _mpv != null && _in.HasValue && _out.HasValue;
    }

    // ---------- start / end typed in ----------

    private void MarkBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        if (e.Key == Key.Escape) ((TextBox)sender).Text = sender == InBox ? Stamp(_in) : Stamp(_out);
        e.Handled = true;
        Focus(); // back to the window: the arrows step frames again (LostKeyboardFocus takes the value)
    }

    private static string Stamp(double? s) => s.HasValue ? Clipper.Stamp(s.Value) : "";

    private void MarkBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => TakeMark((TextBox)sender, sender == InBox);

    private void TakeMark(TextBox box, bool isIn)
    {
        if (_file == null) { ShowMarks(); return; }
        var text = box.Text.Trim();
        double? v = null;
        if (text.Length > 0)
        {
            v = Clipper.ParseStamp(text);
            var dur = _mpv?.Duration ?? 0;
            if (v == null) Message.Text = Loc.F("player.time.bad", text);
            else if (dur > 0 && v > dur) { Message.Text = Loc.F("player.time.over", text, Clipper.Stamp(dur)); v = null; }
            if (v == null) { box.Text = Stamp(isIn ? _in : _out); return; }
        }
        if (isIn) { _in = v; if (_in.HasValue && _out <= _in) _out = null; }
        else { _out = v; if (_out.HasValue && _in >= _out) _in = null; }
        box.Text = Stamp(v);
        ShowMarks();
    }

    private void Fast_Click(object sender, RoutedEventArgs e) => _ = Cut(fast: true);
    private void Exact_Click(object sender, RoutedEventArgs e) => _ = Cut(fast: false);

    private async Task Cut(bool fast)
    {
        if (_file == null || _in is not double a || _out is not double b) return;
        FastButton.IsEnabled = ExactButton.IsEnabled = false;
        Message.Text = Loc.T(fast ? "player.cutting.fast" : "player.cutting.exact");
        FolderButton.Visibility = Visibility.Collapsed;
        try
        {
            var outFile = await Clipper.CutAsync(_file, a, b, fast, MuteCheck.IsChecked == true, CancellationToken.None);
            Message.Text = Loc.F("player.cut.done", Path.GetFileName(outFile));
            _lastFolder = Clipper.ClipsDir;
            FolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { Message.Text = Loc.F("player.cut.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
        ShowMarks();
    }

    // ---------- Shorts 9:16 ----------

    private bool _framing;
    // the frame, kept between uses: its width / height, from 9:16 up to
    // the whole picture, and where its centre stands (a share of the picture's width / height)
    private double _ratio = 9 / 16.0;
    private double _cx = 0.5, _cy = 0.5;
    /// <summary>Test hook: show the frame although the window is not the active one.</summary>
    internal bool FrameTest;
    private enum Grip { None, Move, Left, Right }
    private Grip _grip;
    private Point _dragFrom;
    private Rect _dragRect;                 // the frame (video pixels) when the drag began
    private const double GripWidth = 12;    // screen pixels around the left / right edge that resize the frame

    private void Shorts_Click(object sender, RoutedEventArgs e)
    {
        if (_mpv == null || _file == null) return;
        if (!_framing)
        {
            if (_mpv.VideoWidth <= 0 || _mpv.VideoHeight <= 0) return;
            _framing = true;
            _cx = _cy = 0.5;
            ShortsButton.Content = Loc.T("player.shorts.save");
            ShortsCancelButton.Visibility = Visibility.Visible;
            RatioPanel.Visibility = Visibility.Visible;
            Message.Text = Loc.T("player.shorts.hint");
            LayoutFrame();
            return;
        }
        var crop = CropRect();
        StopFraming();
        _ = CutShorts(crop);
    }

    private void ShortsPad_Click(object sender, RoutedEventArgs e) { StopFraming(); _ = CutShorts(null); }
    private void ShortsCancel_Click(object sender, RoutedEventArgs e) { StopFraming(); Message.Text = ""; }

    private void StopFraming()
    {
        _framing = false;
        _grip = Grip.None;
        FramePopup.IsOpen = false;
        ShortsButton.Content = Loc.T("player.shorts");
        ShortsCancelButton.Visibility = Visibility.Collapsed;
        RatioPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>The ready sizes: 9:16 · 3:4 · 1:1 · 4:3 (the button's text is the size).</summary>
    private void Ratio_Click(object sender, RoutedEventArgs e)
    {
        var p = ((string)((Button)sender).Content).Split(':');
        _ratio = double.Parse(p[0], CultureInfo.InvariantCulture) / double.Parse(p[1], CultureInfo.InvariantCulture);
        Normalize();
    }

    private double MinRatio => 9 / 16.0;

    /// <summary>The frame in the video's own pixels. Full height; if the width runs into the picture's sides, the
    /// height gets smaller instead, so the frame always stays inside the picture.</summary>
    private Rect FrameRect()
    {
        double vw = _mpv!.VideoWidth, vh = _mpv.VideoHeight;
        var r = Math.Max(_ratio, MinRatio);
        var w = Math.Min(vw, vh * r);
        var h = w / r;
        var x = Math.Clamp(_cx * vw - w / 2, 0, vw - w);
        var y = Math.Clamp(_cy * vh - h / 2, 0, vh - h);
        return new Rect(x, y, w, h);
    }

    /// <summary>The frame as ffmpeg cuts it: whole even pixels inside the picture.</summary>
    internal (int X, int Y, int W, int H) CropRect()
    {
        var f = FrameRect();
        int vw = _mpv!.VideoWidth, vh = _mpv.VideoHeight;
        var w = Math.Min(vw, (int)Math.Round(f.Width)) & ~1;
        var h = Math.Min(vh, (int)Math.Round(f.Height)) & ~1;
        var x = Math.Clamp((int)Math.Round(f.X), 0, vw - w) & ~1;
        var y = Math.Clamp((int)Math.Round(f.Y), 0, vh - h) & ~1;
        return (x, y, w, h);
    }

    /// <summary>The centre goes back inside after a move or a new size, so it does not run off past the edge.</summary>
    private void Normalize()
    {
        if (_mpv == null || _mpv.VideoWidth <= 0) return;
        var f = FrameRect();
        _cx = (f.X + f.Width / 2) / _mpv.VideoWidth;
        _cy = (f.Y + f.Height / 2) / _mpv.VideoHeight;
        LayoutFrame();
    }

    /// <summary>Where mpv draws the picture inside the video area (it keeps the proportions: black bars around).</summary>
    private Rect Picture()
    {
        double W = VideoBorder.ActualWidth, H = VideoBorder.ActualHeight, vw = _mpv?.VideoWidth ?? 0, vh = _mpv?.VideoHeight ?? 0;
        if (vw <= 0 || vh <= 0 || W <= 0 || H <= 0) return Rect.Empty;
        var s = Math.Min(W / vw, H / vh);
        return new Rect((W - vw * s) / 2, (H - vh * s) / 2, vw * s, vh * s);
    }

    /// <summary>The frame on the screen (in the video area's coordinates).</summary>
    private Rect ScreenFrame()
    {
        var pic = Picture();
        if (pic.IsEmpty || _mpv == null) return Rect.Empty;
        var s = pic.Width / _mpv.VideoWidth;
        var f = FrameRect();
        return new Rect(pic.X + f.X * s, pic.Y + f.Y * s, f.Width * s, f.Height * s);
    }

    private string RatioName()
    {
        var f = FrameRect();
        var r = f.Width / f.Height;
        foreach (var n in new[] { "9:16", "3:4", "1:1", "4:3", "16:9" })
        {
            var p = n.Split(':');
            if (Math.Abs(r / (double.Parse(p[0]) / double.Parse(p[1])) - 1) < 0.01) return n;
        }
        return r.ToString("0.00", CultureInfo.InvariantCulture) + ":1";
    }

    private void LayoutFrame()
    {
        var pic = Picture();
        var show = _framing && !pic.IsEmpty && (IsActive || FrameTest) && WindowState != WindowState.Minimized;
        if (!show) { FramePopup.IsOpen = false; return; }
        var fr = ScreenFrame();
        FrameCanvas.Width = VideoBorder.ActualWidth;
        FrameCanvas.Height = VideoBorder.ActualHeight;
        static void Place(FrameworkElement el, double left, double top, double width, double height)
        {
            Canvas.SetLeft(el, left); Canvas.SetTop(el, top);
            el.Width = Math.Max(0, width); el.Height = Math.Max(0, height);
        }
        // the dark outside: left and right full height, above and below only over the frame's column
        Place(ShadeLeft, pic.X, pic.Y, fr.X - pic.X, pic.Height);
        Place(ShadeRight, fr.Right, pic.Y, pic.Right - fr.Right, pic.Height);
        Place(ShadeTop, fr.X, pic.Y, fr.Width, fr.Y - pic.Y);
        Place(ShadeBottom, fr.X, fr.Bottom, fr.Width, pic.Bottom - fr.Bottom);
        Place(FrameBox, fr.X, fr.Y, fr.Width, fr.Height);
        Place(GripLeft, fr.X - 3, fr.Y + fr.Height / 2 - 24, 6, 48);
        Place(GripRight, fr.Right - 3, fr.Y + fr.Height / 2 - 24, 6, 48);
        RatioText.Text = RatioName();
        Canvas.SetLeft(RatioText, fr.X + 10); Canvas.SetTop(RatioText, fr.Y + 8);
        var name = RatioText.Text;
        foreach (var b in RatioPanel.Children.OfType<Button>())
            b.FontWeight = (string)b.Content == name ? FontWeights.Bold : FontWeights.Normal;
        FramePopup.IsOpen = true;
        FramePopup.HorizontalOffset += 0.01; FramePopup.HorizontalOffset -= 0.01; // follow the window when it moves
    }

    private Grip GripAt(Point p)
    {
        var fr = ScreenFrame();
        if (fr.IsEmpty) return Grip.None;
        var inHeight = p.Y >= fr.Top - GripWidth && p.Y <= fr.Bottom + GripWidth;
        if (inHeight && Math.Abs(p.X - fr.Left) <= GripWidth) return Grip.Left;
        if (inHeight && Math.Abs(p.X - fr.Right) <= GripWidth) return Grip.Right;
        return Grip.Move;
    }

    private void Frame_Down(object sender, MouseButtonEventArgs e)
    {
        if (_mpv == null) return;
        _dragFrom = e.GetPosition(FrameCanvas);
        _grip = GripAt(_dragFrom);
        _dragRect = FrameRect();
        FrameCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void Frame_Move(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(FrameCanvas);
        if (_grip == Grip.None)
        {
            FrameCanvas.Cursor = GripAt(p) is Grip.Left or Grip.Right ? Cursors.SizeWE : Cursors.SizeAll;
            return;
        }
        DragTo(p);
    }

    /// <summary>Middle: the frame moves. A side: that side follows the mouse, the other stays; the height is the whole
    /// picture, the width from 9:16 up to the picture's side.</summary>
    private void DragTo(Point p)
    {
        var pic = Picture();
        if (_mpv == null || pic.IsEmpty) return;
        double vw = _mpv.VideoWidth, vh = _mpv.VideoHeight, s = pic.Width / vw;
        double dx = (p.X - _dragFrom.X) / s, dy = (p.Y - _dragFrom.Y) / s;
        var r = _dragRect;
        var minW = Math.Min(vw, vh * MinRatio);
        switch (_grip)
        {
            case Grip.Move:
                _cx = (r.X + r.Width / 2 + dx) / vw;
                _cy = (r.Y + r.Height / 2 + dy) / vh;
                break;
            case Grip.Right:
            {
                var w = Math.Clamp(r.Width + dx, minW, vw - r.X);
                _ratio = w / vh; _cx = (r.X + w / 2) / vw; _cy = 0.5;
                break;
            }
            case Grip.Left:
            {
                var w = Math.Clamp(r.Width - dx, minW, r.Right);
                _ratio = w / vh; _cx = (r.Right - w / 2) / vw; _cy = 0.5;
                break;
            }
            default: return;
        }
        Normalize();
    }

    private void Frame_Up(object sender, MouseButtonEventArgs e) { _grip = Grip.None; FrameCanvas.ReleaseMouseCapture(); }

    // the wheel moves the frame sideways (the arrows stay for frames)
    private void Frame_Wheel(object sender, MouseWheelEventArgs e)
    {
        _cx -= e.Delta / 120.0 * 0.03;
        Normalize();
    }

    private void VideoBorder_SizeChanged(object sender, SizeChangedEventArgs e) => LayoutFrame();
    private void Window_Moved(object? sender, EventArgs e) => LayoutFrame();
    private void Window_ActiveChanged(object? sender, EventArgs e) => LayoutFrame(); // the popup must not float over other programs

    private async Task CutShorts((int X, int Y, int W, int H)? crop)
    {
        if (_file == null || _in is not double a || _out is not double b) return;
        ShortsButton.IsEnabled = ShortsPadButton.IsEnabled = FastButton.IsEnabled = ExactButton.IsEnabled = false;
        Message.Text = Loc.T("player.shorts.cutting");
        FolderButton.Visibility = Visibility.Collapsed;
        try
        {
            var outFile = await Clipper.ShortsAsync(_file, a, b, crop, MuteCheck.IsChecked == true, CancellationToken.None);
            Message.Text = Loc.F("player.cut.done", Path.GetFileName(outFile));
            _lastFolder = Clipper.ClipsDir;
            FolderButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { Message.Text = Loc.F("player.cut.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
        ShowMarks();
    }

    private void Frame_Click(object sender, RoutedEventArgs e)
    {
        if (_mpv == null || _file == null) return;
        SafeFile.CreateDir(Clipper.FramesDir);
        var name = $"{Path.GetFileNameWithoutExtension(_file)} {Clipper.Stamp(_mpv.Position).Replace(':', '.')}.png";
        var file = Path.Combine(Clipper.FramesDir, name);
        _mpv.Screenshot(file);
        Message.Text = Loc.F("player.frame.done", name);
        _lastFolder = Clipper.FramesDir;
        FolderButton.Visibility = Visibility.Visible;
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_mpv == null || _file == null) return;
        var tmp = Path.Combine(Path.GetTempPath(), $"funky-frame-{Guid.NewGuid():N}.png");
        _mpv.Screenshot(tmp);
        for (var i = 0; i < 30 && !File.Exists(tmp); i++) await Task.Delay(100); // mpv writes the file asynchronously
        await Task.Delay(150);
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(tmp); bmp.EndInit(); bmp.Freeze();
            Clipboard.SetImage(bmp);
            Message.Text = Loc.T("player.copy.done");
        }
        catch (Exception ex) { Message.Text = Loc.F("player.cut.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
        try { SafeFile.Delete(tmp); } catch { }
    }

    private void Folder_Click(object sender, RoutedEventArgs e) { if (_lastFolder != null) PlayService.OpenFolder(_lastFolder); }

    private void Window_Closed(object? sender, EventArgs e)
    {
        FramePopup.IsOpen = false;
        _timer.Stop();
        _mpv?.Dispose();
        _mpv = null;
    }
}

/// <summary>A plain child window mpv draws into. Disabled, so mouse and keys stay with the WPF window.</summary>
public sealed class VideoHost : HwndHost
{
    public event Action? Ready;

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_DISABLED = 0x08000000, WS_CLIPSIBLINGS = 0x04000000;
        const int SS_BLACKRECT = 0x04; // the video area is black until mpv draws, never a white flash
        var h = CreateWindowEx(0, "static", "", WS_CHILD | WS_VISIBLE | WS_DISABLED | WS_CLIPSIBLINGS | SS_BLACKRECT, 0, 0, 100, 100, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Dispatcher.BeginInvoke(() => Ready?.Invoke(), DispatcherPriority.Loaded);
        return new HandleRef(this, h);
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
}

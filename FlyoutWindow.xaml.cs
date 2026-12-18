using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WF = System.Windows.Forms;

namespace SvitloTray;

public partial class FlyoutWindow : Window
{
    System.Drawing.Point _anchor;
    DateTime _shownAt;

    public bool Sticky { get; set; }
    public event Action? RefreshRequested;
    public event Action? SettingsRequested;

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    public FlyoutWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var h = Handle;
            // WS_EX_TOOLWINDOW — без кнопки в Alt+Tab
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80);
            ApplyTheme();
        };
        RefreshBtn.Click += (_, _) => RefreshRequested?.Invoke();
        SettingsBtn.Click += (_, _) => SettingsRequested?.Invoke();
        SizeChanged += (_, _) => { if (IsVisible) Position(); };
        Deactivated += (_, _) =>
        {
            if (Sticky && !App.Snapshot && (DateTime.Now - _shownAt).TotalMilliseconds > 250) HideFlyout();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideFlyout(); };
    }

    public void ApplyTheme()
    {
        // Суцільний фон без acrylic: на прозорому фоні WPF вимикає ClearType і текст стає піксельним
        Theme.StyleWindow(this, 0);
        Background = Theme.Brush("FlyoutSolid");
        Root.SetResourceReference(Border.BackgroundProperty, "FlyoutSolid");
        foreach (var t in FindTimelines(DaysPanel)) t.InvalidateVisual();
    }

    static System.Collections.Generic.IEnumerable<TimelineControl> FindTimelines(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is TimelineControl t) yield return t;
            foreach (var x in FindTimelines(c)) yield return x;
        }
    }

    public bool ContainsCursor()
    {
        if (!IsVisible) return false;
        Native.GetWindowRect(Handle, out var r);
        var p = WF.Cursor.Position;
        return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    }

    public void ShowAt(System.Drawing.Point anchor, bool activate)
    {
        _anchor = anchor;
        _shownAt = DateTime.Now;
        if (!IsVisible)
        {
            Left = -32000; Top = -32000;
            ShowActivated = activate;
            Show();
            UpdateLayout();
            Position();
            PlayIntro();
        }
        else Position();

        if (activate)
        {
            Activate();
            Native.SetForegroundWindow(Handle);
        }
    }

    public void HideFlyout()
    {
        Sticky = false;
        Hide();
    }

    void Position()
    {
        Native.GetWindowRect(Handle, out var r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var screen = WF.Screen.FromPoint(_anchor);
        var wa = screen.WorkingArea;
        var b = screen.Bounds;
        int margin = (int)Math.Round(12 * VisualTreeHelper.GetDpi(this).DpiScaleX);

        int x = _anchor.X - w / 2;
        x = Math.Max(wa.Left + margin, Math.Min(wa.Right - w - margin, x));
        int y = wa.Top > b.Top ? wa.Top + margin : wa.Bottom - h - margin;
        if (wa.Left > b.Left && _anchor.X < wa.Left) x = wa.Left + margin;       // панель зліва
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    void PlayIntro()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(260);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, dur) { EasingFunction = ease });
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    // ---------- Рендер даних ----------

    public void Render(AppSettings s, GroupDto? g, DateTime now, string? error, bool loading)
    {
        GroupText.Text = string.IsNullOrEmpty(s.Group) ? "Черга не вибрана" : $"Черга {s.Group}";
        AddressText.Text = s.AddressText ?? (string.IsNullOrEmpty(s.Group) ? "Відкрийте налаштування, щоб указати адресу" : "Київ · черга вибрана вручну");
        RefreshBtn.IsEnabled = !loading;

        StatusInfo st;
        if (string.IsNullOrEmpty(s.Group))
            st = new StatusInfo { State = PowerState.Unknown, Title = "Налаштуйте віджет", Subtitle = "Вкажіть адресу або номер черги" };
        else if (g == null)
            st = new StatusInfo
            {
                State = PowerState.Unknown,
                Title = loading ? "Завантаження…" : "Немає даних",
                Subtitle = loading ? "" : (error ?? $"Черги {s.Group} немає в графіку")
            };
        else
            st = ScheduleLogic.Status(g, now);

        StatusTitle.Text = st.Title;
        StatusSub.Text = st.Subtitle;
        StatusSub.Visibility = string.IsNullOrEmpty(st.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
        (string fg, string bg, string glyph) = st.State switch
        {
            PowerState.Off => ("StatusOffFg", "StatusOffBg", ""),
            PowerState.Possible => ("TextPrimary", "Possible", ""),
            PowerState.Soon => ("StatusOnFg", "StatusOnBg", ""),
            PowerState.On => ("StatusOnFg", "StatusOnBg", ""),
            _ => ("Neutral", "NeutralSoft", "")
        };
        StatusCircle.SetResourceReference(Shape_FillProperty, bg);
        StatusGlyph.SetResourceReference(TextBlock.ForegroundProperty, fg);
        StatusGlyph.Text = glyph;

        DaysPanel.Children.Clear();
        if (g != null)
        {
            var (today, tomorrow) = ScheduleLogic.Align(g, now);
            DaysPanel.Children.Add(BuildDay("Сьогодні", now.Date, today, (int)now.TimeOfDay.TotalMinutes));
            DaysPanel.Children.Add(BuildDay("Завтра", now.Date.AddDays(1), tomorrow, null));
        }

        string footer = "";
        if (g?.UpdatedOn is DateTimeOffset u)
        {
            var lu = u.ToLocalTime().DateTime;
            footer = lu.Date == now.Date ? $"оновлено о {lu:HH:mm}" : $"оновлено {lu:dd.MM HH:mm}";
        }
        if (error != null && g != null) footer = "офлайн · " + footer;
        FooterText.Text = footer;
        FooterText.ToolTip = error;
    }

    static readonly DependencyProperty Shape_FillProperty = System.Windows.Shapes.Shape.FillProperty;

    UIElement BuildDay(string label, DateTime date, DayDto? day, int? nowMinute)
    {
        var card = new Border { Margin = new Thickness(0, 8, 0, 0) };
        card.SetResourceReference(StyleProperty, "Card");
        var sp = new StackPanel();
        card.Child = sp;

        var outs = day == null ? new() : ScheduleLogic.DayOutages(day);
        int total = outs.Sum(o => o.end - o.start);

        var head = new Grid();
        head.Children.Add(new TextBlock
        {
            Inlines =
            {
                new System.Windows.Documents.Run(label) { FontWeight = FontWeights.SemiBold },
                new System.Windows.Documents.Run("  " + date.ToString("d MMMM, ddd", ScheduleLogic.Uk)) { Foreground = Theme.Brush("TextSecondary") }
            }
        });
        if (total > 0)
        {
            var tb = new TextBlock
            {
                Text = $"без світла {ScheduleLogic.Dur(TimeSpan.FromMinutes(total))}",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            head.Children.Add(tb);
        }
        sp.Children.Add(head);

        string msg = ScheduleLogic.StatusMessage(day);
        bool hasSlots = day != null && day.Slots.Count > 0;
        if (hasSlots)
        {
            sp.Children.Add(new TimelineControl { Outages = outs, NowMinute = nowMinute, Margin = new Thickness(0, 10, 0, 0) });

            if (outs.Count > 0)
            {
                var wrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var (s, e, p) in outs)
                {
                    bool past = nowMinute is int n && e <= n;
                    var chip = new Border
                    {
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(7, 2, 7, 3),
                        Margin = new Thickness(0, 4, 6, 0),
                        Opacity = past ? 0.5 : 1
                    };
                    chip.SetResourceReference(Border.BackgroundProperty, "PowerOffSoft");
                    var t = new TextBlock
                    {
                        Text = $"{ScheduleLogic.Hm(s)} – {ScheduleLogic.Hm(e)}{(p ? " ?" : "")}",
                        FontSize = 12,
                        TextDecorations = past ? TextDecorations.Strikethrough : null
                    };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "ChipText");
                    chip.Child = t;
                    wrap.Children.Add(chip);
                }
                sp.Children.Add(wrap);
            }
        }
        if (!string.IsNullOrEmpty(msg) && !(hasSlots && outs.Count > 0))
        {
            var m = new TextBlock { Text = msg, FontSize = 12, Margin = new Thickness(0, hasSlots ? 6 : 4, 0, 0) };
            m.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            sp.Children.Add(m);
        }
        return card;
    }
}


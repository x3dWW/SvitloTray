using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace SvitloTray;

public sealed class TrayController : IDisposable
{
    readonly WF.NotifyIcon _icon;
    readonly FlyoutWindow _flyout;
    readonly YasnoClient _client = new();
    readonly DispatcherTimer _hoverTimer, _minuteTimer, _refreshTimer;
    readonly HashSet<DateTime> _notified = new();
    AppSettings _settings;

    Dictionary<string, GroupDto>? _data;
    string? _error;
    bool _loading;
    DateTime _lastFetch = DateTime.MinValue;

    Point _iconPos;
    DateTime _lastIconMove = DateTime.MinValue;
    DateTime? _pendingShow;
    DateTime _lastOver;
    IntPtr _hIcon;
    SettingsWindow? _settingsWindow;

    public TrayController(AppSettings settings)
    {
        _settings = settings;
        _data = YasnoClient.LoadCache();

        _flyout = new FlyoutWindow();
        _flyout.RefreshRequested += () => _ = RefreshAsync();
        _flyout.SettingsRequested += OpenSettings;

        _icon = new WF.NotifyIcon { Text = "", Visible = true };
        _icon.MouseMove += (_, _) => OnIconMove();
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button != WF.MouseButtons.Left) return;
            if (_flyout.IsVisible && _flyout.Sticky) _flyout.HideFlyout();
            else ShowFlyout(sticky: true);
        };
        BuildMenu();

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _hoverTimer.Tick += (_, _) => HoverTick();
        _hoverTimer.Start();

        _minuteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _minuteTimer.Tick += (_, _) => { UpdateIcon(); if (_flyout.IsVisible) RenderFlyout(); CheckNotify(); };
        _minuteTimer.Start();

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _refreshTimer.Tick += (_, _) => _ = RefreshAsync();
        _refreshTimer.Start();

        SystemEvents.UserPreferenceChanged += OnPrefChanged;

        UpdateIcon();
        _ = RefreshAsync();
        if (string.IsNullOrEmpty(_settings.Group)) OpenSettings();
    }

    GroupDto? CurrentGroup =>
        _settings.Group != null && _data != null && _data.TryGetValue(_settings.Group, out var g) ? g : null;

    // ---------- Наведення ----------

    void OnIconMove()
    {
        _iconPos = WF.Cursor.Position;
        _lastIconMove = DateTime.Now;
        if (!_flyout.IsVisible && _pendingShow == null) _pendingShow = DateTime.Now.AddMilliseconds(300);
    }

    bool CursorOnIcon()
    {
        var p = WF.Cursor.Position;
        int tol = (int)(14 * DpiScale());
        return Math.Abs(p.X - _iconPos.X) <= tol && Math.Abs(p.Y - _iconPos.Y) <= tol
               && (DateTime.Now - _lastIconMove).TotalSeconds < 30;
    }

    static double DpiScale()
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return g.DpiX / 96.0;
    }

    void HoverTick()
    {
        var now = DateTime.Now;
        if (!_flyout.IsVisible && _pendingShow is DateTime at)
        {
            if (!CursorOnIcon()) _pendingShow = null;
            else if (now >= at) { _pendingShow = null; ShowFlyout(sticky: false); }
        }
        else if (_flyout.IsVisible && !_flyout.Sticky)
        {
            if (_flyout.ContainsCursor() || CursorOnIcon()) _lastOver = now;
            else if ((now - _lastOver).TotalMilliseconds > 450) _flyout.HideFlyout();
        }
    }

    public void ShowFlyout(bool sticky, Point? anchor = null)
    {
        _pendingShow = null;
        _lastOver = DateTime.Now;
        RenderFlyout();
        if (sticky) _flyout.Sticky = true;
        _flyout.ShowAt(anchor ?? (_iconPos.IsEmpty ? WF.Cursor.Position : _iconPos), sticky);
        if ((DateTime.Now - _lastFetch).TotalMinutes > 5 && !_loading) _ = RefreshAsync();
    }

    void RenderFlyout() => _flyout.Render(_settings, CurrentGroup, DateTime.Now, _error, _loading && _data == null);

    // ---------- Дані ----------

    public async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true;
        if (_flyout.IsVisible) RenderFlyout();
        try
        {
            _data = await _client.GetScheduleAsync();
            _error = null;
            _lastFetch = DateTime.Now;
        }
        catch (Exception ex)
        {
            _error = "Не вдалося оновити: " + (ex is TaskCanceledException ? "тайм-аут" : ex.Message);
        }
        finally
        {
            _loading = false;
            UpdateIcon();
            if (_flyout.IsVisible) RenderFlyout();
        }
    }

    // ---------- Іконка ----------

    void UpdateIcon()
    {
        var g = CurrentGroup;
        var st = g == null ? null : ScheduleLogic.Status(g, DateTime.Now);
        int size = WF.SystemInformation.SmallIconSize.Width;
        if (size < 16) size = 16;

        using var bmp = new Bitmap(size, size);
        using (var gr = Graphics.FromImage(bmp))
        {
            gr.SmoothingMode = SmoothingMode.AntiAlias;
            gr.Clear(Color.Transparent);
            float k = size / 32f;
            var bolt = new[]
            {
                new PointF(19, 1), new PointF(6, 18), new PointF(14.5f, 18), new PointF(11.5f, 31),
                new PointF(26, 12.5f), new PointF(17.5f, 12.5f), new PointF(21.5f, 1)
            }.Select(p => new PointF(p.X * k, p.Y * k)).ToArray();
            var fg = Theme.TaskbarLight ? Color.FromArgb(28, 28, 28) : Color.White;
            using var b = new SolidBrush(fg);
            gr.FillPolygon(b, bolt);

            Color? dot = st?.State switch
            {
                PowerState.Off => Color.FromArgb(0xF0, 0x5A, 0x2A),
                PowerState.Possible => Color.FromArgb(0xFC, 0xC1, 0x00),
                PowerState.Soon => Color.FromArgb(0xFC, 0xC1, 0x00),
                _ => null
            };
            if (dot is Color c)
            {
                float d = 13 * k;
                using var db = new SolidBrush(c);
                gr.FillEllipse(db, size - d, size - d, d, d);
            }
        }
        var h = bmp.GetHicon();
        var old = _icon.Icon;
        _icon.Icon = Icon.FromHandle(h);
        old?.Dispose();
        if (_hIcon != IntPtr.Zero) Native.DestroyIcon(_hIcon);
        _hIcon = h;
    }

    // ---------- Сповіщення ----------

    void CheckNotify()
    {
        if (!_settings.Notify) return;
        var g = CurrentGroup;
        if (g == null) return;
        var now = DateTime.Now;
        var (today, tomorrow) = ScheduleLogic.Align(g, now);
        foreach (var o in ScheduleLogic.Outages(today, tomorrow))
        {
            var left = o.Start - now;
            if (left > TimeSpan.Zero && left.TotalMinutes <= _settings.NotifyMinutes && _notified.Add(o.Start))
            {
                _icon.ShowBalloonTip(8000, o.Possible ? "Можливе відключення" : "Скоро відключення світла",
                    $"О {o.Start:HH:mm} (через {ScheduleLogic.Dur(left)}), до {(o.End.Date > o.Start.Date && o.End.TimeOfDay == TimeSpan.Zero ? "24:00" : o.End.ToString("HH:mm"))}. Черга {_settings.Group}.",
                    WF.ToolTipIcon.None);
            }
        }
    }

    // ---------- Меню ----------

    void BuildMenu()
    {
        var menu = new WF.ContextMenuStrip
        {
            Renderer = new ModernMenuRenderer(Theme.IsLight),
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9f),
            Padding = new WF.Padding(4)
        };
        WF.ToolStripMenuItem Item(string text, Action a)
        {
            var i = new WF.ToolStripMenuItem(text) { Padding = new WF.Padding(6, 5, 6, 5) };
            i.Click += (_, _) => a();
            return i;
        }
        var autostart = Item("Запускати разом з Windows", () => { });
        var notify = Item("Сповіщати перед відключенням", () => { });
        autostart.Click += (_, _) => { try { Autostart.Set(!Autostart.IsEnabled); } catch { } };
        notify.Click += (_, _) => { _settings.Notify = !_settings.Notify; _settings.Save(); };

        menu.Items.Add(Item("Показати графік", () => ShowFlyout(true)));
        menu.Items.Add(Item("Оновити", () => _ = RefreshAsync()));
        menu.Items.Add(Item("Налаштування…", OpenSettings));
        menu.Items.Add(new WF.ToolStripSeparator());
        var themeMenu = new WF.ToolStripMenuItem("Тема") { Padding = new WF.Padding(6, 5, 6, 5) };
        var themes = new[] { ("system", "Як у системі"), ("light", "Світла"), ("dark", "Темна") };
        foreach (var (key, title) in themes)
        {
            var ti = Item(title, () => SetTheme(key));
            ti.Tag = key;
            themeMenu.DropDownItems.Add(ti);
        }
        if (themeMenu.DropDown is WF.ToolStripDropDownMenu dd)
        {
            dd.ShowImageMargin = false;
            dd.Renderer = menu.Renderer;
            dd.Padding = new WF.Padding(4);
        }
        menu.Items.Add(themeMenu);
        menu.Items.Add(autostart);
        menu.Items.Add(notify);
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add(Item("Вийти", () => System.Windows.Application.Current.Shutdown()));
        menu.Opening += (_, _) =>
        {
            _flyout.HideFlyout();
            autostart.Text = (Autostart.IsEnabled ? "✓  " : "     ") + "Запускати разом з Windows";
            notify.Text = (_settings.Notify ? "✓  " : "     ") + "Сповіщати перед відключенням";
            foreach (WF.ToolStripItem ti in themeMenu.DropDownItems)
            {
                var title = themes.First(t => t.Item1 == (string)ti.Tag!).Item2;
                ti.Text = ((string)ti.Tag! == _settings.Theme ? "✓  " : "     ") + title;
            }
        };
        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = menu;
        old?.Dispose();
    }

    public void OpenSettings()
    {
        _flyout.HideFlyout();
        if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
        var groups = _data?.Keys ?? Enumerable.Empty<string>();
        _settingsWindow = new SettingsWindow(_settings, _client, YasnoClient.SortGroups(groups).ToList());
        _settingsWindow.Closed += (_, _) =>
        {
            if (_settingsWindow?.Saved == true)
            {
                _settings = _settingsWindow.Result;
                _settings.Save();
                _notified.Clear();
                UpdateIcon();
                if (_data == null) _ = RefreshAsync();
            }
            _settingsWindow = null;
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    void SetTheme(string mode)
    {
        _settings.Theme = mode;
        _settings.Save();
        ReapplyTheme();
    }

    void ReapplyTheme()
    {
        Theme.Mode = _settings.Theme;
        Theme.Apply();
        _flyout.ApplyTheme();
        if (_flyout.IsVisible) RenderFlyout();
        _settingsWindow?.ApplyTheme();
        BuildMenu();
        UpdateIcon();
    }

    void OnPrefChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
        _flyout.Dispatcher.BeginInvoke(ReapplyTheme);
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPrefChanged;
        _icon.Visible = false;
        _icon.Dispose();
        if (_hIcon != IntPtr.Zero) Native.DestroyIcon(_hIcon);
    }
}

/// <summary>Контекстне меню у стилі Windows 11 (світла/темна тема, заокруглене виділення).</summary>
sealed class ModernMenuRenderer : WF.ToolStripProfessionalRenderer
{
    readonly Color _bg, _fg, _hover, _border, _sep;

    public ModernMenuRenderer(bool light) : base(new WF.ProfessionalColorTable())
    {
        RoundedEdges = true;
        _bg = light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(44, 44, 44);
        _fg = light ? Color.FromArgb(26, 26, 26) : Color.White;
        _hover = light ? Color.FromArgb(234, 234, 234) : Color.FromArgb(61, 61, 61);
        _border = light ? Color.FromArgb(220, 220, 220) : Color.FromArgb(70, 70, 70);
        _sep = light ? Color.FromArgb(225, 225, 225) : Color.FromArgb(64, 64, 64);
    }

    protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e) => e.Graphics.Clear(_bg);

    protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
    {
        using var p = new Pen(_border);
        e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
        using var path = Rounded(r, 4);
        using var b = new SolidBrush(_hover);
        g.FillPath(b, path);
    }

    protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = _fg;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
    {
        using var p = new Pen(_sep);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(p, 4, y, e.Item.Width - 4, y);
    }

    static GraphicsPath Rounded(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

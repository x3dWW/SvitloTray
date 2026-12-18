using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SvitloTray;

public partial class SettingsWindow : Window
{
    readonly YasnoClient _client;
    CancellationTokenSource? _streetCts, _houseCts, _groupCts;
    IdValue? _street, _house;
    string? _foundGroup;
    bool _suppress;

    public bool Saved { get; private set; }
    public AppSettings Result { get; private set; }

    public SettingsWindow(AppSettings s, YasnoClient client, List<string> groups)
    {
        InitializeComponent();
        _client = client;
        Result = s;
        SourceInitialized += (_, _) => ApplyTheme();

        // Початкові значення
        _suppress = true;
        if (s.StreetId is int sid && s.StreetName != null)
        {
            _street = new IdValue { Id = sid, Value = s.StreetName };
            StreetBox.Text = s.StreetName;
            HouseBox.IsEnabled = true;
            if (s.HouseId is int hid && s.HouseName != null)
            {
                _house = new IdValue { Id = hid, Value = s.HouseName };
                HouseBox.Text = s.HouseName;
            }
            if (s.Mode == "address" && s.Group != null) SetFound(s.Group);
        }
        _suppress = false;
        UpdateHints();

        if (groups.Count == 0)
            groups = Enumerable.Range(1, 6).SelectMany(i => new[] { $"{i}.1", $"{i}.2" }).ToList();
        GroupCombo.ItemsSource = groups;
        GroupCombo.SelectedItem = s.Group != null && groups.Contains(s.Group) ? s.Group : groups.FirstOrDefault();

        ModeManual.IsChecked = s.Mode == "manual";
        ModeAddress.IsChecked = s.Mode != "manual";
        ModeAddress.Checked += (_, _) => UpdateMode();
        ModeManual.Checked += (_, _) => UpdateMode();
        UpdateMode();

        try { AutostartBox.IsChecked = Autostart.IsEnabled; } catch { }
        NotifyBox.IsChecked = s.Notify;
        var mins = new[] { 5, 10, 15, 30, 60 };
        NotifyMinutes.ItemsSource = mins.Select(m => $"{m} хв").ToList();
        NotifyMinutes.SelectedIndex = Math.Max(0, Array.IndexOf(mins, s.NotifyMinutes));
        if (NotifyMinutes.SelectedIndex < 0) NotifyMinutes.SelectedIndex = 2;

        StreetBox.TextChanged += (_, _) => OnStreetTyped();
        HouseBox.TextChanged += (_, _) => OnHouseTyped();
        StreetBox.PreviewKeyDown += (_, e) => ListNav(e, StreetList);
        HouseBox.PreviewKeyDown += (_, e) => ListNav(e, HouseList);
        StreetList.PreviewMouseLeftButtonUp += (_, e) => PickFrom(StreetList, e.OriginalSource);
        HouseList.PreviewMouseLeftButtonUp += (_, e) => PickFrom(HouseList, e.OriginalSource);
        StreetList.KeyDown += (_, e) => { if (e.Key == Key.Enter) { PickStreet(StreetList.SelectedItem as IdValue); e.Handled = true; } };
        HouseList.KeyDown += (_, e) => { if (e.Key == Key.Enter) { PickHouse(HouseList.SelectedItem as IdValue); e.Handled = true; } };
        HouseBox.GotKeyboardFocus += (_, _) => { if (_street != null && _house == null && HouseList.Visibility != Visibility.Visible) OnHouseTyped(); };

        SaveBtn.Click += (_, _) => Save();
        CancelBtn.Click += (_, _) => Close();
        Loaded += (_, _) =>
        {
            if (TryFindResource("AccentButtonStyle") is Style accent) SaveBtn.Style = accent;
            if (ModeAddress.IsChecked == true && _street == null) StreetBox.Focus();
        };
    }

    public void ApplyTheme() => Theme.StyleWindow(this, 0);

    void UpdateMode()
    {
        bool addr = ModeAddress.IsChecked == true;
        AddressCard.Visibility = addr ? Visibility.Visible : Visibility.Collapsed;
        ManualCard.Visibility = addr ? Visibility.Collapsed : Visibility.Visible;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    void UpdateHints()
    {
        StreetHint.Visibility = StreetBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        HouseHint.Visibility = HouseBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        HouseHint.Text = _street == null ? "Спершу виберіть вулицю" : "Номер будинку, напр. 12А";
    }

    // ---------- Вулиця ----------

    async void OnStreetTyped()
    {
        UpdateHints();
        if (_suppress) return;
        _street = null; _house = null;
        _suppress = true; HouseBox.Text = ""; _suppress = false;
        HouseBox.IsEnabled = false;
        HouseList.Visibility = Visibility.Collapsed;
        ClearFound();
        UpdateHints();

        _streetCts?.Cancel();
        var cts = _streetCts = new CancellationTokenSource();
        var text = StreetBox.Text.Trim();
        if (text.Length < 2) { StreetList.Visibility = Visibility.Collapsed; return; }
        try
        {
            await Task.Delay(280, cts.Token);
            var res = await _client.SearchStreetsAsync(text, cts.Token);
            if (cts.IsCancellationRequested) return;
            ShowList(StreetList, res, "Вулицю не знайдено");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowError("Пошук недоступний: " + ex.Message); }
    }

    void PickStreet(IdValue? v)
    {
        if (v == null || v.Id == 0) return;
        _street = v;
        _suppress = true; StreetBox.Text = v.Value; StreetBox.CaretIndex = v.Value.Length; _suppress = false;
        StreetList.Visibility = Visibility.Collapsed;
        HouseBox.IsEnabled = true;
        UpdateHints();
        HouseBox.Focus();
    }

    // ---------- Будинок ----------

    async void OnHouseTyped()
    {
        UpdateHints();
        if (_suppress || _street == null) return;
        _house = null;
        ClearFound();

        _houseCts?.Cancel();
        var cts = _houseCts = new CancellationTokenSource();
        var text = HouseBox.Text.Trim();
        try
        {
            await Task.Delay(200, cts.Token);
            var res = await _client.SearchHousesAsync(_street.Id, text, cts.Token);
            if (cts.IsCancellationRequested) return;
            // точний збіг — вибираємо одразу
            var exact = res.FirstOrDefault(h => string.Equals(h.Value, text, StringComparison.OrdinalIgnoreCase));
            ShowList(HouseList, res, "Будинок не знайдено");
            if (exact != null && res.Count == 1) PickHouse(exact);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowError("Пошук недоступний: " + ex.Message); }
    }

    async void PickHouse(IdValue? v)
    {
        if (v == null || v.Id == 0 || _street == null) return;
        _house = v;
        _suppress = true; HouseBox.Text = v.Value; HouseBox.CaretIndex = v.Value.Length; _suppress = false;
        HouseList.Visibility = Visibility.Collapsed;
        UpdateHints();

        _groupCts?.Cancel();
        var cts = _groupCts = new CancellationTokenSource();
        ResultText.Text = "Визначаю чергу…";
        try
        {
            var g = await _client.GetGroupAsync(_street.Id, v.Id, cts.Token);
            if (cts.IsCancellationRequested) return;
            if (g == null) { ClearFound(); ResultText.Text = "Для цієї адреси черга не знайдена"; }
            else SetFound(g);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClearFound(); ShowError("Не вдалося визначити чергу: " + ex.Message); }
    }

    // ---------- Допоміжне ----------

    void ShowList(ListBox list, List<IdValue> items, string empty)
    {
        list.ItemsSource = items.Count > 0 ? items : new List<IdValue> { new() { Id = 0, Value = empty } };
        list.Visibility = Visibility.Visible;
        list.IsEnabled = items.Count > 0;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    void ListNav(KeyEventArgs e, ListBox list)
    {
        if (list.Visibility != Visibility.Visible || !list.IsEnabled) return;
        if (e.Key == Key.Down)
        {
            list.SelectedIndex = 0;
            (list.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && list.Items.Count > 0)
        {
            var first = list.Items[0] as IdValue;
            if (list == StreetList) PickStreet(first); else PickHouse(first);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            list.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
    }

    void PickFrom(ListBox list, object source)
    {
        if ((source as FrameworkElement)?.DataContext is not IdValue v) return;
        if (list == StreetList) PickStreet(v); else PickHouse(v);
    }

    void SetFound(string group)
    {
        _foundGroup = group;
        ResultText.Text = $"Ваша черга: {group}";
        ResultText.FontWeight = FontWeights.SemiBold;
        ResultGlyph.Text = "";
        ResultGlyph.SetResourceReference(TextBlock.ForegroundProperty, "Ok");
        ResultBox.SetResourceReference(Border.BackgroundProperty, "OkSoft");
    }

    void ClearFound()
    {
        _foundGroup = null;
        ResultText.Text = "Виберіть вулицю та будинок";
        ResultText.FontWeight = FontWeights.Normal;
        ResultGlyph.Text = "";
        ResultGlyph.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        ResultBox.SetResourceReference(Border.BackgroundProperty, "NeutralSoft");
    }

    void ShowError(string msg)
    {
        ErrorText.Text = msg;
        ErrorText.Visibility = Visibility.Visible;
    }

    void Save()
    {
        var s = new AppSettings
        {
            Theme = Result.Theme,
            Notify = NotifyBox.IsChecked == true,
            NotifyMinutes = new[] { 5, 10, 15, 30, 60 }[Math.Max(0, NotifyMinutes.SelectedIndex)]
        };
        if (ModeAddress.IsChecked == true)
        {
            if (_foundGroup == null || _street == null || _house == null)
            {
                ShowError("Виберіть вулицю та будинок зі списку, щоб визначити чергу.");
                return;
            }
            s.Mode = "address";
            s.Group = _foundGroup;
            s.StreetId = _street.Id; s.StreetName = _street.Value;
            s.HouseId = _house.Id; s.HouseName = _house.Value;
        }
        else
        {
            if (GroupCombo.SelectedItem is not string g) { ShowError("Виберіть чергу."); return; }
            s.Mode = "manual";
            s.Group = g;
            // адресу зберігаємо, щоб не вводити заново
            s.StreetId = _street?.Id; s.StreetName = _street?.Value;
            s.HouseId = _house?.Id; s.HouseName = _house?.Value;
        }
        try { Autostart.Set(AutostartBox.IsChecked == true); } catch { }
        Result = s;
        Saved = true;
        Close();
    }
}

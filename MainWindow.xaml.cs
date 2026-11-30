using Microsoft.Win32;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Devices.Geolocation;
using Brush = System.Windows.Media.Brush;
using Image = System.Windows.Controls.Image;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using Orientation = System.Windows.Controls.Orientation;
using FontFamily = System.Windows.Media.FontFamily;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using TextBox = System.Windows.Controls.TextBox;

namespace NetAtlas;

public partial class MainWindow : Window
{
    readonly NetworkProbe probe = new();
    readonly DispatcherTimer fastTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer networkTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly Dictionary<string, ProbeResult> results = [];
    readonly Dictionary<string, string> dnsResults = [];
    readonly System.Windows.Forms.NotifyIcon tray;
    AppConfig config = AppConfig.Load();
    bool refreshing;
    string proxySignature = "";
    int tick;
    City selected = WorldClock.Cities.First(c => c.Name == "北京");
    Geolocator? locator;

    public MainWindow()
    {
        App.Log("Window constructor");
        InitializeComponent();
        App.Log("Window initialized");
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(config.WindowLeft ?? area.Right - Width - 16, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(config.WindowTop ?? area.Top + 16, area.Top, Math.Max(area.Top, area.Bottom - Height));
        tray = new System.Windows.Forms.NotifyIcon { Text = "See Ya", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Information, Visible = true };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWidget);
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("显示", null, (_, _) => Dispatcher.Invoke(ShowWidget));
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(() => { tray.Visible = false; System.Windows.Application.Current.Shutdown(); }));
        tray.ContextMenuStrip = menu;
        ApplyAutoStart();
        App.Log("Window configured");
        Loaded += async (_, _) =>
        {
            App.Log($"Window loaded handle={new System.Windows.Interop.WindowInteropHelper(this).Handle} visible={IsVisible} left={Left} top={Top} size={ActualWidth}x{ActualHeight}");
            UpdateClocks();
            fastTimer.Tick += (_, _) => { tick++; UpdateClocks(); if (tick % 60 == 0) WorldImage.Source = WorldMap.Render(DateTime.UtcNow, selected); };
            fastTimer.Start();
            networkTimer.Tick += async (_, _) => await RefreshAll();
            networkTimer.Start();
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            await RefreshAll();
            await StartLocation();
        };
        Closed += (_, _) => { fastTimer.Stop(); networkTimer.Stop(); NetworkChange.NetworkAddressChanged -= OnNetworkChanged; probe.Dispose(); tray.Dispose(); };
    }
    void OnNetworkChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(async () => { foreach (var key in ProfileKeys()) probe.Reset(key.Key); await RefreshAll(); });
    internal void ShowWidget() { Show(); WindowState = WindowState.Normal; Activate(); }
    void ApplyAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        key?.DeleteValue("NetAtlas", false);
        if (config.AutoStart) key?.SetValue("See Ya", "\"" + Environment.ProcessPath + "\"");
        else key?.DeleteValue("See Ya", false);
    }
    List<(string Key, string Name, ProxyProfile? Profile)> ProfileKeys()
    {
        var list = new List<(string, string, ProxyProfile?)> { ("direct", "直连", null), ("system", "系统代理", null) };
        list.AddRange(config.Proxies.Select(p => ("custom:" + p.Name, p.Name, (ProxyProfile?)p)));
        return list;
    }
    async Task RefreshAll()
    {
        if (refreshing) return;
        refreshing = true;
        var signature = SystemProxySignature();
        if (signature != proxySignature) { probe.Reset("system"); proxySignature = signature; }
        FooterText.Text = "正在刷新 · " + DateTime.Now.ToString("HH:mm:ss");
        RenderAdapters();
        var tasks = ProfileKeys().Select(async p =>
        {
            try { var result = await probe.CheckAsync(p.Key, p.Profile, CancellationToken.None); await Dispatcher.InvokeAsync(() => { results[p.Key] = result; RenderProfiles(); }); }
            catch (Exception e) { await Dispatcher.InvokeAsync(() => dnsResults[p.Key] = e.Message); }
        });
        await Task.WhenAll(tasks);
        RenderProfiles();
        FooterText.Text = "已更新 · " + DateTime.Now.ToString("HH:mm:ss") + " · 每 5 秒探测";
        refreshing = false;
    }
    static string SystemProxySignature()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
        return $"{key?.GetValue("ProxyEnable")}|{key?.GetValue("ProxyServer")}|{key?.GetValue("AutoConfigURL")}";
    }
    void RenderProfiles()
    {
        ProfilesList.Items.Clear();
        foreach (var p in ProfileKeys())
        {
            var panel = Card();
            var heading = Label(p.Name, 14, Ink(), true);
            heading.FontFamily = new FontFamily("Segoe UI");
            panel.Children.Add(heading);
            if (results.TryGetValue(p.Key, out var result))
            {
                AddAddress(panel, "IPv4", result.V4, true);
                AddAddress(panel, "IPv6", result.V6, false);
            }
            else panel.Children.Add(Label("正在探测…", 11, Muted()));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2,2,0,0) };
            var button = new Button { Content = "探测 DNS", Style = (Style)System.Windows.Application.Current.Resources["LinkButton"], HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false; button.Content = "探测中…";
                dnsResults[p.Key] = await probe.TestDnsAsync(p.Key, p.Profile, CancellationToken.None);
                RenderProfiles();
            };
            row.Children.Add(button);
            if (results.TryGetValue(p.Key, out var checkedResult)) row.Children.Add(Label(" · " + checkedResult.CheckedAt.ToString("HH:mm:ss"), 10, Muted()));
            panel.Children.Add(row);
            if (dnsResults.TryGetValue(p.Key, out var dns))
            {
                var parts = dns.Split('\n', 2);
                panel.Children.Add(new Expander { Header = "实际 DNS：" + parts[0], Content = Label(parts.Length > 1 ? parts[1] : dns, 10, Ink(), false, true), Foreground = Muted(), FontSize = 10, Margin = new Thickness(2,3,2,3) });
            }
            ProfilesList.Items.Add(new Border { Child = panel, BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(70,119,194,218)), BorderThickness = new Thickness(0,0,0,1) });
        }
    }
    void AddAddress(StackPanel panel, string family, AddressResult address, bool showGeo)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,1,0,0) };
        line.Children.Add(Label(family, 10, Muted()));
        var geo = address.Geo;
        if (geo != null) line.Children.Add(Flag(geo.Code));
        var value = Label(address.Ip ?? (family == "IPv6" ? "无 IPv6" : "未获取"), family == "IPv4" ? 14 : 11, Ink(), family == "IPv4");
        value.ToolTip = address.Error ?? (geo == null ? null : $"{geo.Country} {geo.Region} {geo.City} · {geo.Isp} · ASN {geo.Asn}");
        line.Children.Add(value);
        panel.Children.Add(line);
        if (showGeo && geo != null) panel.Children.Add(Label($"{geo.Country} · {geo.City} · {geo.Isp} · AS{geo.Asn}", 10, Muted()));
        else if (showGeo && address.Error != null) panel.Children.Add(Label(address.Error, 10, Muted()));
    }
    static StackPanel Card() => new() { Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(34,118,184,207)), Margin = new Thickness(0,0,0,3) };
    static Brush Ink() => new SolidColorBrush(System.Windows.Media.Color.FromRgb(233,247,251));
    static Brush Muted() => new SolidColorBrush(System.Windows.Media.Color.FromRgb(154,186,198));
    static TextBlock Label(string value, double size, Brush color, bool bold = false, bool wrap = false) => new() { Text = value, FontSize = size, Foreground = color, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, MaxWidth = 255, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3,1,3,1) };
    static Image Flag(string code)
    {
        var image = new Image { Width = 20, Height = 14, Margin = new Thickness(2,0,5,0) };
        var path = Path.Combine(AppContext.BaseDirectory, "flags", code.ToLowerInvariant() + ".png");
        if (File.Exists(path)) image.Source = new BitmapImage(new Uri(path));
        return image;
    }
    void RenderAdapters()
    {
        AdaptersList.Items.Clear();
        foreach (var line in NetworkProbe.AdapterLines())
        {
            var card = Card();
            card.Children.Add(Label(line, 10, Ink(), false, true));
            AdaptersList.Items.Add(card);
        }
    }
    async Task StartLocation()
    {
        try
        {
            var access = await Geolocator.RequestAccessAsync();
            if (access != GeolocationAccessStatus.Allowed) { LocationText.Text = "Windows 定位未授权；仍可查看公网 IP 估算城市。"; return; }
            locator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default, MovementThreshold = 100 };
            locator.PositionChanged += (_, args) => Dispatcher.Invoke(() => ShowPosition(args.Position));
            ShowPosition(await locator.GetGeopositionAsync());
        }
        catch (Exception e) { LocationText.Text = "系统定位暂不可用：" + e.Message; }
    }
    void ShowPosition(Geoposition position)
    {
        var point = position.Coordinate.Point.Position;
        LocationText.Text = $"纬度 {point.Latitude:F5}° · 经度 {point.Longitude:F5}°\n精度约 {position.Coordinate.Accuracy:F0} 米 · {NearbyCity.Find(point.Latitude,point.Longitude)}\n来源：Windows 系统定位（不是 IP 地址）";
    }
    void UpdateClocks()
    {
        var utc = DateTime.UtcNow;
        CitiesList.Items.Clear();
        foreach (var city in WorldClock.Cities)
        {
            var item = new Button { Content = $"{city.Name}   {WorldClock.LocalTime(city,utc):MM-dd HH:mm:ss}", Background = Brushes.Transparent, Foreground = Ink(), BorderThickness = new Thickness(0), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left, Padding = new Thickness(2,3,0,3) };
            item.Click += (_, _) => SelectCity(city);
            CitiesList.Items.Add(item);
        }
        SelectedCityText.Text = $"{selected.Name} · {WorldClock.LocalTime(selected,utc):yyyy-MM-dd HH:mm:ss}  ·  {WorldClock.SunTimes(selected,utc)}";
        if (WorldImage.Source == null) WorldImage.Source = WorldMap.Render(utc, selected);
    }
    void SelectCity(City city) { selected = city; WorldImage.Source = WorldMap.Render(DateTime.UtcNow, selected); UpdateClocks(); }
    void MapClick(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(WorldImage);
        var x = pos.X / WorldImage.ActualWidth * WorldMap.Width;
        var y = pos.Y / WorldImage.ActualHeight * WorldMap.Height;
        SelectCity(WorldClock.Cities.MinBy(c => Math.Pow((c.Lon+180)*2-x,2)+Math.Pow((90-c.Lat)*2-y,2))!);
    }
    void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != sender) return;
        Dispatcher.BeginInvoke(() => { AddressesScroll?.ScrollToTop(); WorldScroll?.ScrollToTop(); }, DispatcherPriority.Loaded);
    }
    void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        MoveCard();
    }
    void DragSurface(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || e.Handled) return;
        for (DependencyObject? node = e.OriginalSource as DependencyObject; node != null;)
        {
            if (node is ButtonBase or TabItem or Image or ScrollBar or TextBox or PasswordBox) return;
            try { node = VisualTreeHelper.GetParent(node); }
            catch { break; }
        }
        e.Handled = true;
        MoveCard();
    }
    void MoveCard()
    {
        try
        {
            DragMove();
            config.WindowLeft = Left;
            config.WindowTop = Top;
            config.Save();
        }
        catch (InvalidOperationException) { }
    }
    void Hide_Click(object sender, RoutedEventArgs e) => Hide();
    async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAll();
    void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(config) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        config = dialog.Config;
        config.Save(); ApplyAutoStart();
        foreach (var p in ProfileKeys()) probe.Reset(p.Key);
        results.Clear(); dnsResults.Clear();
        _ = RefreshAll();
    }
}

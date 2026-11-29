using System.Windows;
using System.Windows.Controls;
using Control = System.Windows.Controls.Control;
using ListBox = System.Windows.Controls.ListBox;
using TextBox = System.Windows.Controls.TextBox;
using CheckBox = System.Windows.Controls.CheckBox;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using MessageBox = System.Windows.MessageBox;

namespace NetAtlas;

public sealed class SettingsWindow : Window
{
    readonly Dictionary<string, (string User, string Password)> pendingCredentials = [];
    readonly HashSet<string> removedCredentials = [];
    readonly ListBox list = new() { Height = 150 };
    readonly TextBox name = new() { Margin = new Thickness(0,3,0,8) };
    readonly TextBox url = new() { Margin = new Thickness(0,3,0,8), Text = "http://127.0.0.1:8080" };
    readonly TextBox user = new() { Margin = new Thickness(0,3,0,8) };
    readonly PasswordBox password = new() { Margin = new Thickness(0,3,0,8) };
    readonly CheckBox autostart = new() { Content = "登录 Windows 后自动启动", Margin = new Thickness(0,8,0,10) };
    public AppConfig Config { get; }
    public SettingsWindow(AppConfig old)
    {
        Config = new AppConfig { AutoStart = old.AutoStart, WindowLeft = old.WindowLeft, WindowTop = old.WindowTop, Proxies = old.Proxies.Select(p => new ProxyProfile { Name = p.Name, Url = p.Url, Username = p.Username }).ToList() };
        Title = "See Ya · 设置"; Width = 420; Height = 620; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(20,35,48));
        Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(233,247,251));
        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        var fieldBackground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(31,54,68));
        var fieldForeground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(233,247,251));
        foreach (var field in new Control[] { list, name, url, user, password })
        {
            field.Background = fieldBackground;
            field.Foreground = fieldForeground;
        }
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "自定义 HTTP 代理", FontSize = 17, FontWeight = FontWeights.Bold });
        panel.Children.Add(new TextBlock { Text = "可添加多个出口；代理密码保存在 Windows 凭据库。", Margin = new Thickness(0,4,0,10), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(list);
        AddField(panel,"名称",name); AddField(panel,"地址，例如 http://127.0.0.1:7897",url);
        AddField(panel,"用户名（可选）",user); AddField(panel,"密码（可选）",password);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var add = new Button { Content = "添加 / 更新", Padding = new Thickness(12,6,12,6), Margin = new Thickness(0,0,8,0) };
        add.Click += (_, _) => AddProxy(); row.Children.Add(add);
        var remove = new Button { Content = "删除选中", Padding = new Thickness(12,6,12,6) };
        remove.Click += (_, _) => RemoveProxy(); row.Children.Add(remove);
        panel.Children.Add(row);
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ProxyProfile p) { name.Text = p.Name; url.Text = p.Url; user.Text = p.Username; password.Password = ""; } };
        autostart.IsChecked = Config.AutoStart; panel.Children.Add(autostart);
        var save = new Button { Content = "保存设置", Padding = new Thickness(12,8,12,8), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        save.Click += (_, _) =>
        {
            foreach (var oldName in removedCredentials) CredentialStore.Delete(oldName);
            foreach (var (proxyName, credential) in pendingCredentials) CredentialStore.Set(proxyName, credential.User, credential.Password);
            Config.AutoStart = autostart.IsChecked == true;
            DialogResult = true;
        };
        panel.Children.Add(save);
        Content = new ScrollViewer { Content = panel };
        RenderList();
    }
    static void AddField(StackPanel panel, string label, Control input)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0,6,0,0) });
        panel.Children.Add(input);
    }
    void RenderList() { list.ItemsSource = null; list.ItemsSource = Config.Proxies; list.DisplayMemberPath = nameof(ProxyProfile.Name); }
    void AddProxy()
    {
        var n = name.Text.Trim();
        if (string.IsNullOrWhiteSpace(n) || !Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "http" || uri.Port <= 0)
        { MessageBox.Show(this, "请填写名称和有效的 HTTP 代理地址。", "输入无效"); return; }
        var previous = Config.Proxies.FirstOrDefault(p => p.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        if (previous != null) Config.Proxies.Remove(previous);
        Config.Proxies.Add(new ProxyProfile { Name = n, Url = uri.ToString(), Username = user.Text.Trim() });
        removedCredentials.Remove(n);
        if (!string.IsNullOrEmpty(password.Password)) pendingCredentials[n] = (user.Text.Trim(), password.Password);
        else if (previous != null && previous.Username != user.Text.Trim()) removedCredentials.Add(n);
        RenderList();
        name.Clear(); user.Clear(); password.Clear();
    }
    void RemoveProxy()
    {
        if (list.SelectedItem is not ProxyProfile p) return;
        Config.Proxies.Remove(p); removedCredentials.Add(p.Name); pendingCredentials.Remove(p.Name); RenderList();
    }
}

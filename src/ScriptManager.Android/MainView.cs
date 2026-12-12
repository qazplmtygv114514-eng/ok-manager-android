using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ScriptManager.Android;

public sealed class MainView : UserControl
{
    private readonly ObservableCollection<ScriptEntry> _all = new();
    private readonly StackPanel _list = new() { Spacing = 10 };
    private readonly TextBox _search = new() { Watermark = "搜索游戏或脚本…", Height = 48, FontSize = 16 };
    private readonly TextBlock _count = new() { Opacity = .65, FontSize = 12 };
    private readonly TextBlock _detailTitle = new() { FontSize = 20, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detailDescription = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Opacity = .8 };
    private readonly TextBlock _detailCompatibility = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detailUrl = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DodgerBlue };
    private readonly Button _openHomepage = new() { Content = "打开项目主页", HorizontalAlignment = HorizontalAlignment.Left };
    private string _selectedHomepage = "";
    private readonly Border _detailPanel;
    private string _category = "全部";

    public MainView()
    {
        Background = new SolidColorBrush(Color.Parse("#0B1020"));
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(18, 22, 18, 14) };
        var header = new StackPanel { Spacing = 4 };
        header.Children.Add(new TextBlock { Text = "OK脚本管家", FontSize = 27, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        header.Children.Add(new TextBlock { Text = "游戏脚本集中管理 · Android 版", FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#AAB5CE")) });
        _count.Foreground = new SolidColorBrush(Color.Parse("#8190AE"));
        header.Children.Add(_count);
        root.Children.Add(header);

        _search.Margin = new Thickness(0, 18, 0, 12);
        _search.Background = new SolidColorBrush(Color.Parse("#18223A"));
        _search.Foreground = Brushes.White;
        _search.BorderBrush = new SolidColorBrush(Color.Parse("#34415F"));
        _search.TextChanged += (_, _) => RenderList();
        Grid.SetRow(_search, 1);
        root.Children.Add(_search);

        var categories = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var category in new[] { "全部", "游戏自动化", "工具" })
        {
            var button = new Button { Content = category, Padding = new Thickness(14, 8), CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(Color.Parse(category == "全部" ? "#4568E8" : "#18223A")), Foreground = Brushes.White };
            button.Click += (_, _) => { _category = category; RenderList(); };
            categories.Children.Add(button);
        }
        Grid.SetRow(categories, 2);
        root.Children.Add(categories);

        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 3);
        root.Children.Add(scroll);

        _detailPanel = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#18223A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#34415F")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Spacing = 8, Children = { _detailTitle, _detailDescription, _detailCompatibility, _detailUrl, _openHomepage } }
        };
        Grid.SetRow(_detailPanel, 4);
        root.Children.Add(_detailPanel);
        Content = root;
        _openHomepage.Click += (_, _) => OpenHomepage();

        LoadCatalog();
        RenderList();
    }

    private void LoadCatalog()
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var stream = assembly.GetManifestResourceStream(resource);
                if (stream is null) continue;
                using var document = JsonDocument.Parse(stream);
                var json = document.RootElement;
                var id = GetString(json, "id");
                var name = GetString(json, "name");
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) continue;
                var capability = AndroidProjectCompatibility.Analyze(json);
                var sourceCount = json.TryGetProperty("sources", out var sources) && sources.ValueKind == JsonValueKind.Array ? sources.GetArrayLength() : 0;
                _all.Add(new ScriptEntry(id, name, GetString(json, "description"), GetString(json, "category"),
                    GetString(json, "homepageUrl"), sourceCount, capability));
            }
            catch { /* A malformed catalog entry must not prevent the app from opening. */ }
        }
    }

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private void RenderList()
    {
        _list.Children.Clear();
        var query = _search.Text?.Trim() ?? "";
        var entries = _all.Where(x =>
            (_category == "全部" || x.Category == _category) &&
            (query.Length == 0 || x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             x.Description.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => x.Name).ToList();

        var runnable = _all.Count(x => x.Capability.CanRunOnDevice);
        _count.Text = $"已收录 {_all.Count} 个项目 · 安卓可运行声明 {runnable} 个";
        foreach (var entry in entries)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#141E34")),
                BorderBrush = new SolidColorBrush(Color.Parse("#293754")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14)
            };
            var stack = new StackPanel { Spacing = 6 };
            stack.Children.Add(new TextBlock { Text = entry.Name, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            stack.Children.Add(new TextBlock { Text = entry.Description, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#AAB5CE")), TextWrapping = TextWrapping.Wrap, MaxHeight = 52 });
            var row = new DockPanel();
            var status = new TextBlock
            {
                Text = entry.Capability.Label,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse(entry.Capability.CanRunOnDevice ? "#75D6A1" : "#F0B86B")),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(status);
            var detail = new Button { Content = "查看详情", Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Right };
            detail.Click += (_, _) => ShowDetails(entry);
            DockPanel.SetDock(detail, Dock.Right);
            row.Children.Add(detail);
            stack.Children.Add(row);
            card.Child = stack;
            _list.Children.Add(card);
        }
        if (entries.Count == 0)
            _list.Children.Add(new TextBlock { Text = "没有找到匹配的项目。", Foreground = Brushes.White, Margin = new Thickness(4, 18) });
    }

    private void ShowDetails(ScriptEntry entry)
    {
        _selectedHomepage = entry.HomepageUrl;
        _openHomepage.IsVisible = Uri.TryCreate(_selectedHomepage, UriKind.Absolute, out var homeUri) &&
                                  (homeUri.Scheme == "https" || homeUri.Scheme == "http");
        _detailTitle.Text = entry.Name;
        _detailDescription.Text = entry.Description;
        _detailCompatibility.Text = $"{entry.Capability.Label}\n{entry.Capability.Description}";
        _detailUrl.Text = string.IsNullOrWhiteSpace(entry.HomepageUrl) ? "暂无项目主页" : entry.HomepageUrl;
        _detailPanel.IsVisible = true;
    }

    private void OpenHomepage()
    {
        if (!Uri.TryCreate(_selectedHomepage, UriKind.Absolute, out var uri)) return;
        try
        {
            var intent = new Android.Content.Intent(Android.Content.Intent.ActionView, Android.Net.Uri.Parse(uri.ToString()));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Android.App.Application.Context.StartActivity(intent);
        }
        catch { _detailCompatibility.Text = "无法打开项目主页，请检查设备是否有可用浏览器。"; }
    }

    private sealed record ScriptEntry(
        string Id, string Name, string Description, string Category,
        string HomepageUrl, int SourceCount, AndroidProjectCapability Capability);
}

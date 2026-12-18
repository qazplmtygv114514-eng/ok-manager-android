using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Button = Avalonia.Controls.Button;
using Orientation = Avalonia.Layout.Orientation;

namespace ScriptManager.Android;

public sealed class MainView : UserControl
{
    private readonly ObservableCollection<ScriptEntry> _all = new();
    private readonly StackPanel _list = new() { Spacing = 10 };
    private readonly TextBox _search = new() { PlaceholderText = "搜索游戏或脚本…", Height = 48, FontSize = 16 };
    private readonly TextBlock _count = new() { Opacity = .65, FontSize = 12 };
    private readonly TextBlock _detailTitle = new() { FontSize = 20, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detailDescription = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Opacity = .8 };
    private readonly TextBlock _detailCompatibility = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detailUrl = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DodgerBlue };
    private readonly TextBlock _downloadStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _openHomepage = new() { Content = "打开项目主页", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _checkRelease = new() { Content = "检查 GitHub 下载", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _downloadAsset = new() { Content = "下载到本机文件库", HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false };
    private readonly Button _cancelDownload = new() { Content = "取消下载", HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false };
    private readonly AndroidGitHubReleaseService _releaseService = new();
    private readonly AndroidMirrorChyanService _mirrorChyanService = new();
    private readonly TextBox _mirrorCdkInput = new() { PlaceholderText = "Mirror酱 CDK（仅保存在本次运行内存中）", PasswordChar = '●', Height = 44 };
    private readonly AndroidDownloadQueue _downloadQueue;
    private readonly AndroidFileLibrary _fileLibrary;
    private readonly AndroidApkInstaller _apkInstaller = new();
    private readonly string _downloadDirectory;
    private readonly Button _libraryToggle = new() { Content = "下载库", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _accessibilityButton = new() { Content = "开启辅助功能", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _accessibilityStatus = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private bool _showLibrary;
    private string _selectedHomepage = "";
    private string _selectedProjectId = "";
    private JsonElement _selectedManifest;
    private AndroidProjectCapability? _selectedCapability;
    private AndroidReleaseAsset? _selectedAsset;
    private readonly Border _detailPanel;
    private string _category = "全部";

    public MainView()
    {
        AndroidStartupDiagnostics.Mark("MainView constructor entered");
        Background = new SolidColorBrush(Color.Parse("#0B1020"));
        _downloadDirectory = Path.Combine(
            global::Android.App.Application.Context.FilesDir?.AbsolutePath ?? global::Android.App.Application.Context.CacheDir!.AbsolutePath,
            "downloads");
        _fileLibrary = new AndroidFileLibrary(_downloadDirectory);
        _downloadQueue = new AndroidDownloadQueue(_downloadDirectory);
        _downloadQueue.ProgressChanged += OnDownloadProgress;
        AndroidStartupDiagnostics.Mark("MainView services initialized");

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(18, 22, 18, 14) };
        var header = new StackPanel { Spacing = 4 };
        header.Children.Add(new TextBlock { Text = "OK脚本管家", FontSize = 27, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        header.Children.Add(new TextBlock { Text = "项目目录 · 下载管理 · Android 版", FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#AAB5CE")) });
        _count.Foreground = new SolidColorBrush(Color.Parse("#8190AE"));
        header.Children.Add(_count);
        header.Children.Add(_libraryToggle);
        header.Children.Add(_accessibilityStatus);
        header.Children.Add(_accessibilityButton);
        _accessibilityButton.Click += (_, _) => OpenAccessibilitySettings();
        AttachedToVisualTree += (_, _) =>
        {
            OkManagerAccessibilityService.ConnectionChanged += OnAccessibilityConnectionChanged;
            UpdateAccessibilityStatus();
        };
        DetachedFromVisualTree += (_, _) => OkManagerAccessibilityService.ConnectionChanged -= OnAccessibilityConnectionChanged;
        _libraryToggle.Click += async (_, _) =>
        {
            _showLibrary = !_showLibrary;
            _libraryToggle.Content = _showLibrary ? "返回项目目录" : "下载库";
            if (_detailPanel is not null) _detailPanel.IsVisible = false;
            if (_showLibrary)
                await RenderLibraryAsync();
            else
                RenderList();
        };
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

        var detailActions = new StackPanel { Spacing = 8 };
        detailActions.Children.Add(_openHomepage);
        detailActions.Children.Add(_checkRelease);
        detailActions.Children.Add(_downloadAsset);
        detailActions.Children.Add(_cancelDownload);
        _detailPanel = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#18223A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#34415F")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Spacing = 8, Children = { _detailTitle, _detailDescription, _detailCompatibility, _detailUrl, _mirrorCdkInput, _downloadStatus, detailActions } }
        };
        Grid.SetRow(_detailPanel, 4);
        root.Children.Add(_detailPanel);
        Content = root;
        AndroidStartupDiagnostics.Mark("MainView visual tree assigned");

        _openHomepage.Click += (_, _) => OpenHomepage();
        _checkRelease.Click += async (_, _) => await CheckReleaseAsync();
        _downloadAsset.Click += async (_, _) => await DownloadSelectedAssetAsync();
        _cancelDownload.Click += (_, _) =>
        {
            if (_downloadQueue.Cancel(_selectedProjectId))
                _downloadStatus.Text = "已请求取消下载…";
        };

        AndroidStartupDiagnostics.Mark("MainView loading embedded catalog");
        LoadCatalog();
        AndroidStartupDiagnostics.Mark($"MainView catalog loaded: {_all.Count} entries");
        RenderList();
        AndroidStartupDiagnostics.Mark("MainView initial list rendered");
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
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private void RenderList()
    {
        if (_showLibrary)
        {
            _ = RenderLibraryAsync();
            return;
        }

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

    private async Task RenderLibraryAsync()
    {
        _list.Children.Clear();
        _list.Children.Add(new TextBlock
        {
            Text = "本机下载文件库",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White
        });

        try
        {
            var files = await _fileLibrary.ListAsync();
            if (files.Count == 0)
            {
                _list.Children.Add(new TextBlock
                {
                    Text = "暂时没有下载文件。项目下载完成后会保存在这里。",
                    Foreground = new SolidColorBrush(Color.Parse("#AAB5CE")),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(4, 12)
                });
                return;
            }

            foreach (var file in files)
            {
                var card = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#141E34")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#293754")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12)
                };
                var panel = new StackPanel { Spacing = 6 };
                panel.Children.Add(new TextBlock
                {
                    Text = file.FileName,
                    FontSize = 14,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap
                });
                panel.Children.Add(new TextBlock
                {
                    Text = $"{file.SizeBytes / 1024d / 1024d:F1} MB · {file.ModifiedAt.ToLocalTime():yyyy-MM-dd HH:mm}",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.Parse("#8190AE"))
                });
                var delete = new Button { Content = "删除文件", HorizontalAlignment = HorizontalAlignment.Left };
                delete.Click += async (_, _) =>
                {
                    try
                    {
                        await _fileLibrary.DeleteAsync(file.FileName);
                        await RenderLibraryAsync();
                    }
                    catch (Exception ex)
                    {
                        _downloadStatus.Text = $"删除失败：{ex.Message}";
                    }
                };
                if (Path.GetExtension(file.FileName).Equals(".apk", StringComparison.OrdinalIgnoreCase))
                {
                    var install = new Button { Content = "交给 Android 安装器", HorizontalAlignment = HorizontalAlignment.Left };
                    install.Click += async (_, _) =>
                    {
                        install.IsEnabled = false;
                        try
                        {
                            await _apkInstaller.InstallAsync(file.FullPath);
                        }
                        catch (Exception ex)
                        {
                            _downloadStatus.Text = $"无法启动系统安装器：{ex.Message}";
                        }
                        finally
                        {
                            install.IsEnabled = true;
                        }
                    };
                    panel.Children.Add(install);
                }

                panel.Children.Add(delete);
                card.Child = panel;
                _list.Children.Add(card);
            }
        }
        catch (Exception ex)
        {
            _list.Children.Add(new TextBlock
            {
                Text = $"无法读取下载库：{ex.Message}",
                Foreground = Brushes.OrangeRed,
                TextWrapping = TextWrapping.Wrap
            });
        }
    }

    private void ShowDetails(ScriptEntry entry)
    {
        _selectedProjectId = entry.Id;
        _selectedHomepage = entry.HomepageUrl;
        _selectedCapability = entry.Capability;
        _selectedAsset = null;
        _downloadAsset.IsEnabled = false;
        _cancelDownload.IsEnabled = false;
        _downloadStatus.Text = "";
        _openHomepage.IsVisible = Uri.TryCreate(_selectedHomepage, UriKind.Absolute, out var homeUri) &&
                                  (homeUri.Scheme == "https" || homeUri.Scheme == "http");
        _detailTitle.Text = entry.Name;
        _detailDescription.Text = entry.Description;
        _detailCompatibility.Text = $"{entry.Capability.Label}\n{entry.Capability.Description}";
        _detailUrl.Text = string.IsNullOrWhiteSpace(entry.HomepageUrl) ? "暂无项目主页" : entry.HomepageUrl;
        _selectedManifest = FindManifest(entry.Id);
        var hasMirrorSource = _selectedManifest.ValueKind == JsonValueKind.Object &&
            _selectedManifest.TryGetProperty("sources", out var sources) &&
            sources.ValueKind == JsonValueKind.Array &&
            sources.EnumerateArray().Any(s => GetString(s, "type").Equals("MirrorChyan", StringComparison.OrdinalIgnoreCase));
        _mirrorCdkInput.IsVisible = hasMirrorSource;
        _checkRelease.IsEnabled = _selectedManifest.ValueKind == JsonValueKind.Object &&
            _selectedManifest.TryGetProperty("sources", out var availableSources) &&
            availableSources.ValueKind == JsonValueKind.Array &&
            availableSources.EnumerateArray().Any(s =>
                GetString(s, "type").Equals("GitHubRelease", StringComparison.OrdinalIgnoreCase) ||
                GetString(s, "type").Equals("MirrorChyan", StringComparison.OrdinalIgnoreCase));
        _detailPanel.IsVisible = true;
    }

    private static JsonElement FindManifest(string id)
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var stream = assembly.GetManifestResourceStream(resource);
                if (stream is null) continue;
                using var document = JsonDocument.Parse(stream);
                if (GetString(document.RootElement, "id").Equals(id, StringComparison.OrdinalIgnoreCase))
                    return document.RootElement.Clone();
            }
            catch { }
        }
        return default;
    }

    private async Task CheckReleaseAsync()
    {
        if (_selectedManifest.ValueKind != JsonValueKind.Object)
            return;

        _checkRelease.IsEnabled = false;
        _downloadAsset.IsEnabled = false;
        _selectedAsset = null;
        _downloadStatus.Text = "正在检查可用下载源…";
        try
        {
            var sources = _selectedManifest.GetProperty("sources");
            var mirrorConfiguredButSkipped = false;
            for (var i = 0; i < sources.GetArrayLength(); i++)
            {
                var source = sources[i];
                var type = GetString(source, "type");

                if (type.Equals("MirrorChyan", StringComparison.OrdinalIgnoreCase))
                {
                    var cdk = _mirrorCdkInput.Text?.Trim() ?? "";
                    if (cdk.Length == 0)
                    {
                        mirrorConfiguredButSkipped = true;
                        continue;
                    }

                    _selectedAsset = await _mirrorChyanService.FindAssetAsync(
                        source, cdk, _selectedHomepage);
                }
                else if (type.Equals("GitHubRelease", StringComparison.OrdinalIgnoreCase))
                {
                    var assets = await _releaseService.FindAssetsAsync(_selectedManifest, i);
                    _selectedAsset = assets.FirstOrDefault();
                }
                else
                {
                    continue;
                }

                if (_selectedAsset is null)
                    continue;

                var size = _selectedAsset.SizeBytes > 0
                    ? $" · {(_selectedAsset.SizeBytes / 1024d / 1024d):F1} MB"
                    : "";
                var platformWarning = _selectedCapability?.CanRunOnDevice == true
                    ? "检测到安卓平台声明；安装前仍需核对 APK 签名和系统兼容性。"
                    : "注意：该项目没有安卓运行声明，下载内容可能是 Windows 版本，不能在手机本机执行。";
                var credentialNote = type.Equals("MirrorChyan", StringComparison.OrdinalIgnoreCase)
                    ? "\nCDK仅保存在本次运行内存中，不会写入文件。"
                    : "";
                _downloadStatus.Text = $"最新版本：{_selectedAsset.Version}\n文件：{_selectedAsset.AssetName}{size}\n{platformWarning}{credentialNote}\n下载仅保存到应用私有文件库，不会自动安装或执行。";
                _downloadAsset.IsEnabled = true;
                return;
            }

            _downloadStatus.Text = mirrorConfiguredButSkipped
                ? "该项目优先使用 Mirror酱，但尚未输入 CDK；当前没有可用的 GitHub 备用源。"
                : "没有找到可用的下载源。";
        }
        catch (Exception ex)
        {
            _downloadStatus.Text = $"检查失败：{ex.Message}";
        }
        finally
        {
            _checkRelease.IsEnabled = true;
        }
    }

    private async Task DownloadSelectedAssetAsync()
    {
        if (_selectedAsset is null || string.IsNullOrWhiteSpace(_selectedProjectId))
            return;

        _downloadAsset.IsEnabled = false;
        var fileName = Path.GetFileName(_selectedAsset.AssetName);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            _downloadStatus.Text = "下载文件名无效。";
            return;
        }

        try
        {
            await _downloadQueue.EnqueueAsync(new AndroidDownloadRequest(
                _selectedProjectId,
                _detailTitle.Text ?? _selectedProjectId,
                _selectedAsset.DownloadUri,
                $"{_selectedProjectId}-{fileName}",
                _selectedAsset.Sha256));
            _downloadStatus.Text = "已加入下载队列。";
            _cancelDownload.IsEnabled = true;
        }
        catch (Exception ex)
        {
            _downloadStatus.Text = $"无法加入下载队列：{ex.Message}";
            _downloadAsset.IsEnabled = true;
        }
    }

    private void OnDownloadProgress(AndroidDownloadProgress progress)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!string.Equals(progress.ProjectId, _selectedProjectId, StringComparison.OrdinalIgnoreCase))
                return;

            var total = progress.TotalBytes is > 0 ? $" / {progress.TotalBytes.Value / 1024d / 1024d:F1} MB" : "";
            _downloadStatus.Text = progress.State switch
            {
                AndroidDownloadState.Queued => "下载任务排队中…",
                AndroidDownloadState.Downloading => $"下载中：{progress.BytesReceived / 1024d / 1024d:F1} MB{total}",
                AndroidDownloadState.Verifying => "下载完成，正在校验文件…",
                AndroidDownloadState.Completed => $"下载完成，已保存：{progress.BytesReceived / 1024d / 1024d:F1} MB",
                AndroidDownloadState.Cancelled => "下载已取消。",
                AndroidDownloadState.Failed => $"下载失败：{progress.Error}",
                _ => progress.State.ToString()
            };

            _cancelDownload.IsEnabled = progress.State is AndroidDownloadState.Queued or AndroidDownloadState.Downloading or AndroidDownloadState.Verifying;
            if (progress.State is AndroidDownloadState.Completed or AndroidDownloadState.Cancelled or AndroidDownloadState.Failed)
                _downloadAsset.IsEnabled = _selectedAsset is not null;

            if (_showLibrary && progress.State == AndroidDownloadState.Completed)
                _ = RenderLibraryAsync();
        });
    }

    private void OpenAccessibilitySettings()
    {
        UpdateAccessibilityStatus();
        try
        {
            var intent = new global::Android.Content.Intent(global::Android.Provider.Settings.ActionAccessibilitySettings);
            intent.AddFlags(global::Android.Content.ActivityFlags.NewTask);
            global::Android.App.Application.Context.StartActivity(intent);
            _accessibilityStatus.Text = "请在系统设置中找到 OK 脚本管家，并由你手动启用辅助功能服务。";
        }
        catch (Exception ex)
        {
            _accessibilityStatus.Text = $"无法打开辅助功能设置：{ex.Message}";
        }
    }

    private void UpdateAccessibilityStatus()
    {
        var enabled = OkManagerAccessibilityService.Current is not null;
        _accessibilityButton.Content = "辅助功能设置";
        _accessibilityStatus.Text = enabled
            ? "辅助功能服务已连接。自动化操作仍需由用户明确发起。"
            : "辅助功能默认关闭；启用需要你在 Android 系统设置中明确授权。";
    }

    private void OnAccessibilityConnectionChanged(bool connected)
    {
        Dispatcher.UIThread.Post(UpdateAccessibilityStatus);
    }

    private void OpenHomepage()
    {
        if (!Uri.TryCreate(_selectedHomepage, UriKind.Absolute, out var uri)) return;
        try
        {
            var intent = new global::Android.Content.Intent(global::Android.Content.Intent.ActionView, global::Android.Net.Uri.Parse(uri.ToString()));
            intent.AddFlags(global::Android.Content.ActivityFlags.NewTask);
            global::Android.App.Application.Context.StartActivity(intent);
        }
        catch { _detailCompatibility.Text = "无法打开项目主页，请检查设备是否有可用浏览器。"; }
    }

    private sealed record ScriptEntry(
        string Id, string Name, string Description, string Category,
        string HomepageUrl, int SourceCount, AndroidProjectCapability Capability);
}

using ScriptManager.Core.Services;

namespace ScriptManager.Tests;

public sealed class OkScriptTaskTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "ScriptManagerTests_" + Guid.NewGuid().ToString("N"));

    private const string Config = """
        config = {
            "debug": False,
            "gui_icon": "icons/icon.png",  # [not a task]
            "onetime_tasks": [  # 用户点击触发的任务
                ["src.tasks.LauncherTask", "LauncherTask"],
                ["src.tasks.DailyTask", "DailyTask"],
                # ["src.tasks.ShopSpecialTask", "ShopSpecialTask"],
                ['src.tasks.FishingTask', 'FishingTask'],
                ["ok", "DiagnosisTask"],
            ],
            "trigger_tasks": [
                ["src.tasks.AutoCombatTask", "AutoCombatTask"],
            ],
        }
        """;

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public void Parse_SkipsCommentedEntriesAndStopsAtListEnd()
    {
        var tasks = OkScriptTaskService.ParseOnetimeTasks(Config);

        Assert.Equal(new[] { "LauncherTask", "DailyTask", "FishingTask", "DiagnosisTask" }, tasks.Select(t => t.ClassName));
        Assert.Equal(new[] { 1, 2, 3, 4 }, tasks.Select(t => t.Index));
        Assert.Equal("ok", tasks[3].Module);
    }

    [Fact]
    public void LoadTasks_UsesTaskNamesTranslatedFromGettextCatalogs()
    {
        var root = Path.Combine(_tempRoot, "named");
        Directory.CreateDirectory(Path.Combine(root, "src", "tasks"));
        File.WriteAllText(Path.Combine(root, "config.py"), Config);
        File.WriteAllText(Path.Combine(root, "src", "tasks", "DailyTask.py"), """
            class Helper:
                def __init__(self):
                    self.name = "Not this one"


            class DailyTask(BaseTask):
                # Daily.

                def __init__(self, *args, **kwargs):
                    super().__init__(*args, **kwargs)
                    self.name = "📅 Daily \"Task\""
                    self.description = "x"
            """);
        File.WriteAllText(Path.Combine(root, "src", "tasks", "FishingTask.py"), """
            class FishingTask(BaseTask):
                def __init__(self):
                    self.name = '🎣 Fishing'
            """);

        var zhCn = Path.Combine(root, "i18n", "zh_CN", "LC_MESSAGES");
        Directory.CreateDirectory(zhCn);
        File.WriteAllText(Path.Combine(zhCn, "ok.po"), """
            msgid ""
            msgstr ""
            "Content-Type: text/plain; charset=UTF-8\n"

            msgid "📅 Daily \"Task\""
            msgstr "📅 每日"
            "任务"

            #, fuzzy
            msgid "🎣 Fishing"
            msgstr "钓鱼（待校对）"
            """);
        var zhTw = Path.Combine(root, "i18n", "zh_TW", "LC_MESSAGES");
        Directory.CreateDirectory(zhTw);
        File.WriteAllBytes(Path.Combine(zhTw, "ok.mo"), BuildMo(("🎣 Fishing", "🎣 釣魚")));

        var tasks = OkScriptTaskService.LoadTasks(root);
        var daily = tasks.Single(t => t.ClassName == "DailyTask");
        var fishing = tasks.Single(t => t.ClassName == "FishingTask");
        var diagnosis = tasks.Single(t => t.ClassName == "DiagnosisTask");

        Assert.Equal("📅 Daily \"Task\"", daily.Name);
        Assert.Equal("📅 每日任务", daily.DisplayName(ScriptManager.Core.Localization.AppLanguage.ZhHans));
        Assert.Equal("📅 Daily \"Task\"", daily.DisplayName(ScriptManager.Core.Localization.AppLanguage.En));
        // The fuzzy zh_CN entry is ignored; zh_TW comes from the compiled .mo.
        Assert.Equal("🎣 Fishing", fishing.DisplayName(ScriptManager.Core.Localization.AppLanguage.ZhHans));
        Assert.Equal("🎣 釣魚", fishing.DisplayName(ScriptManager.Core.Localization.AppLanguage.ZhHant));
        // No module file: the class name.
        Assert.Equal("DiagnosisTask", diagnosis.DisplayName(ScriptManager.Core.Localization.AppLanguage.ZhHans));
        Assert.Equal(2, daily.Index);
    }

    private static byte[] BuildMo(params (string Id, string Str)[] entries)
    {
        var all = new[] { ("", "Content-Type: text/plain; charset=UTF-8\n") }.Concat(entries).OrderBy(e => e.Item1, StringComparer.Ordinal).ToArray();
        var ids = all.Select(e => System.Text.Encoding.UTF8.GetBytes(e.Item1)).ToArray();
        var strs = all.Select(e => System.Text.Encoding.UTF8.GetBytes(e.Item2)).ToArray();
        var n = all.Length;
        var origTable = 28;
        var transTable = origTable + n * 8;
        var dataStart = transTable + n * 8;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x950412deu); w.Write(0u); w.Write((uint)n); w.Write((uint)origTable); w.Write((uint)transTable); w.Write(0u); w.Write(0u);
        var offset = dataStart;
        var layout = new List<(int Len, int Off)>();
        foreach (var b in ids.Concat(strs)) { layout.Add((b.Length, offset)); offset += b.Length + 1; }
        foreach (var (len, off) in layout) { w.Write((uint)len); w.Write((uint)off); }
        foreach (var b in ids.Concat(strs)) { w.Write(b); w.Write((byte)0); }
        return ms.ToArray();
    }

    [Fact]
    public void Parse_NoOnetimeTasks_ReturnsEmpty()
    {
        Assert.Empty(OkScriptTaskService.ParseOnetimeTasks("config = {'debug': True}"));
    }

    [Fact]
    public void TaskArguments_RunTaskHeadlessAndExit()
    {
        var task = new OkScriptTask(2, "src.tasks.DailyTask", "DailyTask");
        Assert.Equal("-t 2 -e --headless", OkScriptTaskService.AppendTaskArguments("", task));
        Assert.Equal("-X utf8 -u \"main.py\" -t 2 -e --headless", OkScriptTaskService.AppendTaskArguments("-X utf8 -u \"main.py\"", task));
        Assert.Equal("-t 2 -e --headless -r 1920x1080", OkScriptTaskService.AppendTaskArguments(null, task, new GameResolution(1920, 1080)));
        Assert.Equal("-t 2 -e", OkScriptTaskService.AppendTaskArguments("", task, headless: false));
        Assert.Equal("-X utf8 -u \"main.py\" -t 2 -e -r 1920x1080", OkScriptTaskService.AppendTaskArguments("-X utf8 -u \"main.py\"", task, new GameResolution(1920, 1080), headless: false));
    }

    [Theory]
    [InlineData("1920x1080", 1920, 1080)]
    [InlineData(" 2560 X 1440 ", 2560, 1440)]
    [InlineData("1280*720", 1280, 720)]
    [InlineData("1600,900", 1600, 900)]
    public void Resolution_ParsesOkScriptFormats(string text, int width, int height)
    {
        Assert.True(GameResolution.TryParse(text, out var r));
        Assert.Equal(new GameResolution(width, height), r);
        Assert.Equal($"{width}x{height}", r!.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("1920")]
    [InlineData("0x1080")]
    [InlineData("abcxdef")]
    public void Resolution_RejectsInvalid(string text)
    {
        Assert.False(GameResolution.TryParse(text, out _));
    }

    [Fact]
    public void LoadTasks_FindsRootConfigAndIgnoresConfigWithoutTasks()
    {
        // ok-wuthering-waves keeps config.py at the root (main.py: from config import config).
        var project = Path.Combine(_tempRoot, "root");
        Directory.CreateDirectory(Path.Combine(project, "src"));
        File.WriteAllText(Path.Combine(project, "config.py"), Config);
        File.WriteAllText(Path.Combine(project, "src", "config.py"), "x = 1");
        Assert.Equal(4, OkScriptTaskService.LoadTasks(project).Count);

        var other = Path.Combine(_tempRoot, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "config.py"), "settings = {}");
        Assert.Empty(OkScriptTaskService.LoadTasks(other));
    }

    [Fact]
    public void LoadTasks_FindsGitCloneAndPyAppifyLayouts()
    {
        var clone = Path.Combine(_tempRoot, "clone");
        Directory.CreateDirectory(Path.Combine(clone, "src"));
        File.WriteAllText(Path.Combine(clone, "src", "config.py"), Config);
        Assert.Equal(4, OkScriptTaskService.LoadTasks(clone).Count);

        var package = Path.Combine(_tempRoot, "package");
        var app = Path.Combine(package, "data", "apps", "ok-ww");
        Directory.CreateDirectory(Path.Combine(app, "working", "src"));
        File.WriteAllText(Path.Combine(app, "app.json"), "{}");
        File.WriteAllText(Path.Combine(app, "working", "src", "config.py"), Config);
        Assert.Equal("LauncherTask", OkScriptTaskService.LoadTasks(package)[0].ClassName);

        Assert.Empty(OkScriptTaskService.LoadTasks(Path.Combine(_tempRoot, "missing")));
    }

    [Fact]
    public void GameResolution_PresetsWithinAndClampToMax_RespectChildSessionLimit()
    {
        var cap1080 = new GameResolution(1920, 1080);
        var presets1080 = GameResolution.PresetsWithin(cap1080);
        Assert.Equal(
            new[] { "1280x720", "1600x900", "1920x1080" },
            presets1080.Select(r => r.ToString()));

        Assert.Equal(cap1080, GameResolution.ClampToMax(new GameResolution(2560, 1440), cap1080));
        Assert.Equal(cap1080, GameResolution.ClampToMax(new GameResolution(3840, 2160), cap1080));
        Assert.Equal(new GameResolution(1600, 900), GameResolution.ClampToMax(new GameResolution(1600, 900), cap1080));
        Assert.Null(GameResolution.ClampToMax(null, cap1080));
        Assert.Null(GameResolution.ClampToMax(new GameResolution(1920, 1080), new GameResolution(800, 600)));
        Assert.Equal(new GameResolution(3840, 2160), GameResolution.ClampToMax(new GameResolution(3840, 2160), null));
    }

    [Fact]
    public void FilterQueueTasks_HidesLauncherTaskAndPreservesOriginalOneBasedIndices()
    {
        var raw = OkScriptTaskService.ParseOnetimeTasks(Config);
        var filtered = OkScriptTaskService.FilterQueueTasks(raw);

        Assert.Equal(new[] { "DailyTask", "FishingTask", "DiagnosisTask" }, filtered.Select(t => t.ClassName));
        Assert.Equal(new[] { 2, 3, 4 }, filtered.Select(t => t.Index));
        Assert.True(OkScriptTaskService.IsHiddenQueueTaskName("LauncherTask"));
        Assert.False(OkScriptTaskService.IsHiddenQueueTaskName("DailyTask"));
    }

    [Fact]
    public void SelectDefaultTask_PrefersSavedThenQueueArgumentsThenFirstTask()
    {
        var tasks = OkScriptTaskService.FilterQueueTasks(OkScriptTaskService.ParseOnetimeTasks(Config));

        Assert.Equal("FishingTask", OkScriptTaskService.SelectDefaultTask(tasks, preferredTaskName: "FishingTask", queueArguments: "-t DiagnosisTask -e")?.ClassName);
        Assert.Equal("DiagnosisTask", OkScriptTaskService.SelectDefaultTask(tasks, preferredTaskName: null, queueArguments: "-t DiagnosisTask -e --auto-start true")?.ClassName);
        Assert.Equal("DailyTask", OkScriptTaskService.SelectDefaultTask(tasks, preferredTaskName: null, queueArguments: null)?.ClassName);
        Assert.Null(OkScriptTaskService.SelectDefaultTask(Array.Empty<OkScriptTask>()));
    }
}

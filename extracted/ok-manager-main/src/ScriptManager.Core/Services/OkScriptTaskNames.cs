using System.Text;
using System.Text.RegularExpressions;
using ScriptManager.Core.Localization;

namespace ScriptManager.Core.Services;

/// <summary>
/// Display names of ok-script one-time tasks: the <c>self.name = "..."</c> set in the task class, translated
/// through the project's gettext catalog (<c>i18n/&lt;locale&gt;/LC_MESSAGES/ok.po</c>, or <c>ok.mo</c>).
/// </summary>
public static partial class OkScriptTaskNames
{
    /// <summary>gettext locale folders to try for each app language, most specific first.</summary>
    public static IReadOnlyList<string> LocalesFor(AppLanguage language) => language switch
    {
        AppLanguage.ZhHans => new[] { "zh_CN", "zh_Hans", "zh_SG", "zh" },
        AppLanguage.ZhHant => new[] { "zh_TW", "zh_Hant", "zh_HK", "zh" },
        _ => new[] { "en_US", "en_GB", "en" }
    };

    /// <summary>
    /// Returns <paramref name="tasks"/> with <see cref="OkScriptTask.Name"/> and its translations filled in from
    /// the project whose <c>config.py</c> is <paramref name="configPath"/>. Tasks without a readable name keep their class name.
    /// </summary>
    public static IReadOnlyList<OkScriptTask> Attach(IReadOnlyList<OkScriptTask> tasks, string configPath)
    {
        if (tasks.Count == 0) return tasks;
        var configDir = Path.GetDirectoryName(configPath);
        if (configDir is null) return tasks;

        // Module paths ("src.task.DailyTask") are relative to the project root: the folder of config.py, or
        // its parent when config.py lives in src/.
        var roots = new List<string> { configDir };
        if (Directory.GetParent(configDir) is { } parent) roots.Add(parent.FullName);

        var catalogs = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            foreach (var (locale, catalog) in LoadCatalogs(Path.Combine(root, "i18n")))
                catalogs.TryAdd(locale, catalog);
        }

        var result = new List<OkScriptTask>(tasks.Count);
        foreach (var task in tasks)
        {
            var name = roots.Select(r => ReadTaskName(r, task.Module, task.ClassName)).FirstOrDefault(n => n is not null);
            if (name is null)
            {
                result.Add(task);
                continue;
            }

            var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (locale, catalog) in catalogs)
            {
                if (catalog.TryGetValue(name, out var translated) && !string.IsNullOrWhiteSpace(translated))
                    translations[locale] = translated;
            }
            result.Add(task with { Name = name, NameTranslations = translations });
        }
        return result;
    }

    /// <summary>The <c>self.name</c> assigned in class <paramref name="className"/> of <paramref name="module"/>, or null.</summary>
    public static string? ReadTaskName(string projectRoot, string module, string className)
    {
        var relative = module.Replace('.', Path.DirectorySeparatorChar);
        foreach (var file in new[] { Path.Combine(projectRoot, relative + ".py"), Path.Combine(projectRoot, relative, "__init__.py") })
        {
            if (!File.Exists(file)) continue;
            try
            {
                return ExtractTaskName(File.ReadAllText(file), className);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>Finds <c>class ClassName</c> and the first <c>self.name = "..."</c> in its body.</summary>
    public static string? ExtractTaskName(string source, string className)
    {
        var classMatch = new Regex(@"^class\s+" + Regex.Escape(className) + @"\b[^\n]*:", RegexOptions.Multiline).Match(source);
        if (!classMatch.Success) return null;

        var bodyStart = classMatch.Index + classMatch.Length;
        var next = NextTopLevelClass().Match(source, bodyStart);
        var body = next.Success ? source[bodyStart..next.Index] : source[bodyStart..];

        var nameMatch = SelfNameAssignment().Match(body);
        if (!nameMatch.Success) return null;
        var value = Unescape(nameMatch.Groups["value"].Value).Trim();
        return value.Length == 0 ? null : value;
    }

    /// <summary>Loads every <c>&lt;locale&gt;/LC_MESSAGES/ok.po</c> (or <c>ok.mo</c>) under <paramref name="i18nDir"/>.</summary>
    public static IEnumerable<(string Locale, IReadOnlyDictionary<string, string> Catalog)> LoadCatalogs(string i18nDir)
    {
        if (!Directory.Exists(i18nDir)) yield break;
        foreach (var localeDir in Directory.EnumerateDirectories(i18nDir))
        {
            var messages = Path.Combine(localeDir, "LC_MESSAGES");
            IReadOnlyDictionary<string, string>? catalog = null;
            try
            {
                var po = Path.Combine(messages, "ok.po");
                var mo = Path.Combine(messages, "ok.mo");
                if (File.Exists(po)) catalog = ParsePo(File.ReadAllText(po, Encoding.UTF8));
                else if (File.Exists(mo)) catalog = ParseMo(File.ReadAllBytes(mo));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                catalog = null;
            }
            if (catalog is { Count: > 0 })
                yield return (Path.GetFileName(localeDir), catalog);
        }
    }

    /// <summary>msgid → msgstr of a gettext .po file (multi-line strings joined, fuzzy and empty entries kept out).</summary>
    public static IReadOnlyDictionary<string, string> ParsePo(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string? current = null; // "msgid" or "msgstr" while reading continuation lines
        var msgid = new StringBuilder();
        var msgstr = new StringBuilder();
        var fuzzy = false;
        var hasEntry = false;

        void Flush()
        {
            if (hasEntry && !fuzzy && msgid.Length > 0 && msgstr.Length > 0)
                result[msgid.ToString()] = msgstr.ToString();
            msgid.Clear();
            msgstr.Clear();
            current = null;
            fuzzy = false;
            hasEntry = false;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("#,", StringComparison.Ordinal) && line.Contains("fuzzy", StringComparison.Ordinal))
            {
                Flush();
                fuzzy = true;
                continue;
            }
            if (line.Length == 0 || line.StartsWith('#'))
            {
                if (line.Length == 0) Flush();
                continue;
            }
            if (line.StartsWith("msgid ", StringComparison.Ordinal))
            {
                if (current == "msgstr") Flush(); // next entry without a blank line in between
                current = "msgid";
                hasEntry = true;
                msgid.Append(Quoted(line["msgid ".Length..]));
            }
            else if (line.StartsWith("msgstr ", StringComparison.Ordinal))
            {
                current = "msgstr";
                msgstr.Append(Quoted(line["msgstr ".Length..]));
            }
            else if (line.StartsWith('"'))
            {
                if (current == "msgid") msgid.Append(Quoted(line));
                else if (current == "msgstr") msgstr.Append(Quoted(line));
            }
            else
            {
                // msgctxt, msgid_plural, msgstr[n]: not used for task names.
                current = null;
            }
        }
        Flush();
        return result;
    }

    /// <summary>msgid → msgstr of a compiled gettext .mo file.</summary>
    public static IReadOnlyDictionary<string, string> ParseMo(byte[] data)
    {
        if (data.Length < 28) throw new InvalidDataException("Not a .mo file.");
        var magic = BitConverter.ToUInt32(data, 0);
        bool bigEndian;
        if (magic == 0x950412de) bigEndian = false;
        else if (magic == 0xde120495) bigEndian = true;
        else throw new InvalidDataException("Not a .mo file.");

        uint U32(int offset)
        {
            if (offset < 0 || offset + 4 > data.Length) throw new InvalidDataException("Truncated .mo file.");
            var v = BitConverter.ToUInt32(data, offset);
            return bigEndian ? System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(v) : v;
        }
        string Str(int tableOffset, int i)
        {
            var length = (int)U32(tableOffset + i * 8);
            var offset = (int)U32(tableOffset + i * 8 + 4);
            if (offset < 0 || offset + length > data.Length) throw new InvalidDataException("Truncated .mo file.");
            return Encoding.UTF8.GetString(data, offset, length);
        }

        var count = (int)U32(8);
        var originals = (int)U32(12);
        var translations = (int)U32(16);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var id = Str(originals, i);
            if (id.Length == 0 || id.Contains('\0')) continue; // header and plural entries
            var str = Str(translations, i);
            if (str.Length > 0) result[id] = str;
        }
        return result;
    }

    private static string Quoted(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1];
        return Unescape(s);
    }

    private static string Unescape(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            var n = s[++i];
            sb.Append(n switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => n });
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"^class\s+\w", RegexOptions.Multiline)]
    private static partial Regex NextTopLevelClass();

    [GeneratedRegex(@"self\.name\s*=\s*(?:_\(\s*)?(?<q>['""])(?<value>(?:\\.|(?!\k<q>).)*)\k<q>")]
    private static partial Regex SelfNameAssignment();
}

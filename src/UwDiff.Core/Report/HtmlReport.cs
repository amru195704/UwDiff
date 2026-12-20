using System.Globalization;
using System.Text;
using UwDiff.Core.Text;

namespace UwDiff.Core.Report;

/// <summary>
/// 比べた結果を、1 つの HTML にする（-html・画面の［報告書を書き出す…］。v3.1.0）。
/// 何を比べたか（名前だけ。フォルダの道は書かない）・条件・件数・色分けした変更の一覧を書く。比べ直さず、結果の置き場所（<see cref="ResultPackage"/>）から作る。
/// スクリプトも外からの読み込みも入れない（見出しの決まりでも止める）。変更は先頭の <see cref="MaxRows"/> 件までで、超えたら全部の数を書く。
/// </summary>
public static class HtmlReport
{
    public const int MaxRows = 10_000;
    /// <summary>1 つの欄に書く文字の上限（長すぎる行・値で、開けない大きさにしないため）。</summary>
    public const int MaxCellChars = 2_000;
    private const int Context = 3;

    private const string Style = """
        body{font-family:system-ui,-apple-system,"Hiragino Sans","Yu Gothic UI",sans-serif;margin:24px;color:#1b1f24;background:#fff;line-height:1.6}
        h1{font-size:1.4em;margin:0 0 .2em}h2{font-size:1.1em;margin:1.6em 0 .4em}
        .when{color:#57606a;margin:0}.warn{background:#fff8c5;border:1px solid #d4a72c;padding:8px 12px}
        table{border-collapse:collapse;width:100%}th,td{border:1px solid #d0d7de;padding:2px 8px;text-align:left;vertical-align:top}
        thead th{background:#f6f8fa;position:sticky;top:0}.info{width:auto}.info th{background:#f6f8fa;white-space:nowrap}
        .num{text-align:right;color:#57606a;font-variant-numeric:tabular-nums;white-space:nowrap}
        .rows td{font-family:ui-monospace,Menlo,Consolas,"MS Gothic",monospace;font-size:12px;white-space:pre-wrap;overflow-wrap:anywhere}
        .rows td.k{font-family:inherit;white-space:nowrap}.text{table-layout:fixed}
        .add,.n{background:#e6ffec}.del,.o{background:#ffebe9}.chg{background:#fff8c5}.na{background:#eaeef2}
        .n mark{background:#9be9a8;color:inherit}.o mark{background:#ffb3ad;color:inherit}.gap td{background:#f6f8fa;color:#57606a;text-align:center}
        .more{color:#57606a;font-style:italic}
        @media print{body{margin:0}thead th{position:static}mark,.add,.del,.chg,.o,.n{-webkit-print-color-adjust:exact;print-color-adjust:exact}}
        """;

    /// <summary>報告書を書く（一時ファイルに書き、終わってから path の名前にする）。</summary>
    /// <param name="raw">比べたときに -raw を付けたか（Word・Excel・PDF の行の並びを同じにするため）。</param>
    public static void Write(string path, ResultPackage p, bool ja, string tempDir, bool raw = false)
    {
        if (p.Counts is null)
            throw new InvalidDataException(ja ? "この結果には件数の記録がありません。比べ直してから書き出してください" : "This result has no recorded counts. Compare again, then export");
        using OutputGuard.SafeFile file = OutputGuard.SafeFile.Create(path);
        var w = new StreamWriter(file, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { NewLine = "\n" };
        new Writer(w, p, p.Counts, ja, tempDir, raw).All();
        w.Dispose();
        file.Commit();
    }

    /// <summary>HTML の文字にする。制御文字と片割れのサロゲートは、見える印に替える。上限を超えた分は切って、全部の文字数を書く。</summary>
    public static string Escape(string s, bool ja = true) => Part(s, 0, s.Length) + More(s, ja);

    private static string More(string s, bool ja) =>
        s.Length <= MaxCellChars ? "" : "<span class=\"more\">" + (ja ? $"…（全 {s.Length:N0} 文字）" : $"… ({s.Length:N0} characters)") + "</span>";

    private static string Part(string s, int from, int end)
    {
        int stop = Math.Min(end, MaxCellChars);
        if (stop < end && stop > 0 && char.IsHighSurrogate(s[stop - 1])) stop--;
        var b = new StringBuilder(Math.Max(0, stop - from) + 16);
        for (int i = from; i < stop; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '<': b.Append("&lt;"); break;
                case '>': b.Append("&gt;"); break;
                case '&': b.Append("&amp;"); break;
                case '"': b.Append("&quot;"); break;
                case '\'': b.Append("&#39;"); break;
                case '\t' or '\n': b.Append(c); break;
                case '\r': if (i + 1 >= s.Length || s[i + 1] != '\n') b.Append('␍'); break;
                case < ' ': b.Append((char)(0x2400 + c)); break;
                case '\x7f': b.Append('␡'); break;
                case >= '\x80' and <= '\x9f' or '\ufffe' or '\uffff': b.Append('\ufffd'); break;
                // 文字の並びを逆さに見せる印は、見えるようにする（別の内容に見せかけられないように）
                case >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069': b.Append(CultureInfo.InvariantCulture, $"[U+{(int)c:X4}]"); break;
                default:
                    if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) b.Append(c).Append(s[++i]);
                    else b.Append(char.IsSurrogate(c) ? '\ufffd' : c);
                    break;
            }
        }
        return b.ToString();
    }

    /// <summary>組になった旧・新の、違う所（先頭と末尾の同じ文字を除いた所）に印を付ける。</summary>
    public static (string Old, string New) Marked(string o, string n, bool ja)
    {
        int head = 0, max = Math.Min(o.Length, n.Length);
        while (head < max && o[head] == n[head]) head++;
        if (head > 0 && char.IsHighSurrogate(o[head - 1])) head--;
        int tail = 0;
        while (tail < max - head && o[^(tail + 1)] == n[^(tail + 1)]) tail++;
        if (tail > 0 && char.IsLowSurrogate(o[^tail])) tail--;
        string One(string s)
        {
            int end = s.Length - tail;
            string mid = end > head && head < MaxCellChars ? "<mark>" + Part(s, head, end) + "</mark>" : "";
            return Part(s, 0, head) + mid + Part(s, end, s.Length) + More(s, ja);
        }
        return (One(o), One(n));
    }

    private sealed class Writer(TextWriter w, ResultPackage p, ResultCounts c, bool ja, string tempDir, bool raw)
    {
        private string T(string j, string e) => ja ? j : e;
        private string E(string s) => Escape(s, ja);

        /// <summary>フォルダの道を除いた名前（「x.uwvz!収録名」は、.uwvz の名前と収録名）。</summary>
        private static string NameOf(string path)
        {
            int bang = path.LastIndexOf(".uwvz!", StringComparison.OrdinalIgnoreCase);
            string entry = bang < 0 ? "" : path[(bang + 5)..];
            string file = (bang < 0 ? path : path[..(bang + 5)]).TrimEnd('/', '\\');
            return file[(file.LastIndexOfAny(['/', '\\']) + 1)..] + entry;
        }

        public void All()
        {
            string title = T("比較の報告書", "Comparison report");
            w.WriteLine("<!DOCTYPE html>");
            w.WriteLine($"<html lang=\"{(ja ? "ja" : "en")}\"><head><meta charset=\"utf-8\">");
            w.WriteLine("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">");
            w.WriteLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            w.WriteLine($"<title>{E(title + ": " + NameOf(p.Old) + " → " + NameOf(p.New))}</title>");
            w.WriteLine("<style>\n" + Style.ReplaceLineEndings("\n") + "\n</style></head><body>");
            w.WriteLine($"<h1>{title}</h1>");
            w.WriteLine($"<p class=\"when\">{T("書き出した日時", "Exported")}: {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}</p>");

            w.WriteLine($"<h2>{T("比べた物と条件", "What was compared")}</h2>\n<table class=\"info\">");
            string unit = p.Mode == "folder" ? "" : p.Mode == "text" ? T(" 行", " lines") : T(" 行", " rows");
            Info(T("旧", "Old"), NameOf(p.Old) + (unit.Length > 0 ? $"（{c.OldTotal:N0}{unit}）" : ""));
            Info(T("新", "New"), NameOf(p.New) + (unit.Length > 0 ? $"（{c.NewTotal:N0}{unit}）" : ""));
            Info(T("比べ方", "Comparison"), p.Mode switch
            {
                "text" => T("テキスト（行の並びを保つ）", "Text (in order)"),
                "folder" => T("フォルダどうし", "Folders"),
                "unordered" => T("行の順番を問わない", "Lines in any order"),
                _ => T("表（キー列で照合）", "Tables (matched by key)"),
            });
            if (p.Mode == "table") Info(T("キー列", "Key columns"), string.Join(", ", p.Keys));
            foreach (string line in Conditions()) Info(T("条件", "Condition"), line);
            w.WriteLine("</table>");

            w.WriteLine($"<h2>{T("件数", "Counts")}</h2>");
            foreach (string s in p.UncomparedSheets)
                w.WriteLine($"<p class=\"warn\">{T("比べられなかったシート", "Sheet that could not be compared")}: {E(s)}</p>");
            if (c.OldDuplicateKeys + c.NewDuplicateKeys > 0)
                w.WriteLine($"<p class=\"warn\">{T($"キーが重複しています（旧 {c.OldDuplicateKeys:N0}・新 {c.NewDuplicateKeys:N0}）。行の対応付けは当てになりません",
                    $"Duplicate keys (old {c.OldDuplicateKeys:N0}, new {c.NewDuplicateKeys:N0}): the matching of rows is not reliable")}</p>");
            w.WriteLine("<table class=\"info\">");
            foreach (var (name, n) in CountRows()) w.WriteLine($"<tr><th>{name}</th><td class=\"num\">{n:N0}</td></tr>");
            w.WriteLine("</table>");

            w.WriteLine($"<h2>{T("変更", "Changes")}</h2>");
            long total = Differences;
            if (total == 0)
                w.WriteLine($"<p>{(p.UncomparedSheets.Count > 0 ? T("比べられた所に、違いはありません", "No differences in what could be compared") : T("違いはありません", "No differences"))}</p>");
            else
            {
                if (total > MaxRows)
                    w.WriteLine($"<p class=\"warn\">{T($"全部で {total:N0} 件のうち、先頭の {MaxRows:N0} 件だけを載せています", $"Showing only the first {MaxRows:N0} of {total:N0} changes")}</p>");
                if (p.Mode == "text") TextRows();
                else CsvRows();
            }
            w.WriteLine("</body></html>");
        }

        private void Info(string name, string value) => w.WriteLine($"<tr><th>{E(name)}</th><td>{E(value)}</td></tr>");

        private IEnumerable<string> Conditions()
        {
            if (p.IgnoreAllSpace) yield return T("空白をすべて無視", "Ignoring all whitespace");
            else if (p.IgnoreSpaceChange) yield return T("空白の量の違いを無視", "Ignoring changes in the amount of whitespace");
            if (p.IgnoreCase) yield return T("英字の大文字・小文字を区別しない", "Ignoring case");
            if (p.StrictEol) yield return T("改行コードの違いも違いとみなす", "Line-ending differences count as changes");
            if (p.Include is { Length: > 0 } i) yield return T("比べるファイル: ", "Files to compare: ") + i;
            if (p.Exclude is { Length: > 0 } x) yield return T("除くファイル・フォルダ: ", "Excluded: ") + x;
            if (p.IgnoreFiles.Count > 0) yield return T("除外の規則のファイル: ", "Exclusion rule files: ") + string.Join(", ", p.IgnoreFiles.Select(NameOf));
            foreach (string line in ResultRules.Lines(p, ja)) yield return line;
        }

        /// <summary>載せる変更の数。表は変わった値ごとに 1 件、テキストは変更の行（左右に並べた行）ごとに 1 件。</summary>
        private long Differences => p.Mode switch
        {
            "text" => c.ChangedLines,
            "folder" => c.Added + c.Deleted + c.Changed + c.NotComparable,
            _ => c.Added + c.Deleted + c.ChangedValues,
        };

        private IEnumerable<(string, long)> CountRows()
        {
            if (p.Mode == "folder")
            {
                yield return (T("旧だけ", "Only in old"), c.Deleted);
                yield return (T("新だけ", "Only in new"), c.Added);
                yield return (T("違う", "Different"), c.Changed);
                if (c.NotComparable > 0) yield return (T("比べられない", "Not comparable"), c.NotComparable);
                yield return (T("同じ", "Same"), c.Same);
                yield break;
            }
            bool text = p.Mode == "text";
            yield return (text ? T("追加した行", "Lines added") : T("追加の行", "Rows added"), c.Added);
            yield return (text ? T("削除した行", "Lines deleted") : T("削除の行", "Rows deleted"), c.Deleted);
            if (text) yield return (T("変更の箇所", "Places changed"), c.Changed);
            else if (p.Mode == "table")
            {
                yield return (T("変更の行", "Rows changed"), c.Changed);
                yield return (T("変更の値", "Values changed"), c.ChangedValues);
            }
            yield return (text ? T("同じ行", "Lines unchanged") : T("同じ行", "Rows unchanged"), c.Same);
        }

        // ---- 表・順番を問わない比較・フォルダ（差分・一覧の CSV から） ----

        private static readonly Dictionary<string, (string Css, string En)> Kinds = new()
        {
            ["追加"] = ("add", "Added"), ["削除"] = ("del", "Deleted"), ["変更"] = ("chg", "Changed"),
            ["新だけ"] = ("add", "Only in new"), ["旧だけ"] = ("del", "Only in old"), ["違う"] = ("chg", "Different"), ["比べられない"] = ("na", "Not comparable"),
        };
        private static readonly Dictionary<string, string> FixedHeads = new()
        {
            ["区分"] = "Kind", ["シート"] = "Sheet", ["行"] = "Line", ["列"] = "Column", ["旧値"] = "Old value", ["新値"] = "New value",
            ["パス"] = "Path", ["旧の大きさ"] = "Old size", ["新の大きさ"] = "New size", ["旧の更新日時"] = "Old modified", ["新の更新日時"] = "New modified",
        };

        private void CsvRows()
        {
            using var reader = new StreamReader(p.ResultFile ?? throw new InvalidDataException(T("差分のファイルがありません", "The result file is missing")), Encoding.UTF8);
            string[] head = ReadCsvRow(reader) ?? [];
            bool table = p.Mode == "table";
            int firstKey = head.Length - 3 - p.Keys.Count;      // 表: 区分,(シート,)キー列…,列,旧値,新値
            w.WriteLine("<table class=\"rows\"><thead><tr>");
            for (int i = 0; i < head.Length; i++)
            {
                bool isKey = table && i >= firstKey && i < head.Length - 3;      // 利用者の列の名前は訳さない
                w.Write($"<th>{E(!ja && !isKey && FixedHeads.TryGetValue(head[i], out string? en) ? en : head[i])}</th>");
            }
            w.WriteLine("</tr></thead><tbody>");
            int shown = 0;
            while (shown < MaxRows && ReadCsvRow(reader) is { } row)
            {
                if (row.Length < 2 || row[0] == "同じ") continue;
                var (css, en) = Kinds.GetValueOrDefault(row[0], ("", row[0]));
                w.Write($"<tr><td class=\"k {css}\">{E(ja ? row[0] : en)}</td>");
                bool values = table && css == "chg" && row.Length >= 4;
                for (int i = 1; i < row.Length - (values ? 2 : 0); i++) w.Write($"<td>{E(row[i])}</td>");
                if (values)
                {
                    var (o, n) = Marked(row[^2], row[^1], ja);
                    w.Write($"<td class=\"o\">{o}</td><td class=\"n\">{n}</td>");
                }
                w.WriteLine("</tr>");
                shown++;
            }
            w.WriteLine("</tbody></table>");
        }

        /// <summary>CSV の 1 行（引用符の中の改行も読む）。終わりなら null。全部をメモリに載せない。</summary>
        private static string[]? ReadCsvRow(TextReader r)
        {
            if (r.Peek() < 0) return null;
            var row = new List<string>();
            var b = new StringBuilder();
            bool quoted = false;
            while (true)
            {
                int ch = r.Read();
                if (quoted)
                {
                    if (ch < 0) break;
                    if (ch != '"') b.Append((char)ch);
                    else if (r.Peek() == '"') { r.Read(); b.Append('"'); }
                    else quoted = false;
                }
                else if (ch is < 0 or '\n') break;
                else if (ch == '"' && b.Length == 0) quoted = true;
                else if (ch == ',') { row.Add(b.ToString()); b.Clear(); }
                else if (ch != '\r' || r.Peek() is not ('\n' or < 0)) b.Append((char)ch);
            }
            row.Add(b.ToString());
            return [.. row];
        }

        // ---- テキスト（変更の位置と、旧・新の行から） ----

        private void TextRows()
        {
            DisplayFile? o = null, n = null;
            try
            {
                o = DisplayFile.Prepare(p.Old, p.OldEncoding is { } eo ? TextEncodings.Parse(eo) : null, raw, tempDir, savedIndex: p.OldIndex);
                n = DisplayFile.Prepare(p.New, p.NewEncoding is { } en ? TextEncodings.Parse(en) : null, raw, tempDir, savedIndex: p.NewIndex);
                if (o.Index.Lines != c.OldTotal || n.Index.Lines != c.NewTotal)
                    throw new IOException(T("比べた後にファイルが変わっています。比べ直してから書き出してください", "The files changed after the comparison. Compare again, then export"));
                var olds = new Lines(o);
                var news = new Lines(n);
                w.WriteLine("<table class=\"rows text\"><colgroup><col style=\"width:6em\"><col><col style=\"width:6em\"><col></colgroup>");
                w.WriteLine($"<thead><tr><th colspan=\"2\">{T("旧", "Old")}</th><th colspan=\"2\">{T("新", "New")}</th></tr></thead><tbody>");
                int shown = 0;
                long nextOld = 1, nextNew = 1;      // ここまで出した
                void Same(long count)
                {
                    for (; count > 0; count--, nextOld++, nextNew++)
                        w.WriteLine($"<tr><td class=\"num\">{nextOld}</td><td>{E(olds[nextOld])}</td><td class=\"num\">{nextNew}</td><td>{E(news[nextNew])}</td></tr>");
                }
                bool first = true;
                foreach (Hunk h in p.ResultFile is { } file ? HunkRecorder.Load(file) : [])
                {
                    if (shown >= MaxRows) { Same(Math.Min(Context, h.OldLine - nextOld)); goto Done; }
                    long between = h.OldLine - nextOld;
                    if (!first) { long after = Math.Min(Context, between); Same(after); between -= after; }
                    if (between > Context)
                    {
                        long skip = between - Context;
                        w.WriteLine($"<tr class=\"gap\"><td colspan=\"4\">{T($"同じ {skip:N0} 行", $"{skip:N0} unchanged lines")}</td></tr>");
                        nextOld += skip;
                        nextNew += skip;
                    }
                    Same(h.OldLine - nextOld);
                    first = false;
                    for (int i = 0; i < Math.Max(h.OldCount, h.NewCount) && shown < MaxRows; i++, shown++)
                    {
                        bool hasOld = i < h.OldCount, hasNew = i < h.NewCount;
                        string a = hasOld ? olds[h.OldLine + i] : "", b = hasNew ? news[h.NewLine + i] : "";
                        var (x, y) = hasOld && hasNew ? Marked(a, b, ja) : (E(a), E(b));
                        w.Write(hasOld ? $"<tr><td class=\"num\">− {h.OldLine + i}</td><td class=\"o\">{x}</td>" : "<tr><td></td><td></td>");
                        w.WriteLine(hasNew ? $"<td class=\"num\">＋ {h.NewLine + i}</td><td class=\"n\">{y}</td></tr>" : "<td></td><td></td></tr>");
                    }
                    if (shown >= MaxRows && c.ChangedLines > shown) goto Done;
                    nextOld = h.OldLine + h.OldCount;
                    nextNew = h.NewLine + h.NewCount;
                }
                Same(Math.Min(Context, Math.Min(c.OldTotal - nextOld + 1, c.NewTotal - nextNew + 1)));
                Done:
                w.WriteLine("</tbody></table>");
            }
            finally
            {
                foreach (DisplayFile? f in new[] { o, n })
                    if (f is { Temporary: true }) try { File.Delete(f.Path); } catch (IOException) { }
            }
        }

        /// <summary>順に読む行（続けて読むので、まとめて読んだ 1 塊だけを持つ）。</summary>
        private sealed class Lines(DisplayFile f)
        {
            private readonly Encoding _enc = TextEncodings.Get(f.Encoding);
            private List<byte[]> _block = [];
            private long _at = -1;
            public string this[long no]
            {
                get
                {
                    long at = (no - 1) / 256;
                    if (at != _at) (_block, _at) = (f.Index.Read(at * 256 + 1, 256), at);
                    int i = (int)((no - 1) % 256);
                    return i < _block.Count ? _enc.GetString(_block[i]) : "";
                }
            }
        }
    }
}

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using UwDiff.App;
using UwDiff.App.Views;
using UwDiff.Core;
using UwDiff.Core.Report;

namespace UwDiff.UiTests;

/// <summary>報告書（-html・［報告書を書き出す…］。v3.1.0）。</summary>
public partial class HtmlReportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "uvd-html-" + Guid.NewGuid().ToString("N")[..8]);
    public HtmlReportTests() => Directory.CreateDirectory(Path.Combine(_dir, "tmp"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Html => Path.Combine(_dir, "報告.html");

    private string Write(string name, string text, Encoding? enc = null)
    {
        string p = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text, enc ?? new UTF8Encoding(false));
        return p;
    }

    private async Task<(int Code, string Out, string Err, string Html)> Report(params string[] args)
    {
        var o = await UvdRunner.RunAsync([.. args, "-html", Html, "-tmp", Path.Combine(_dir, "tmp"), "-q"], null);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_dir, "tmp")));      // 報告書のための一時の物を残さない
        return (o.ExitCode, o.Output, o.Error, File.Exists(Html) ? File.ReadAllText(Html) : "");
    }

    [GeneratedRegex("<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline)] private static partial Regex RowRe();
    [GeneratedRegex("<t[dh][^>]*>(.*?)</t[dh]>", RegexOptions.Singleline)] private static partial Regex CellRe();
    [GeneratedRegex("<[^>]+>")] private static partial Regex TagRe();

    /// <summary>変更の表の行（欄は | でつなぐ。文字は HTML から戻す）。</summary>
    private static string[] Rows(string html)
    {
        int at = html.IndexOf("<table class=\"rows", StringComparison.Ordinal);
        return at < 0 ? [] : [.. RowRe().Matches(html[html.IndexOf("<tbody>", at, StringComparison.Ordinal)..])
            .Select(r => string.Join("|", CellRe().Matches(r.Groups[1].Value).Select(c => WebUtility.HtmlDecode(TagRe().Replace(c.Groups[1].Value, "")))))];
    }

    private void Safe(string html)
    {
        Assert.Contains("default-src 'none'", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http:", html);
        Assert.DoesNotContain("https:", html);
        Assert.DoesNotContain("url(", html);
        Assert.DoesNotContain("src=", html);
        Assert.DoesNotContain("href=", html);
        Assert.DoesNotContain(Path.GetFileName(_dir), html);      // フォルダの道を書かない
        Assert.DoesNotContain(Environment.UserName + "/", html);
    }

    [Fact]
    public async Task テキストの変更が前後の行と行番号付きで並ぶ()
    {
        string a = Write("old/設定.txt", string.Concat(Enumerable.Range(1, 30).Select(i => $"line {i}\n")));
        string b = Write("new/設定.txt", string.Concat(Enumerable.Range(1, 30).Select(i => i switch { 10 => "LINE 10 <b>&\"'\n", 20 => "", 28 => "line 28\nたした\n", _ => $"line {i}\n" })));
        var r = await Report(a, b, "-b", "-ignore-re", "<t>\\d+");
        Assert.Equal((1, ""), (r.Code, r.Err));
        Safe(r.Html);
        Assert.Equal([
            "同じ 6 行", "7|line 7|7|line 7", "8|line 8|8|line 8", "9|line 9|9|line 9",
            "− 10|line 10|＋ 10|LINE 10 <b>&\"'",
            "11|line 11|11|line 11", "12|line 12|12|line 12", "13|line 13|13|line 13", "同じ 3 行",
            "17|line 17|17|line 17", "18|line 18|18|line 18", "19|line 19|19|line 19",
            "− 20|line 20||",
            "21|line 21|20|line 21", "22|line 22|21|line 22", "23|line 23|22|line 23", "同じ 2 行",
            "26|line 26|25|line 26", "27|line 27|26|line 27", "28|line 28|27|line 28",
            "||＋ 28|たした",
            "29|line 29|29|line 29", "30|line 30|30|line 30"], Rows(r.Html));
        Assert.Contains("空白の量の違いを無視", r.Html);
        Assert.Contains("比べていない部分（正規表現）: &lt;t&gt;\\d+", r.Html);
        Assert.Contains("設定.txt（30 行）", r.Html);
        Assert.Contains("<mark>line 10</mark>", r.Html);
    }

    [Theory]
    [InlineData("utf-16")] [InlineData("shift_jis")]
    public async Task ほかの文字コードでも同じ行が出る(string name)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var enc = Encoding.GetEncoding(name);
        string a = Write("a.txt", "いち\r\nに\r\nさん\r\n", enc), b = Write("b.txt", "いち\r\nニ\r\nさん\r\n", enc);
        string[] want = ["1|いち|1|いち", "− 2|に|＋ 2|ニ", "3|さん|3|さん"];
        string[] option = name == "shift_jis" ? ["-enc", "cp932"] : [];
        Assert.Equal(want, Rows((await Report([a, b, .. option])).Html));
    }

    [Fact]
    public async Task 表は変わった値ごとに並び条件と比べていない列が出る()
    {
        string a = Write("a.csv", "id,値段,メモ,時刻\n1,100,\"<script>alert(1)</script>\",9\n2,200,\"a,b\n\"\"c\"\"\",9\n3,3,x,9\n");
        string b = Write("b.csv", "id,値段,メモ,時刻\n1,100,\"<img src=x onerror=alert(1)>\",8\n2,210,\"a,b\n\"\"d\"\"\",8\n4,4,x,8\n");
        var r = await Report(a, b, "-key", "id", "-ignore", "時刻", "-num", "値段", "-tol", "0.5");
        Assert.Equal((1, ""), (r.Code, r.Err));
        Safe(r.Html.Replace("img src=x onerror", ""));      // 値の文字として出るのはよい（タグにならないことは下で見る）
        Assert.Equal(new[] { "変更|1|メモ|<script>alert(1)</script>|<img src=x onerror=alert(1)>", "変更|2|値段|200|210", "変更|2|メモ|a,b\n\"c\"|a,b\n\"d\"", "削除|3|||", "追加|4|||" }.Order(),
                     Rows(r.Html).Order());
        Assert.Contains("比べていない列: 時刻", r.Html);
        Assert.Contains("許容差 0.5", r.Html);
        Assert.Contains("2<mark>0</mark>0", r.Html);
        Assert.DoesNotContain("<img", r.Html);

        var same = await Report(a, a, "-key", "id", "-ignore", "時刻");
        Assert.Equal(0, same.Code);
        Assert.Contains("違いはありません", same.Html);
        Assert.Contains("比べていない列: 時刻", same.Html);
        Assert.Empty(Rows(same.Html));

        string dup = Write("dup.csv", "id,値段,メモ,時刻\n1,1,,\n1,2,,\n");
        Assert.Contains("キーが重複しています", (await Report(dup, a, "-key", "id")).Html);
        Assert.Contains("行の順番を問わない", (await Report(a, b, "-unordered")).Html);
    }

    [Fact]
    public async Task 上限を超えたら全部の数を書いて先頭だけを載せる()
    {
        string a = Write("a.csv", "id,v\n" + string.Concat(Enumerable.Range(0, 25_000).Select(i => $"{i},a\n")));
        string b = Write("b.csv", "id,v\n" + string.Concat(Enumerable.Range(0, 25_000).Select(i => $"{i},b\n")));
        var r = await Report(a, b, "-key", "id");
        Assert.Contains("全部で 25,000 件のうち、先頭の 10,000 件だけ", r.Html);
        Assert.Equal(10_000, Rows(r.Html).Length);
        r = await Report(a, b);
        Assert.Contains("全部で 25,000 件のうち、先頭の 10,000 件だけ", r.Html);
        string[] rows = Rows(r.Html);
        Assert.Equal(("1|id,v|1|id,v", "− 10001|9999,a|＋ 10001|9999,b", 10_001), (rows[0], rows[^1], rows.Length));

        // ちょうど上限なら、断りは出ない
        string c = Write("c.csv", "id,v\n" + string.Concat(Enumerable.Range(0, 25_000).Select(i => $"{i},{(i < 10_000 ? "c" : "a")}\n")));
        r = await Report(a, c);
        Assert.DoesNotContain("件のうち", r.Html);
        Assert.Equal(10_001 + 3, Rows(r.Html).Length);
    }

    [Fact]
    public async Task フォルダは違う物の一覧だけ()
    {
        foreach (string side in new[] { "旧版", "新版" }) Write(side + "/sub/same.txt", "x");
        Write("旧版/a&b.txt", "1"); Write("新版/a&b.txt", "2"); Write("旧版/old.txt", "1"); Write("新版/sub/new,1.txt", "1"); Write("新版/skip.tmp", "1");
        var r = await Report(Path.Combine(_dir, "旧版"), Path.Combine(_dir, "新版") + Path.DirectorySeparatorChar, "-exclude", "*.tmp");
        Assert.Equal((1, ""), (r.Code, r.Err));
        Safe(r.Html);
        Assert.Equal(new[] { "旧だけ old.txt", "新だけ sub/new,1.txt", "違う a&b.txt" }.Order(), Rows(r.Html).Select(x => string.Join(" ", x.Replace('\\', '/').Split('|')[..2])).Order());
        Assert.Contains("除くファイル・フォルダ: *.tmp", r.Html);
        Assert.Contains("<td>旧版</td>", r.Html);
        Assert.Contains("<td>新版</td>", r.Html);
    }

    [Fact]
    public async Task 書き出し先が入力や差分と同じなら止めて_元のファイルを壊さない()
    {
        string a = Write("a.txt", "1\n"), b = Write("b.txt", "2\n"), d = Path.Combine(_dir, "d.diff");
        foreach (string[] bad in new[] { new[] { a, b, "-html", a }, [a, b, "-html", b], [a, b, "-o", d, "-html", d], [a, b, "-html", "-"], [a, b, "-html"] })
            Assert.Equal(2, (await UvdRunner.RunAsync([.. bad, .. bad[^1] == "-html" ? Array.Empty<string>() : ["-q"]], null)).ExitCode);
        Assert.Equal(("1\n", "2\n"), (File.ReadAllText(a), File.ReadAllText(b)));
        Directory.CreateDirectory(Path.Combine(_dir, "x")); Directory.CreateDirectory(Path.Combine(_dir, "y"));
        string inside = Write("x/in.txt", "1"); Write("y/in.txt", "2");
        var o = await UvdRunner.RunAsync([Path.Combine(_dir, "x"), Path.Combine(_dir, "y"), "-html", inside, "-q"], null);
        Assert.Equal((2, "1"), (o.ExitCode, File.ReadAllText(inside)));
    }

    [Fact]
    public async Task 報告書を付けても_差分と要約と終了コードは変わらない()
    {
        string a = Write("a.txt", "1\n2\n3\n"), b = Write("b.txt", "1\nx\n3\n"), d1 = Path.Combine(_dir, "1.diff"), d2 = Path.Combine(_dir, "2.diff");
        var plain = await UvdRunner.RunAsync([a, b, "-o", d1, "-q"], null);
        var with = await Report(a, b, "-o", d2);
        Assert.Equal(plain.ExitCode, with.Code);
        Assert.Equal(File.ReadAllText(d1), File.ReadAllText(d2));
        static string[] Stable(string s) => [.. s.Split('\n').Where(l => !l.StartsWith("時間"))];
        Assert.Equal(Stable(plain.Output), Stable(with.Out));
    }

    [Fact]
    public void 文字は必ず逃がし_長い値は切って全部の長さを書く()
    {
        Assert.Equal("&lt;a href=&quot;x&quot;&gt;&amp;&#39;␀␛\ufffd[U+202E]😀\t", HtmlReport.Escape("<a href=\"x\">&'\0\u001b\ud800\u202e😀\t"));
        string longText = new string('あ', HtmlReport.MaxCellChars - 1) + "😀" + new string('い', 10);
        Assert.Equal(new string('あ', HtmlReport.MaxCellChars - 1) + "<span class=\"more\">…（全 2,011 文字）</span>", HtmlReport.Escape(longText));
        Assert.Equal(("a<mark>&lt;</mark>b", "a<mark>&gt;&gt;</mark>b"), HtmlReport.Marked("a<b", "a>>b", true));
        Assert.Equal(("<mark>😀</mark>", "<mark>😁</mark>"), HtmlReport.Marked("😀", "😁", true));
        Assert.Equal(("aa", "aa<mark>a</mark>"), HtmlReport.Marked("aa", "aaa", true));
        string x = new('x', 5000);
        var (o, n) = HtmlReport.Marked(x, x + "y", true);
        Assert.Equal(new string('x', 2000) + "<span class=\"more\">…（全 5,000 文字）</span>", o);
        Assert.Equal(new string('x', 2000) + "<span class=\"more\">…（全 5,001 文字）</span>", n);
    }

    [AvaloniaFact]
    public async Task 画面から書き出せて_比べた後にファイルが変われば断る()
    {
        string a = Write("a.csv", "id,v\n1,a\n2,b\n"), b = Write("b.csv", "id,v\n1,a\n2,c\n3,d\n");
        bool ja = Loc.Ja;
        var w = new MainWindow([]);
        w.Show();
        try
        {
            Assert.False(w._report.Button.IsEnabled);
            w._old.Text = a; w._new.Text = b; w._key.Text = "id";
            await w.CompareAsync(a, b);
            Assert.True(w._report.Button.IsEnabled);
            var table = (ResultPackage)((TabItem)w._tabs.SelectedItem!).Tag!;
            await w._report.WriteAsync(table, Html);
            Assert.Contains(Html, w._status.Text);
            Assert.Equal(["変更|2|v|b|c", "追加|3|||"], Rows(File.ReadAllText(Html)).OrderDescending());

            Loc.Set(false);
            await w._report.WriteAsync(table, Html);
            string en = File.ReadAllText(Html);
            Safe(en);
            Assert.Equal(["Added|3|||", "Changed|2|v|b|c"], Rows(en).Order());
            Assert.DoesNotMatch("[ぁ-ん一-龠]", en);

            await w._report.WriteAsync(table, a);      // 比べた元のファイルには書かない
            Assert.Equal("id,v\n1,a\n2,b\n", File.ReadAllText(a));

            w._key.Text = "";
            await w.CompareAsync(a, b);
            var text = (ResultPackage)((TabItem)w._tabs.SelectedItem!).Tag!;
            File.AppendAllText(b, "4,e\n");
            File.Delete(Html);
            await w._report.WriteAsync(text, Html);
            Assert.False(File.Exists(Html));
            Assert.Contains("changed after the comparison", w._status.Text);
        }
        finally { Loc.Set(ja); w.Close(); }
    }
}

using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using UwDiff.App;
using UwDiff.App.Views;
using UwDiff.Core;
using UwDiff.Core.Diff;

namespace UwDiff.UiTests;

/// <summary>比べない列・部分と、数値の許容差（v3.1.0）。指定が無いときは、出る物が今までと同じこと。</summary>
public class CompareRulesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "uvd-rules-" + Guid.NewGuid().ToString("N")[..8]);
    public CompareRulesTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Write(string name, string text, Encoding? enc = null)
    {
        string p = Path.Combine(_dir, name);
        File.WriteAllText(p, text, enc ?? new UTF8Encoding(false));
        return p;
    }

    private static async Task<(int Code, string Out, string Err)> Uvd(params string[] args)
    {
        var o = await UvdRunner.RunAsync([.. args, "-q"], null);
        return (o.ExitCode, o.Output, o.Error);
    }

    private (string Old, string New) Tables() =>
        (Write("a.csv", "id,値段,更新日時,重さ\n1,100,09:00,1.0\n2,200,09:00,2.5\n3,300,09:00,x\n4,400,09:00,4\n"),
         Write("b.csv", "id,値段,更新日時,重さ,備考\n1,100,10:00,1.00,\n2,210,10:00,2.5004,\n3,300,10:00,y,メモ\n5,500,10:00,5,\n"));

    private string Diff => Path.Combine(_dir, "d.csv");
    private string[] Rows() => File.ReadAllLines(Diff).Skip(1).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task 比べない列は差分に出ず要約に必ず出る()
    {
        var (a, b) = Tables();
        var r = await Uvd(a, b, "-key", "id", "-ignore", "更新日時,#4", "-o", Diff);
        Assert.Equal(1, r.Code);
        Assert.Equal(["削除,4,,,", "変更,2,値段,200,210", "変更,3,備考,,メモ", "追加,5,,,"], Rows());
        Assert.Contains("比べていない列: 更新日時, 重さ", r.Out);
        Assert.Contains("変更 2 行（2 セル）／同じ 1", r.Out);

        // 比べない列だけが違うなら「同じ」（終了コード 0）。それでも、比べていない列は出る
        string c = Write("c.csv", File.ReadAllText(a).Replace("09:00", "11:00"));
        var same = await Uvd(a, c, "-key", "id", "-ignore", "更新日時");
        Assert.Equal(0, same.Code);
        Assert.Contains("比べていない列: 更新日時", same.Out);
        Assert.Equal(1, (await Uvd(a, c, "-key", "id")).Code);
    }

    [Fact]
    public async Task 指定した列だけを比べる()
    {
        var (a, b) = Tables();
        string json = Path.Combine(_dir, "s.json");
        var r = await Uvd(a, b, "-key", "id", "-only", "値段", "-o", Diff, "-json", json);
        Assert.Equal(["削除,4,,,", "変更,2,値段,200,210", "追加,5,,,"], Rows());
        Assert.Contains("比べた列だけ（-only）: 値段", r.Out);
        Assert.Contains("比べていない列: 更新日時, 重さ, 備考", r.Out);
        Assert.Contains("\"ignoredColumns\":[\"更新日時\",\"重さ\",\"備考\"],\"onlyColumns\":[\"値段\"]", File.ReadAllText(json));
    }

    [Fact]
    public async Task 指定が無ければ要約もjsonも今までの形()
    {
        var (a, b) = Tables();
        string json = Path.Combine(_dir, "s.json");
        var r = await Uvd(a, b, "-key", "id", "-json", json);
        Assert.DoesNotContain("比べていない", r.Out);
        Assert.DoesNotContain("許容差", r.Out);
        Assert.DoesNotContain("ignored", File.ReadAllText(json));
        Assert.EndsWith("\"serial\":false}\n", File.ReadAllText(json));
    }

    [Fact]
    public async Task 数として比べる列と許容差()
    {
        var (a, b) = Tables();
        string[] common = [a, b, "-key", "id", "-only", "重さ", "-num", "重さ", "-o", Diff];
        var exact = await Uvd(common);
        Assert.Equal(["削除,4,,,", "変更,2,重さ,2.5,2.5004", "変更,3,重さ,x,y", "追加,5,,,"], Rows());
        Assert.Contains("許容差 0）／許容差の中で同じとみなした値 1／数として読めず文字で比べた値 1", exact.Out);
        var near = await Uvd([.. common, "-tol", "0.0004"]);   // ちょうどの差は同じ
        Assert.Equal(["削除,4,,,", "変更,3,重さ,x,y", "追加,5,,,"], Rows());
        Assert.Contains("許容差 0.0004）／許容差の中で同じとみなした値 2／数として読めず文字で比べた値 1", near.Out);
        await Uvd([.. common, "-tol", "0.00039"]);
        Assert.Contains("変更,2,重さ,2.5,2.5004", Rows());
    }

    [Theory]
    [InlineData("1.0", "1.00", "0", true)]
    [InlineData("0.1", "0.3", "0.2", true)]          // 2 進の小数だと 0.2 を超える
    [InlineData("0.1", "0.3000000000000000000000001", "0.2", false)]
    [InlineData(" +1e3 ", "1000", "0", true)]
    [InlineData("-5", "5", "10", true)]
    [InlineData("-0", "0.000", "0", true)]
    [InlineData("007", "7", "0", true)]
    [InlineData("12345678901234567890", "12345678901234567891", "0", false)]
    [InlineData("79228162514264337593543950335", "-79228162514264337593543950335", "1", false)]
    public void 十進のまま比べる(string a, string b, string tolerance, bool same)
    {
        Assert.True(DecimalValue.TryParse(Encoding.UTF8.GetBytes(tolerance), out decimal t));
        bool read = DecimalValue.TryParse(Encoding.UTF8.GetBytes(a), out decimal x) & DecimalValue.TryParse(Encoding.UTF8.GetBytes(b), out decimal y);
        Assert.Equal(same, read && DecimalValue.Near(x, y, t));
    }

    [Theory]
    [InlineData("")] [InlineData("-")] [InlineData("1,000")] [InlineData("1円")] [InlineData("１")] [InlineData("1.2.3")] [InlineData("NaN")] [InlineData("1e")]
    [InlineData("0x10")] [InlineData(".")] [InlineData("1e-40")] [InlineData("0.00000000000000000000000000001")] [InlineData("12345678901234567890123456789")] [InlineData("1e400")]
    public void 正確に読めない値は数としない(string s) => Assert.False(DecimalValue.TryParse(Encoding.UTF8.GetBytes(s), out _));

    [Fact]
    public async Task 使えない指定は比べる前に断る()
    {
        var (a, b) = Tables();
        string d1 = Directory.CreateDirectory(Path.Combine(_dir, "x")).FullName, d2 = Directory.CreateDirectory(Path.Combine(_dir, "y")).FullName;
        (string[] Args, string Word)[] bad =
        [
            ([a, b, "-ignore", "値段"], "-key"), ([a, b, "-unordered", "-only", "値段"], "-key"), ([a, b, "-num", "値段"], "-key"), ([a, b, "-tol", "1"], "-key"),
            ([a, b, "-key", "id", "-ignore-re", "x"], "テキスト"), ([a, b, "-unordered", "-ignore-re", "x"], "テキスト"),
            ([a, b, "-key", "id", "-ignore", "id"], "キー列"), ([a, b, "-key", "id", "-ignore", "#1"], "キー列"), ([a, b, "-key", "id", "-num", "id"], "キー列"),
            ([a, b, "-key", "id", "-ignore", "無い列"], "見出しにありません"), ([a, b, "-key", "id", "-only", "値段,無い列"], "見出しにありません"),
            ([a, b, "-key", "id", "-ignore", "*.tmp"], "-ignore-file"), ([a, b, "-key", "id", "-ignore", "rules.txt"], "-ignore-file"),
            ([a, b, "-key", "id", "-ignore", "値段", "-only", "重さ"], "一緒に使えません"), ([a, b, "-key", "id", "-ignore", "値段", "-num", "値段"], "比べない列"),
            ([a, b, "-key", "id", "-tol", "1"], "-num"), ([a, b, "-key", "id", "-num", "値段", "-tol", "-1"], "0 以上"), ([a, b, "-key", "id", "-num", "値段", "-tol", "abc"], "0 以上"),
            ([a, b, "-key", "id", "-ignore", ","], "列の名前"), ([a, b, "-ignore-re", "("], "式を読めません"), ([a, b, "-ignore-re", ""], "空"),
            ([d1, d2, "-ignore-re", "x"], "フォルダ"), ([d1, d2, "-key", "id", "-ignore", "値段"], "フォルダ"),
        ];
        foreach (var (args, word) in bad)
        {
            var r = await Uvd(args);
            Assert.True(r.Code == 2, string.Join(' ', args));
            Assert.Contains(word, r.Err);
        }
        Assert.DoesNotContain("-ignore-file", (await Uvd(a, b, "-key", "id", "-ignore", "無い列")).Err);
    }

    [Theory]
    [InlineData("utf8")] [InlineData("cp932")] [InlineData("eucjp")] [InlineData("utf16le")]
    public async Task 比べない部分は元の文のまま出る(string encoding)
    {
        Encoding enc = TextEncodings.Get(TextEncodings.Parse(encoding)!.Value);
        string a = Write("a.log", "開始 09:00:01 表示\n同じ行\n値 1 時刻 09:00:02\n末 09:00:03", enc);
        string b = Write("b.log", "開始 10:30:01 表示\n同じ行\n値 2 時刻 10:30:02\n末 10:30:03", enc);
        string diff = Path.Combine(_dir, "t.diff");
        string[] args = [a, b, "-enc", encoding, "-ignore-re", @"\d\d:\d\d:\d\d", "-U", "0", "-o", diff];
        var r = await Uvd(args);
        Assert.Equal(1, r.Code);
        string text = (encoding == "utf16le" ? Encoding.UTF8 : enc).GetString(File.ReadAllBytes(diff));
        Assert.Contains("-値 1 時刻 09:00:02\n+値 2 時刻 10:30:02\n", text);
        Assert.DoesNotContain("開始", text);
        Assert.DoesNotContain("末", text);
        Assert.Contains(@"比べていない部分（-ignore-re）: \d\d:\d\d:\d\d", r.Out);
        // 2 つ目の式も足すと同じになる。それでも、比べていない部分は出る
        var same = await Uvd([.. args[..^2], "-ignore-re", @"値 \d"]);
        Assert.Equal(0, same.Code);
        Assert.Contains(@"比べていない部分（-ignore-re）: 値 \d", same.Out);
    }

    [Fact]
    public async Task 比べない部分はほかの無視と組み合わせられ_読めないバイトも取り違えない()
    {
        string a = Write("a.txt", "t=1  Abc\r\nx\r\n"), b = Write("b.txt", "t=22 abc\nx\n");
        Assert.Equal(1, (await Uvd(a, b, "-ignore-re", "t=\\d+")).Code);
        Assert.Equal(0, (await Uvd(a, b, "-ignore-re", "t=\\d+", "-b", "-i")).Code);
        // 行末の \r は式の前に除くので、$ は行の終わりに合う
        Assert.Equal(0, (await Uvd(a, b, "-ignore-re", "t=.*$")).Code);
        string p = Path.Combine(_dir, "p.bin"), q = Path.Combine(_dir, "q.bin");
        File.WriteAllBytes(p, [(byte)'t', (byte)'1', 0xFF, (byte)'\n']);
        File.WriteAllBytes(q, [(byte)'t', (byte)'2', 0xFE, (byte)'\n']);
        Assert.Equal(1, (await Uvd(p, q, "-enc", "utf8", "-ignore-re", "t\\d")).Code);
        File.WriteAllBytes(q, [(byte)'t', (byte)'2', 0xFF, (byte)'\n']);
        Assert.Equal(0, (await Uvd(p, q, "-enc", "utf8", "-ignore-re", "t\\d")).Code);
    }

    [Fact]
    public void 見出しの一覧は旧の並びに新の列を足す()
    {
        var (a, b) = Tables();
        Assert.Equal(["id", "値段", "更新日時", "重さ", "備考"], TableHeadings.Read(a, b));
        Assert.Equal(["id", "#2", "値"], TableHeadings.Read(Write("q.csv", "id,\"x,y\",値\n"), Write("r.csv", "id,値\n")));
    }

    [AvaloniaFact]
    public async Task 画面で列を選んで比べると_タブに比べなかった列が出る()
    {
        Loc.Set(true);
        var (a, b) = Tables();
        var w = new MainWindow([]);
        w.Show();
        try
        {
            Assert.False(w._rules._columns.IsEnabled);
            Assert.True(w._rules._parts.IsEnabled);
            w._old.Text = a;
            w._new.Text = b;
            w._key.Text = "id";
            Dispatcher.UIThread.RunJobs();
            Assert.True(w._rules._columns.IsEnabled);
            Assert.False(w._rules._parts.IsEnabled);
            await w._rules.PickAsync(w._rules._pickColumns, w._rules._columns);
            Assert.Equal(5, w._rules.Choices.Count);
            w._rules.Choices[2].IsChecked = true;
            w._rules._numeric.Text = "重さ";
            w._rules._tolerance.Text = "0.001";
            w._rules._parts.Text = "残っていても効かない";
            Assert.Equal(["-ignore", "更新日時", "-num", "重さ", "-tol", "0.001"], w._rules.Options());
            await w.CompareAsync(a, b);
            var view = Assert.IsType<TableDiffView>(((Avalonia.Controls.TabItem)w._tabs.Items[0]!).Content);
            Assert.True(view._rules.IsVisible);
            Assert.Contains("比べていない列: 更新日時", view._rules.Text);
            Assert.Contains("許容差 0.001", view._rules.Text);
            Loc.Set(false);
            Assert.Contains("Columns not compared: 更新日時", view._rules.Text);

            w._key.Text = "";
            w._rules._parts.Text = @"\d\d:\d\d";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(["-ignore-re", @"\d\d:\d\d"], w._rules.Options());
            await w.CompareAsync(a, Write("c.csv", File.ReadAllText(a).Replace("09:00", "11:00")));
            var text = Assert.IsType<TextDiffView>(((Avalonia.Controls.TabItem)w._tabs.Items[1]!).Content);
            Assert.Contains(@"\d\d:\d\d", text._rules.Text);
            // 指定しなければ、行は出ない
            w._rules._parts.Text = "";
            await w.CompareAsync(a, b);
            Assert.False(((TextDiffView)((Avalonia.Controls.TabItem)w._tabs.Items[2]!).Content!)._rules.IsVisible);
        }
        finally { Loc.Set(true); w.Close(); }
    }
}

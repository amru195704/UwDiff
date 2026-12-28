using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UwDiff.App;
using UwDiff.App.Views;

[assembly: CollectionBehavior(DisableTestParallelization = true)]
[assembly: AvaloniaTestApplication(typeof(UwDiff.UiTests.TestAppBuilder))]

namespace UwDiff.UiTests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // 試験では本物の設定（言語）を書き換えない
        Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", Path.Combine(Path.GetTempPath(), $"uvd-ui-settings-{Environment.ProcessId}"));
        return Build();
    }

    private static AppBuilder Build() => AppBuilder.Configure<App.App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}

/// <summary>
/// 画面の試験: 旧・新を選んで「比べる」→ テキスト・表・フォルダのタブが開き、中身が正しく出るか。読めない形式は断るか。
/// 写し（PNG）も撮る（説明書・見た目の確かめ用）。
/// </summary>
public class UiTests
{
    private static readonly string Work = Path.Combine(Path.GetTempPath(), $"uvd-ui-{Environment.ProcessId}");
    private static string Shots
    {
        get
        {
            string d = Environment.GetEnvironmentVariable("UVD_SHOTS") is { Length: > 0 } s ? s : Path.Combine(Path.GetTempPath(), "uvd-shots");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    private static string Write(string name, string text, Encoding? enc = null)
    {
        Directory.CreateDirectory(Work);
        string p = Path.Combine(Work, name);
        File.WriteAllText(p, text, enc ?? new UTF8Encoding(false));
        return p;
    }

    private static async Task WaitUntil(Func<bool> cond, string what, int ms = 20000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!cond())
        {
            Dispatcher.UIThread.RunJobs();
            if (sw.ElapsedMilliseconds > ms) throw new Xunit.Sdk.XunitException("待っても " + what);
            await Task.Delay(20);
        }
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Shot(Window w, string name)
    {
        w.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var size = new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height);
        using var bmp = new RenderTargetBitmap(size, new Vector(96, 96));
        bmp.Render(w);
        bmp.Save(Path.Combine(Shots, name + ".png"));
    }

    private static MainWindow Open()
    {
        var w = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 700 };
        w.Show();
        return w;
    }

    private static T Current<T>(MainWindow w) where T : Control => (T)((TabItem)w._tabs.SelectedItem!).Content!;

    [AvaloniaFact]
    public async Task 起動の引数と開けの通知が重なっても比較のタブは1つ()
    {
        // Mac で引数 2 つを付けて直接起動すると、同じ 2 つが OS の「開け」の通知でも届く（指示-20261209-01 の A-2）
        string o = Write("startup-dup-old.txt", "1\n2\n3\n");
        string n = Write("startup-dup-new.txt", "1\n2x\n3\n");
        var w = new MainWindow(new[] { o, n }) { Width = 1200, Height = 700 };
        w.Show();
        // 比べている途中に通知が届く場合
        w.OpenFromOs([o, n]);
        await WaitUntil(() => w._tabs.ItemCount >= 1, "起動の引数の比較が終わらない");
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, w._tabs.ItemCount);
        Assert.Equal(o, w._old.Text);
        Assert.Equal(n, w._new.Text);
        // 外すのは起動の分の 1 回だけ: その後に同じ 2 つを開き直したら、もう一度比べる
        w.OpenFromOs([o, n]);
        await WaitUntil(() => w._tabs.ItemCount >= 2, "開き直しの比較が始まらない");
        w.Close();

        // 比べ終わった後に通知が届く場合
        w = new MainWindow(new[] { o, n }) { Width = 1200, Height = 700 };
        w.Show();
        await WaitUntil(() => w._tabs.ItemCount >= 1, "起動の引数の比較が終わらない");
        w.OpenFromOs([o, n]);
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, w._tabs.ItemCount);
        // 引数に無いファイルが通知で届いたら、今までどおり欄に入れて比べる
        string c = Write("startup-dup-third.txt", "1\n2y\n3\n");
        w.OpenFromOs([c]);
        Assert.Equal(c, w._new.Text);
        await WaitUntil(() => w._tabs.ItemCount >= 2, "通知のファイルの比較が始まらない");
        w.Close();
    }

    [AvaloniaFact]
    public async Task テキストを比べて左右に並べる()
    {
        var oldLines = Enumerable.Range(1, 2000).Select(i => $"{i:0000} 杭 P{i} 確認").ToList();
        var newLines = oldLines.ToList();
        newLines[9] = "0010 杭 P10 移設";      // 1 か所の変更
        newLines.RemoveAt(500);                 // 削除
        newLines.Insert(1500, "追加の行");      // 追加
        string o = Write("old.txt", string.Join("\n", oldLines) + "\n");
        string n = Write("new.txt", string.Join("\n", newLines) + "\n", Encoding.GetEncoding("utf-8"));
        var w = Open();
        w._old.Text = o;
        w._new.Text = n;
        await w.CompareAsync(o, n);
        Assert.Single(w._tabs.Items);
        var v = Current<TextDiffView>(w);
        await WaitUntil(() => v._changeRows.Count > 0, "変更の位置が出ない");
        Assert.Equal(3, v._changeRows.Count);
        Assert.Contains("変更 3 か所", v._summary.Text);
        // 「変更の所だけ」: 同じ行は前後 3 行だけ残して畳む
        int folded = v._list.ItemCount;
        Assert.True(folded < 40, $"畳んだ行数 {folded}");
        v.Jump(+1);
        var row = (TextRow)v._list.SelectedItem!;
        Assert.Equal(RowKind.Changed, row.Kind);
        Assert.Equal("0010 杭 P10 確認", row.OldText);
        Assert.Equal("0010 杭 P10 移設", row.NewText);
        Shot(w, "text");
        v._foldBox.IsChecked = false;
        await WaitUntil(() => v._list.ItemCount > 1000, "畳みを外しても全部の行が出ない");
        Assert.Equal(2001, v._list.ItemCount);   // 旧 2000 行 + 追加 1 行（削除行と追加行は別の行）
        w.Close();
    }

    [AvaloniaFact]
    public async Task 表を照合して区分で絞る()
    {
        string o = Write("old.csv", "点名,X,備考\nP1,1.0,a\nP2,2.0,b\nP3,3.0,c\n");
        string n = Write("new.csv", "点名,X,備考\nP1,1.5,a\nP3,3.0,c2\nP4,4.0,d\n");
        var w = Open();
        w._key.Text = "点名";
        await w.CompareAsync(o, n);
        var v = Current<TableDiffView>(w);
        await WaitUntil(() => v._visible.Length == 4, "差分の行が出ない");   // 変更 2（P1 の X・P3 の備考）・削除 1（P2）・追加 1（P4）
        v._kind.SelectedIndex = 3;   // 変更
        await WaitUntil(() => v._visible.Length == 2, "区分で絞れない");
        v._kind.SelectedIndex = 0;   // すべて
        await WaitUntil(() => v._visible.Length == 4, "絞りを戻せない");
        Shot(w, "table");
        // 反映はこのアプリに無い: 採る欄・ボタンを出さず、一覧だけ
        Assert.Null(TableDiffView.ApplyRunner);
        Assert.False(v._list.GetVisualDescendants().OfType<CheckBox>().Any(c => c.IsVisible));
        Assert.DoesNotContain(v.GetVisualDescendants().OfType<Button>(), x => x.IsVisible && x.Content as string == Loc.T("Apply"));
        string outPath = Path.Combine(Work, "applied.csv");
        Assert.Equal(2, (await v.ApplyToAsync(outPath)).ExitCode);
        Assert.False(File.Exists(outPath));
        w.Close();
    }

    /// <summary>圧縮・Word・PDF は文字化けしたまま比べず、開けるアプリの名前を知らせる。</summary>
    [AvaloniaFact]
    public async Task 読めない形式は断って開けるアプリを知らせる()
    {
        Loc.Set(true);
        foreach (string name in new[] { "a.log.gz", "app.log.1" })
            foreach (string side in new[] { "ro", "rn" })
            {
                Directory.CreateDirectory(Path.Combine(Work, side));
                using var z = new System.IO.Compression.GZipStream(File.Create(Path.Combine(Work, side, name)), System.IO.Compression.CompressionLevel.Fastest);
                z.Write(Encoding.UTF8.GetBytes(side));
            }
        foreach (string side in new[] { "ro", "rn" }) File.WriteAllText(Path.Combine(Work, side, "a.pdf"), "%PDF-1.7 " + side);
        var w = Open();
        foreach (string name in new[] { "a.log.gz", "app.log.1", "a.pdf" })
        {
            await w.CompareAsync(Path.Combine(Work, "ro", name), Path.Combine(Work, "rn", name));
            Assert.Empty(w._tabs.Items);
            Assert.Contains(name, w._status.Text);
            Assert.Contains("UwVCmp", w._status.Text);
        }
        w.Close();
    }

    /// <summary>断りの文は、コマンドでは日本語、画面では画面の言語。zip はどの製品でも比べられないので、ほかの製品を案内しない。</summary>
    [AvaloniaFact]
    public async Task 断りの文は出す先の言語に合わせる()
    {
        string P(string side, string name) { Directory.CreateDirectory(Path.Combine(Work, side)); return Path.Combine(Work, side, name); }
        foreach (string side in new[] { "zo", "zn" })
        {
            using (var zip = System.IO.Compression.ZipFile.Open(P(side, "arc.zip"), System.IO.Compression.ZipArchiveMode.Create))
            using (var e = new StreamWriter(zip.CreateEntry("a.txt").Open())) e.Write(side);
            using (var zip = System.IO.Compression.ZipFile.Open(P(side, "memo.bin"), System.IO.Compression.ZipArchiveMode.Create))
            using (var e = new StreamWriter(zip.CreateEntry("word/document.xml").Open())) e.Write(side);
            using var gz = new System.IO.Compression.GZipStream(File.Create(P(side, "a.log.gz")), System.IO.Compression.CompressionLevel.Fastest);
            gz.Write(Encoding.UTF8.GetBytes(side));
        }
        var w = Open();
        UwDiff.Core.InputFile.Japanese = () => Loc.Ja;                                 // 起動のとき Loc.Load が入れるもの
        try
        {
            foreach (bool ja in new[] { true, false })
            {
                Loc.Set(ja);
                await w.CompareAsync(P("zo", "arc.zip"), P("zn", "arc.zip"));
                Assert.Contains(ja ? "arc.zip は zip です。展開してから" : "arc.zip is a zip file; extract it", w._status.Text);
                Assert.DoesNotContain("UwVCmp", w._status.Text);
                await w.CompareAsync(P("zo", "a.log.gz"), P("zn", "a.log.gz"));
                Assert.Contains(ja ? "a.log.gz（gzip）は" : "cannot compare a.log.gz (gzip)", w._status.Text);
                await w.CompareAsync(P("zo", "memo.bin"), P("zn", "memo.bin"));       // 名前でなく中身の形式を言う
                Assert.Contains(ja ? "memo.bin（Word）は" : "cannot compare memo.bin (Word)", w._status.Text);
                Assert.DoesNotContain("tar", w._status.Text);
                File.Copy(P("zo", "a.log.gz"), P("zo", "bundle.1"), true);                     // 名前で分からない圧縮は、書庫かもしれない
                await w.CompareAsync(P("zo", "bundle.1"), P("zo", "bundle.1"));
                Assert.Contains(ja ? "中身が tar の書庫なら、先に展開" : "if it contains a tar archive, extract it first", w._status.Text);
                File.Move(P("zo", "bundle.1"), Path.Combine(Work, "bundle.1"), true);   // フォルダの比較に混ぜない
            }
            UwDiff.Core.InputFile.Japanese = () => true;                                           // コマンドで動くときの既定
            var folder = await UvdRunner.RunAsync([Path.Combine(Work, "zo"), Path.Combine(Work, "zn"), "-detail", Path.Combine(Work, "明細")], null);
            Assert.Contains("明細を作れない: a.log.gz（a.log.gz（gzip）は、このアプリでは比べられません", folder.Error);
            Assert.DoesNotContain("This app", folder.Error);
        }
        finally { UwDiff.Core.InputFile.Japanese = () => true; Loc.Set(true); w.Close(); }
    }

    /// <summary>反映（apply）は UwVCmp の機能なので、UwDiff の画面の例に出さない。</summary>
    [AvaloniaFact]
    public void コマンドラインの例に反映を出さない()
    {
        try { foreach (bool ja in new[] { true, false }) { Loc.Set(ja); Assert.DoesNotContain("apply", Loc.T("CmdHelp")); } }
        finally { Loc.Set(true); }
    }

    [AvaloniaFact]
    public async Task フォルダを比べて違うファイルを開く()
    {
        string a = Path.Combine(Work, "dirA"), b = Path.Combine(Work, "dirB");
        Directory.CreateDirectory(Path.Combine(a, "sub"));
        Directory.CreateDirectory(Path.Combine(b, "sub"));
        File.WriteAllText(Path.Combine(a, "same.txt"), "x\n");
        File.WriteAllText(Path.Combine(b, "same.txt"), "x\n");
        File.WriteAllText(Path.Combine(a, "sub", "diff.txt"), "1\n2\n3\n");
        File.WriteAllText(Path.Combine(b, "sub", "diff.txt"), "1\n2x\n3\n");
        File.WriteAllText(Path.Combine(a, "old_only.txt"), "o");
        File.WriteAllText(Path.Combine(b, "new_only.txt"), "n");
        var w = Open();
        await w.CompareAsync(a, b);
        var v = Current<FolderDiffView>(w);
        await WaitUntil(() => v._list.ItemCount == 3, "違いの一覧が出ない");   // 既定は「違いだけ」
        Assert.Contains("旧だけ 1・新だけ 1・違う 1・同じ 1", v._summary.Text);
        Shot(w, "folder");
        await w.CompareAsync(Path.Combine(a, "sub", "diff.txt"), Path.Combine(b, "sub", "diff.txt"));
        Assert.Equal(2, w._tabs.Items.Count);
        var t = Current<TextDiffView>(w);
        await WaitUntil(() => t._changeRows.Count == 1, "1 組の差分が開かない");
        w.Close();
    }

    /// <summary>巨大なファイル（UVD_UI_BIG_OLD・UVD_UI_BIG_NEW があるときだけ）: 比べて画面に出し、最初と最後の変更へ飛べるまでの時間。</summary>
    [AvaloniaFact]
    public async Task 巨大なテキストを開く()
    {
        if (Environment.GetEnvironmentVariable("UVD_UI_BIG_OLD") is not { Length: > 0 } o || Environment.GetEnvironmentVariable("UVD_UI_BIG_NEW") is not { Length: > 0 } n) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var w = Open();
        await w.CompareAsync(o, n);
        long compared = sw.ElapsedMilliseconds;
        var v = Current<TextDiffView>(w);
        await WaitUntil(() => v._changeRows.Count > 0, "変更の位置が出ない", 600_000);
        long shown = sw.ElapsedMilliseconds;
        v.Jump(-1);   // 最後の変更へ
        var last = (TextRow)v._list.SelectedItem!;
        long jumped = sw.ElapsedMilliseconds;
        File.AppendAllText(Path.Combine(Shots, "big.txt"), $"{DateTime.Now:s} 比べる {compared} ms・画面に出る {shown} ms・最後の変更へ {jumped - shown} ms・変更 {v._changeRows.Count:N0} か所・最後 旧 {last.OldNo} 行目\n");
        Shot(w, "text_big");
        Assert.NotNull(last.OldNo ?? last.NewNo);
        w.Close();
    }

    [AvaloniaFact]
    public async Task 日本語と英語を切り替える()
    {
        Loc.Set(true);
        string o = Write("lang_old.txt", "a\nb\nc\n"), n = Write("lang_new.txt", "a\nB\nc\n");
        var w = Open();
        await w.CompareAsync(o, n);
        var v = Current<TextDiffView>(w);
        await WaitUntil(() => v._changeRows.Count == 1, "差分が出ない");
        Assert.Equal("比べる", w._compare.Content);
        Assert.Contains("変更 1 か所", v._summary.Text);
        Assert.Equal("旧と新を比べて、結果を新しいタブで開く", ToolTip.GetTip(w._compare));
        Shot(w, "lang_ja");
        Loc.Set(false);
        await WaitUntil(() => (string?)w._compare.Content == "Compare", "英語にならない");
        Assert.Contains("1 change(s)", v._summary.Text);
        Assert.Equal("Compare old and new and open the result in a new tab", ToolTip.GetTip(w._compare));
        // メニュー: ファイル・ヘルプ（mac 以外は設定・終了・について も入る）
        var menu = NativeMenu.GetMenu(w)!;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "File", "Help" }, menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToArray());
        var file = menu.Items.OfType<NativeMenuItem>().First().Menu!.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToList();
        Assert.Contains("Command Line…", file);
        var help = menu.Items.OfType<NativeMenuItem>().Last().Menu!.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToList();
        Assert.Contains("Command Line Setup…", help);
        Assert.Contains("GitHub: UwDiff", help);
        Shot(w, "lang_en");
        Loc.Set(true);
        await WaitUntil(() => (string?)w._compare.Content == "比べる", "日本語に戻らない");
        Dispatcher.UIThread.RunJobs();   // mac は上の段を入れ直す（見出しを描き直させるため）
        Assert.Equal(new[] { "ファイル", "ヘルプ" }, menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToArray());
        w.Close();
    }

    [AvaloniaFact]
    public void アプリのメニューとについてと言語の切り替え()
    {
        Loc.Set(true);
        // アプリのメニュー（mac の UwDiff メニュー）は起動のときに入っている
        var app = NativeMenu.GetMenu(Avalonia.Application.Current!)!;
        Assert.Equal(new[] { "UwDiff について", "設定…", "UwDiff を隠す", "ほかを隠す", "すべてを表示", "UwDiff を終了" }, app.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header).ToArray());
        var w = Open();
        // 上の欄の切り替え
        Assert.Equal(0, w._lang.SelectedIndex);
        w._lang.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Loc.Ja);
        Assert.Equal(new[] { "About UwDiff", "Settings…", "Hide UwDiff", "Hide Others", "Show All", "Quit UwDiff" }, app.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header).ToArray());
        Assert.Equal("Compare", w._compare.Content);
        // について: 版とビルド番号
        var about = AboutWindow.Make();
        about.Show();
        var texts = about.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains($"Version {Uvd.Cli.Program.Version}  (build {Uvd.Cli.Program.BuildNumber})", texts);
        Assert.Contains("What's new (downloads)", texts);
        Shot(about, "about_en");
        about.Close();
        w._lang.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Loc.Ja);
        Assert.Equal("UwDiff について", app.Items.OfType<NativeMenuItem>().First().Header);
        Assert.Equal("UwDiff を終了", app.Items.OfType<NativeMenuItem>().Last().Header);
        // Avalonia の英語の既定の項目（Services・Hide・Quit など）は出さない
        Assert.True(App.Program.MacOptions.DisableDefaultApplicationMenuItems);
        w.Close();
    }

    [AvaloniaFact]
    public async Task コマンドラインで比べて結果を開く()
    {
        Loc.Set(true);
        string o = Write("cmd old.csv", "点名,X\nP1,1\nP2,2\n"), n = Write("cmd_new.csv", "点名,X\nP1,1.5\nP3,3\n");
        var w = Open();
        var c = new CommandLineWindow(w, "");
        c._args.Text = $"uvd \"{o}\" {n} -key 点名";
        await c.RunAsync();
        Assert.Single(w._tabs.Items);
        var v = Current<TableDiffView>(w);
        await WaitUntil(() => v._visible.Length == 3, "差分の行が出ない");   // 変更 P1 X・削除 P2・追加 P3
        // 比べないコマンドは結果のタブを開かず、出力だけ
        c._args.Text = "--version";
        await c.RunAsync();
        Assert.Single(w._tabs.Items);
        w.Close();
    }

    [Fact]
    public void 引数を空白で分ける()
    {
        Assert.Equal(new[] { "a b.csv", "c", "-key", "点名,種別" }, CommandLineWindow.Split("\"a b.csv\" c -key 点名,種別"));
        Assert.Equal(new[] { "x", "", "y" }, CommandLineWindow.Split("x '' y"));
        Assert.Equal(new[] { "say \"hi\"" }, CommandLineWindow.Split("\"say \\\"hi\\\"\""));
    }

    [AvaloniaFact]
    public async Task タブを切り替えても表が読める()
    {
        Loc.Set(true);
        string o = Write("tab_old.csv", "点名,X\n" + string.Concat(Enumerable.Range(1, 300).Select(i => $"P{i},{i}\n")));
        string n = Write("tab_new.csv", "点名,X\n" + string.Concat(Enumerable.Range(1, 300).Select(i => $"P{i},{(i % 3 == 0 ? i + 1 : i)}\n")));
        var w = Open();
        w._key.Text = "点名";
        await w.CompareAsync(o, n);
        var t = Current<TableDiffView>(w);
        await WaitUntil(() => t._visible.Length == 100, "差分の行が出ない");
        w._key.Text = "";
        await w.CompareAsync(o, n);        // 2 つめのタブ（テキスト）を開く → 1 つめは画面から外れる
        Assert.Equal(2, w._tabs.Items.Count);
        w._tabs.SelectedIndex = 0;         // 戻る
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("変更", t.Row(99)[0]);  // 読み口が閉じられていない
        w.Close();
    }

    [AvaloniaFact]
    public async Task 区切りと引用符の指定で表を比べる()
    {
        Loc.Set(true);
        // セミコロン区切り・引用符を使わない（値の中の " は普通の文字）
        string o = Write("semi_old.txt", "id;x;memo\n1;a;5\" pipe\n2;b;x\n");
        string n = Write("semi_new.txt", "id;x;memo\n1;A;5\" pipe\n3;c;y\n");
        var w = Open();
        await w.CompareAsync(o, n, new[] { "-key", "id", "-d", ";", "-quote", "off" });
        var v = Current<TableDiffView>(w);
        await WaitUntil(() => v._visible.Length == 3, "差分の行が出ない");   // 変更 1 の x・削除 2・追加 3
        w.Close();
    }

    [AvaloniaFact]
    public async Task フォルダのときだけ含める除くを使える()
    {
        Loc.Set(true);
        string a = Path.Combine(Work, "incA"), b = Path.Combine(Work, "incB");
        foreach (string d in new[] { a, b }) { Directory.CreateDirectory(Path.Combine(d, ".git")); Directory.CreateDirectory(Path.Combine(d, "sub")); }
        File.WriteAllText(Path.Combine(a, "x.csv"), "1\n"); File.WriteAllText(Path.Combine(b, "x.csv"), "2\n");
        File.WriteAllText(Path.Combine(a, "y.log"), "1\n"); File.WriteAllText(Path.Combine(b, "y.log"), "2\n");
        File.WriteAllText(Path.Combine(a, "z.txt"), "1\n"); File.WriteAllText(Path.Combine(b, "z.txt"), "2\n");
        File.WriteAllText(Path.Combine(a, ".git", "HEAD"), "1"); File.WriteAllText(Path.Combine(b, ".git", "HEAD"), "2");
        File.WriteAllText(Path.Combine(a, "sub", "w.tmp"), "1"); File.WriteAllText(Path.Combine(b, "sub", "w.tmp"), "2");
        var w = Open();
        // ファイルのときは入力できない
        w._old.Text = Path.Combine(a, "x.csv");
        w._new.Text = Path.Combine(b, "x.csv");
        Dispatcher.UIThread.RunJobs();
        Assert.False(w._include.IsEnabled);
        Assert.False(w._exclude.IsEnabled);
        Assert.Equal("旧と新にフォルダを指定したときだけ使える", ToolTip.GetTip(w._include));
        // 片方だけフォルダでも入力できない
        w._old.Text = a;
        Dispatcher.UIThread.RunJobs();
        Assert.False(w._include.IsEnabled);
        // 両方フォルダなら入力でき、比べるときに渡す
        w._new.Text = b;
        Dispatcher.UIThread.RunJobs();
        Assert.True(w._include.IsEnabled);
        Assert.True(w._exclude.IsEnabled);
        w._include.Text = "*.csv;*.log;*.tmp";
        w._exclude.Text = ".git;sub";
        await w.CompareAsync(w._old.Text, w._new.Text);
        var v = Current<FolderDiffView>(w);
        await WaitUntil(() => v._list.ItemCount == 2, "含める・除くが効かない");   // x.csv・y.log だけ（z.txt は含めず、.git・sub は除く）
        Assert.Contains("違う 2", v._summary.Text);
        Shot(w, "folder_include");
        w.Close();
    }

    [AvaloniaFact]
    public async Task 結果から開くと比べ方も上の欄に入る()
    {
        // uvd -open と同じ: 書き出した結果の置き場所を、別の窓で開く
        string o = Write("open_old.csv", "id,x\n1,a\n2,b\n");
        string n = Write("open_new.csv", "id,x\n1,A\n3,c\n");
        var w = Open();
        await w.CompareAsync(o, n, new[] { "-key", "id", "-b", "-i" });
        var v = Current<TableDiffView>(w);
        await WaitUntil(() => v._visible.Length == 3, "差分の行が出ない");
        string dir = Path.GetDirectoryName(v._pkg.ResultFile!)!;
        var w2 = Open();
        w2.OpenResult(dir);
        Assert.Equal(o, w2._old.Text);
        Assert.Equal("id", w2._key.Text);
        Assert.True(w2._b.IsChecked);
        Assert.True(w2._i.IsChecked);
        Assert.False(w2._w.IsChecked);
        w2.Close();
        w.Close();
    }

    [AvaloniaFact]
    public void 等幅フォントは同梱の字体の次にこの機械にあるものを選ぶ()
    {
        // 先頭は同梱の字体（日本語も持つ等幅）。2 つ目は並べた名前のうちこの機械にある 1 つだけ（Linux で 1 つも無いと落ちた）
        var mono = Palette.Mono;
        Assert.Equal(App.App.BundledMono, Palette.BundledMono);
        Assert.Equal("Noto Sans Mono CJK JP", mono.FamilyNames[0]);
        Assert.Contains("avares://UwDiff/Assets/Fonts", mono.Key?.Source?.ToString() ?? "");
        var have = Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.InRange(mono.FamilyNames.Count, 1, 2);
        if (mono.FamilyNames.Count == 2) Assert.Contains(mono.FamilyNames[1], have);
        if (OperatingSystem.IsMacOS()) Assert.Equal("Menlo", mono.FamilyNames[1]);
    }

    [AvaloniaFact]
    public void 同梱の等幅の字体を読めて_日本語と数字を描ける()
    {
        Assert.True(Avalonia.Platform.AssetLoader.Exists(new Uri("avares://UwDiff/Assets/Fonts/NotoSansMonoCJKjp-Regular.otf")));
        Assert.True(Avalonia.Media.FontManager.Current.TryGetGlyphTypeface(
            new Avalonia.Media.Typeface(new Avalonia.Media.FontFamily(App.App.BundledMono)), out var g));
        Assert.Equal("Noto Sans Mono CJK JP", g!.FamilyName);
        Assert.NotEqual(0, g.CharacterToGlyphMap['補']);   // 日本語も同じ字体で描ける
        Assert.NotEqual(0, g.CharacterToGlyphMap['7']);
    }

    [AvaloniaFact]
    public void 画面の既定の字体は日本語を持つ字体を先にする()
    {
        // Inter に日本語が混ざると数字・英字が上にずれる。ある名前だけを並べる（無ければ Inter だけ）
        var f = Assert.IsType<Avalonia.Media.FontFamily>(Avalonia.Application.Current!.Resources["ContentControlThemeFontFamily"]);
        Assert.Equal("Inter", f.FamilyNames[^1]);
        if (OperatingSystem.IsMacOS()) Assert.Equal("Hiragino Sans", f.FamilyNames[0]);
    }

    [AvaloniaFact]
    public void ヘルプの使い方などは情報サイトを開く()
    {
        foreach (bool ja in new[] { true, false })
        {
            Loc.Set(ja);
            foreach (string u in new[] { Links.HowTo, Links.News, Links.Support })
            {
                Assert.StartsWith("https://uvp.y42u.net/", u);
                Assert.Equal(!ja, u.Contains("/en/"));
            }
        }
        Loc.Set(true);
    }

    [AvaloniaFact]
    public async Task 比べられないときは理由を出す()
    {
        var w = Open();
        await w.CompareAsync(Path.Combine(Work, "無い.txt"), Path.Combine(Work, "無い2.txt"));
        Assert.Empty(w._tabs.Items);
        Assert.Contains("見つかりません", w._status.Text);
        w.Close();
    }
}

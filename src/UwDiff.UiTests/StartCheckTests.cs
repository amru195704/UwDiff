using Avalonia.Headless.XUnit;
using UwDiff.App;

namespace UwDiff.UiTests;

/// <summary>
/// Linux で画面を起動する前の確かめ（画面を出す先・画面用のライブラリが無いときの案内）と、
/// OS から渡されたファイル（Mac の「このアプリケーションで開く」）を旧・新の欄に入れる決まり。
/// </summary>
public class StartCheckTests
{
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "", true)]
    [InlineData(true, ":0", false)]
    [InlineData(false, null, false)]           // Linux 以外は DISPLAY を見ない
    public void 画面の有無の判定(bool linux, string? display, bool missing)
    {
        Assert.Equal(missing, StartCheck.Missing(linux, display));
        Assert.Equal(missing, Uvd.Cli.DisplayCheck.Missing(linux, display));
    }

    [Fact]
    public void 案内は言語に合わせ_英語は半角だけで書く()
    {
        Assert.Equal("UwDiff: no display (DISPLAY is not set). Use the uvd command where there is no screen.",
                     StartCheck.NoDisplay("UwDiff", "uvd", ja: false));
        Assert.Contains("uvd", StartCheck.NoDisplay("UwDiff", "uvd", ja: true));
        Assert.DoesNotContain(StartCheck.MissingLibraryMessage("UwDiff", "uvd", ja: false, "libX11.so.6: x"), c => c > 0x7F);
        Assert.Contains("libX11.so.6", StartCheck.MissingLibraryMessage("UwDiff", "uvd", ja: true, "libX11.so.6: x"));
    }

    [Fact]
    public void 足りないライブラリの名前を例外から取り出す()
    {
        var inner = new DllNotFoundException("Unable to load shared library 'libSkiaSharp' ...\n"
            + "libfontconfig.so.1: cannot open shared object file: No such file or directory\n");
        Assert.Equal("libfontconfig.so.1: cannot open shared object file: No such file or directory",
                     StartCheck.MissingLibrary(new TypeInitializationException("SkiaSharp.SKImageInfo", inner)));
        Assert.Null(StartCheck.MissingLibrary(new InvalidOperationException("x")));
    }

    [Fact]
    public void 起動の途中の例外は案内にして終了コード1で返す()
    {
        TextWriter saved = Console.Error;
        var err = new StringWriter();
        Console.SetError(err);
        try
        {
            Assert.Equal(7, StartCheck.Guard("UwDiff", "uvd", () => 7));
            Assert.Equal(1, StartCheck.Guard("UwDiff", "uvd", () => throw new InvalidOperationException("XOpenDisplay failed")));
            Assert.Contains("DISPLAY", err.ToString());
            Assert.Throws<InvalidOperationException>(() => StartCheck.Guard("UwDiff", "uvd", () => throw new InvalidOperationException("x")));
        }
        finally { Console.SetError(saved); }
    }

    [Fact]
    public void OSから渡されたファイルを旧と新に入れる()
    {
        // 2 つ以上: 先頭の 2 つを旧・新に入れて比べる（入っていた物は置き換える）
        Assert.Equal(("a", "b", true), StartCheck.Place(["a", "b", "c"], "x", "y"));
        // 1 つ: 旧が空なら旧へ（新がまだ無ければ比べない）
        Assert.Equal(("a", "", false), StartCheck.Place(["a"], "", null));
        Assert.Equal(("a", "y", true), StartCheck.Place(["a"], " ", "y"));
        // 1 つ: 旧があれば新へ入れて比べる
        Assert.Equal(("x", "a", true), StartCheck.Place(["a"], "x", ""));
        Assert.Equal(("x", "a", true), StartCheck.Place(["a"], "x", "y"));
        // 0: 何もしない
        Assert.Equal(("x", "y", false), StartCheck.Place([], "x", "y"));
    }

    [Fact]
    public void 起動の引数で受け取ったファイルは_開けの通知から1回ずつ外す()
    {
        var t0 = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        string a = Path.Combine(Path.GetTempPath(), "uvd-startup", "a.txt"), b = Path.Combine(Path.GetTempPath(), "uvd-startup", "b.txt");
        string c = Path.Combine(Path.GetTempPath(), "uvd-startup", "c.txt");
        // 引数の 2 つがそのまま通知でも届く（Mac で直接起動したとき）: 全部外れる
        var s = new StartCheck.StartupFiles([a, b], t0);
        Assert.Empty(s.Without([a, b], t0.AddSeconds(1)));
        // 外すのは 1 回だけ: その後に同じファイルを開き直したら通す
        Assert.Equal([a, b], s.Without([a, b], t0.AddSeconds(2)));
        // 1 つずつ別々に届いても外れる。引数に無いファイルは通す
        s = new StartCheck.StartupFiles([a, b], t0);
        Assert.Equal([c], s.Without([c, a], t0.AddSeconds(1)));
        Assert.Empty(s.Without([b], t0.AddSeconds(1)));
        Assert.Equal([b], s.Without([b], t0.AddSeconds(1)));
        // 書き方が違っても同じ場所なら同じ（相対の部分を含む）
        s = new StartCheck.StartupFiles([a, b], t0);
        Assert.Empty(s.Without([Path.Combine(Path.GetTempPath(), "uvd-startup", "x", "..", "a.txt")], t0.AddSeconds(1)));
        // 起動からしばらく過ぎた後の通知は、利用者が開き直したものとして通す
        s = new StartCheck.StartupFiles([a, b], t0);
        Assert.Equal([a, b], s.Without([a, b], t0.AddSeconds(11)));
        // 引数が無ければ何も外さない
        Assert.Equal([a], new StartCheck.StartupFiles([], t0).Without([a], t0));
    }

    /// <summary>
    /// 画面の言語を読み直す試験なので、終わったら必ず元の言語に戻す（2026-12-09 検査 -02 の A-3:
    /// OS の言語が日本語でない所で、この試験の後が英語のままになり、後ろの試験が落ちていた）。
    /// 言語を変えると開いている窓へ知らせが飛ぶので、画面のスレッドで流す。
    /// </summary>
    [AvaloniaFact]
    public async Task 設定ファイルが名前付きパイプでも言語の読み込みは待たない()
    {
        if (OperatingSystem.IsWindows()) return;
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        bool ja = Loc.Ja;      // 試験を始めたときの言語（読み直さない。読み直すと OS の言語に変わる）
        string dir = Path.Combine(Path.GetTempPath(), $"uvd-fifo-settings-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var limit = TimeSpan.FromSeconds(5);
        try
        {
            string fifo = Path.Combine(dir, "settings.json");
            Assert.Equal(0, mkfifo(fifo, 0x1A4));
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", dir);
            await Task.Run(Loc.Load).WaitAsync(limit);          // 返らなければ TimeoutException で落ちる
            // 保存も待たない。読めない物には書かない（パイプのまま）
            await Task.Run(Loc.SaveSettings).WaitAsync(limit);
            Assert.Single(Directory.GetFileSystemEntries(dir));
            Assert.False(UwView.Core.SmallFile.CanRead(fifo));
            // /dev/zero へのリンクでも読み続けない
            string zero = Path.Combine(dir, "z");
            Directory.CreateDirectory(zero);
            File.CreateSymbolicLink(Path.Combine(zero, "settings.json"), "/dev/zero");
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", zero);
            await Task.Run(Loc.Load).WaitAsync(limit);
            // リンクの設定（600）は、保存してもリンクのまま・600 のまま（A-2）
            string linked = Path.Combine(dir, "l");
            Directory.CreateDirectory(linked);
            string real = Path.Combine(dir, "real-settings.json");
            File.WriteAllText(real, "{\"Language\":\"en\"}");
            File.SetUnixFileMode(real, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.CreateSymbolicLink(Path.Combine(linked, "settings.json"), real);
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", linked);
            await Task.Run(Loc.Load).WaitAsync(limit);
            Assert.False(Loc.Ja);
            await Task.Run(Loc.SaveSettings).WaitAsync(limit);
            Assert.Equal(real, new FileInfo(Path.Combine(linked, "settings.json")).LinkTarget);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(real));
            Assert.Contains("\"Language\":\"en\"", File.ReadAllText(real));
        }
        finally
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Set(ja);
        }
        Assert.Equal(ja, Loc.Ja);
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "mkfifo")]
    private static extern int mkfifo([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, uint mode);
}

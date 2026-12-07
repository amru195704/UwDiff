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
}

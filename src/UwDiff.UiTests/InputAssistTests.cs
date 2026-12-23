using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UwDiff.App;
using UwDiff.App.Views;

namespace UwDiff.UiTests;

/// <summary>入力欄の「×」と以前の入力の一覧。本物の設定には触れない（試験用のフォルダ）。</summary>
public class InputAssistTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "uvd-input-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Func<string?> _savedFolder = InputAssist.Folder;

    public InputAssistTests()
    {
        Directory.CreateDirectory(_dir);
        InputAssist.Folder = () => _dir;
        InputAssist.Reset();
    }

    public void Dispose()
    {
        InputAssist.Folder = _savedFolder;
        InputAssist.Reset();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static (Window W, TextBox Box, TextBox Other) Make(Action<TextBox> attach)
    {
        var box = new TextBox { Name = "T", Width = 240 };
        var other = new TextBox { Name = "O", Width = 240 };
        attach(box);
        var w = new Window { Width = 400, Height = 300, Content = new StackPanel { Margin = new Thickness(10), Children = { box, other } } };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, box, other);
    }

    private static Button ClearButton(TextBox box) =>
        box.GetVisualDescendants().OfType<Button>().Single(b => b.Name?.EndsWith("Clear") == true);

    private static Popup HistoryPopup(TextBox box) =>
        box.GetVisualDescendants().OfType<Popup>().Single();

    private static List<string> Rows(TextBox box) =>
        HistoryPopup(box).Child!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    private static void Type(TextBox box, string text)
    {
        box.Focus();
        box.Text = (box.Text ?? "") + text;   // 打った後の文字（1 文字ずつは覚えないことを見る）
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void 消すボタンは文字があるときだけ出て押すとその欄だけ空になりカーソルは残る()
    {
        var (w, box, other) = Make(b => InputAssist.AddClear(b));
        other.Text = "そのまま";
        var clear = ClearButton(box);
        Assert.False(clear.IsVisible);
        Type(box, "abc");
        Assert.True(clear.IsVisible);
        Assert.Equal("入力を消す", ToolTip.GetTip(clear));
        Assert.Equal("入力を消す", Avalonia.Automation.AutomationProperties.GetName(clear));
        Assert.False(clear.Focusable);
        clear.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("", box.Text);
        Assert.Equal("そのまま", other.Text);
        Assert.True(box.IsFocused);
        Assert.False(clear.IsVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void 英語の文言()
    {
        var saved = InputAssist.Japanese;
        InputAssist.Japanese = () => false;
        try
        {
            var (w, box, _) = Make(b => InputAssist.AddClear(b));
            Assert.Equal("Clear", ToolTip.GetTip(ClearButton(box)));
            w.Close();
        }
        finally { InputAssist.Japanese = saved; }
    }

    [AvaloniaFact]
    public void 消したら絞り込みは手で全部消したときと同じになる()
    {
        int filtered = 0, cleared = 0;
        var (w, box, _) = Make(b =>
        {
            b.TextChanged += (_, _) => filtered++;
            InputAssist.AddHistory(b, "f", InputAssist.RememberOn.LostFocus, onCleared: () => cleared++);
        });
        Type(box, "obj");
        int before = filtered;
        ClearButton(box).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before + 1, filtered);   // 欄の文字が変わった知らせが 1 回（手で消したときと同じ道）
        Assert.Equal(1, cleared);
        Assert.Empty(InputAssist.Items("f"));   // 消しただけでは覚えない
        w.Close();
    }

    [AvaloniaFact]
    public void 使った時だけ覚え新しい順で同じ物は1つ()
    {
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "k"));
        foreach (var s in new[] { "a", "b", "c" }) { box.Text = s; Dispatcher.UIThread.RunJobs(); }
        Assert.Empty(InputAssist.Items("k"));          // 打っただけでは覚えない
        foreach (var s in new[] { "one", "two", "one", "  ", "" }) { box.Text = s; InputAssist.Remember(box); }
        Assert.Equal(["one", "two"], InputAssist.Items("k"));
        Assert.Empty(InputAssist.Items("other"));      // 種類ごとに分ける
        w.Close();
    }

    [AvaloniaFact]
    public void Enterと離れた時に覚える()
    {
        var (w, box, other) = Make(b => InputAssist.AddHistory(b, "e", InputAssist.RememberOn.Enter | InputAssist.RememberOn.LostFocus));
        Type(box, "enter");
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = box });
        Assert.Equal(["enter"], InputAssist.Items("e"));
        box.Text = "leave";
        other.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["leave", "enter"], InputAssist.Items("e"));
        w.Close();
    }

    [AvaloniaFact]
    public void 上限は20件で再起動の後も残る()
    {
        for (int i = 0; i < 25; i++) InputAssist.Push("p", $"v{i}");
        Assert.Equal(20, InputAssist.Items("p").Count);
        Assert.Equal("v24", InputAssist.Items("p")[0]);
        Assert.Equal("v5", InputAssist.Items("p")[^1]);
        InputAssist.Reset();                             // 起動し直し
        Assert.Equal(20, InputAssist.Items("p").Count);
        Assert.Equal("v24", InputAssist.Items("p")[0]);
        Assert.True(File.Exists(Path.Combine(_dir, "input-history.json")));
    }

    [AvaloniaFact]
    public void 壊れたファイルは空から始め次の保存で写して残す()
    {
        string path = Path.Combine(_dir, "input-history.json");
        File.WriteAllText(path, "{ これは JSON ではない");
        Assert.Empty(InputAssist.Items("p"));
        InputAssist.Push("p", "new");
        Assert.Equal(["new"], InputAssist.Items("p"));
        Assert.Contains(Directory.GetFiles(_dir), f => Path.GetFileName(f).StartsWith("input-history.json.corrupt-"));
        InputAssist.Reset();
        Assert.Equal(["new"], InputAssist.Items("p"));
    }

    [AvaloniaFact]
    public void 消すボタンだけの欄は何も保存しない()
    {
        var (w, key, _) = Make(b => InputAssist.AddClear(b));
        Type(key, "UVD-TEST-0000");
        InputAssist.Remember(key);
        key.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = key });
        Assert.False(File.Exists(Path.Combine(_dir, "input-history.json")));
        Assert.Empty(key.GetVisualDescendants().OfType<Popup>());
        w.Close();
    }

    [AvaloniaFact]
    public void 押すと一覧が開き打つと絞られ選ぶと入る()
    {
        foreach (var s in new[] { "gamma", "beta", "alpha" }) InputAssist.Push("h", s);
        var (w, box, other) = Make(b => InputAssist.AddHistory(b, "h"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        Assert.Equal(["alpha", "beta", "gamma"], Rows(box));
        Assert.True(box.IsFocused);                   // 一覧は入力を奪わない（変換の邪魔をしない）

        Type(box, "ET");
        Assert.Equal(["beta"], Rows(box));            // 含む物だけ・大小は区別しない
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = box });
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = box });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("beta", box.Text);
        Assert.False(HistoryPopup(box).IsOpen);
        Assert.True(box.IsFocused);

        box.Text = "zzz";
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);       // 当たる物が無ければ出さない

        box.Text = "";
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = box });
        Assert.False(HistoryPopup(box).IsOpen);

        box.Focus();
        Dispatcher.UIThread.RunJobs();
        other.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);       // 離れたら閉じる
        w.Close();
    }

    [AvaloniaFact]
    public void 変換中の文字は欄に入らないので一覧は確定の邪魔をしない()
    {
        InputAssist.Push("ime", "東京都");
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "ime"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        // 変換中（未確定）の文字は TextBox.Text に入らない。確定した文字だけで絞る
        box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "東京", Source = box });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("東京", box.Text);              // 二重に入らない
        Assert.Equal(["東京都"], Rows(box));
        Assert.True(box.IsFocused);
        w.Close();
    }

    private static bool Press(TextBox box, Key key)
    {
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = box };
        box.RaiseEvent(e);
        Dispatcher.UIThread.RunJobs();
        return e.Handled;
    }

    // ── 差し戻し（検査 -20261223-02）の直し。キーは偽の文字列だけを使う ──

    [Theory]
    [InlineData("YUVC-AAAAA-BBBBB-CCCCC-DDDDD", true)]          // 自前のキーの形
    [InlineData("yuvct-aaaaa-bbbbb-ccccc-ddddd", true)]         // 小文字・試用の T
    [InlineData("license activate YUGCT-ABCDE-FGHJK", true)]    // 文の中
    [InlineData("\"UVC-ABC-DEF\"", true)]                      // 引用符
    [InlineData("UGCT-ABCD-EFG", true)]                         // 固定の試用キーの形（4 字と 3 字）
    [InlineData("YUVGE-AAAAA-BBBBB", true)]
    [InlineData("UDC-1234-5678", true)]                         // 数字だけの組もキーとみなす（守りを優先）
    [InlineData("/data/UVC-2026-1223/log.txt", true)]           // フォルダの場所の中（覚えない方へ倒す）
    [InlineData("鍵は UVC-ABC-DEF.", true)]                      // 文の終わりの「.」
    [InlineData("UVC-ABC-DEF.", true)]                          // 末尾の「.」
    [InlineData("UVC-AAAA-BBB.csv", false)]                     // 拡張子の形
    [InlineData("/data/UVC-AAAA-BBB.csv", false)]
    [InlineData("UVG-123", false)]                              // 組が 1 つ
    [InlineData("UVC-AB-CD", false)]                            // 組が 3 字より短い
    [InlineData("x.UVC-ABC-DEF", false)]                        // 前が「.」
    [InlineData("AUVC-ABC-DEF", false)]                         // 前が英数字
    [InlineData("UVCX-ABC-DEF", false)]                         // 頭が違う
    [InlineData("ERROR timeout=30", false)]
    [InlineData("", false)]
    public void キーの形の判定(string text, bool expected) => Assert.Equal(expected, InputAssist.LooksLikeKey(text));

    [AvaloniaFact]
    public void キーの形の文字はどの欄でも覚えない()
    {
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "args", InputAssist.RememberOn.Enter));
        box.Text = "license activate yuvct-aaaaa-bbbbb-ccccc-ddddd";
        InputAssist.Remember(box);
        Press(box, Avalonia.Input.Key.Enter);
        InputAssist.Push("args", "x UGCT-ABCD-EFG");
        box.Text = "--json a.csv b.csv";
        InputAssist.Remember(box);
        Assert.Equal(["--json a.csv b.csv"], InputAssist.Items("args"));
        string json = File.ReadAllText(Path.Combine(_dir, "input-history.json"));
        Assert.DoesNotContain("aaaaa", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UGCT", json, StringComparison.OrdinalIgnoreCase);
        w.Close();
    }

    [AvaloniaFact]
    public void 読んだ履歴にキーの形があれば一覧に出さずファイルからも消す()
    {
        string path = Path.Combine(_dir, "input-history.json");
        File.WriteAllText(path, """{"commandArgs":["license activate YUVC-AAAAA-BBBBB-CCCCC-DDDDD","a.csv b.csv"],"path":["/x/UVC-AAAA-BBB.csv"]}""");
        InputAssist.Reset();
        Assert.Equal(["a.csv b.csv"], InputAssist.Items("commandArgs"));
        Assert.Equal(["/x/UVC-AAAA-BBB.csv"], InputAssist.Items("path"));
        string json = File.ReadAllText(path);
        Assert.DoesNotContain("AAAAA", json);
        Assert.Contains("a.csv b.csv", json);
        Assert.Empty(Directory.GetFiles(_dir, "*.corrupt-*"));
    }

    [AvaloniaFact]
    public void 壊れた履歴の写しではキーの形を伏せる()
    {
        string path = Path.Combine(_dir, "input-history.json");
        File.WriteAllText(path, "{ \"commandArgs\": [\"license activate YUVC-AAAAA-BBBBB-CCCCC-DDDDD\", ");   // 途中で切れた JSON
        InputAssist.Reset();
        Assert.Empty(InputAssist.Items("commandArgs"));
        InputAssist.Push("path", "a.csv");
        string kept = Assert.Single(Directory.GetFiles(_dir, "input-history.json.corrupt-*"));
        string copy = File.ReadAllText(kept);
        Assert.DoesNotContain("AAAAA", copy);
        Assert.Contains("license activate ****", copy);                 // 形は残し、キーの所だけ「*」
        Assert.False(InputAssist.LooksLikeKey(copy));
        Assert.Equal(["a.csv"], InputAssist.Items("path"));
    }

    [AvaloniaTheory]
    [InlineData(@"{ ""h"": [""\u0022YUVC-FAKAA-FAKBB-FAKCC\u0022"", ")]          // \u0022 で囲まれている
    [InlineData(@"{ ""h"": [""\u0027  uvct-fakaa-fakbb \u0027"", ")]            // \u0027 で囲まれ、小文字
    [InlineData(@"{ ""h"": [""\u65e5\u672cYUGC-FAKAA-FAKBB"", ")]              // 日本語（\uXXXX）の直後
    [InlineData(@"{ ""h"": [""license activate YUDCT-FAKAA-FA")]               // 途中で切れている
    [InlineData(@"{ ""h"": [""UVG-FAKAA"", ")]                                 // 組が 1 つ
    [InlineData(@"{ ""h"": [""YUVGE\u002dFAKAA\u002dFAKBB"", ")]               // 「-」が \u002d
    [InlineData("{ \"h\": [\"x.YUVC-FAKAA-FAKBB.y\", ")]                       // 前後が英数字・「.」
    public void 壊れた履歴の写しでは広めの形で伏せる(string raw)
    {
        string path = Path.Combine(_dir, "input-history.json");
        File.WriteAllText(path, raw);
        InputAssist.Reset();
        Assert.Empty(InputAssist.Items("h"));
        InputAssist.Push("path", "a.csv");
        foreach (var f in Directory.GetFiles(_dir, "input-history.json*"))
        {
            string text = File.ReadAllText(f);
            Assert.DoesNotContain("FAK", text, StringComparison.OrdinalIgnoreCase);
            Assert.False(InputAssist.MayHoldKey(text), f);
        }
        Assert.Equal(["a.csv"], InputAssist.Items("path"));
        // 覚えるかどうかの判定は今の形のまま（組が 1 つの物・英数字の続きの中の物は覚えてよい）
        Assert.False(InputAssist.LooksLikeKey("UVG-ABCDE"));
        Assert.False(InputAssist.LooksLikeKey("xUVC-ABC-DEF"));
    }

    [AvaloniaFact]
    public void 書く前に読み直してもう一方が足した物を消さない()
    {
        string path = Path.Combine(_dir, "input-history.json");
        InputAssist.Push("h", "a");
        // 同時に動いているもう一方のアプリが b を足した（こちらのメモリの一覧は a だけのまま）
        File.WriteAllText(path, """{"h":["b","a"],"other":["x"]}""");
        InputAssist.Push("h", "c");
        Assert.Equal(["c", "b", "a"], InputAssist.Items("h"));
        Assert.Equal(["x"], InputAssist.Items("other"));
        // もう一方がキーの形の物を書いていても、読み直した分から外す
        File.WriteAllText(path, """{"h":["UGCT-ABCD-EFG","c","b","a"]}""");
        InputAssist.Push("h", "d");
        Assert.Equal(["d", "c", "b", "a"], InputAssist.Items("h"));
        Assert.DoesNotContain("UGCT", File.ReadAllText(path));
    }

    [AvaloniaFact]
    public void 一覧の物を選んでいないEnterは打った文字のまま欄の持ち主に届く()
    {
        foreach (var t in new[] { "beta", "alpha" }) InputAssist.Push("h", t);
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "h"));
        bool ran = false;
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) ran = true; };
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Type(box, "al");
        Assert.True(HistoryPopup(box).IsOpen);
        // マウスを一覧の行に載せただけでは選ばない（色だけ）
        var row = HistoryPopup(box).Child!.GetLogicalDescendants().OfType<Border>().First(b => b.Child is TextBlock);
        row.RaiseEvent(new PointerEventArgs(InputElement.PointerEnteredEvent, row, new Pointer(1, PointerType.Mouse, true), w, default, 0, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), KeyModifiers.None));
        Assert.False(Press(box, Avalonia.Input.Key.Enter));
        Assert.True(ran);
        Assert.Equal("al", box.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void 変換中は上下_Enter_Esc_Tabを一覧に取らせず変換が終われば戻る()
    {
        foreach (var t in new[] { "東京都", "東北" }) InputAssist.Push("ime", t);
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "ime"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        var presenter = box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
        presenter.PreeditText = "とう";                       // 変換中（未確定の文字がある）
        Assert.True(InputAssist.Composing(box));
        foreach (var k in new[] { Avalonia.Input.Key.Down, Avalonia.Input.Key.Up, Avalonia.Input.Key.Enter, Avalonia.Input.Key.Escape })
            Assert.False(Press(box, k), k.ToString());
        Assert.True(HistoryPopup(box).IsOpen);                // Esc で閉じない（変換の取り消しのまま）
        Assert.Equal("", box.Text ?? "");                     // Enter で一覧の物が入らない
        Press(box, Avalonia.Input.Key.Tab);                   // Tab は欄（窓）の働き。一覧の物は入らない
        Assert.Equal("", box.Text ?? "");
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(Press(box, Avalonia.Input.Key.ImeProcessed));
        presenter.PreeditText = null;                         // 確定・取り消しの後は元の働き
        Assert.True(Press(box, Avalonia.Input.Key.Down));
        Assert.True(Press(box, Avalonia.Input.Key.Enter));
        Assert.Equal("東北", box.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void 複数行の欄では上下とEnterは欄の働きのままで一覧はクリックで選ぶ()
    {
        InputAssist.Push("folders", "/a\n/b");
        var (w, box, _) = Make(b => { b.AcceptsReturn = true; InputAssist.AddHistory(b, "folders"); });
        box.Text = "/c";
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        Assert.Equal(["/a ; /b"], Rows(box));
        box.CaretIndex = 2;
        foreach (var k in new[] { Avalonia.Input.Key.Down, Avalonia.Input.Key.Up })
            Press(box, k);
        Assert.Equal("/c", box.Text);                         // ↓↑ で一覧の物が入らない
        Press(box, Avalonia.Input.Key.Enter);
        Assert.StartsWith("/c", box.Text);                    // Enter は改行（欄の働き）で、一覧の物に置き換わらない
        Assert.NotEqual("/a\n/b", box.Text);
        box.Text = "/c";
        Dispatcher.UIThread.RunJobs();
        if (!HistoryPopup(box).IsOpen) { box.Text = ""; Dispatcher.UIThread.RunJobs(); }
        var row = HistoryPopup(box).Child!.GetLogicalDescendants().OfType<Border>().First(b => b.Child is TextBlock);
        row.RaiseEvent(new PointerPressedEventArgs(row, new Pointer(1, PointerType.Mouse, true), w, default, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("/a\n/b", box.Text);                     // クリックで選ぶと 1 行に 1 つに戻る
        Assert.False(HistoryPopup(box).IsOpen);               // 選んだらすぐ閉じ、開き直さない
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);
        w.Close();
    }

    [AvaloniaFact]
    public async Task 画面の欄は比べた時に覚え写しを撮る()
    {
        string a = Path.Combine(_dir, "a.csv"), b = Path.Combine(_dir, "b.csv");
        File.WriteAllText(a, "id,v\n1,1\n", new UTF8Encoding(false));
        File.WriteAllText(b, "id,v\n1,2\n", new UTF8Encoding(false));
        var w = new MainWindow([]);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        InputAssist.Folder = () => _dir;
        InputAssist.Reset();
        w._old.Text = a;
        w._new.Text = b;
        w._key.Text = "id";
        w._include.Text = "*.csv";      // ファイルを比べるときは使わない欄（覚えない）
        w._exclude.Text = "tmp";
        Assert.Empty(InputAssist.Items("path"));
        await w.CompareAsync(w._old.Text, w._new.Text);
        Assert.Equal([b, a], InputAssist.Items("path"));
        Assert.Equal(["id"], InputAssist.Items("key"));
        Assert.Empty(InputAssist.Items("include"));   // 含める・除くはフォルダを比べたときだけ覚える
        Assert.Empty(InputAssist.Items("exclude"));

        string shots = Environment.GetEnvironmentVariable("UVD_SHOTS") is { Length: > 0 } s ? s : Path.Combine(Path.GetTempPath(), "uvd-shots");
        Directory.CreateDirectory(shots);
        foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            Application.Current!.RequestedThemeVariant = theme;
            w._key.Focus();
            w._key.Text = "";
            Dispatcher.UIThread.RunJobs();
            UiTests.Shot(w, $"input-assist-main-{name}");
            w._old.Focus();
            Dispatcher.UIThread.RunJobs();
            // 一覧は別の窓（ポップアップ）なので、その中身を撮る
            var child = HistoryPopup(w._old).Child!;
            child.Measure(Size.Infinity);
            child.Arrange(new Rect(child.DesiredSize));
            var px = new PixelSize(Math.Max(1, (int)child.Bounds.Width), Math.Max(1, (int)child.Bounds.Height));
            using var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(px, new Vector(96, 96));
            bmp.Render(child);
            bmp.Save(Path.Combine(shots, $"input-assist-history-{name}.png"));
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        w.Close();
    }

    private static void ClickRow(Window w, TextBox box, int index)
    {
        var row = HistoryPopup(box).Child!.GetLogicalDescendants().OfType<Border>().Where(b => b.Child is TextBlock).ElementAt(index);
        row.RaiseEvent(new PointerPressedEventArgs(row, new Pointer(1, PointerType.Mouse, true), w, default, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
    }

    private static void ClickBox(Window w, TextBox box) =>
        box.RaiseEvent(new PointerPressedEventArgs(box, new Pointer(2, PointerType.Mouse, true), w, default, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));

    [AvaloniaFact]
    public void 一覧から選んだらすぐ閉じてフォーカスが戻っても開き直さない()
    {
        foreach (var t in new[] { "gamma", "beta", "alpha" }) InputAssist.Push("h", t);
        var (w, box, other) = Make(b => InputAssist.AddHistory(b, "h"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);

        // クリックで選ぶ（実際の窓の順番: 一覧が別の窓なので、欄がいったんフォーカスを失い、選んだ後に戻る）
        other.Focus();
        ClickRow(w, box, 1);
        Assert.False(HistoryPopup(box).IsOpen);
        Dispatcher.UIThread.RunJobs();                        // 失った・戻ったの知らせと、後に回した開く処理が鳴る
        Assert.Equal("beta", box.Text);
        Assert.True(box.IsFocused);                           // カーソルは欄に残る
        Assert.Equal(4, box.CaretIndex);
        Assert.False(HistoryPopup(box).IsOpen);
        // 文字の知らせが後で鳴る版（Avalonia 11.3 など）でも開き直さない
        box.RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);

        // もう一度欄を押せば開く
        ClickBox(w, box);
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);

        // ↓ と Enter で選んだときも同じ。その後に文字を打てば開く
        Assert.True(Press(box, Avalonia.Input.Key.Down));
        Assert.True(Press(box, Avalonia.Input.Key.Enter));
        Assert.False(HistoryPopup(box).IsOpen);
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);
        box.Text = "a";
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        w.Close();
    }

    [AvaloniaFact]
    public void 一覧が別の窓でも選んだ後は開き直さず_ほかの欄へ移って戻れば開く()
    {
        foreach (var t in new[] { "beta", "alpha" }) InputAssist.Push("h", t);
        var (w, box, other) = Make(b => InputAssist.AddHistory(b, "h"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        var w2 = new Window { Width = 200, Height = 100, Content = new TextBox { Name = "W2" } };
        w2.Show();
        ((TextBox)w2.Content!).Focus();                       // 別の窓にフォーカスが移る
        ClickRow(w, box, 0);
        w.Activate();                                         // 選んだ後に元の窓へ戻る
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("alpha", box.Text);
        Assert.False(HistoryPopup(box).IsOpen);
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);

        // 同じ窓のほかの欄へ移って戻ったら、今までどおり開く
        other.Focus();
        Dispatcher.UIThread.RunJobs();
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(HistoryPopup(box).IsOpen);
        w2.Close();
        w.Close();
    }

    [AvaloniaFact]
    public void 選んだ後に消すボタンで消せば今までどおり一覧が開く()
    {
        foreach (var t in new[] { "beta", "alpha" }) InputAssist.Push("h", t);
        var (w, box, _) = Make(b => InputAssist.AddHistory(b, "h"));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        ClickRow(w, box, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.False(HistoryPopup(box).IsOpen);
        ClearButton(box).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("", box.Text);
        Assert.True(HistoryPopup(box).IsOpen);
        w.Close();
    }
}

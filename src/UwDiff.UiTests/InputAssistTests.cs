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
        Assert.Empty(InputAssist.Items("path"));
        await w.CompareAsync(w._old.Text, w._new.Text);
        Assert.Equal([b, a], InputAssist.Items("path"));
        Assert.Equal(["id"], InputAssist.Items("key"));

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
}

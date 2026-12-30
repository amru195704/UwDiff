// 「改善提案」ボタン（主の窓の上の欄・ヘルプのメニュー・について の窓）と、クラッシュの記録の窓の試験。共通の部品の試験は FeedbackTests.cs。
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UwDiff.App;
using Xunit;

namespace UwDiff.UiTests;

[Collection("CrashLog")]
public class FeedbackUiTests
{
    private static string[] Heads(NativeMenu m) => [.. m.Items.Select(i => i is NativeMenuItemSeparator ? "—" : ((NativeMenuItem)i).Header ?? "")];

    [AvaloniaFact]
    public void 上の欄とヘルプとについての窓に改善があり押すと投稿ページを開く()
    {
        Loc.Set(true);
        CrashLog.Install(Path.Combine(Path.GetTempPath(), "uw-feedback-ui-" + Guid.NewGuid().ToString("N"), "logs"), "UwDiff", "test");
        var opened = new List<string>();
        FeedbackOpen.OpenForTest = opened.Add;
        var w = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 700 };
        w.Show();
        try
        {
            Assert.Equal("改善提案", w._feedback.Content);
            Assert.Equal("要望・不具合・その他を投稿ページに書きます（ブラウザで開きます）", ToolTip.GetTip(w._feedback));
            Assert.Contains(w._feedback, w.GetVisualDescendants().OfType<Button>());
            w._feedback.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string url = Assert.Single(opened);
            Assert.StartsWith(Feedback.PageJa + "#app=UwDiff&ver=" + Uri.EscapeDataString(Uvd.Cli.Program.Version), url);
            Assert.Matches("&id=UwDiff-[2-9A-HJKMNP-Z]{4}-[2-9A-HJKMNP-Z]{4}", url);
            Assert.DoesNotContain("crash=", url);

            var help = NativeMenu.GetMenu(w)!.Items.OfType<NativeMenuItem>().Last().Menu!;
            var heads = Heads(help);
            Assert.Equal(["使い方", "最新情報", "お問い合わせ", "改善提案", "—"], heads.Take(5).ToArray());

            var about = AboutWindow.Make();
            about.Show();
            var ab = about.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "AboutFeedback");
            Assert.Equal("改善提案", ab.Content);
            opened.Clear();
            ab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.StartsWith(Feedback.PageJa + "#app=UwDiff&", Assert.Single(opened));
            about.Close();

            Loc.Set(false);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Feedback", w._feedback.Content);
            Assert.Equal(["How to Use", "What's New", "Contact", "Feedback", "—"], Heads(help).Take(5).ToArray());
            opened.Clear();
            w._feedback.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.StartsWith(Feedback.PageEn + "#app=UwDiff&", Assert.Single(opened));
        }
        finally
        {
            FeedbackOpen.OpenForTest = null;
            Loc.Set(true);
            w.Close();
        }
    }

    /// <summary>「について」の端末番号: 起動だけでは作らず、窓を開いた時に作って保存する。「改善提案」で渡す番号と同じ（保存できないときも）。日英。</summary>
    [AvaloniaFact]
    public void についての窓に改善提案と同じ端末番号を出す()
    {
        Loc.Set(true);
        CrashLog.Install(Path.Combine(Path.GetTempPath(), "uw-feedback-ui-" + Guid.NewGuid().ToString("N"), "logs"), "UwDiff", "test");
        string folder = Loc.SettingsFolder!;
        string file = Path.Combine(folder, Feedback.IdFileName);
        var opened = new List<string>();
        void Clear() { if (Directory.Exists(file)) Directory.Delete(file); File.Delete(file); FeedbackTests.Restart(); }
        string Shown(Window a, bool ja)
        {
            Dispatcher.UIThread.RunJobs();
            string text = a.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "AboutDevice").Text!;
            string head = ja ? "端末番号: " : "Device number: ";
            Assert.StartsWith(head, text);
            Assert.True(Feedback.IsDeviceNumber("UwDiff", text[head.Length..]), text);
            return text[head.Length..];
        }
        void Press(Button b, string id)
        {
            opened.Clear();
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("&id=" + id + "&", Assert.Single(opened) + "&");
        }
        static Button InAbout(Window a) => a.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "AboutFeedback");
        static Window Open() { var a = AboutWindow.Make(); a.Show(); return a; }
        Directory.CreateDirectory(folder);
        Clear();
        FeedbackOpen.OpenForTest = opened.Add;
        var w = new MainWindow(Array.Empty<string>()) { Width = 1200, Height = 700 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.False(File.Exists(file), "起動だけで端末番号を作った");
            var bar = w._feedback;
            foreach (bool ja in new[] { true, false })
            {
                Loc.Set(ja);
                Clear();
                // 無い → 開いた時に作って保存する
                var about = Open();
                string id = Shown(about, ja);
                Assert.Equal(id, File.ReadAllText(file).Trim());
                Press(InAbout(about), id);
                Press(bar, id);
                if (Environment.GetEnvironmentVariable("UW_ABOUT_SHOTS") is { Length: > 0 } shots)   // 画面の写し（ふだんは撮らない）
                    Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(about)?.Save(Path.Combine(shots, $"UwDiff-about-{(ja ? "ja" : "en")}.png"));
                about.Close();
                // ある → 起動し直しても変えない
                FeedbackTests.Restart();
                about = Open();
                Assert.Equal(id, Shown(about, ja));
                about.Close();
                // 形が違う → 作り直して保存する
                File.WriteAllText(file, "壊れた中身");
                FeedbackTests.Restart();
                about = Open();
                id = Shown(about, ja);
                Assert.Equal(id, File.ReadAllText(file).Trim());
                Press(InAbout(about), id);
                about.Close();
                // 保存できない（同じ名前のフォルダがある）→ 窓は開き、同じ起動の間は同じ番号
                Clear();
                Directory.CreateDirectory(file);
                about = Open();
                id = Shown(about, ja);
                Press(InAbout(about), id);
                Press(bar, id);
                about.Close();
                about = Open();
                Assert.Equal(id, Shown(about, ja));
                about.Close();
            }
        }
        finally
        {
            Clear();
            FeedbackOpen.OpenForTest = null;
            Loc.Set(true);
            w.Close();
        }
    }

    /// <summary>「について」の端末番号は、マウスで選んで ⌘C / Ctrl+C で写せる。見た目（高さ・大きさ・色）と、Tab の順・Esc・右クリックは前のまま。日英。</summary>
    [AvaloniaFact]
    public async Task についての端末番号は選んで写せる()
    {
        Directory.CreateDirectory(Loc.SettingsFolder!);
        try
        {
            foreach (bool ja in new[] { true, false })
            {
                Loc.Set(ja);
                var about = AboutWindow.Make();
                about.Show();
                bool closed = false;
                about.Closed += (_, _) => closed = true;
                Dispatcher.UIThread.RunJobs();
                var t = about.GetVisualDescendants().OfType<SelectableTextBlock>().Single(x => x.Name == "AboutDevice");
                string text = t.Text!, id = text[(ja ? "端末番号: " : "Device number: ").Length..];
                Assert.True(Feedback.IsDeviceNumber("UwDiff", id), text);
                // 見た目: すぐ上の版の行と同じ字・色・左の端で、高さはふつうの文字で出したときと同じ
                var line = about.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Text?.StartsWith("Version ") == true);
                var plain = new TextBlock { Text = text, FontSize = line.FontSize, FontFamily = line.FontFamily, FontWeight = line.FontWeight };
                plain.Measure(Size.Infinity);
                Assert.Equal((plain.DesiredSize.Height, line.Bounds.X, line.FontSize, line.FontFamily, line.FontWeight), (t.Bounds.Height, t.Bounds.X, t.FontSize, t.FontFamily, t.FontWeight));
                Assert.Equal(line.Foreground?.ToString(), t.Foreground?.ToString());
                Assert.Equal(line.Bounds.Bottom + 6, t.Bounds.Y, 3);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);   // マウスの当たりは、描いたあとに決まる
                Dispatcher.UIThread.RunJobs();
                // Tab の順: 1 周しても番号には止まらない
                for (int i = 0; i < 12; i++)
                {
                    about.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.False(t.IsFocused, "Tab で端末番号に止まった");
                }
                // 番号だけを選ぶ（1 文字目から・「:」と番号のすき間から・文字の右の空いた所から後ろ向きに）→ 写した文字は番号と同じ。行の端から端までなら見出しも入る
                foreach (var (from, dx, want, back) in new[] { (text.Length - id.Length, 0.5, id, false), (text.Length - id.Length, -0.5, id, false), (text.Length - id.Length, 0.5, id, true), (0, 0.5, text, false) })
                {
                    t.ClearSelection();      // 前の回に選んだ所を残さない
                    Assert.Equal("", t.SelectedText);
                    await about.Clipboard!.SetTextAsync("前の中身");
                    Point At(int i, double x) { var r = t.TextLayout.HitTestTextPosition(i); return t.TranslatePoint(new Point(r.X + x, t.Bounds.Height / 2), about)!.Value; }
                    Point a = At(from, dx), b = At(text.Length, 12);
                    if (back) (a, b) = (b, a);
                    about.MouseDown(a, MouseButton.Left);
                    about.MouseMove(new Point((a.X + b.X) / 2, a.Y), RawInputModifiers.LeftMouseButton);
                    about.MouseMove(b, RawInputModifiers.LeftMouseButton);
                    about.MouseUp(b, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(want, t.SelectedText);
                    var copy = Application.Current!.PlatformSettings!.HotkeyConfiguration.Copy.First(g => g.Key == Key.C);
                    about.KeyPress(Key.C, copy.KeyModifiers == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control, PhysicalKey.C, null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(want, await about.Clipboard!.TryGetTextAsync());
                }
                // 右クリックで何も出ない。打っても文字は変わらない
                Assert.Null(t.ContextFlyout);
                Assert.Null(t.ContextMenu);
                about.KeyTextInput("x");
                Assert.Equal(text, t.Text);
                // 番号を選んだままの Esc: 閉じるボタンのある窓は閉じ、無い窓は今までどおり閉じない
                Assert.True(t.IsFocused);
                about.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(false, closed);
                if (!closed) about.Close();
            }
        }
        finally
        {
            Loc.Set(true);
        }
    }

    /// <summary>クラッシュの記録があるときの窓: 渡す文をそのまま見せ、選べて、写せる（日英）。</summary>
    [AvaloniaFact]
    public void クラッシュの記録の窓は渡す文をそのまま見せる()
    {
        var crash = new FeedbackCrash("time: 2026-12-26 22:10:05 +09:00\nversion: UwDiff 3.1.2\nwhere: UIThread\ntype: System.InvalidOperationException\nat A.B()",
                                      "time: 2026-12-26 22:10:05 +09:00\nversion: UwDiff 3.1.2\nwhere: UIThread\ntype: System.InvalidOperationException\nat A.B()\nat C.D()", "mark");
        var url = Feedback.BuildUrl(Feedback.PageJa, "UwDiff", "3.1.2", "macOS", "UwDiff-2345-6789", crash.Summary);
        var plan = new FeedbackPlan("https://example.invalid/feedback/#app=UwDiff", crash, url);
        foreach (bool ja in new[] { true, false })
        {
            var w = new FeedbackWindow(plan, ja);
            w.Show();
            try
            {
                Assert.Equal(url.CrashIncluded, w.CrashText.Text);
                Assert.True(w.CrashText.IsReadOnly);
                Assert.True(w.SendCrash.IsChecked);
                Assert.Equal(ja ? "改善提案の投稿" : "Send feedback", w.Title);
                Assert.Equal(ja ? "クラッシュの記録も送る" : "Also send the crash record", w.SendCrash.Content);
                Assert.Equal(ja ? "記録をコピー" : "Copy record", w.CopyButton.Content);
                Assert.Equal(ja ? "ページを開く" : "Open page", w.OpenButton.Content);
                foreach (Control c in new Control[] { w.CrashText, w.SendCrash, w.CopyButton, w.CancelButton, w.OpenButton })
                    Assert.NotNull(ToolTip.GetTip(c));
                w.SendCrash.IsChecked = false;
                w.OpenButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(FeedbackChoice.Open, w.Choice);   // 外すと記録を付けずに開く
            }
            finally { w.Close(); }
        }
    }
}

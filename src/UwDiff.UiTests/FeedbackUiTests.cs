// 「改善提案」ボタン（主の窓の上の欄・ヘルプのメニュー・について の窓）と、クラッシュの記録の窓の試験。共通の部品の試験は FeedbackTests.cs。
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

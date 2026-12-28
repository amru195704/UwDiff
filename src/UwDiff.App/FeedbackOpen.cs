// 「改善提案」を押したとき（主の窓・ヘルプのメニュー・について の窓）。共通の部品は Feedback.cs・FeedbackWindow.cs。
using System;
using Avalonia.Controls;

namespace UwDiff.App;

internal static class FeedbackOpen
{
    /// <summary>試験用: 投稿ページを開く代わりに呼ぶ（null なら Links.Open）。</summary>
    internal static Action<string>? OpenForTest;

    /// <summary>投稿ページを開く（まだ渡していないクラッシュの記録があれば、先に小さな窓で渡す文を見せる）。</summary>
    public static void Run(Window? owner)
    {
        string? build = Uvd.Cli.Program.BuildNumber;
        var ctx = new FeedbackContext("UwDiff", Uvd.Cli.Program.Version, string.IsNullOrEmpty(build) || build == "?" ? null : build,
                                      Loc.SettingsFolder, CrashLog.FilePath, Loc.Ja);
        _ = FeedbackFlow.RunAsync(owner, ctx, OpenForTest ?? Links.Open);
    }
}

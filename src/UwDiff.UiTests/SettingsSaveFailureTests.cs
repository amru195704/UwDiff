using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using UwDiff.App;

namespace UwDiff.UiTests;

/// <summary>
/// 設定を保存できないとき、黙らずに画面の下の状態の行で知らせる（検査 -04 §10-1・指示-20261209-19）。
/// 変えた値（言語）はこの起動の間は残る。保存できるようになれば失敗の印は消える。
/// 本物の設定には触れない（試験用のフォルダを UWDIFF_SETTINGS で指す）。
/// </summary>
public class SettingsSaveFailureTests
{
    [AvaloniaFact]
    public async Task 設定を保存できなければ状態の行で知らせ_値はこの起動の間残る()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess) return;
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        bool ja = Loc.Ja;
        string dir = Path.Combine(Path.GetTempPath(), $"uvd-savefail-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "settings.json");
        MainWindow? w = null;
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", dir);
            Loc.Set(true);
            Loc.SaveSettings();
            Assert.Null(Loc.LastSaveError);
            w = new MainWindow(Array.Empty<string>()) { Width = 1000, Height = 600 };
            w.Show();
            Dispatcher.UIThread.RunJobs();

            File.SetUnixFileMode(file, UnixFileMode.None);       // あるが読めない設定（書けば元の設定を失うので書かない）
            await Task.Run(Loc.SaveSettings);                    // 画面のスレッドでない所から保存しても落ちない
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(Loc.LastSaveError);
            Assert.Contains("設定を保存できませんでした", w._status.Text);
            Assert.Contains(file, w._status.Text);
            Assert.True(Loc.Ja);                                 // 変えた値は残る

            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Loc.SaveSettings();
            Dispatcher.UIThread.RunJobs();
            Assert.Null(Loc.LastSaveError);
            Assert.DoesNotContain("設定を保存できませんでした", w._status.Text ?? "");   // 保存し直して書けたら消える（検査 -20 B-2）

            // 英語の画面では英語で（理由の終わりの「.」と句点が重ならない。検査 -20 の気づき 1）
            File.SetUnixFileMode(file, UnixFileMode.None);
            Loc.Set(false);
            Dispatcher.UIThread.RunJobs();
            Assert.StartsWith("Could not save the settings", w._status.Text);
            Assert.DoesNotContain("..", w._status.Text);

            // 失敗の知らせが出ている間に言語を替えて、保存できたら消える（前の言語の文を残さない）
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Loc.Set(true);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(Loc.LastSaveError);
            Assert.DoesNotContain("Could not save", w._status.Text ?? "");
            Assert.DoesNotContain("設定を保存できませんでした", w._status.Text ?? "");

            // ほかの知らせ（比べた結果など）は、保存できても消さない
            File.SetUnixFileMode(file, UnixFileMode.None);
            Loc.SaveSettings();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("設定を保存できませんでした", w._status.Text);
        }
        finally
        {
            if (File.Exists(file)) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            w?.Close();
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Set(ja);
            Loc.SaveSettings();
            Directory.Delete(dir, true);
        }
        // 閉じた窓には届かない
        Assert.Null(Loc.LastSaveError);
    }
}

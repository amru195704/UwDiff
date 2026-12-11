using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using UwDiff.App;

namespace UwDiff.UiTests;

/// <summary>
/// 壊れた設定ファイルを、既定の設定で上書きして消さない（外部からの指摘）。
/// 読めるが中身を読めなかった settings.json は、保存の前に <c>settings.json.corrupt-&lt;日時&gt;</c> へ元のバイトのまま写して残し、
/// 状態の行で 1 回だけ知らせる。本物の設定には触れない（試験用のフォルダを UWDIFF_SETTINGS で指す）。
/// </summary>
public class SettingsCorruptTests
{
    [AvaloniaTheory]
    [InlineData("{\"Language\":")]                     // 途中で切れた JSON
    [InlineData("null")]                               // JSON として読めるが中身が無い
    [InlineData("{\"Language\": 5}")]                  // 形が違う
    [InlineData("")]                                   // 空
    public void 壊れた設定は写して残してから書く_元のバイトが残る(string broken)
    {
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        bool ja = Loc.Ja;
        string dir = Path.Combine(Path.GetTempPath(), $"uvd-corrupt-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "settings.json");
        byte[] original = Encoding.UTF8.GetBytes(broken);
        MainWindow? w = null;
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", dir);
            File.WriteAllBytes(file, original);
            Loc.Load();                                   // 読めない → 既定で始める
            Assert.True(UwView.Core.SmallFile.IsMarkedUnloadable(file));
            w = new MainWindow(Array.Empty<string>()) { Width = 1000, Height = 600 };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            Loc.SaveSettings();                           // 保存（前はここで元の設定を既定で上書きした）
            Dispatcher.UIThread.RunJobs();

            string[] kept = Directory.GetFiles(dir, "settings.json.corrupt-*");
            Assert.Single(kept);
            Assert.Equal(original, File.ReadAllBytes(kept[0]));        // 元のバイトのまま
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(kept[0]));
            Assert.True(UwView.Core.SmallFile.IsJson(File.ReadAllBytes(file)));   // 新しい設定は読める
            Assert.False(UwView.Core.SmallFile.IsMarkedUnloadable(file));
            Assert.Null(Loc.LastSaveError);
            Assert.Contains(kept[0], w._status.Text);                  // 状態の行で知らせる
            Assert.Null(Loc.TakeCorruptNotice());                      // 1 回だけ

            // 2 回目の保存は写さない（今の設定は読める JSON）
            Loc.SaveSettings();
            Assert.Single(Directory.GetFiles(dir, "settings.json.corrupt-*"));
            // 読み直せば印は付かない
            Loc.Load();
            Assert.False(UwView.Core.SmallFile.IsMarkedUnloadable(file));
        }
        finally
        {
            w?.Close();
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Load();
            Loc.Set(ja);
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void 正しい設定_無い設定では写さない()
    {
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        bool ja = Loc.Ja;
        string dir = Path.Combine(Path.GetTempPath(), $"uvd-corrupt-ok-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "settings.json");
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", dir);
            Loc.Load();                                   // 無い
            Loc.SaveSettings();
            Assert.True(File.Exists(file));
            File.WriteAllText(file, "{\"Language\":\"en\"}");
            Loc.Load();                                   // 正しい
            Assert.False(Loc.Ja);
            Loc.SaveSettings();
            Assert.Empty(Directory.GetFiles(dir, "settings.json.corrupt-*"));
            Assert.Null(Loc.TakeCorruptNotice());
        }
        finally
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Load();
            Loc.Set(ja);
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void 読めない設定には書かない()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess) return;
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        bool ja = Loc.Ja;
        string dir = Path.Combine(Path.GetTempPath(), $"uvd-corrupt-ro-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "settings.json");
        byte[] original = Encoding.UTF8.GetBytes("{\"Language\":");
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", dir);
            File.WriteAllBytes(file, original);
            File.SetUnixFileMode(file, UnixFileMode.None);
            Loc.Load();
            Loc.SaveSettings();
            Assert.NotNull(Loc.LastSaveError);
            Assert.Empty(Directory.GetFiles(dir, "settings.json.corrupt-*"));
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal(original, File.ReadAllBytes(file));          // 1 バイトも変えない
        }
        finally
        {
            if (File.Exists(file)) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Load();
            Loc.Set(ja);
            Loc.SaveSettings();
            Directory.Delete(dir, true);
        }
    }
}

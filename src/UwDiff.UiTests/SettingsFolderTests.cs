using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using UwDiff.App;

namespace UwDiff.UiTests;

/// <summary>
/// 設定の置き場所: OS の置き場所のフォルダがまだ無い（Linux で ~/.config が無いなど）ときも、起動したフォルダに書かない。
/// 前は GetFolderPath が空の文字を返し、起動したフォルダに UwDiff/settings.json を作っていた。
/// HOME はプロセスの初めから変えておく必要があるので、この試験の実行ファイルを別のプロセスで起こして確かめる。本物の設定には触れない。
/// </summary>
public class SettingsFolderTests
{
    private const string ChildEnv = "UVD_TEST_SETTINGS_FOLDER_CHILD", CwdEnv = "UVD_TEST_SETTINGS_FOLDER_CWD";

    [Theory]
    [InlineData("empty")]      // HOME はあるが、中に設定の置き場所のフォルダが無い
    [InlineData("relative")]   // HOME が相対パス（Linux では置き場所が決まらない）
    public async Task 起動したフォルダに設定を作らない(string home)
    {
        if (OperatingSystem.IsWindows()) return;   // Windows の置き場所は HOME で変わらない（本物の設定に触れるので行わない）
        if (home == "relative" && !OperatingSystem.IsLinux()) return;   // mac は OS が絶対パスに直す
        string root = Path.Combine(Path.GetTempPath(), $"uvd-setfolder-{Environment.ProcessId}-{Guid.NewGuid():N}");
        string cwd = Path.Combine(root, "cwd"), homeDir = Path.Combine(root, "home");
        Directory.CreateDirectory(cwd);
        Directory.CreateDirectory(homeDir);
        try
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "UwDiff.UiTests");
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            psi.ArgumentList.Add("-method");
            psi.ArgumentList.Add($"{typeof(SettingsFolderTests).FullName}.{nameof(Child)}");
            string value = home == "empty" ? homeDir : "rel-home";
            psi.Environment["HOME"] = value;
            psi.Environment["CFFIXED_USER_HOME"] = value;
            psi.Environment.Remove("XDG_CONFIG_HOME");
            psi.Environment.Remove("UWDIFF_SETTINGS");
            psi.Environment[ChildEnv] = home;
            psi.Environment[CwdEnv] = cwd;
            using var p = Process.Start(psi)!;
            var err = p.StandardError.ReadToEndAsync();
            string text = await p.StandardOutput.ReadToEndAsync() + await err;
            await p.WaitForExitAsync();
            Assert.True(p.ExitCode == 0, text);
            Assert.Contains("Total: 1", text);
            Assert.Empty(Directory.GetFileSystemEntries(cwd));   // 起動したフォルダに何も増えない
            string[] made = Directory.GetFiles(homeDir, "settings.json", SearchOption.AllDirectories);
            if (home == "empty") Assert.Equal("UwDiff", Path.GetFileName(Path.GetDirectoryName(Assert.Single(made))));
            else Assert.Empty(made);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>上の試験が別のプロセスで起こす中身（ふつうに流したときは何もしない）。</summary>
    [AvaloniaFact]
    public void Child()
    {
        if (Environment.GetEnvironmentVariable(ChildEnv) is not { Length: > 0 } home) return;
        Directory.SetCurrentDirectory(Environment.GetEnvironmentVariable(CwdEnv)!);   // 試験の部品が実行ファイルの場所へ移しているので、戻す
        Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", null);
        Loc.Load();
        var w = new MainWindow(Array.Empty<string>()) { Width = 1000, Height = 600 };
        w.Show();
        Loc.Set(!Loc.Ja);                                     // 言語を変えて保存
        App.Views.InputAssist.Push("settings-folder-test", "word");   // 以前の入力
        string id = Feedback.DeviceNumber(Loc.SettingsFolder, "UwDiff");   // 端末番号
        Assert.True(Feedback.IsDeviceNumber("UwDiff", id));
        Dispatcher.UIThread.RunJobs();
        if (home == "empty")
        {
            Assert.True(Path.IsPathFullyQualified(Loc.SettingsFolder!));
            Assert.Null(Loc.LastSaveError);
            Assert.True(File.Exists(Path.Combine(Loc.SettingsFolder!, "settings.json")));
            Assert.True(File.Exists(Path.Combine(Loc.SettingsFolder!, "input-history.json")));
            Assert.Equal(id, Feedback.DeviceNumber(Loc.SettingsFolder, "UwDiff"));   // 覚えている
        }
        else
        {
            Assert.Null(Loc.SettingsFolder);
            Assert.NotNull(Loc.LastSaveError);
            Assert.Equal(Loc.T("SettingsNoFolder"), w._status.Text);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void 置き場所が決まらなければ保存せず_状態の行で知らせる()
    {
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        var os = Loc.OsFolder;
        bool ja = Loc.Ja;
        MainWindow? w = null;
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", null);
            Loc.OsFolder = () => throw new InvalidOperationException("決まらない");
            Assert.Null(Loc.SettingsFolder);
            Loc.Load();
            w = new MainWindow(Array.Empty<string>()) { Width = 1000, Height = 600 };
            w.Show();
            foreach (bool j in new[] { !Loc.Ja, Loc.Ja })
            {
                Loc.Set(j);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(j, Loc.Ja);                                     // 変えた言語はこの起動の間効く
                Assert.NotNull(Loc.LastSaveError);
                Assert.Equal(Loc.T("SettingsNoFolder"), w._status.Text);     // 今の言語で知らせる
            }
            App.Views.InputAssist.Push("settings-folder-test", "word");
            Assert.Contains("word", App.Views.InputAssist.Items("settings-folder-test"));   // この起動の間は使える
            Assert.True(Feedback.IsDeviceNumber("UwDiff", Feedback.DeviceNumber(Loc.SettingsFolder, "UwDiff")));
        }
        finally
        {
            w?.Close();
            Loc.OsFolder = os;
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved);
            Loc.Set(ja);
            Loc.SaveSettings();
        }
        Assert.Null(Loc.LastSaveError);
    }

    [Fact]
    public void ふつうの置き場所と_UWDIFF_SETTINGS_の働きは前と同じ()
    {
        string? saved = Environment.GetEnvironmentVariable("UWDIFF_SETTINGS");
        try
        {
            Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", null);
            string os = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (os.Length > 0) Assert.Equal(Path.Combine(os, "UwDiff"), Loc.SettingsFolder);   // 読むだけ
            foreach (string d in new[] { Path.Combine(Path.GetTempPath(), "uvd-x"), "rel" })
            {
                Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", d);
                Assert.Equal(d, Loc.SettingsFolder);
            }
        }
        finally { Environment.SetEnvironmentVariable("UWDIFF_SETTINGS", saved); }
    }
}

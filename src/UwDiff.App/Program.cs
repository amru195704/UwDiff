using Avalonia;
using Avalonia.Media;

namespace UwDiff.App;

internal static class Program
{
    /// <summary>
    /// 起動のしかた:
    ///   UwDiff                         空の画面
    ///   UwDiff 旧 新 [uvd のオプション]  比べて見せる
    ///   UwDiff --result 置き場所        uvd -open が書いた結果を見せる（もう一度比べない）
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        App.StartArgs = args;
        Loc.Load();
        // Linux で画面の表示先が無い（ssh・コンテナなど）・画面用のライブラリが無いときは、落ちずに案内を出す。CLI の uvd なら使える
        if (StartCheck.Run("UwDiff", "uvd") is { } failed) return failed;
        // 処理されなかった例外を設定の置き場所の logs/crash.log に残す（「改善提案」ボタンで、伏せた要約を投稿ページに渡せる）
        // 置き場所が決まらなければ記録しない（起動したフォルダには書かない）
        if (Loc.SettingsFolder is { } folder)
            CrashLog.Install(System.IO.Path.Combine(folder, "logs"), "UwDiff", Uvd.Cli.Program.Version);
        return StartCheck.Guard("UwDiff", "uvd", () => CrashLog.Run(() => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args)));
    }

    /// <summary>mac: アプリ名のメニューに Avalonia の英語の既定の項目を出さない（隠す・終了などは App が画面の言語で置く）。</summary>
    internal static readonly MacOSPlatformOptions MacOptions = new() { DisableDefaultApplicationMenuItems = true };

    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder b = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(MacOptions)
            .WithInterFont()
            .LogToTrace();
        // Linux: 既定のフォントを、同梱の Inter にする（フォントが 1 つも無い・fontconfig が既定を返さない環境でも起動できるように。
        // OS に任せると「Default font family name can't be null or empty」で落ちた）
        // Linux: 日本語の字体が PC に無いと、メニュー・ボタン・状態表示の日本語が「≣」になる。画面の文字の字体（Inter）に無い字は、
        // 同梱の字体で描く（本文と同じ Noto Sans Mono CJK JP。mac・Windows は OS の日本語の字体のまま。指示-20261208-02 の 2）
        if (OperatingSystem.IsLinux())
            b = b.With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = [new FontFallback { FontFamily = new Avalonia.Media.FontFamily(App.BundledMono) }],
            });
        return b;
    }
}

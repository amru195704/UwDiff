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
        return StartCheck.Guard("UwDiff", "uvd", () => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args));
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder b = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
        // Linux: 既定のフォントを、同梱の Inter にする（フォントが 1 つも無い・fontconfig が既定を返さない環境でも起動できるように。
        // OS に任せると「Default font family name can't be null or empty」で落ちた）
        if (OperatingSystem.IsLinux()) b = b.With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
        return b;
    }
}

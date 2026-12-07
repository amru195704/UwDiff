namespace Uvd.Cli;

/// <summary>
/// 画面を出す先があるか（Linux の DISPLAY）。-open は画面を起動する前にこれを見て、無ければ失敗で終わる
///（起動した画面は別のプロセスなので、そちらが案内を出して終わっても、コマンドは成功で終わっていた）。
/// </summary>
public static class DisplayCheck
{
    /// <summary>今の環境に画面を出す先が無いか（Linux で DISPLAY が空）。Linux 以外は常に false。</summary>
    public static bool Missing() => Missing(OperatingSystem.IsLinux(), Environment.GetEnvironmentVariable("DISPLAY"));

    /// <summary>判定の中身（試験用に、OS と DISPLAY の値を受け取る）。</summary>
    public static bool Missing(bool linux, string? display) => linux && string.IsNullOrEmpty(display);

    /// <summary>-open を断るときの文（先頭のコマンド名は呼び手が付ける）。</summary>
    public const string OpenMessage = "画面を出す先（DISPLAY）がありません。-open は画面のある所で使ってください";
}

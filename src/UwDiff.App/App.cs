using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace UwDiff.App;

public sealed class App : Application
{
    public static string[] StartArgs { get; set; } = Array.Empty<string>();

    /// <summary>同梱の等幅の字体（Assets/Fonts/NotoSansMonoCJKjp-Regular.otf・Noto Sans Mono CJK JP 2.004・OFL 1.1）。</summary>
    internal const string BundledMono = "avares://UwDiff/Assets/Fonts#Noto Sans Mono CJK JP";

    private static readonly string[] JaNames = { "Hiragino Sans", "Yu Gothic UI", "Meiryo UI", "Noto Sans CJK JP", "Noto Sans JP" };

    /// <summary>
    /// ふつうの文字の字体。日本語を持つ字体のうち、この機械にある最初の 1 つ＋Inter（無ければ Inter）。
    /// ある名前だけを選ぶ（<see cref="Palette.Mono"/> と同じ理由: 1 つも無い並びを渡すと Linux で落ちることがあった）。
    /// </summary>
    internal static Avalonia.Media.FontFamily JaFont()
    {
        string? pick = null;
        try
        {
            var have = new HashSet<string>(Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            pick = JaNames.FirstOrDefault(have.Contains);
        }
        catch (Exception) { }   // 字体を数えられない環境: Inter のまま（落とさない）
        return new Avalonia.Media.FontFamily(pick is null ? "fonts:Inter#Inter" : $"{pick}, fonts:Inter#Inter");
    }

    private NativeMenuItem? _about, _settings, _hide, _hideOthers, _showAll, _quit;

    public override void Initialize()
    {
        // mac のアプリのメニュー（UwDiff について・設定…）。窓を作る前に入れる（後から入れると Avalonia の既定の
        // 「About Avalonia」のままになる。UwView は App.axaml で入れている）
        _about = new NativeMenuItem();
        _about.Click += (_, _) => { if (Main is { } w) _ = AboutWindow.ShowAsync(w); };
        _settings = new NativeMenuItem { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.OemComma, Avalonia.Input.KeyModifiers.Meta) };
        _settings.Click += (_, _) => Main?.OpenSettings();
        var appMenu = new NativeMenu();
        appMenu.Items.Add(_about);
        appMenu.Items.Add(new NativeMenuItemSeparator());
        appMenu.Items.Add(_settings);
        // Avalonia の英語の既定の項目（Hide・Hide Others・Show All・Quit）の代わり（既定の項目は Program の MacOSPlatformOptions で出さない）。
        // 文言は画面の言語に合わせる。Services（サービス）は Avalonia から作れないので置かない
        _hide = new NativeMenuItem { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.H, Avalonia.Input.KeyModifiers.Meta) };
        _hide.Click += (_, _) => MacAppMenu.Hide();
        _hideOthers = new NativeMenuItem { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.H, Avalonia.Input.KeyModifiers.Meta | Avalonia.Input.KeyModifiers.Alt) };
        _hideOthers.Click += (_, _) => MacAppMenu.HideOthers();
        _showAll = new NativeMenuItem();
        _showAll.Click += (_, _) => MacAppMenu.ShowAll();
        _quit = new NativeMenuItem { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Q, Avalonia.Input.KeyModifiers.Meta) };
        _quit.Click += (_, _) => (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown();
        appMenu.Items.Add(new NativeMenuItemSeparator());
        appMenu.Items.Add(_hide);
        appMenu.Items.Add(_hideOthers);
        appMenu.Items.Add(_showAll);
        appMenu.Items.Add(new NativeMenuItemSeparator());
        appMenu.Items.Add(_quit);
        NativeMenu.SetMenu(this, appMenu);
        AppMenuTexts();
        Loc.Changed += AppMenuTexts;
        Name = "UwDiff";
        RequestedThemeVariant = ThemeVariant.Default;   // OS のライト／ダークに合わせる
        Styles.Add(new FluentTheme());
        // 既定の字体を日本語の字体に（Inter に日本語が混ざると、日本語は別の字体で補われ、数字・英字が上にずれて見える）
        Resources["ContentControlThemeFontFamily"] = JaFont();
        // 比較の本文・コマンドの等幅に、同梱の字体を先に使う（日本語も持つ等幅。PC に無くても同じ字で描く）
        Palette.BundledMono ??= BundledMono;
        // 一覧の 1 行を詰める（差分は行数が多いので、一度に多く見せる）
        Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.PaddingProperty, new Thickness(4, 0)),
                new Setter(Layoutable.MinHeightProperty, 0d),
            },
        });
    }

    private void AppMenuTexts()
    {
        if (_about != null) _about.Header = Loc.T("AppAbout");
        if (_settings != null) _settings.Header = Loc.T("AppSettings");
        if (_hide != null) _hide.Header = Loc.Ja ? "UwDiff を隠す" : "Hide UwDiff";
        if (_hideOthers != null) _hideOthers.Header = Loc.Ja ? "ほかを隠す" : "Hide Others";
        if (_showAll != null) _showAll.Header = Loc.Ja ? "すべてを表示" : "Show All";
        if (_quit != null) _quit.Header = Loc.Ja ? "UwDiff を終了" : "Quit UwDiff";
    }

    private static MainWindow? Main => (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(StartArgs);
            CrashLog.WatchUi(desktop);
        }
        StartCheck.HookFileActivation(this, files => Main?.OpenFromOs(files));
        base.OnFrameworkInitializationCompleted();
    }
}

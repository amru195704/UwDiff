using System.Collections;
using System.Collections.Specialized;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Media;
using UwDiff.Core;
using UwDiff.Core.Text;

namespace UwDiff.App;

/// <summary>
/// 要るときだけ項目を作る一覧（数億行でも、画面に出ている分だけ作る）。Avalonia の ListBox は IList を直接使い、写さない。
/// </summary>
public sealed class VirtualList<T> : IList, IReadOnlyList<T>, INotifyCollectionChanged where T : class
{
    private readonly Func<int, T> _make;
    private readonly Dictionary<int, T> _cache = new();
    private readonly Queue<int> _order = new();
    public int Count { get; }

    public VirtualList(int count, Func<int, T> make)
    {
        Count = count;
        _make = make;
    }

    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (_cache.TryGetValue(index, out T? v)) return v;
            v = _make(index);
            _cache[index] = v;
            _order.Enqueue(index);
            if (_order.Count > 2000) _cache.Remove(_order.Dequeue());
            return v;
        }
    }

    object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
    public event NotifyCollectionChangedEventHandler? CollectionChanged { add { } remove { } }
    public bool IsFixedSize => true;
    public bool IsReadOnly => true;
    public bool IsSynchronized => false;
    public object SyncRoot => this;
    public int Add(object? value) => throw new NotSupportedException();
    public void Clear() => throw new NotSupportedException();
    public bool Contains(object? value) => IndexOf(value) >= 0;
    public int IndexOf(object? value)
    {
        foreach (var (k, v) in _cache) if (ReferenceEquals(v, value)) return k;
        return -1;
    }
    public void Insert(int index, object? value) => throw new NotSupportedException();
    public void Remove(object? value) => throw new NotSupportedException();
    public void RemoveAt(int index) => throw new NotSupportedException();
    public void CopyTo(Array array, int index)
    {
        for (int i = 0; i < Count; i++) array.SetValue(this[i], index + i);
    }
    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>表示用ファイルの行を、256 行の塊で読んで覚えておく。</summary>
public sealed class LineCache
{
    private const int Block = 256;
    private readonly DisplayFile _f;
    private readonly Encoding _enc;
    private readonly Dictionary<long, string[]> _blocks = new();
    private readonly Queue<long> _order = new();
    private readonly object _lock = new();

    public LineCache(DisplayFile f)
    {
        _f = f;
        _enc = TextEncodings.Get(f.Encoding);
    }

    public long Lines => _f.Index.Lines;

    /// <summary>no 行目（1 始まり）。長すぎる行は画面のために切る。</summary>
    public string Get(long no)
    {
        long b = (no - 1) / Block;
        lock (_lock)
        {
            if (!_blocks.TryGetValue(b, out string[]? lines))
            {
                lines = _f.Index.Read(b * Block + 1, Block).Select(x => Decode(x)).ToArray();
                _blocks[b] = lines;
                _order.Enqueue(b);
                if (_order.Count > 512) _blocks.Remove(_order.Dequeue());
            }
            int i = (int)((no - 1) % Block);
            return i < lines.Length ? lines[i] : "";
        }
    }

    private string Decode(byte[] b)
    {
        string s = _enc.GetString(b, 0, Math.Min(b.Length, 8000));
        if (b.Length > 8000) s += Loc.T("LongLine");
        return s.Replace("\t", "    ");
    }
}

/// <summary>uvd を同じプロセスの中で 1 回ずつ実行する（標準出力・標準エラーを受け取り、進み具合を拾う）。</summary>
public static partial class UvdRunner
{
    private static readonly SemaphoreSlim s_one = new(1, 1);

    public sealed record Outcome(int ExitCode, string Output, string Error);

    public static async Task<Outcome> RunAsync(string[] args, Action<double>? progress)
    {
        await s_one.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                TextWriter oldOut = Console.Out, oldErr = Console.Error;
                var output = new StringWriter();
                var error = new ProgressWriter(progress);
                Console.SetOut(output);
                Console.SetError(error);
                try
                {
                    int rc = Uvd.Cli.Program.Run(args);
                    return new Outcome(rc, output.ToString(), error.Text);
                }
                finally
                {
                    Console.SetOut(oldOut);
                    Console.SetError(oldErr);
                }
            });
        }
        finally
        {
            s_one.Release();
        }
    }

    [GeneratedRegex(@"(\d+(?:\.\d)?)%")]
    private static partial Regex Percent();

    /// <summary>「\r  読み込み  45.3%」のような進み具合を拾い、それ以外の行（エラー）は貯める。</summary>
    private sealed class ProgressWriter(Action<double>? progress) : TextWriter
    {
        private readonly StringBuilder _text = new();
        private readonly StringBuilder _line = new();
        public override Encoding Encoding => Encoding.UTF8;
        public string Text => _text.ToString().Trim();

        public override void Write(char value)
        {
            if (value == '\r' || value == '\n')
            {
                string l = _line.ToString();
                _line.Clear();
                Match m = Percent().Match(l);
                if (l.Contains("読み込み") || l.Contains("中身の比較"))
                {
                    if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double p))
                        progress?.Invoke(p / 100);
                }
                else if (l.Trim().Length > 0) _text.AppendLine(l);
                return;
            }
            _line.Append(value);
        }
    }
}

/// <summary>
/// 結果のタブの中身。タブを閉じたとき（と窓を閉じたとき）に Release を呼ぶ。
/// タブを切り替えるだけでも画面から外れる（OnDetachedFromVisualTree が鳴る）ので、後片付けをそこでしてはいけない。
/// </summary>
public interface IResultView
{
    void Release();
}

/// <summary>差分の色（ライト・ダークのどちらでも見えるよう、半透明にする）。</summary>
public static class Palette
{
    public static readonly IBrush Deleted = new SolidColorBrush(Color.Parse("#40F05050"));
    public static readonly IBrush Inserted = new SolidColorBrush(Color.Parse("#4040B040"));
    public static readonly IBrush DeletedStrong = new SolidColorBrush(Color.Parse("#90F05050"));
    public static readonly IBrush InsertedStrong = new SolidColorBrush(Color.Parse("#9040B040"));
    public static readonly IBrush Changed = new SolidColorBrush(Color.Parse("#30E0A020"));
    public static readonly IBrush Fold = new SolidColorBrush(Color.Parse("#20808080"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#888888"));
    /// <summary>「比べられない」の行（中身を読めない物）。追加・削除・変更とは別の、色の薄い灰色。</summary>
    public static readonly IBrush NotComparable = new SolidColorBrush(Color.Parse("#40808080"));
    /// <summary>
    /// 本文の等幅フォント。並べた名前のうち、この機械に実際にあるものを 1 つ選ぶ（どれも無ければ画面の既定のフォント）。
    /// 「Menlo, Consolas, …」のように並べて渡すと、Linux で 1 つも無いときに代わりへ切り替わらず落ちることがあった。
    /// </summary>
    public static FontFamily Mono => s_mono ??= BundledMono is { Length: > 0 } b
        ? new FontFamily(PickMonoName() is { } n ? $"{b}, {n}" : b)
        : PickMono();
    private static FontFamily? s_mono;

    /// <summary>
    /// アプリが同梱した等幅の字体（例 avares://…/Assets/Fonts#名前）。あれば先に使い、無い字はこの機械の等幅で補う。
    /// null なら今までどおり。<see cref="Mono"/> を初めて使う前（起動のはじめ）に入れる。
    /// </summary>
    public static string? BundledMono { get; set; }

    private static readonly string[] MonoNames =
    {
        "Menlo", "Consolas", "Cascadia Mono", "DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono", "Noto Mono",
        "Ubuntu Mono", "Source Code Pro", "JetBrains Mono", "Hack", "Noto Sans Mono CJK JP", "FreeMono", "Courier New",
    };

    private static FontFamily PickMono() => PickMonoName() is { } n ? new FontFamily(n) : FontFamily.Default;

    private static string? PickMonoName()
    {
        try
        {
            var have = new HashSet<string>(FontManager.Current.SystemFonts.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (string n in MonoNames)
                if (have.Contains(n)) return n;
        }
        catch (Exception) { }   // フォントを数えられない環境: 既定のフォントで出す（落とさない）
        return null;
    }

    public static IBrush? OfKind(string kind) => kind switch
    {
        "追加" or "新だけ" => Inserted,
        "削除" or "旧だけ" => Deleted,
        "変更" or "違う" => Changed,
        "比べられない" => NotComparable,
        _ => null,
    };
}

/// <summary>
/// Linux で画面を起動する前の確かめ。画面を出す先（DISPLAY）が無いとき・画面用のライブラリ（libfontconfig・libX11 など）が
/// 入っていないときに、スタックを出して落ちず、CLI を案内して終わる。
/// 画面用のライブラリが無いサーバーでは、DISPLAY が無いことより先にライブラリの読み込みで落ちるので、DISPLAY を先に見る。
/// </summary>
internal static class StartCheck
{
    /// <summary>画面を出す先が無ければ案内を出して終了コード 1 を返す。あれば null（そのまま起動を続ける）。</summary>
    public static int? Run(string app, string cli)
    {
        if (!Missing(OperatingSystem.IsLinux(), Environment.GetEnvironmentVariable("DISPLAY"))) return null;
        Console.Error.WriteLine(NoDisplay(app, cli, Loc.Ja));
        return 1;
    }

    /// <summary>判定の中身（試験用に、OS と DISPLAY の値を受け取る）。</summary>
    public static bool Missing(bool linux, string? display) => linux && string.IsNullOrEmpty(display);

    public static string NoDisplay(string app, string cli, bool ja) => ja
        ? $"{app}: 画面を出す先（DISPLAY）がありません。画面の無い所では CLI の {cli} を使ってください。"
        : $"{app}: no display (DISPLAY is not set). Use the {cli} command where there is no screen.";

    public static string MissingLibraryMessage(string app, string cli, bool ja, string detail) => ja
        ? $"{app}: 画面に要るライブラリが入っていないため、起動できません（{detail}）。画面の無い所では CLI の {cli} を使ってください。"
        : $"{app}: cannot start the app because a library it needs for the screen is not installed ({detail}). "
          + $"Use the {cli} command where there is no screen.";

    /// <summary>画面の部品が読み込めなかった例外から、足りないライブラリの名前を含む行を取り出す（無ければ null）。</summary>
    public static string? MissingLibrary(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is not DllNotFoundException) continue;
            foreach (string line in e.Message.Split('\n'))
                if (line.Contains("cannot open shared object file", StringComparison.Ordinal)) return line.Trim();
            return e.Message.Split('\n')[0].Trim();
        }
        return null;
    }

    /// <summary>画面を起動する。画面を出す先や画面用のライブラリが無かったときは、案内を出して 1 を返す。</summary>
    public static int Guard(string app, string cli, Func<int> start)
    {
        try { return start(); }
        catch (Exception ex) when (ex.Message.Contains("XOpenDisplay", StringComparison.Ordinal))
        {
            Console.Error.WriteLine(NoDisplay(app, cli, Loc.Ja));
            return 1;
        }
        catch (Exception ex) when (OperatingSystem.IsLinux() && MissingLibrary(ex) is { } detail)
        {
            Console.Error.WriteLine(MissingLibraryMessage(app, cli, Loc.Ja, detail));
            return 1;
        }
    }

    /// <summary>
    /// OS からの「このファイルを開け」の通知（Mac の「このアプリケーションで開く」・open -a・アイコンへのドラッグ）を受ける。
    /// 起動の途中で届いた分は、まとめて 1 回で渡す（2 つ選んで開いたとき、旧・新として受け取れるように）。
    /// </summary>
    public static void HookFileActivation(Avalonia.Application app, Action<IReadOnlyList<string>> open)
    {
        if (app.TryGetFeature(typeof(Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime))
            is not Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime activatable) return;
        var pending = new List<string>();
        activatable.Activated += (_, e) =>
        {
            if (e is not Avalonia.Controls.ApplicationLifetimes.FileActivatedEventArgs f) return;
            var paths = f.Files.Select(i => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(i)).OfType<string>().ToList();
            if (paths.Count == 0) return;
            bool first = pending.Count == 0;
            pending.AddRange(paths);
            if (!first) return;
            // 続けて届く通知を少し待ってから渡す
            Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                var all = pending.ToList();
                pending.Clear();
                open(all);
            }, TimeSpan.FromMilliseconds(300));
        };
    }

    /// <summary>
    /// 渡されたファイルを旧・新の欄にどう入れるか。2 つ以上なら先頭の 2 つを旧・新に入れて比べる。
    /// 1 つなら、旧が空なら旧へ、そうでなければ新へ入れ、両方そろったら比べる。
    /// </summary>
    public static (string Old, string New, bool Compare) Place(IReadOnlyList<string> files, string? oldText, string? newText)
    {
        string o = oldText ?? "", n = newText ?? "";
        if (files.Count == 0) return (o, n, false);
        if (files.Count >= 2) return (files[0], files[1], true);
        if (string.IsNullOrWhiteSpace(o)) return (files[0], n, !string.IsNullOrWhiteSpace(n));
        return (o, files[0], true);
    }

    /// <summary>
    /// 起動の引数で受け取ったファイルの控え。Mac では、引数で渡したファイルが OS の「開け」の通知でももう一度届く
    /// （同じ比較のタブが 2 つできる）。通知で届いた分から、引数で受け取り済みの物を 1 回ずつ外す。
    /// 起動のしばらく後に同じファイルを開き直したときは外さない（<paramref name="window"/> を過ぎたら控えを捨てる）。
    /// </summary>
    public sealed class StartupFiles(IEnumerable<string> args, DateTime startedUtc, TimeSpan? window = null)
    {
        private readonly List<string> _left = [.. args.Select(Full).OfType<string>()];
        private readonly DateTime _untilUtc = startedUtc + (window ?? TimeSpan.FromSeconds(10));

        /// <summary>通知で届いたファイルから、起動の引数と同じ物を外した残り。</summary>
        public IReadOnlyList<string> Without(IReadOnlyList<string> files, DateTime nowUtc)
        {
            if (nowUtc > _untilUtc) _left.Clear();
            if (_left.Count == 0) return files;
            var rest = new List<string>();
            foreach (string f in files)
            {
                int i = Full(f) is { } full ? _left.FindIndex(x => string.Equals(x, full, Comparison)) : -1;
                if (i >= 0) _left.RemoveAt(i);
                else rest.Add(f);
            }
            return rest;
        }

        private static StringComparison Comparison
            => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        private static string? Full(string path)
        {
            try { return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path.Trim()); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException) { return null; }
        }
    }
}

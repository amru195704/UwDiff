using System.Globalization;
using UwDiff.Core;

namespace Uvd.Cli;

/// <summary>
/// uvd: 2 つ（2 本のファイル、または 2 つのフォルダ）を比べる。
/// 比べ方は入力とオプションで決める: フォルダどうし → フォルダの比較／-key あり → 表の比較／-unordered → 順番を問わない比較／それ以外 → テキストの比較。
/// 終了コードは diff と同じ: 0 = 同じ、1 = 違いあり、2 = エラー。
/// </summary>
public static class Program
{
    internal const string Usage = """
        使い方:
          uvd 旧 新 [-o 差分]                         テキストの比較（行の並びを保つ。unified diff）
          uvd 旧 新 -key 列名 [-o 差分.csv]           表（CSV・TSV）をキー列で照合する
          uvd 旧 新 -unordered [-o 差分.csv]          行の順番を問わずに比べる（同じ行の数まで）
          uvd 旧フォルダ 新フォルダ [-o 一覧.csv]      フォルダどうしを比べる（ファイル名で対応付け）
          uvd -open                                   画面（UwDiff）を開く
          uvd --version                               版数

        共通:
          -o 出力              差分の書き出し先（無ければ要約だけ）
          -enc 文字コード      旧・新の両方（auto・utf8・cp932・eucjp・utf16le・utf16be。既定 auto）
          -enc-old / -enc-new  片方だけ
          -json 結果.json      要約を JSON で書く
          -html 報告書.html    比べた物・条件・件数・色分けした変更を 1 つの HTML に書く（変更は先頭の 10,000 件まで。
                               フォルダの道は書かず、名前だけ。フォルダどうしの比較は一覧だけ）
          -tmp フォルダ        一時ファイルの置き場所（既定は OS の一時フォルダ）
          -q                   進み具合を出さない
          -open                結果を画面（UwDiff）で開く（画面はもう一度比べない）

        テキストの比較:
          -U 行数              前後の文脈の行数（既定 3）
          -b                   空白の量の違いを無視する（続いた空白を 1 つとみなし、行頭・行末の空白は無視）
          -w                   空白・タブをすべて無視する
          -i                   英字の大文字・小文字を区別しない
          -ignore-re 式        行の中で、正規表現に合う部分を比べない（例 '\d\d:\d\d:\d\d'。何回でも書ける。差分には元の文を出す）
          -strict-eol          改行コード（\r\n と \n）の違いも違いとみなす（既定は無視）

        表の比較:
          -key 列名            キー列（見出しの名前か #1 のような列番号）。複数は -key A,B か -key A -key B
          -d 区切り            auto・,・tab（既定 auto: .tsv・.tab はタブ、.csv はカンマ、ほかは見出しの行から）
          -quote on|off        引用符（"）を CSV の決まりどおり扱うか（既定 on。引用符を使わない TSV は off）
          -ignore 列名         比べない列（例 -ignore 更新日時,連番。#3 のような列番号でもよい。何回でも書ける）
          -only 列名           この列だけを比べる（-ignore とは一緒に使えない）
          -num 列名            数として比べる列（1.0 と 1.00 を同じとみなす。読めない値は文字のまま比べ、その数を出す）
          -tol 差              -num の列で、この差までは同じとみなす（例 0.001。既定 0。10 進のまま計算する）
                               比べなかった列・式・許容差は、要約に必ず出す
          -mem 大きさ          待ち行に使うメモリの上限（例 4GB・512MB。既定は実メモリの 4 割）。超えた分は一時ファイルへ
          -nodup               キーの重複を数えない
          （試験用: -block MB・-workers N・-shards N・-serial・-parseonly）

        フォルダの比較:
          -include 指定        比べるファイル（uvf のファイルの指定と同じ書き方。例 "*.csv,**/*.log"。既定はすべて）
                               区切りはカンマ（無ければ空白）。* ? はフォルダをまたがない・** は何段でも・{a,b} は a か b
                               フォルダから見たパスに当てる: *.csv は直下だけ、**/*.csv は下の階層も
          -exclude 指定        除くファイル・フォルダ（uvf の除外と同じ .gitignore の書き方。例 ".git,*.tmp"）
                               / が無ければどの深さの名前にも当たる・末尾 / はフォルダだけ・! で取り消し
          --ignore-file ファイル  除外の規則をファイルから足す（何回でも。.gitignore と同じ書き方。uvf と同じ）
          -detail フォルダ     中身が違うファイルの差分を 1 本ずつ書く（テキストは .diff、-key があれば表の .csv）

        詳しい使い方: https://uvp.y42u.net/uwdiff-manual/
        """;

    /// <summary>
    /// 支援の案内の 1 行（宣伝部 UwDiff宣伝課の文案 A-4）。--version・--help の最後にだけ標準出力へ出す。
    /// 差分の出力・終了コード・標準エラーには出さない（patch やスクリプトで使われるため）。uvd の出力は日本語なので日本語の文。
    /// </summary>
    internal const string SupportLine = "UwDiff は個人・社内業務での利用なら今後も無料です。支援（任意）: https://github.com/sponsors/amru195704";

    private static int Main(string[] args)
    {
        Utf8Console();
        return Run(args);
    }

    /// <summary>
    /// Windows では、標準出力・標準エラーを UTF-8（BOM なし）で出す。何もしないと日本語の Windows では、
    /// リダイレクト（&gt; out.txt・| で別のプログラムへ）した先に Shift_JIS（CP932）で出て、UTF-8 で読む側で化ける
    /// （2026-12-10 Windows 11 での確かめ）。uvf と同じ。
    /// 端末に直接出すときも、コンソールの文字コードを UTF-8 にするので化けない。Windows 以外は前から UTF-8 なので変えない。
    /// 差分を標準出力へ書くとき（-o -）は、前からファイルと同じ書き方でバイトを書くので、ここには関係しない。
    /// </summary>
    private static void Utf8Console()
    {
        if (!OperatingSystem.IsWindows()) return;
        try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); }
        catch (IOException) { }   // コンソールの文字コードを変えられない: 今までどおり
    }

    /// <summary>
    /// uvd を実行する（画面からも同じプロセスの中で呼ぶ）。-result があれば結果を画面用の置き場所に書き、-open なら画面を起動する。
    /// </summary>
    public static int Run(string[] args)
    {
        string? workDir = null;
        try
        {
            if (args.Length > 0 && args[0] == "apply") throw new NotSupportedException("反映（apply）は、このコマンドには入っていません。UwVCmp（追加機能）の機能です");
            if (args.Length == 1 && args[0] is "--version" or "-version")
            {
                Console.WriteLine($"uvd (UwDiff) {Version} (build {BuildNumber})");
                Console.WriteLine(SupportLine);
                return 0;
            }
            CliArgs a = CliArgs.Parse(args);
            if (a.Help)
            {
                Console.WriteLine(Usage);
                Console.WriteLine(SupportLine);
                return 0;
            }
            // 画面の無い所（Linux で DISPLAY が無い）の -open は、比べる前に断る（画面を起動しても出せない）
            if (a.Open && DisplayCheck.Missing())
            {
                Console.Error.WriteLine("uvd: " + DisplayCheck.OpenMessage);
                return 2;
            }
            // uvd -open だけ: 画面を開く（比べるものは画面で選ぶ）
            if (a.Open && a.Positional.Count == 0) return LaunchGui(null) ? 0 : 2;
            if (a.Positional.Count != 2) throw new ArgumentException("使い方: uvd 旧 新 [-key 列名] [-o 差分]（-h で詳しく）");
            // 書き出し先が入力と同じファイルなら、読む前に止める（リンクをたどって比べる。元のファイルを壊さない）
            // 「-」を標準出力として扱うのはテキストの比較だけ（表・フォルダでは「-」という名前のファイル）
            bool toStdout = a.OutPath == "-" && !a.Unordered && a.Keys.Count == 0 && !Directory.Exists(a.Positional[0]);
            if (!toStdout) OutputGuard.Check(a.OutPath, "差分（-o）", a.Positional[0], a.Positional[1]);
            OutputGuard.Check(a.JsonPath, "要約（-json）", a.Positional[0], a.Positional[1], toStdout ? null : a.OutPath);
            if (a.HtmlPath == "-") throw new ArgumentException("-html には、書き出すファイルの名前を書いてください（標準出力には出せません）");
            OutputGuard.Check(a.HtmlPath, "報告書（-html）", a.Positional[0], a.Positional[1], toStdout ? null : a.OutPath, a.JsonPath);
            // 報告書は、画面に渡すのと同じ結果の形から作る。報告書だけのときの置き場所は、終わったら片付ける
            if (a.HtmlPath != null && a.ResultDir == null && !a.Open) a.ResultDir = workDir = ResultPackage.NewFolder(a.TempDir);
            if (a.Open && a.ResultDir == null) a.ResultDir = ResultPackage.NewFolder(a.TempDir);
            if (a.ResultDir != null) Directory.CreateDirectory(a.ResultDir);
            // 画面に渡す要約: 標準出力に出す行を写しておく
            TextWriter stdout = Console.Out;
            var captured = new StringWriter();
            if (a.ResultDir != null) Console.SetOut(new TeeWriter(stdout, captured));
            int rc;
            try
            {
                rc = Dispatch(a);
            }
            finally
            {
                if (a.ResultDir != null) Console.SetOut(stdout);
            }
            if (a.HtmlPath != null && a.Result != null)
                UwDiff.Core.Report.HtmlReport.Write(a.HtmlPath, a.Result, ja: true, a.TempDir ?? Path.GetTempPath(), a.Raw);
            if (workDir == null && a.ResultDir != null && a.Result != null)
            {
                a.Result.Summary = captured.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
                a.Result.Save(a.ResultDir);
                if (a.Open) LaunchGui(a.ResultDir);
            }
            return rc;
        }
        catch (FileNotFoundException ex)
        {
            Console.Error.WriteLine("uvd: ファイルが見つかりません: " + ex.FileName);
            return 2;
        }
        catch (DirectoryNotFoundException ex)
        {
            Console.Error.WriteLine("uvd: フォルダが見つかりません: " + ex.Message);
            return 2;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException
                                   or UwView.Core.Documents.OfficeRejectedException)
        {
            Console.Error.WriteLine("uvd: " + InputFile.ErrorText(ex));
            // UVD_DEBUG=1 なら、どこで起きたかも出す（調べるとき用）
            if (Environment.GetEnvironmentVariable("UVD_DEBUG") == "1") Console.Error.WriteLine(ex);
            return 2;
        }
        finally
        {
            if (workDir != null)
                try { Directory.Delete(workDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static int Dispatch(CliArgs a)
    {
        bool dirs = Directory.Exists(a.Positional[0]) && Directory.Exists(a.Positional[1]);
        a.CheckRules(dirs);
        if (dirs) return FolderCommand.Run(a);
        if (Directory.Exists(a.Positional[0]) || Directory.Exists(a.Positional[1]))
            throw new ArgumentException("ファイルとフォルダは比べられません（両方ファイルか、両方フォルダにしてください）");
        if (a.Unordered) return TableCommand.RunUnordered(a);
        if (a.Keys.Count > 0) return TableCommand.Run(a);
        return TextCommand.Run(a);
    }

    /// <summary>
    /// 画面（UwDiff）を起動して結果の置き場所を渡す（null なら何も渡さず開くだけ）。画面は uvd と同じフォルダに置く（環境変数 UVD_GUI で別の場所も指定できる）。
    /// </summary>
    private static bool LaunchGui(string? resultDir)
    {
        string dir = AppContext.BaseDirectory;
        string? gui = Environment.GetEnvironmentVariable("UVD_GUI");
        if (string.IsNullOrEmpty(gui))
        {
            foreach (string name in new[] { "UwDiff.exe", "UwDiff" })
            {
                string p = Path.Combine(dir, name);
                if (File.Exists(p)) { gui = p; break; }
            }
        }
        if (string.IsNullOrEmpty(gui) || !File.Exists(gui))
        {
            Console.Error.WriteLine($"uvd: 画面（UwDiff）が見つかりません（{dir}）" + (resultDir != null ? $"。結果は {resultDir} にあります" : ""));
            return false;
        }
        var psi = new System.Diagnostics.ProcessStartInfo(gui) { UseShellExecute = false };
        if (resultDir != null)
        {
            psi.ArgumentList.Add(ResultPackage.Argument);
            psi.ArgumentList.Add(resultDir);
        }
        System.Diagnostics.Process.Start(psi);
        return true;
    }

    /// <summary>書いたものを 2 か所へ送る（標準出力と、画面に渡す要約）。</summary>
    private sealed class TeeWriter(TextWriter a, TextWriter b) : TextWriter
    {
        public override System.Text.Encoding Encoding => a.Encoding;
        public override void Write(char value) { a.Write(value); b.Write(value); }
        public override void Write(string? value) { a.Write(value); b.Write(value); }
        public override void WriteLine(string? value) { a.WriteLine(value); b.WriteLine(value); }
        public override void Flush() { a.Flush(); b.Flush(); }
    }

    /// <summary>照合と反映で共通の、ファイルの形のオプション。</summary>
    public sealed class FormatOptions
    {
        public FileEncoding? OldEncoding, NewEncoding;
        public byte? Delimiter;
        public bool Quotes = true;

        /// <summary>a が形のオプションなら読んで true。</summary>
        public bool TryParse(string a, Func<string> next)
        {
            switch (a)
            {
                case "-enc": OldEncoding = NewEncoding = TextEncodings.Parse(next()); return true;
                case "-enc-old": OldEncoding = TextEncodings.Parse(next()); return true;
                case "-enc-new": NewEncoding = TextEncodings.Parse(next()); return true;
                case "-d":
                    Delimiter = next() switch
                    {
                        "auto" => null,
                        "tab" or "\\t" or "\t" => (byte)'\t',
                        "," or "comma" => (byte)',',
                        ";" => (byte)';',
                        "|" => (byte)'|',
                        string x => throw new ArgumentException("-d は auto・,・tab・;・| のどれか: " + x),
                    };
                    return true;
                case "-quote":
                    Quotes = next().ToLowerInvariant() switch
                    {
                        "on" or "yes" => true,
                        "off" or "no" or "none" => false,
                        string x => throw new ArgumentException("-quote は on か off: " + x),
                    };
                    return true;
                default: return false;
            }
        }
    }

    internal static long ParseSize(string s)
    {
        string t = s.Trim().ToUpperInvariant();
        long mul = 1;
        if (t.EndsWith("GB")) { mul = 1L << 30; t = t[..^2]; }
        else if (t.EndsWith("MB")) { mul = 1L << 20; t = t[..^2]; }
        else if (t.EndsWith("KB")) { mul = 1L << 10; t = t[..^2]; }
        else if (t.EndsWith('G')) { mul = 1L << 30; t = t[..^1]; }
        else if (t.EndsWith('M')) { mul = 1L << 20; t = t[..^1]; }
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v <= 0)
            throw new ArgumentException("大きさは 4GB・512MB のように: " + s);
        return (long)(v * mul);
    }

    /// <summary>版数（Directory.Build.props の InformationalVersion）。</summary>
    public static string Version => typeof(Program).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "?";

    /// <summary>ビルド番号（Directory.Build.props の BuildNumber＝コンパイル日時 yy.MM.dd.HH）。</summary>
    public static string BuildNumber => typeof(Program).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(m => m.Key == "BuildNumber")?.Value ?? "?";

    internal static string Mb(long b) => (b / 1048576.0).ToString("F0", CultureInfo.InvariantCulture) + " MB";

    internal static string J(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
    internal static string F(double d) => d.ToString("F3", CultureInfo.InvariantCulture);
    internal static string L(IEnumerable<string> xs) => "[" + string.Join(",", xs.Select(J)) + "]";
}

/// <summary>比べるときのオプション（すべての比べ方で共通に読む）。</summary>
public sealed class CliArgs
{
    public readonly List<string> Positional = new();
    public readonly List<string> Keys = new();
    public readonly List<string> IgnoreFiles = new();
    public readonly Program.FormatOptions Format = new();
    /// <summary>表: 比べない列・比べる列だけ・数として比べる列（-ignore・-only・-num）と許容差（-tol）。</summary>
    public readonly List<string> IgnoreColumns = new(), OnlyColumns = new(), NumericColumns = new();
    public decimal? Tolerance;
    /// <summary>テキスト: 比べない部分の式（-ignore-re）。</summary>
    public readonly List<string> IgnoreParts = new();
    public string? OutPath, JsonPath, HtmlPath, TempDir, DetailDir, Include, Exclude;
    public int Block = 32, Workers, Shards, Context = 3;
    public long Mem;
    public bool Dup = true, Serial, Quiet, ParseOnly, Help, Unordered, Raw;
    public bool IgnoreSpaceChange, IgnoreAllSpace, IgnoreCase, StrictEol;
    /// <summary>結果を画面用の置き場所に書く（-result）。-open なら一時フォルダ。</summary>
    public string? ResultDir;
    public bool Open;
    /// <summary>コマンドが埋める、画面に渡す結果（ResultDir があるときだけ）。</summary>
    internal ResultPackage? Result;

    internal ResultPackage NewResult(string mode, string? resultFile) => Result = new ResultPackage
    {
        Mode = mode,
        Old = Path.GetFullPath(Positional[0]),
        New = Path.GetFullPath(Positional[1]),
        ResultFile = resultFile == null ? null : Path.GetFullPath(resultFile),
        Keys = new List<string>(Keys),
        IgnoreSpaceChange = IgnoreSpaceChange,
        IgnoreAllSpace = IgnoreAllSpace,
        IgnoreCase = IgnoreCase,
        StrictEol = StrictEol,
        IgnoreColumns = new List<string>(IgnoreColumns),
        OnlyColumns = new List<string>(OnlyColumns),
        NumericColumns = new List<string>(NumericColumns),
        Tolerance = ToleranceText,
        IgnoreParts = new List<string>(IgnoreParts),
        Include = Include,
        Exclude = Exclude,
        IgnoreFiles = new List<string>(IgnoreFiles),
        Delimiter = Format.Delimiter switch { null => null, (byte)'\t' => "tab", byte d => ((char)d).ToString() },
        Quotes = Format.Quotes,
        OldEncoding = Format.OldEncoding?.ToString(),
        NewEncoding = Format.NewEncoding?.ToString(),
    };

    /// <summary>許容差を書いたままに近い形で（無ければ null）。</summary>
    public string? ToleranceText => Tolerance?.ToString(CultureInfo.InvariantCulture);

    /// <summary>比べない列・部分と許容差を、使えない比べ方で付けていないか。黙って無視すると「比べた」と誤解するので断る。</summary>
    internal void CheckRules(bool folders)
    {
        string? table = IgnoreColumns.Count > 0 ? "-ignore" : OnlyColumns.Count > 0 ? "-only" : NumericColumns.Count > 0 ? "-num" : Tolerance != null ? "-tol" : null;
        if (folders && (table ?? (IgnoreParts.Count > 0 ? "-ignore-re" : null)) is { } option)
            throw new ArgumentException($"{option} は、フォルダどうしの比較では使えません（ファイルを 1 組ずつ比べてください）");
        if (table != null && (Keys.Count == 0 || Unordered)) throw new ArgumentException($"{table} は、表の比較（-key 列名）で使います");
        if (IgnoreParts.Count > 0 && (Keys.Count > 0 || Unordered)) throw new ArgumentException("-ignore-re は、テキストの比較だけで使います（表の列を比べないときは -ignore 列名）");
        if (Tolerance != null && NumericColumns.Count == 0) throw new ArgumentException("-tol は、数として比べる列（-num 列名）と一緒に使います");
    }

    private static string[] Names(string list, string option) =>
        list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } names ? names
            : throw new ArgumentException($"{option} の後に列の名前が要ります");

    private static decimal ParseTolerance(string s) =>
        UwDiff.Core.Diff.DecimalValue.TryParse(System.Text.Encoding.UTF8.GetBytes(s), out decimal t) && t >= 0 ? t
            : throw new ArgumentException("-tol は 0 以上の数で書いてください（例 0.001）: " + s);

    public static CliArgs Parse(string[] args)
    {
        var c = new CliArgs();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} の後に値が要ります");
            int Int() => int.Parse(Next(), CultureInfo.InvariantCulture);
            if (c.Format.TryParse(a, Next)) continue;
            switch (a)
            {
                case "-key": c.Keys.AddRange(Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); break;
                case "-ignore": c.IgnoreColumns.AddRange(Names(Next(), a)); break;
                case "-only": c.OnlyColumns.AddRange(Names(Next(), a)); break;
                case "-num": c.NumericColumns.AddRange(Names(Next(), a)); break;
                case "-tol": c.Tolerance = ParseTolerance(Next()); break;
                case "-ignore-re": c.IgnoreParts.Add(Next()); break;
                case "-o": c.OutPath = Next(); break;
                case "-json": c.JsonPath = Next(); break;
                case "-html": c.HtmlPath = Next(); break;
                case "-mem": c.Mem = Program.ParseSize(Next()); break;
                case "-tmp": c.TempDir = Next(); break;
                case "-detail": c.DetailDir = Next(); break;
                case "-include": c.Include = Next(); break;
                case "-exclude": c.Exclude = Next(); break;
                case "--ignore-file" or "-ignore-file": c.IgnoreFiles.Add(Next()); break;
                case "-block": c.Block = Int(); break;
                case "-workers": c.Workers = Int(); break;
                case "-shards": c.Shards = Int(); break;
                case "-U": c.Context = Int(); break;
                case "-b": c.IgnoreSpaceChange = true; break;
                case "-w": c.IgnoreAllSpace = true; break;
                case "-i": c.IgnoreCase = true; break;
                case "-strict-eol": c.StrictEol = true; break;
                case "-unordered": c.Unordered = true; break;
                case "-raw": c.Raw = true; break;
                case "-result": c.ResultDir = Next(); break;
                case "-open": c.Open = true; break;
                case "-nodup": c.Dup = false; break;
                case "-serial": c.Serial = true; break;
                case "-q": c.Quiet = true; break;
                case "-parseonly": c.ParseOnly = true; break;
                case "-h" or "--help": c.Help = true; break;
                default:
                    if (a.StartsWith('-') && a.Length > 1) throw new ArgumentException("知らないオプション: " + a);
                    c.Positional.Add(a);
                    break;
            }
        }
        return c;
    }
}

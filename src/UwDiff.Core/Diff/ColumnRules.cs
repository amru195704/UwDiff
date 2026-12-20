using System.Globalization;

namespace UwDiff.Core.Diff;

/// <summary>
/// 表の比較で、どの列をどう比べるか（<c>-ignore</c>・<c>-only</c>・<c>-num</c>・<c>-tol</c>）。既定は、キー以外の列を全部、文字のまま比べる。
/// 列の指定はキー列と同じ（見出しの名前か、<c>#1</c> のような 1 始まりの列番号）。
/// </summary>
public sealed class ColumnRules
{
    /// <summary>比べない列。</summary>
    public IReadOnlyList<string> Ignore { get; init; } = [];
    /// <summary>この列だけを比べる（空なら全部）。</summary>
    public IReadOnlyList<string> Only { get; init; } = [];
    /// <summary>数として比べる列。</summary>
    public IReadOnlyList<string> Numeric { get; init; } = [];
    /// <summary>数として比べるとき、この差までは同じとみなす。</summary>
    public decimal Tolerance { get; init; }

    public bool IsDefault => Ignore.Count + Only.Count + Numeric.Count == 0;

    /// <summary>
    /// 見出しと照らして、列ごとの扱いを決める。無い列・キー列・食い違う指定は ArgumentException（黙って全部を比べない・比べ残さない）。
    /// </summary>
    /// <param name="known">この見出しに無くても誤りにしない指定（Excel で、ほかのシートにはある列）。</param>
    internal ColumnPlan Resolve(string[] oldHeader, string[] newHeader, IReadOnlyList<string> keyNames, Func<string, bool>? known = null)
    {
        if (Ignore.Count > 0 && Only.Count > 0) throw new ArgumentException("-ignore と -only は一緒に使えません（どちらか片方で指定してください）");
        HashSet<string> Names(IReadOnlyList<string> wanted, string option)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string w in wanted)
            {
                string? name = Find(oldHeader, w) ?? Find(newHeader, w);
                if (name == null)
                {
                    if (known?.Invoke(w) == true) continue;
                    throw new ArgumentException(NotFound(w, option, oldHeader, newHeader));
                }
                if (keyNames.Contains(name) && option != "-only") throw new ArgumentException($"{option}: 「{name}」はキー列なので指定できません");
                set.Add(name);
            }
            return set;
        }
        var ignore = Names(Ignore, "-ignore");
        var only = Names(Only, "-only");
        var numeric = Names(Numeric, "-num");
        bool Compared(string name) => Only.Count > 0 ? only.Contains(name) && !keyNames.Contains(name) : !ignore.Contains(name);
        foreach (string n in numeric)
            if (!Compared(n)) throw new ArgumentException($"-num: 「{n}」は比べない列なので、数として比べる指定はできません");
        return new ColumnPlan(Compared, numeric.Contains);
    }

    /// <summary>見出しの中の列の名前（無ければ null）。</summary>
    public static string? Find(string[] header, string wanted)
    {
        if (Array.IndexOf(header, wanted) >= 0) return wanted;
        return wanted.StartsWith('#') && int.TryParse(wanted.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int k) && k >= 1 && k <= header.Length
            ? header[k - 1] : null;
    }

    /// <summary>列が無いときの文。ファイルの名前を書いたと見える値には、除外の規則のファイルの指定（-ignore-file）を案内する。</summary>
    public static string NotFound(string wanted, string option, params string[][] headers)
    {
        string s = $"{option}: 列「{wanted}」が見出しにありません（見出し: {string.Join(", ", headers.SelectMany(h => h).Distinct())}）";
        bool file = option == "-ignore" && (wanted.Contains('/') || wanted.Contains('\\') || wanted.Contains('*') || wanted.StartsWith('.')
                                            || Path.GetExtension(wanted).Length > 1 || File.Exists(wanted));
        return file ? s + "。ファイルの除外は -ignore-file です" : s;
    }
}

/// <summary>見出しと照らして決めた、列ごとの扱い。</summary>
internal sealed record ColumnPlan(Func<string, bool> Compared, Func<string, bool> Numeric);

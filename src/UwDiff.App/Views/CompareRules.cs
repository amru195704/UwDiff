using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using UwDiff.Core;

namespace UwDiff.App.Views;

/// <summary>
/// 比べない列・数として比べる列と許容差（表）と、比べない部分（テキスト）を入れる欄。uvd の -ignore・-only・-num・-tol・-ignore-re になる。
/// 使えない比べ方のときは入力できなくし、その値は渡さない（残っていても効かない）。列は見出しの一覧から選べる。
/// </summary>
public sealed class CompareRules : WrapPanel
{
    /// <summary>列の指定の意味（0＝比べない列、1＝この列だけ比べる）。</summary>
    internal readonly ComboBox _mode = new() { MinWidth = 130 };
    internal readonly TextBox _columns = new() { Width = 200 };
    internal readonly Button _pickColumns = new();
    internal readonly TextBox _numeric = new() { Width = 170 };
    internal readonly Button _pickNumeric = new();
    internal readonly TextBox _tolerance = new() { Width = 110 };
    internal readonly TextBox _parts = new() { Width = 300 };
    private readonly Func<(string? Old, string? New)> _paths;
    private readonly Action<string, bool> _status;
    private bool _table, _text;

    /// <param name="paths">いま選んでいる旧・新（見出しを読む相手）。</param>
    /// <param name="status">状態の行に出す。</param>
    public CompareRules(Func<(string? Old, string? New)> paths, Action<string, bool> status)
    {
        _paths = paths;
        _status = status;
        Orientation = Orientation.Horizontal;
        Margin = new Thickness(8, 0, 8, 4);
        foreach (Control c in new Control[] { _mode, _columns, _pickColumns, _numeric, _pickNumeric, _tolerance, _parts })
        {
            c.Margin = new Thickness(6, 2);
            c.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetShowOnDisabled(c, true);
            Children.Add(c);
        }
        InputAssist.AddHistory(_columns, "columns");
        InputAssist.AddHistory(_numeric, "numeric");
        InputAssist.AddHistory(_tolerance, "tolerance");
        InputAssist.AddHistory(_parts, "parts");
        _pickColumns.Click += async (_, _) => await PickAsync(_pickColumns, _columns);
        _pickNumeric.Click += async (_, _) => await PickAsync(_pickNumeric, _numeric);
        Texts();
        Update(false, true);
    }

    /// <summary>比べた時に、使える欄の文字を覚える（使えない比べ方で入力できない欄は覚えない）。</summary>
    public void Remember()
    {
        foreach (var box in new[] { _columns, _numeric, _tolerance, _parts })
            if (box.IsEffectivelyEnabled) InputAssist.Remember(box);
    }

    /// <summary>文言を、いまの言語で入れ直す。</summary>
    public void Texts()
    {
        int sel = Math.Max(0, _mode.SelectedIndex);
        _mode.ItemsSource = new[] { Loc.T("RuleIgnore"), Loc.T("RuleOnly") };
        _mode.SelectedIndex = sel;
        _columns.PlaceholderText = Loc.T("RuleColumnsPlaceholder");
        _numeric.PlaceholderText = Loc.T("RuleNumericPlaceholder");
        _tolerance.PlaceholderText = Loc.T("RuleTolerancePlaceholder");
        _parts.PlaceholderText = Loc.T("RulePartsPlaceholder");
        _pickColumns.Content = _pickNumeric.Content = Loc.T("RulePick");
        Update(_table, _text);
    }

    /// <summary>今の比べ方（表・テキスト。フォルダや順番を問わない比較ならどちらも false）に合わせて、使える欄だけを開ける。</summary>
    public void Update(bool table, bool text)
    {
        _table = table;
        _text = text;
        foreach (var (c, tip) in new (Control, string)[]
                 {
                     (_mode, "TipRuleMode"), (_columns, "TipRuleColumns"), (_pickColumns, "TipRulePick"), (_numeric, "TipRuleNumeric"),
                     (_pickNumeric, "TipRulePick"), (_tolerance, "TipRuleTolerance"),
                 })
        {
            c.IsEnabled = table;
            ToolTip.SetTip(c, Loc.T(table ? tip : "TipRuleTableOnly"));
        }
        _parts.IsEnabled = text;
        ToolTip.SetTip(_parts, Loc.T(text ? "TipRuleParts" : "TipRuleTextOnly"));
    }

    /// <summary>今の比べ方で効く分だけを、uvd の指定にする。</summary>
    public List<string> Options()
    {
        var args = new List<string>();
        void Add(string option, TextBox box)
        {
            if (string.IsNullOrWhiteSpace(box.Text)) return;
            args.Add(option);
            args.Add(box.Text.Trim());
        }
        if (_table)
        {
            Add(_mode.SelectedIndex == 1 ? "-only" : "-ignore", _columns);
            Add("-num", _numeric);
            Add("-tol", _tolerance);
        }
        if (_text && !string.IsNullOrEmpty(_parts.Text)) args.AddRange(["-ignore-re", _parts.Text]);   // 式の前後の空白は式のうち
        return args;
    }

    /// <summary>開いた結果の比べ方を欄に写す（比べ直せるように）。</summary>
    public void Set(ResultPackage p)
    {
        _mode.SelectedIndex = p.OnlyColumns.Count > 0 ? 1 : 0;
        _columns.Text = string.Join(",", p.OnlyColumns.Count > 0 ? p.OnlyColumns : p.IgnoreColumns);
        _numeric.Text = string.Join(",", p.NumericColumns);
        _tolerance.Text = p.Tolerance ?? "";
        _parts.Text = p.IgnoreParts.Count == 1 ? p.IgnoreParts[0] : string.Join("|", p.IgnoreParts.Select(x => $"(?:{x})"));
    }

    /// <summary>最後に開いた見出しの一覧（試験用）。</summary>
    internal List<CheckBox> Choices { get; private set; } = new();

    /// <summary>旧・新の見出しを読んで一覧を出し、選んだ列を欄に入れる。</summary>
    internal async Task PickAsync(Button at, TextBox target)
    {
        var (oldPath, newPath) = _paths();
        if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath))
        {
            _status(Loc.T("NeedBoth"), true);
            return;
        }
        List<string> names;
        try { names = await Task.Run(() => TableHeadings.Read(oldPath.Trim(), newPath.Trim())); }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException or InvalidOperationException or NotSupportedException
                                       or UnauthorizedAccessException or UwView.Core.Documents.OfficeRejectedException)
        {
            _status(Loc.F("CannotRead", InputFile.ErrorText(ex)), true);
            return;
        }
        static List<string> Split(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        List<string> chosen = Split(target.Text);
        Choices = names.Select(n => new CheckBox { Content = new TextBlock { Text = n }, Tag = n, IsChecked = chosen.Contains(n), MinHeight = 24 }).ToList();
        foreach (CheckBox c in Choices)
            c.IsCheckedChanged += (_, _) =>
            {
                // 一覧に無い指定（列番号など手で書いた物）は残す
                var keep = Split(target.Text).Where(x => !names.Contains(x));
                target.Text = string.Join(",", Choices.Where(x => x.IsChecked == true).Select(x => (string)x.Tag!).Concat(keep));
            };
        var list = new StackPanel();
        list.Children.AddRange(Choices);
        new Flyout { Content = new ScrollViewer { MaxHeight = 360, Content = list, Padding = new Thickness(0, 0, 12, 0) } }.ShowAt(at);
    }

    /// <summary>結果のタブに出す、比べなかった列・部分の行（指定が無ければ出さない）。</summary>
    internal static void Note(TextBlock t, ResultPackage p)
    {
        t.Text = string.Join("\n", ResultRules.Lines(p, Loc.Ja));
        t.IsVisible = t.Text.Length > 0;
    }

    internal static TextBlock NoteBlock() => new()
    {
        TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 4), IsVisible = false, MaxLines = 6,
        FontWeight = Avalonia.Media.FontWeight.SemiBold,
    };
}

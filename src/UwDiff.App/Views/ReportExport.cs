using Avalonia.Controls;
using Avalonia.Platform.Storage;
using UwDiff.Core;
using UwDiff.Core.Report;

namespace UwDiff.App.Views;

/// <summary>［報告書を書き出す…］: 開いているタブの結果を 1 つの HTML にする（-html と同じ物。画面の言語で書く）。比べ直さない。</summary>
public sealed class ReportExport
{
    public Button Button { get; } = new();
    private readonly TabControl _tabs;
    private readonly Func<string> _tempDir;
    private readonly Action<string, bool> _status;
    private bool _busy;

    public ReportExport(TabControl tabs, Func<string> tempDir, Action<string, bool> status)
    {
        _tabs = tabs;
        _tempDir = tempDir;
        _status = status;
        tabs.SelectionChanged += (_, _) => Update();
        Button.Click += async (_, _) => await PickAsync();
        ToolTip.SetShowOnDisabled(Button, true);
        Texts();
        Update();
    }

    public void Texts()
    {
        Button.Content = Loc.T("ExportReport");
        ToolTip.SetTip(Button, Loc.T("TipExportReport"));
    }

    private ResultPackage? Current => (_tabs.SelectedItem as TabItem)?.Tag as ResultPackage;

    private void Update() => Button.IsEnabled = !_busy && Current != null;

    private async Task PickAsync()
    {
        if (Current is not { } pkg || TopLevel.GetTopLevel(_tabs) is not { } top) return;
        IStorageFile? file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("ExportReport"),
            SuggestedFileName = Loc.T("ReportName") + ".html",
            DefaultExtension = "html",
            FileTypeChoices = [new FilePickerFileType("HTML") { Patterns = ["*.html"] }],
        });
        if (file?.TryGetLocalPath() is { } path) await WriteAsync(pkg, path);
    }

    internal async Task WriteAsync(ResultPackage pkg, string path)
    {
        _busy = true;
        Update();
        _status(Loc.T("ReportWriting"), false);
        bool ja = Loc.Ja;
        try
        {
            await Task.Run(() =>
            {
                OutputGuard.Check(path, Loc.T("ExportReport"), pkg.Old, pkg.New, pkg.ResultFile);
                HtmlReport.Write(path, pkg, ja, _tempDir());
            });
            _status(Loc.F("ReportWritten", path), false);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or InvalidOperationException or NotSupportedException
                                   or UnauthorizedAccessException or UwView.Core.Documents.OfficeRejectedException)
        {
            _status(Loc.F("ReportFailed", InputFile.ErrorText(ex)), true);
        }
        finally
        {
            _busy = false;
            Update();
        }
    }
}

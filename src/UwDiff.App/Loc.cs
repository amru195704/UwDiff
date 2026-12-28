using System.Runtime.InteropServices;
using System.Text.Json;

namespace UwDiff.App;

/// <summary>
/// 画面の言語（日本語・英語）と文言。設定の窓で切り替えると Changed が鳴り、開いている窓・タブが文言を入れ替える。
/// 選んだ言語は設定ファイルに覚える。初めて起動したときは OS の言語に合わせる（日本語でなければ英語）。
/// CLI（uvd）の出力は日本語のまま（画面の状態欄にそのまま出すことがある）。
/// </summary>
public static class Loc
{
    public static bool Ja { get; private set; } = true;
    public static event Action? Changed;

    /// <summary>文言（日本語, 英語）。</summary>
    private static readonly Dictionary<string, (string Ja, string En)> S = new()
    {
        // メニュー
        ["AppAbout"] = ("UwDiff について", "About UwDiff"),
        ["AppSettings"] = ("設定…", "Settings…"),
        ["FileMenu"] = ("ファイル", "File"),
        ["OpenOld"] = ("旧を開く…", "Open Old…"),
        ["OpenNew"] = ("新を開く…", "Open New…"),
        ["CompareMenu"] = ("比べる", "Compare"),
        ["CmdMenu"] = ("コマンドライン…", "Command Line…"),
        ["OpenResult"] = ("結果を開く…", "Open Result…"),
        ["CloseTab"] = ("閉じる", "Close"),
        ["CloseAll"] = ("すべて閉じる", "Close All"),
        ["Quit"] = ("終了", "Quit"),
        ["HelpMenu"] = ("ヘルプ", "Help"),
        ["HelpHowTo"] = ("使い方", "How to Use"),
        ["HelpNews"] = ("最新情報", "What's New"),
        ["HelpSupport"] = ("お問い合わせ", "Contact"),
        ["HelpFeedback"] = ("改善提案", "Feedback"),
        ["TipFeedback"] = ("要望・不具合・その他を投稿ページに書きます（ブラウザで開きます）", "Send a request, bug report or other feedback on the web page (opens in your browser)"),
        ["CliCommandMenu"] = ("コマンドライン設定…", "Command Line Setup…"),
        // 上の欄
        ["Old"] = ("旧", "Old"),
        ["New"] = ("新", "New"),
        ["OldPlaceholder"] = ("旧（ファイルかフォルダ。ここへ落としてもよい）", "Old (file or folder; you can drop it here)"),
        ["NewPlaceholder"] = ("新", "New"),
        ["PickFile"] = ("ファイル…", "File…"),
        ["PickFolder"] = ("フォルダ…", "Folder…"),
        ["KeyPlaceholder"] = ("キー列（表として比べるとき。例: 点名,種別）", "Key columns (to compare as tables, e.g. ID,Type)"),
        ["IgnoreSpaceChange"] = ("空白の量を無視", "Ignore whitespace amount"),
        ["IgnoreAllSpace"] = ("空白をすべて無視", "Ignore all whitespace"),
        ["IgnoreCase"] = ("大文字・小文字を無視", "Ignore case"),
        ["Unordered"] = ("順番を問わない", "Ignore order"),
        ["Include"] = ("含める", "Include"),
        ["Exclude"] = ("除く", "Exclude"),
        ["IncludePlaceholder"] = ("例: **/*.csv,**/*.log", "e.g. **/*.csv,**/*.log"),
        ["ExcludePlaceholder"] = ("例: .git,*.tmp", "e.g. .git,*.tmp"),
        ["TipInclude"] = ("比べるファイル（uvf のファイルの指定と同じ書き方。-include）\n・区切りはカンマ（無ければ空白）\n・* ? はフォルダをまたがない、** は何段でも、{a,b} は a か b\n・*.csv は直下だけ、**/*.csv は下の階層も\n・空ならすべて", "Files to compare (same syntax as uvf file specifications; -include)\n- separate with commas (or spaces if there is no comma)\n- * and ? do not cross folders, ** spans any depth, {a,b} means a or b\n- *.csv = top folder only, **/*.csv = all subfolders too\n- empty = all files"),
        ["TipExclude"] = ("除くファイル・フォルダ（uvf の除外と同じ .gitignore の書き方。-exclude）\n・区切りはカンマ（無ければ空白）\n・/ が無ければどの深さの名前にも当たる（.git・*.tmp）\n・末尾の / はフォルダだけ、先頭の / は直下から、! で取り消し\n・フォルダに当たれば、その下をすべて除く", "Files / folders to skip (same .gitignore syntax as uvf exclusions; -exclude)\n- separate with commas (or spaces if there is no comma)\n- a pattern without / matches a name at any depth (.git, *.tmp)\n- trailing / = folders only, leading / = top folder, ! negates\n- a matching folder is skipped entirely"),
        ["TipFolderOnly"] = ("旧と新にフォルダを指定したときだけ使える", "Available only when both old and new are folders"),
        ["Compare"] = ("比べる", "Compare"),
        // 比べない列・部分と許容差
        ["RuleIgnore"] = ("比べない列", "Ignore columns"),
        ["RuleOnly"] = ("この列だけ比べる", "Only columns"),
        ["RuleColumnsPlaceholder"] = ("例: 更新日時,連番", "e.g. Updated,No"),
        ["RulePick"] = ("選ぶ…", "Pick…"),
        ["RuleNumericPlaceholder"] = ("数として比べる列", "Compare as numbers"),
        ["RuleTolerancePlaceholder"] = ("許容差 0.001", "Tolerance 0.001"),
        ["RulePartsPlaceholder"] = ("比べない部分（正規表現。例: \\d\\d:\\d\\d:\\d\\d）", "Ignore parts (regex, e.g. \\d\\d:\\d\\d:\\d\\d)"),
        ["TipRuleMode"] = ("右に書いた列を、比べないか、その列だけを比べるか（-ignore・-only）", "Ignore the columns on the right, or compare only those (-ignore / -only)"),
        ["TipRuleColumns"] = ("列の名前か #3 のような列番号。複数はカンマで。キー列は指定できない。比べなかった列は結果に必ず出る", "Column names or numbers such as #3, separated by commas. Key columns cannot be used. Columns that were not compared are always shown in the result"),
        ["TipRulePick"] = ("旧・新の見出しの一覧から選ぶ", "Pick from the headings of old and new"),
        ["TipRuleNumeric"] = ("数として比べる列（1.0 と 1.00 を同じとみなす。-num）。数として読めない値は文字のまま比べ、その数を出す", "Columns compared as numbers (1.0 equals 1.00; -num). Values that are not numbers are compared as text and counted"),
        ["TipRuleTolerance"] = ("数として比べる列で、この差までは同じとみなす（-tol。空なら 0）", "In the number columns, differences up to this are treated as equal (-tol; 0 if empty)"),
        ["TipRuleParts"] = ("行の中で、この正規表現に合う部分を比べない（時刻など。-ignore-re）。結果には元の文が出る", "Parts of a line matching this regular expression are not compared (times, for example; -ignore-re). The result shows the original text"),
        ["TipRuleTableOnly"] = ("キー列を入れて、表として比べるときだけ使える", "Available only when comparing tables by key columns"),
        ["TipRuleTextOnly"] = ("テキストとして比べるときだけ使える（キー列が空で、順番を問わない比較・フォルダでないとき）", "Available only when comparing as text (no key columns, not ignoring order, not folders)"),
        // ツールチップ
        ["TipOld"] = ("比べる元（旧）のファイルかフォルダ。窓へ 2 つ落とすと旧・新に入る", "The old file or folder. Drop two files on the window to fill both"),
        ["TipNew"] = ("比べる先（新）のファイルかフォルダ", "The new file or folder"),
        ["TipPickFile"] = ("ファイルを選ぶ（テキスト・CSV・TSV）", "Choose a file (text, CSV, TSV)"),
        ["TipPickFolder"] = ("フォルダを選ぶ（フォルダどうしを比べる）", "Choose a folder (compare two folders)"),
        ["TipKey"] = ("入れると表（CSV・TSV）としてキー列で照合する。行の順番が違ってもよい。複数はカンマで。空ならテキストとして比べる", "Compare as tables (CSV, TSV) by these key columns; row order may differ. Separate several with commas. Leave empty to compare as text"),
        ["TipIgnoreSpaceChange"] = ("テキスト: 続いた空白を 1 つとみなし、行頭・行末の空白を無視する（-b）", "Text: treat runs of spaces as one and ignore leading/trailing spaces (-b)"),
        ["TipIgnoreAllSpace"] = ("テキスト: 空白・タブをすべて無視する（-w）", "Text: ignore all spaces and tabs (-w)"),
        ["TipIgnoreCase"] = ("テキスト: 英字の大文字・小文字を区別しない（-i）", "Text: ignore ASCII case (-i)"),
        ["TipUnordered"] = ("行の順番を見ずに、増えた行・減った行だけを比べる（同じ行の数まで。-unordered）", "Compare which lines were added or removed, regardless of order (-unordered)"),
        ["TipCompare"] = ("旧と新を比べて、結果を新しいタブで開く", "Compare old and new and open the result in a new tab"),
        ["ExportReport"] = ("報告書を書き出す…", "Export report…"),
        ["TipExportReport"] = ("開いている結果を 1 つの HTML にする（比べた物・条件・件数・色分けした変更。変更は先頭の 10,000 件まで。フォルダの道は書かない。-html）", "Save the open result as one HTML file (what was compared, conditions, counts and colour-coded changes; up to the first 10,000 changes; folder paths are not written; -html)"),
        ["ReportName"] = ("比較の報告書", "comparison-report"),
        ["ReportWriting"] = ("報告書を書き出しています…", "Exporting the report…"),
        ["ReportWritten"] = ("報告書を書き出しました: {0}", "Report saved: {0}"),
        ["ReportFailed"] = ("報告書を書き出せませんでした: {0}", "Could not export the report: {0}"),
        ["TipCloseTab"] = ("このタブを閉じる", "Close this tab"),
        // テキストの結果
        ["PrevChange"] = ("◀ 前の変更", "◀ Previous"),
        ["NextChange"] = ("次の変更 ▶", "Next ▶"),
        ["ChangesOnly"] = ("変更の所だけ", "Changes only"),
        ["TipPrevChange"] = ("前の変更の所へ（Shift+F7）", "Go to the previous change (Shift+F7)"),
        ["TipNextChange"] = ("次の変更の所へ（F7）", "Go to the next change (F7)"),
        ["TipChangesOnly"] = ("同じ行が続く所を、前後 3 行だけ残して畳む", "Fold unchanged runs, keeping 3 lines of context"),
        ["Indexing"] = ("行の位置を調べています…", "Indexing lines…"),
        ["CannotRead"] = ("読めません: {0}", "Cannot read: {0}"),
        ["TextSame"] = ("同じ（{0:N0} 行）", "Same ({0:N0} lines)"),
        ["TextSummary"] = ("変更 {0:N0} か所・削除 {1:N0} 行・追加 {2:N0} 行（旧 {3:N0} 行／新 {4:N0} 行）", "{0:N0} change(s), {1:N0} deleted, {2:N0} added (old {3:N0} lines / new {4:N0} lines)"),
        ["FoldRow"] = ("…… 同じ行 {0:N0} 行 ……", "…… {0:N0} unchanged lines ……"),
        ["LongLine"] = (" …（長い行の残りは省略）", " … (rest of the long line omitted)"),
        // 表の結果
        ["Kind"] = ("区分", "Kind"),
        ["All"] = ("すべて", "All"),
        ["Added"] = ("追加", "Added"),
        ["Deleted"] = ("削除", "Deleted"),
        ["Changed"] = ("変更", "Changed"),
        ["SearchPlaceholder"] = ("キー・値で探す（Enter）", "Search keys / values (Enter)"),
        ["TakeAll"] = ("すべて採る", "Take All"),
        ["TakeNone"] = ("すべて外す", "Take None"),
        ["Apply"] = ("採った変更を反映…", "Apply Taken Changes…"),
        ["Take"] = ("採る", "Take"),
        ["TipKind"] = ("区分で絞り込む", "Filter by kind"),
        ["TipSearch"] = ("キーや値に、この文字を含む行だけを出す（Enter で探す）", "Show only rows whose keys or values contain this text (press Enter)"),
        ["TipTakeAll"] = ("表示している行をすべて採る", "Take all rows shown"),
        ["TipTakeNone"] = ("表示している行をすべて外す", "Untake all rows shown"),
        ["TipApply"] = ("採った変更だけを旧に当てた新しいファイルを書き出す（元のファイルは変えない。旧の文字コード・区切り・改行を保つ）", "Write a new file = old file with only the taken changes applied (originals are not modified; encoding, delimiter and line endings are kept)"),
        ["TipApplyDisabled"] = ("Excel のシート・順番を問わない比較は、差分の一覧まで（反映はできない）", "Excel sheets and order-independent results can be listed but not applied"),
        ["TipTakeRow"] = ("この変更を採る（反映する）", "Take (apply) this change"),
        ["Reading"] = ("読んでいます…", "Reading…"),
        ["TableSummary"] = ("追加 {0:N0}・削除 {1:N0}・変更 {2:N0} セル／表示 {3:N0}・採る {4:N0}", "{0:N0} added, {1:N0} deleted, {2:N0} changed cells / {3:N0} shown, {4:N0} taken"),
        ["TableSummaryOnly"] = ("追加 {0:N0}・削除 {1:N0}・変更 {2:N0} セル／表示 {3:N0}", "{0:N0} added, {1:N0} deleted, {2:N0} changed cells / {3:N0} shown"),
        ["SaveApplied"] = ("反映したファイルの保存先", "Save the applied file as"),
        ["AppliedSuffix"] = ("_反映", "_applied"),
        ["Applied"] = ("反映しました: {0}", "Applied: {0}"),
        ["AppliedPartly"] = ("反映しました（反映しなかったものがあります）: {0}\n{1}", "Applied (some changes were not applied): {0}\n{1}"),
        ["ApplyFailed"] = ("反映できません: {0}", "Could not apply: {0}"),
        // フォルダの結果
        ["DiffsOnly"] = ("違いだけ", "Differences"),
        ["Different"] = ("違う", "Different"),
        ["OnlyOld"] = ("旧だけ", "Only old"),
        ["OnlyNew"] = ("新だけ", "Only new"),
        ["Same"] = ("同じ", "Same"),
        ["SettingsSaveFailed"] = ("設定を保存できませんでした（{0}：{1}）。変えた設定はこの起動の間だけ効きます。設定ファイルとフォルダを読み書きできるかを確かめてください。",
                                  "Could not save the settings ({0}): {1}. Your changes apply only until you quit. Check that the settings file and its folder can be read and written."),
        ["SettingsNoFolder"] = ("設定の置き場所が決められないので、設定を保存できません。変えた設定はこの起動の間だけ効きます。環境変数 HOME を絶対パスで設定してください。",
                                "The settings cannot be saved because their folder could not be determined. Your changes apply only until you quit. Set the HOME environment variable to an absolute path."),
        ["SettingsCorruptKept"] = ("設定ファイルが壊れていて読めなかったので、既定の設定で始めました（{0}）。元のファイルは {1} に残しました。",
                                   "The settings file could not be read because it was damaged, so default settings were used ({0}). The original file was kept as {1}."),
        ["Path"] = ("パス", "Path"),
        ["OldSize"] = ("旧の大きさ", "Old size"),
        ["NewSize"] = ("新の大きさ", "New size"),
        ["OldTime"] = ("旧の更新日時", "Old modified"),
        ["NewTime"] = ("新の更新日時", "New modified"),
        ["FolderHint"] = ("（「違う」の行をダブルクリックで差分を開く）", "(double-click a \"Different\" row to open its diff)"),
        ["FolderSummaryNotComparable"] = ("{0}・比べられない {1:N0}", "{0}, {1:N0} not comparable"),
        ["FolderSummary"] = ("旧だけ {0:N0}・新だけ {1:N0}・違う {2:N0}・同じ {3:N0}", "{0:N0} only old, {1:N0} only new, {2:N0} different, {3:N0} same"),
        ["TipFolderKind"] = ("区分で絞り込む（既定は違いだけ）", "Filter by kind (default: differences only)"),
        // 状態・知らせ
        ["NeedBoth"] = ("旧と新を選んでください", "Choose both old and new"),
        ["Comparing"] = ("比べています…", "Comparing…"),
        ["CannotCompare"] = ("比べられません: {0}", "Cannot compare: {0}"),
        ["CannotLoadResult"] = ("結果を読めません: {0}", "Cannot read the result: {0}"),
        ["ResultOpened"] = ("{0} を開きました", "Opened {0}"),
        ["OpenResultTitle"] = ("結果の置き場所（uvd -result・-open が書いたフォルダ）", "Result folder (written by uvd -result / -open)"),
        ["Ok"] = ("OK", "OK"),
        ["Cancel"] = ("やめる", "Cancel"),
        ["Close"] = ("閉じる", "Close"),
        // 設定
        ["SettingsTitle"] = ("設定", "Settings"),
        ["Language"] = ("言語", "Language"),
        ["LangJa"] = ("日本語", "日本語 (Japanese)"),
        ["LangEn"] = ("English", "English"),
        ["TipLanguage"] = ("画面の言語を切り替える（CLI の出力は日本語のまま）", "Switch the display language (CLI output stays Japanese)"),
        // について
        ["AboutText"] = ("CSV・テキストを、どんな文字コード・OS でも、多数・巨大でも高速に比べる無料の道具。", "A free tool that compares many and huge CSV and text files fast — any encoding, any OS."),
        ["License"] = ("ライセンス", "License"),
        ["AboutNews"] = ("最新情報（ダウンロード）", "What's new (downloads)"),
        ["AboutHowTo"] = ("使い方（操作マニュアル）", "How to use (user manual)"),
        ["TipLangBox"] = ("画面の言語（日本語・English）。設定… でも切り替えられる", "Display language (Japanese / English). Also in Settings…"),
        // 支援の案内（帯）。文は宣伝部 UwDiff宣伝課の文案 A-1〜A-5（GeoMediaHub/2-ops/reports/2026-11/2026-11-12-UwDiff_支援の案内_文案.md）。
        // Pro へのリンクは出さない（2026-10-24 の決定）。金額は書かない
        ["SupportTitle"] = ("UwDiff をお使いいただき、ありがとうございます", "Thanks for using UwDiff"),
        ["SupportBody1"] = ("UwDiff は、個人での利用と社内業務での利用なら今後も無料です。", "UwDiff stays free for personal use and internal business use."),
        ["SupportBody2"] = ("支援は、3 つの OS（Windows・macOS・Linux）での試験、試験に使う大きなデータ、配布の費用に使います。", "Support pays for testing on three OSes (Windows, macOS, Linux), the large test data, and distribution."),
        ["SupportBody3"] = ("お金でなくても、うまく比べられなかったファイルの報告や、手元の大きなファイルで測った結果が助かります →", "Not money? Reports of files it did not compare well, and measurements from your own large files, help too →"),
        ["SupportReport"] = ("報告する", "Report"),
        ["SupportSeasonTitle"] = ("今年もお使いいただき、ありがとうございました", "Thank you for using UwDiff this year"),
        ["SupportSeasonBody1"] = ("UwDiff は、個人での利用と社内業務での利用なら来年も無料です。今年直したことを uvp のブログにまとめています。", "UwDiff stays free for personal and internal business use next year too. We've summarized this year's changes on the uvp blog."),
        ["SupportDonate"] = ("支援する（GitHub Sponsors）", "Support (GitHub Sponsors)"),
        ["SupportLater"] = ("後で", "Later"),
        ["SupportNever"] = ("もう表示しない", "Don't show again"),
        ["TipSupportLater"] = ("90 日後にもう一度だけ表示します", "We'll show this once more in 90 days."),
        ["SupportSetting"] = ("支援の案内を表示しない", "Don't show support messages"),
        ["SupportSettingNote"] = ("1 か月ほどお使いいただいた後と年末に、画面の上に支援の案内を表示します（間は 90 日以上あけます）。使った日数はこのパソコンの中だけで数え、外部には送りません。", "After about a month of use, and at the end of the year, UwDiff shows a support message at the top of the window (at least 90 days apart). Days of use are counted only on this computer and are never sent anywhere."),
        // コマンドライン
        ["CmdTitle"] = ("コマンドライン（uvd）", "Command Line (uvd)"),
        ["CmdHelp"] = ("uvd に渡す引数を入れて「実行」。比べた結果は新しいタブで開く（uvd -open と同じ）。例: 旧.csv 新.csv -key 点名", "Enter the arguments for uvd and click Run. Comparison results open in a new tab (same as uvd -open). e.g. old.csv new.csv -key ID"),
        ["Run"] = ("実行", "Run"),
        ["TipRun"] = ("uvd を実行する（Enter）", "Run uvd (Enter)"),
        ["TipCmdArgs"] = ("uvd の引数（先頭の uvd は無くてもよい）。空白を含むパスは \" で囲む", "Arguments for uvd (the leading \"uvd\" is optional). Quote paths with spaces"),
        ["CmdHelpButton"] = ("オプション一覧", "Options"),
        ["TipCmdHelpButton"] = ("uvd -h の出力を見る", "Show the output of uvd -h"),
        // コマンドライン設定
        ["CliMissing"] = ("この版には uvd が入っていません。配布版（dmg / zip / tar.gz）のアプリで実行してください。", "This build does not include uvd. Run this from the released app (dmg / zip / tar.gz)."),
        ["CliNotInPlace"] = ("ディスクイメージ（dmg）から直接起動しています。\nアプリを「アプリケーション」フォルダへ移し、そこから起動してからもう一度実行してください。", "The app is running directly from the disk image (dmg).\nMove it to the Applications folder, launch it from there, and try again."),
        ["CliInstalled"] = ("uvd はコマンドラインで使えます。\n\n{0}\n\nアプリを入れ替えたあとなどは「登録し直す」を選んでください。\n使うのをやめるときは「解除する」を選んでください。", "uvd is available on the command line.\n\n{0}\n\nAfter replacing the app, choose \"Re-install\". To stop using it, choose \"Remove\"."),
        ["CliReinstall"] = ("登録し直す", "Re-install"),
        ["CliRemove"] = ("解除する", "Remove"),
        ["CliOther"] = ("uvd は既に別の場所で登録されています:\n  {0}\n\nこのアプリの uvd に置き換えますか？\n\n{1}", "uvd is already registered from another place:\n  {0}\n\nReplace it with this app's uvd?\n\n{1}"),
        ["CliReplace"] = ("置き換える", "Replace"),
        ["CliAsk"] = ("コンソールで uvd と打つだけで使えるようにします。\n\n{0}", "Make uvd available by name in a terminal.\n\n{0}"),
        ["CliDoInstall"] = ("使えるようにする", "Install"),
        ["CliPlanWin"] = ("ユーザーの環境変数 PATH に次のフォルダを追加します（管理者権限は要りません）:\n  {0}", "This adds the following folder to your user PATH (no administrator rights needed):\n  {0}"),
        ["CliPlanLink"] = ("次のリンクを作ります:\n  {0} → {1}\n\n管理者のパスワードを聞かれることがあります。", "This creates the link:\n  {0} → {1}\n\nYou may be asked for an administrator password."),
        ["CliFailed"] = ("できませんでした。\n{0}", "Failed.\n{0}"),
        ["CliRemoved"] = ("uvd の登録を解除しました。", "Removed uvd."),
        ["CliDone"] = ("uvd を使えるようにしました（{0}）。\n新しく開いたターミナルから使えます。\n\n  uvd -open\n  uvd 旧 新 -open\n  uvd 旧.csv 新.csv -key 点名 -o 差分.csv", "uvd is installed ({0}).\nOpen a new terminal window to use it.\n\n  uvd -open\n  uvd old new -open\n  uvd old.csv new.csv -key ID -o diff.csv"),
    };

    public static string T(string key) => S.TryGetValue(key, out var v) ? (Ja ? v.Ja : v.En) : key;
    public static string F(string key, params object?[] args) => string.Format(System.Globalization.CultureInfo.InvariantCulture, T(key), args);

    /// <summary>差分・一覧の区分（データは日本語）を、いまの言語の表示に。</summary>
    public static string Kind(string kind) => Ja ? kind : kind switch
    {
        "追加" => "Added",
        "削除" => "Deleted",
        "変更" => "Changed",
        "旧だけ" => "Only old",
        "新だけ" => "Only new",
        "違う" => "Different",
        "同じ" => "Same",
        "比べられない" => "Not comparable",
        _ => kind,
    };

    public static void Set(bool ja)
    {
        if (Ja == ja) return;
        Ja = ja;
        Save();
        Changed?.Invoke();
    }

    // ---- 設定ファイル ----
    /// <summary>settings.json の中身。言語は自分で選んだときだけ書く（選ぶまでは OS の言語に合わせ続ける）。</summary>
    private sealed class Settings
    {
        public string? Language { get; set; }
        /// <summary>支援の案内（帯）の記録。手元だけで持ち、外部へは送らない（UwView と同じ名前）。</summary>
        public SupportPromptState SupportBanner { get; set; } = new();
    }

    private static Settings _settings = new();

    /// <summary>支援の案内の記録（変えたら <see cref="SaveSettings"/> で保存する）。</summary>
    public static SupportPromptState Support => _settings.SupportBanner ??= new();

    /// <summary>
    /// 設定のフォルダ。UWDIFF_SETTINGS があればそこ、無ければ OS の設定の置き場所の下の UwDiff。
    /// 置き場所が決まらない（HOME が相対パスなど）ときは null で、設定・以前の入力・端末番号・クラッシュの記録は保存しない。
    /// 前は、OS の置き場所がまだ無い（Linux で ~/.config が無いなど）と、起動したフォルダに UwDiff/settings.json を作っていた。
    /// </summary>
    public static string? SettingsFolder => Environment.GetEnvironmentVariable("UWDIFF_SETTINGS") is { Length: > 0 } d ? d : DefaultFolder();

    /// <summary>OS の置き場所の下の UwDiff（決まらなければ InvalidOperationException。試験で差し替える）。</summary>
    internal static Func<string> OsFolder = () => UwView.Core.AppDataLocation.Folder("UwDiff");

    private static string? DefaultFolder()
    {
        try { return OsFolder(); }
        catch (InvalidOperationException) { return null; }
    }

    private static string? SettingsFile => SettingsFolder is { } d ? Path.Combine(d, "settings.json") : null;

    /// <summary>起動時に一度: 覚えた言語、無ければ OS の言語。</summary>
    public static void Load()
    {
        UwView.Core.SmallFile.Japanese = () => Ja;   // 部品の誤りの文も画面の言語に合わせる（検査 -04 §10-6）
        UwDiff.Core.InputFile.Japanese = () => Ja;
        Views.InputAssist.Folder = () => SettingsFolder;   // 以前の入力は設定と同じフォルダに（input-history.json）
        Views.InputAssist.Japanese = () => Ja;
        Views.InputAssist.WatchLanguage = act => { Changed += act; return new Views.InputAssist.Unwatch(() => Changed -= act); };
        _settings = new Settings();
        PendingCorruptNotice = null;
        bool loaded = false;
        string? file = SettingsFile;
        try
        {
            if (file is not null && UwView.Core.SmallFile.CanRead(file) && JsonSerializer.Deserialize<Settings>(UwView.Core.SmallFile.ReadText(file)) is { } st)
            {
                _settings = st;
                loaded = true;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
        // 読めるのに中身を読めなかった（壊れた JSON・null・形が違う）設定は、次の保存の前に .corrupt-<日時> へ写して残す。
        // 前は既定で動き、次の保存で既定が元のファイルを上書きして、言語と支援の案内の記録が黙って消えた（外部からの指摘）。
        if (file is not null)
        {
            if (loaded) UwView.Core.SmallFile.ClearUnloadable(file);
            else if (UwView.Core.SmallFile.CanRead(file)) UwView.Core.SmallFile.MarkUnloadable(file);
        }
        _settings.SupportBanner ??= new();
        Ja = _settings.Language is { } l ? l == "ja" : OsIsJapanese();
    }

    private static void Save()
    {
        _settings.Language = Ja ? "ja" : "en";
        SaveSettings();
    }

    /// <summary>最後の保存で書けなかった理由（書けたら null）。変えた値はこの起動の間は残る（検査 -04 §10-1・指示-20261209-19）。</summary>
    public static string? LastSaveError { get; private set; }

    /// <summary>
    /// 保存に失敗するたびと、失敗の後で保存できたときに呼ぶ（画面は <see cref="LastSaveError"/> を見て、状態の行に出すか消す。
    /// 前は黙って失敗し、次の起動で元に戻っていた。検査 -20 B-2: 保存し直しても知らせが残った）。
    /// </summary>
    public static event Action? SaveStateChanged;

    /// <summary>
    /// 壊れていた設定ファイルを写して残した先（まだ画面で知らせていなければ）。画面は <see cref="TakeCorruptNotice"/> で 1 回だけ受け取る。
    /// </summary>
    public static string? PendingCorruptNotice { get; private set; }

    /// <summary>壊れた設定を残した知らせの文を 1 回だけ返す（無ければ null）。</summary>
    public static string? TakeCorruptNotice()
    {
        if (PendingCorruptNotice is not { } kept) return null;
        PendingCorruptNotice = null;
        return F("SettingsCorruptKept", SettingsFile ?? "", kept);
    }

    /// <summary>保存の失敗の知らせの文（どこに・なぜ）。</summary>
    public static string SaveFailedText => SettingsFile is { } file ? F("SettingsSaveFailed", file, LastSaveError ?? "") : T("SettingsNoFolder");

    /// <summary>設定ファイルを書く（言語と支援の案内の記録）。書けなくても止めない（失敗は <see cref="SaveStateChanged"/> で知らせる）。</summary>
    public static void SaveSettings()
    {
        if (SettingsFolder is not { } folder || SettingsFile is not { } file)
        {
            LastSaveError = T("SettingsNoFolder");   // 置き場所が決まらない。起動したフォルダには書かない
            SaveStateChanged?.Invoke();
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            // 書き切ってから置き換える。壊れた設定は書く前に <名前>.corrupt-<日時> へ元のバイトのまま写す。読めない物には書かない。
            if (UwView.Core.SmallFile.WriteJson(file, JsonSerializer.Serialize(_settings)) is { } kept)
            {
                PendingCorruptNotice = kept;
                SaveStateChanged?.Invoke();
            }
            if (LastSaveError is null) return;
            LastSaveError = null;
            SaveStateChanged?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastSaveError = UwView.Core.SmallFile.Reason(ex);
            SaveStateChanged?.Invoke();
        }
    }

    /// <summary>
    /// OS の言語が日本語か。InvariantGlobalization なので CultureInfo では分からない:
    /// mac は AppleLanguages、Windows は GetUserDefaultUILanguage、Linux は LANG などを見る。
    /// </summary>
    private static bool OsIsJapanese()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return (GetUserDefaultUILanguage() & 0x3FF) == 0x11;
            if (OperatingSystem.IsMacOS())
            {
                var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/defaults", "read -g AppleLanguages") { RedirectStandardOutput = true, UseShellExecute = false };
                using var p = System.Diagnostics.Process.Start(psi)!;
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(2000);
                // 先頭の言語（"(\n    \"ja-JP\",\n …"）
                int q = o.IndexOf('"');
                return q >= 0 && o.AsSpan(q + 1).StartsWith("ja");
            }
            string lang = Environment.GetEnvironmentVariable("LC_ALL") is { Length: > 0 } a ? a
                : Environment.GetEnvironmentVariable("LC_MESSAGES") is { Length: > 0 } m ? m
                : Environment.GetEnvironmentVariable("LANG") ?? "";
            return lang.StartsWith("ja", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or EntryPointNotFoundException or DllNotFoundException)
        {
            return true;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();
}

/// <summary>ヘルプのリンク先（使い方・最新情報・お問い合わせは UwView情報サイト、GitHub と書いた項目は GitHub。英語の画面では英語のページを開く）。</summary>
public static class Links
{
    public const string Repo = "https://github.com/amru195704/UwDiff";
    public const string Site = "https://uvp.y42u.net";
    public static string HowTo => Loc.Ja ? Site + "/uwdiff-manual/" : Site + "/en/uwdiff-manual-en/";
    public static string News => Loc.Ja ? Site + "/uwdiff-download/" : Site + "/en/uwdiff-download-en/";
    public static string Support => Loc.Ja ? Site + "/support/" : Site + "/en/support-en/";
    public static string RepoHome => Loc.Ja ? Repo : Repo + "/blob/main/README.en.md";
    public static string Profile => Loc.Ja ? "https://github.com/amru195704" : "https://github.com/amru195704/amru195704/blob/main/README.en.md";
    public static string LicenseFile => Loc.Ja ? Repo + "/blob/main/LICENSEjp.txt" : Repo + "/blob/main/LICENSE";

    /// <summary>試験用: ブラウザを開かずに URL を受け取る（null なら本当に開く）。</summary>
    internal static Action<string>? Override { get; set; }

    public static void Open(string url)
    {
        if (Override != null) { Override(url); return; }
        try
        {
            if (OperatingSystem.IsMacOS()) System.Diagnostics.Process.Start("open", url);
            else if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            else System.Diagnostics.Process.Start("xdg-open", url);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}

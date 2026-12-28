# UwView.Formats

[UwView](https://github.com/amru195704/UwView) の `UwView.Core`（無料版の公開部品）から、圧縮ファイル・Word・Excel・PDF の見分け（読む部品は入れない）、CLI をコマンドラインで使えるようにする設定（`Cli/CliCommandSetup.cs`）、ファイルの指定と除外の書き方（`Cli/Braces.cs`・`Cli/IgnoreRules.cs`。uvf と同じ書き方にするため）、設定の置き場所の決め方（`AppDataLocation.cs`）に要るファイルだけを写したもの。

- **ファイルは変えない**（直すときは UwView で直してから写し直す）。名前空間も `UwView.Core` のまま。
- 写した後に外すもの（`tools/sync_uwview.sh` が外す）: `OfficeDocumentFile.cs` の `UnsupportedText`（UwView Pro の案内。UwDiff では使わない）。
- UwDiff だけの直し（写し直すと消えるので、`git diff` で見て戻す）: `Documents/OfficeText.cs` の `OfficeReject.Unavailable` の断りの文（形式の名前を中身で言う）。
- 写し直し: `tools/sync_uwview.sh <UwView の作業ツリー>`
- ライセンス: UwView と同じ（UwDiff と同じ）。使っている外部のパッケージは無い

## 元

- リポジトリ: https://github.com/amru195704/UwView
- commit: `842ba4ef8cab74ca5cbaa97c7052855178eb43da`
- 写したファイル（`UwView.Core/` からの場所）:

  - `AppDataLocation.cs`
  - `Cli/Braces.cs`
  - `Cli/CliCommandSetup.cs`
  - `Cli/IgnoreRules.cs`
  - `CompressedFormats.cs`
  - `CompressedInput.cs`
  - `Crc32.cs`
  - `Documents/OfficeText.cs`
  - `FormatReaders.cs`
  - `LinkedFile.cs`
  - `OfficeDocumentFile.cs`
  - `SmallFile.cs`
  - `TextProbe.cs`
  - `ThreadBudget.cs`

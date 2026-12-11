*日本語 ｜ [English](#uwdiff-v203-english)*

## UwDiff v2.0.3

### 🛠 直したこと

- **設定ファイル（settings.json）が壊れていると、UwDiff が上書きし、元の中身が知らせもなく消えていました。** 書く前に、壊れたファイルを同じフォルダの `settings.json.corrupt-<日時>` に写して残します。窓で 1 回知らせます。値の種類が違う（数の所に文字がある など）ときも同じです。読めない設定ファイルには書きません。
- 設定（画面の言語）を保存できなかったとき、黙らずに画面の下の状態の行で知らせます。保存し直せたら消えます。
- フォルダを比べるとき、名前付きパイプ・デバイスへのリンクなど中身を読めない物があると、比較が返らないことがありました。待たずに「比べられない」として先へ進みます。
- フォルダ比較の区分の列が狭く、長い区分（「比べられない」など）が切れていました。区分の言葉に合わせた幅にし、比べられない物を灰色で出します。
- Windows で、`uvd` の出力を UTF-8（BOM なし）にそろえました。リダイレクトやパイプで受けたときに文字が化けません。

### 📥 インストール・ダウンロード

```bash
brew install --cask amru195704/uwdiff/uwdiff     # Mac（更新は brew upgrade --cask uwdiff）
scoop install uwdiff                             # Windows（更新は scoop update uwdiff）
sudo snap install uwdiff                         # Linux（更新は snap refresh uwdiff）
```

手で入れる場合は、このページの下の **Assets** から取ってください。Mac は dmg（Apple シリコン〈M1〜M4〉用の `arm64`・Intel 用の `x64`）、Windows は zip（`x64`・`arm64`）、Linux は tar.gz（`x86_64`・`aarch64`）です。.NET を別に入れる必要はありません。チェックサムは `SHA256SUMS-2.0.3.txt` にあります。

```
2b7a9a97e235145ba975c545c787c83c7399ac3fc4c32d63cd76f31040587246  UwDiff-2.0.3-linux-aarch64.tar.gz
d7b533049c84b99be1a728f13dc8d269f603e34e7e0acb24fa2c1d5d064c9071  UwDiff-2.0.3-linux-x86_64.tar.gz
8aab191c8c357b7c8dcd14664fd562630dc306dd4267868e324db46336280b20  UwDiff-2.0.3-mac-arm64.dmg
4834f641a1145e2863e62ec9bdacfec3c9e410542d6410dc626b694afe9a09e0  UwDiff-2.0.3-mac-x64.dmg
4dc1877cd33e23fcec8c1a68d3b82b5c25a2073302f5269d0c424e9744a08735  UwDiff-2.0.3-win-arm64.zip
624c21bc0e0ade4fbb492cd86d04141a7078a531614b7ee039615e40adfd0577  UwDiff-2.0.3-win-x64.zip
（2026-12-11 作成。macOS 版は署名・公証済み。ビルド番号はすべて 26.12.11.13（日本時間）です）
```

（前の版は v2.0.2 です → [v2.0.2](https://github.com/amru195704/UwDiff/releases/tag/v2.0.2)）

---

## UwDiff v2.0.3 (English)

*[日本語](#uwdiff-v203) ｜ English*

### 🛠 Fixes

- **When the settings file (settings.json) was broken, UwDiff wrote over it, and its contents were lost without a word.** Before writing, it now copies the broken file to `settings.json.corrupt-<time>` in the same folder and tells you once in the window. The same applies when a value has the wrong type (text where a number belongs, and so on). A settings file that cannot be read is not written to.
- When the settings (the screen language) cannot be saved, UwDiff now tells you in the status line at the bottom instead of failing silently. The message goes away once a later save succeeds.
- When comparing folders, an item whose contents cannot be read (a named pipe, a link to a device, and so on) could keep the comparison from returning. It is now marked "Not comparable" without waiting, and the comparison goes on.
- In the folder comparison, the category column was narrow and long categories (such as "Not comparable") were cut off. The column now fits the category words, and items that cannot be compared are shown in grey.
- On Windows, the output of `uvd` is now always UTF-8 (without BOM), so text is not garbled when you redirect or pipe it.

### 📥 Install / download

```bash
brew install --cask amru195704/uwdiff/uwdiff     # Mac (update: brew upgrade --cask uwdiff)
scoop install uwdiff                             # Windows (update: scoop update uwdiff)
sudo snap install uwdiff                         # Linux (update: snap refresh uwdiff)
```

To install by hand, get the files from **Assets** below: a dmg for the Mac (`arm64` for Apple silicon M1–M4, `x64` for Intel), a zip for Windows (`x64`, `arm64`) and a tar.gz for Linux (`x86_64`, `aarch64`). You do not need to install .NET separately. Checksums are in `SHA256SUMS-2.0.3.txt`.

```
2b7a9a97e235145ba975c545c787c83c7399ac3fc4c32d63cd76f31040587246  UwDiff-2.0.3-linux-aarch64.tar.gz
d7b533049c84b99be1a728f13dc8d269f603e34e7e0acb24fa2c1d5d064c9071  UwDiff-2.0.3-linux-x86_64.tar.gz
8aab191c8c357b7c8dcd14664fd562630dc306dd4267868e324db46336280b20  UwDiff-2.0.3-mac-arm64.dmg
4834f641a1145e2863e62ec9bdacfec3c9e410542d6410dc626b694afe9a09e0  UwDiff-2.0.3-mac-x64.dmg
4dc1877cd33e23fcec8c1a68d3b82b5c25a2073302f5269d0c424e9744a08735  UwDiff-2.0.3-win-arm64.zip
624c21bc0e0ade4fbb492cd86d04141a7078a531614b7ee039615e40adfd0577  UwDiff-2.0.3-win-x64.zip
(Built 2026-12-11. The macOS builds are signed and notarized. All build numbers are 26.12.11.13, Japan time.)
```

(The previous release is v2.0.2 → [v2.0.2](https://github.com/amru195704/UwDiff/releases/tag/v2.0.2))

---
**支援について**: UwDiff は、個人での利用と社内業務での利用なら今後も無料です。続いてほしいと思っていただけたら [GitHub Sponsors](https://github.com/sponsors/amru195704) からどうぞ（任意です）。うまく比べられなかったファイルの報告や、手元の大きなファイルで測った結果も助かります → [Issues](https://github.com/amru195704/UwDiff/issues)。

**Supporting UwDiff**: UwDiff stays free for personal use and internal business use. If you would like it to keep going, you can support it via [GitHub Sponsors](https://github.com/sponsors/amru195704) (optional). Reports of files it did not compare well, and measurements from your own large files, help too → [Issues](https://github.com/amru195704/UwDiff/issues).

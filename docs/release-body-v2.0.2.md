<!--
パス: UwDiff/docs/release-body-v2.0.2.md（GitHub Releases の本文。下書き・開発部 GeoApl開発課・2026-12-07・指示-20261207-03 の続き・オーナー指示「他の 3 製品も修正して」）
- 中身: 画面の無い所の -open の終了コード、画面用のライブラリが無いときの案内、Mac の「このアプリケーションで開く」。
- 配布物は 2026-12-07 に作った。SHA256・作成日・ビルド番号は入れてある。
- 書式は UwView の release-notes-v2.0.2.md に合わせた。文の仕上げ・英語の見直しは宣伝部 UwDiff宣伝課。
-->
*日本語 ｜ [English](#uwdiff-v202-english)*

## UwDiff v2.0.2

### 🛠 直したこと

- **画面の無い所（Linux で DISPLAY が無い）で `uvd -open` を実行すると、何も開かないまま、成功か比較の終了コードで終わっていました。** 比べる前に案内を出して、失敗（終了コード 2）で終わります。
- 画面用のライブラリ（libfontconfig など）が入っていない Linux のサーバーで UwDiff を起動すると、エラーの詳細を出して落ちていました。画面の無い所では `uvd` を使うよう案内して終わります。案内は画面の言語（日本語・英語）に合わせます。
- 英語の画面で、「コマンドライン」の窓の終了コードの表示のかっこを半角にしました。

### ✨ 足したこと

- **Mac の Finder の「このアプリケーションで開く」と `open -a UwDiff 旧 新` に対応しました。** 2 つ渡すと旧・新として比べます。1 つ渡すと、旧が空なら旧へ、そうでなければ新へ入れ、両方そろったら比べます。
- 比べる処理、`uvd` の出力は v2.0.1 と同じです。

### 📥 ダウンロード

```bash
brew install --cask amru195704/uwview/uwdiff     # Mac（更新は brew upgrade --cask uwdiff）
scoop install uwdiff                             # Windows（更新は scoop update uwdiff）
sudo snap install uwdiff                         # Linux（更新は snap refresh uwdiff）
```

手で入れる場合は、このページの下の **Assets** から取ってください。Mac は dmg（Apple シリコン〈M1〜M4〉用の `arm64`・Intel 用の `x64`）、Windows は zip（`x64`・`arm64`）、Linux は tar.gz（`x86_64`・`aarch64`）です。.NET を別に入れる必要はありません。チェックサムは `SHA256SUMS-2.0.2.txt` にあります。

```
39e69758604927ee69300d643389d5b3bfc143992166be040acd9b8ee68c211c  UwDiff-2.0.2-linux-aarch64.tar.gz
93380af6d806a88076c05634f72b5841fb4c773cd6130ffc7805b7a8f610b3ac  UwDiff-2.0.2-linux-x86_64.tar.gz
eada5edcdbcd0bb433717027f8a855286cdcdb1846be8d8f5b73291ea72e3e6d  UwDiff-2.0.2-mac-arm64.dmg
95a78a453ba7577f0899c994586708b87ba9d873a6a05a3c67d0507a325e0cec  UwDiff-2.0.2-mac-x64.dmg
775dd34e4ee67c5a85b03d9d6dce90c09bd075b4a865c1cf1f21884b249a56f8  UwDiff-2.0.2-win-arm64.zip
c688f09c9b9c71cfd66a48b9c3368f91d7c55067942035e79bf6e8324cd9aac4  UwDiff-2.0.2-win-x64.zip
（2026-12-07 作成。macOS 版は署名・公証済み。ビルド番号はすべて 26.12.07.19（日本時間）です）
```

（前の版は v2.0.1 “Fixed Star” です → [v2.0.1](https://github.com/amru195704/UwDiff/releases/tag/v2.0.1)）

---

## UwDiff v2.0.2 (English)

*[日本語](#uwdiff-v202) ｜ English*

### 🛠 Fixed

- **Running `uvd -open` where there is no screen (Linux without DISPLAY) ended with success or the comparison's exit code although nothing was opened.** It now prints a message before comparing and ends with failure (exit code 2).
- Starting UwDiff on a Linux server without the libraries the screen needs (libfontconfig and so on) crashed with an error dump. It now tells you to use `uvd` where there is no screen and exits. The message follows the display language (Japanese or English).
- In the English screen, the parentheses around the exit code in the Command Line window are now half-width.

### ✨ Added

- **"Open With" in Finder and `open -a UwDiff old new` now work on Mac.** Two files are compared as old and new. One file goes to Old if it is empty, otherwise to New, and the comparison runs once both are set.
- The comparison itself and the output of `uvd` are the same as in v2.0.1.

### 📥 Download

```bash
brew install --cask amru195704/uwview/uwdiff     # Mac (update: brew upgrade --cask uwdiff)
scoop install uwdiff                             # Windows (update: scoop update uwdiff)
sudo snap install uwdiff                         # Linux (update: snap refresh uwdiff)
```

To install by hand, get the files from **Assets** below: a dmg for the Mac (`arm64` for Apple silicon M1–M4, `x64` for Intel), a zip for Windows (`x64`, `arm64`), a tar.gz for Linux (`x86_64`, `aarch64`). No separate .NET installation is needed. Checksums are in `SHA256SUMS-2.0.2.txt`.

```
39e69758604927ee69300d643389d5b3bfc143992166be040acd9b8ee68c211c  UwDiff-2.0.2-linux-aarch64.tar.gz
93380af6d806a88076c05634f72b5841fb4c773cd6130ffc7805b7a8f610b3ac  UwDiff-2.0.2-linux-x86_64.tar.gz
eada5edcdbcd0bb433717027f8a855286cdcdb1846be8d8f5b73291ea72e3e6d  UwDiff-2.0.2-mac-arm64.dmg
95a78a453ba7577f0899c994586708b87ba9d873a6a05a3c67d0507a325e0cec  UwDiff-2.0.2-mac-x64.dmg
775dd34e4ee67c5a85b03d9d6dce90c09bd075b4a865c1cf1f21884b249a56f8  UwDiff-2.0.2-win-arm64.zip
c688f09c9b9c71cfd66a48b9c3368f91d7c55067942035e79bf6e8324cd9aac4  UwDiff-2.0.2-win-x64.zip
(Built 2026-12-07. The macOS builds are signed and notarized. All build numbers are 26.12.07.19, Japan time.)
```

(The previous release is v2.0.1 "Fixed Star" → [v2.0.1](https://github.com/amru195704/UwDiff/releases/tag/v2.0.1))

---
**支援について**: UwDiff は、個人での利用と社内業務での利用なら今後も無料です。続いてほしいと思っていただけたら [GitHub Sponsors](https://github.com/sponsors/amru195704) からどうぞ（任意です）。うまく比べられなかったファイルの報告や、手元の大きなファイルで測った結果も助かります → [Issues](https://github.com/amru195704/UwDiff/issues)。

**Supporting UwDiff**: UwDiff stays free for personal use and internal business use. If you would like it to keep going, you can support it via [GitHub Sponsors](https://github.com/sponsors/amru195704) (optional). Reports of files it did not compare well, and measurements from your own large files, help too → [Issues](https://github.com/amru195704/UwDiff/issues).

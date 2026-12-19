*日本語 ｜ [English](#uwdiff-v204-english)*

## UwDiff v2.0.4

### ⌨️ コマンド（uvd）

- `uvd --help` の最後に、詳しい使い方のページ（UwDiff の操作マニュアル）への案内を 1 行足しました。

### 📥 インストール・ダウンロード

```bash
brew install --cask amru195704/uwdiff/uwdiff     # Mac（更新は brew upgrade --cask uwdiff）
scoop install uwdiff                             # Windows（更新は scoop update uwdiff）
sudo snap install uwdiff                         # Linux（更新は snap refresh uwdiff）
```

手で入れる場合は、このページの下の **Assets** から取ってください。
- Mac は dmg です（Apple シリコン〈M1〜M4〉用の `arm64`・Intel 用の `x64`）。
- Windows は zip です（`x64`・`arm64`）。
- Linux は tar.gz です（`x86_64`・`aarch64`）。

.NET を別に入れる必要はありません。チェックサムは `SHA256SUMS-2.0.4.txt` にあります。

```
76cb4991dc4e6f753961e5cabf390267687d2de27fbb7ebfe9e2c624a2fa6a17  UwDiff-2.0.4-linux-aarch64.tar.gz
ea89afa6f424f0cd5da8f0203451d54bc6c4a30d2a2191ffa41b713ba9e97503  UwDiff-2.0.4-linux-x86_64.tar.gz
cab15ab7c15099c608e7fb72d33248e3219efc88c3e4a6f4f06ebf62ee5ccd31  UwDiff-2.0.4-mac-arm64.dmg
34b847faff326dac9534043a48aed2a9ac2696b1a713ac6907655d01f6372008  UwDiff-2.0.4-mac-x64.dmg
a3a13e7ae194b056f104ef2db92490faf146b017e732e5b928182b22c39420e4  UwDiff-2.0.4-win-arm64.zip
f4a2943cfed89f1d91b7aa6807bf44fa46a656f477fe2d705977497c9b1b0935  UwDiff-2.0.4-win-x64.zip
（2026-12-19 作成。macOS 版は署名・公証済み。ビルド番号はすべて 26.12.19.16（日本時間）です）
```

（前の版は v2.0.3 です → [v2.0.3](https://github.com/amru195704/UwDiff/releases/tag/v2.0.3)）

---

## UwDiff v2.0.4 (English)

*[日本語](#uwdiff-v204) ｜ English*

### ⌨️ Command line (uvd)

- `uvd --help` now ends with a line pointing to the detailed guide (the UwDiff manual).

### 📥 Install / download

```bash
brew install --cask amru195704/uwdiff/uwdiff     # Mac (update: brew upgrade --cask uwdiff)
scoop install uwdiff                             # Windows (update: scoop update uwdiff)
sudo snap install uwdiff                         # Linux (update: snap refresh uwdiff)
```

To install by hand, get the files from **Assets** below:
- a dmg for the Mac (`arm64` for Apple silicon M1–M4, `x64` for Intel)
- a zip for Windows (`x64`, `arm64`)
- a tar.gz for Linux (`x86_64`, `aarch64`)

You do not need to install .NET separately. Checksums are in `SHA256SUMS-2.0.4.txt`.

```
76cb4991dc4e6f753961e5cabf390267687d2de27fbb7ebfe9e2c624a2fa6a17  UwDiff-2.0.4-linux-aarch64.tar.gz
ea89afa6f424f0cd5da8f0203451d54bc6c4a30d2a2191ffa41b713ba9e97503  UwDiff-2.0.4-linux-x86_64.tar.gz
cab15ab7c15099c608e7fb72d33248e3219efc88c3e4a6f4f06ebf62ee5ccd31  UwDiff-2.0.4-mac-arm64.dmg
34b847faff326dac9534043a48aed2a9ac2696b1a713ac6907655d01f6372008  UwDiff-2.0.4-mac-x64.dmg
a3a13e7ae194b056f104ef2db92490faf146b017e732e5b928182b22c39420e4  UwDiff-2.0.4-win-arm64.zip
f4a2943cfed89f1d91b7aa6807bf44fa46a656f477fe2d705977497c9b1b0935  UwDiff-2.0.4-win-x64.zip
(Built 2026-12-19. The macOS builds are signed and notarized. All build numbers are 26.12.19.16, Japan time.)
```

(The previous release is v2.0.3 → [v2.0.3](https://github.com/amru195704/UwDiff/releases/tag/v2.0.3))

---
**支援について**: UwDiff は、個人での利用と社内業務での利用なら今後も無料です。続いてほしいと思っていただけたら [GitHub Sponsors](https://github.com/sponsors/amru195704) からどうぞ（任意です）。うまく比べられなかったファイルの報告や、手元の大きなファイルで測った結果も助かります → [Issues](https://github.com/amru195704/UwDiff/issues)。

**Supporting UwDiff**: UwDiff stays free for personal use and internal business use. If you would like it to keep going, you can support it via [GitHub Sponsors](https://github.com/sponsors/amru195704) (optional). Reports of files it did not compare well, and measurements from your own large files, help too → [Issues](https://github.com/amru195704/UwDiff/issues).

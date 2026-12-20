#!/bin/bash
# > パス: tools/test-mac-doctypes.sh
# mac の「このアプリケーションで開く」の宣言（tools/mac-doctypes.plist.in）の試験。アプリは作らない・起動しない。
#   tools/test-mac-doctypes.sh          宣言の中身を確かめる（どの OS でも。plutil が無ければ python3 で読む）
#   tools/test-mac-doctypes.sh --ls     mac だけ: 検査用の空のアプリを登録して、種類ごとに一覧に出るかを見る（終わったら登録を外す）
set -euo pipefail
cd "$(dirname "$0")/.."
IN=tools/mac-doctypes.plist.in
T="$(mktemp -d "${TMPDIR:-/tmp}/doctypes.XXXXXX")"
fail=0; ok() { echo "  ok  $1"; }; ng() { echo "  NG  $1"; fail=1; }
P="$T/Info.plist"
{ echo '<?xml version="1.0" encoding="UTF-8"?>'
  echo '<plist version="1.0"><dict>'
  echo '  <key>CFBundleName</key><string>DocTypesProbe</string>'
  echo "  <key>CFBundleIdentifier</key><string>${PROBE_ID:-net.y42u.probe.doctypes}</string>"
  echo '  <key>CFBundleExecutable</key><string>probe</string>'
  echo '  <key>CFBundlePackageType</key><string>APPL</string>'
  cat "$IN"
  echo '</dict></plist>'; } > "$P"
python3 - "$P" public.plain-text public.log public.comma-separated-values-text public.tab-separated-values-text public.xml public.json public.data public.folder <<'PY' || fail=1
import plistlib, sys
d = plistlib.load(open(sys.argv[1], 'rb'))
want = sys.argv[2:]
types = [t for e in d['CFBundleDocumentTypes'] for t in e['LSItemContentTypes']]
bad = 0
for w in want:
    if w not in types: print('  NG  宣言に無い:', w); bad = 1
# この版で比べない形式（圧縮・Word・Excel・PDF）は、名指ししない
for w in ('org.openxmlformats.spreadsheetml.sheet', 'org.openxmlformats.spreadsheetml.sheet.macroenabled', 'org.openxmlformats.wordprocessingml.document', 'org.openxmlformats.wordprocessingml.document.macroenabled', 'com.adobe.pdf', 'public.zip-archive', 'org.gnu.gnu-zip-archive', 'public.bzip2-archive', 'org.tukaani.xz-archive'):
    if w in types: print('  NG  比べない形式を宣言している:', w); bad = 1
for e in d['CFBundleDocumentTypes']:
    if e.get('LSHandlerRank') != 'Alternate': print('  NG  順位が Alternate でない:', e.get('CFBundleTypeName')); bad = 1
if len(types) != len(set(types)): print('  NG  同じ種類が 2 回ある'); bad = 1
named = [t for t in types if t not in ('public.data', 'public.folder')]
if not named: print('  NG  名指しの種類が無い（一覧に出ない）'); bad = 1
if not bad: print('  ok  宣言 %d 組・種類 %d 個・どれも Alternate' % (len(d['CFBundleDocumentTypes']), len(types)))
sys.exit(bad)
PY
if [ "${1:-}" = "--ls" ]; then
  [ "$(uname)" = Darwin ] || { echo "--ls は mac だけです" >&2; exit 2; }
  LSREG=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister
  APP="$T/DocTypesProbe.app"; mkdir -p "$APP/Contents/MacOS" "$T/f/dir"
  cp "$P" "$APP/Contents/Info.plist"
  printf '#!/bin/sh\nexit 0\n' > "$APP/Contents/MacOS/probe"; chmod +x "$APP/Contents/MacOS/probe"
  cat > "$T/apps.swift" <<'SW'
import Foundation
import AppKit
let probe = CommandLine.arguments[1]
for p in CommandLine.arguments.dropFirst(2) {
  let u = URL(fileURLWithPath: p)
  let hit = NSWorkspace.shared.urlsForApplications(toOpen: u).contains { $0.resolvingSymlinksInPath().path == probe }
  let def = NSWorkspace.shared.urlForApplication(toOpen: u)?.resolvingSymlinksInPath().path == probe
  print("\(u.lastPathComponent)\t\(hit ? "listed" : "-")\t\(def ? "DEFAULT" : "-")")
}
SW
  swiftc -O "$T/apps.swift" -o "$T/apps" 2>/dev/null
  for e in txt log csv tsv xml json md; do printf 'a,b\n' > "$T/f/s.$e"; done; printf 'a\n' > "$T/f/noext"
  "$LSREG" -f "$APP"
  trap '"$LSREG" -u "$APP" >/dev/null 2>&1 || true' EXIT
  REAL="$(cd "$APP" && pwd -P)"
  "$T/apps" "$REAL" "$T"/f/s.* "$T/f/noext" "$T/f/dir" > "$T/out.tsv"
  while IFS=$'\t' read -r name hit def; do
    [ "$hit" = listed ] && ok "一覧に出る: $name" || ng "一覧に出ない: $name"
    [ "$def" = "-" ] || ng "既定のアプリになっている: $name"
  done < "$T/out.tsv"
  "$LSREG" -u "$APP" >/dev/null 2>&1 || true; trap - EXIT
  "$T/apps" "$REAL" "$T/f/s.txt" | grep -q listed && ng "登録が外れていない" || ok "検査用の登録を外した"
fi
echo "作業フォルダ: ${T}（残しています）"
[ $fail = 0 ] && echo "PASS" || { echo "FAIL"; exit 1; }

# > パス: tools/foldercases.py
# フォルダ対フォルダ（旧だけ・新だけ・違う・同じの一覧、除く・含める指定、明細）と、読めない形式の断り方を、小さいデータで確かめる。
# 使い方: python3 -I tools/foldercases.py <uvd の実行ファイル> <作業フォルダ>
import csv, gzip, json, os, shutil, subprocess, sys, zipfile

UVD, WORK = sys.argv[1], sys.argv[2]
SELF = os.path.dirname(os.path.abspath(__file__))
CHECK = os.path.join(SELF, 'testdata', 'check_unified.py')
shutil.rmtree(WORK, ignore_errors=True)
os.makedirs(WORK)
results = []

def run(*args):
    return subprocess.run([UVD, *args, '-q'], capture_output=True, text=True)

def report(name, ok, msg=''):
    print(f'{"○" if ok else "×"} {name}' + (f': {msg}' if msg else ''))
    results.append(ok)

def check_unified(old_txt, new_txt, diff):
    p = subprocess.run([sys.executable, '-I', CHECK, old_txt, new_txt, diff], capture_output=True, text=True)
    return p.returncode == 0, p.stdout.strip()

# ---------- フォルダ ----------
A, B = f'{WORK}/dir_old', f'{WORK}/dir_new'
def put(root, rel, data):
    path = os.path.join(root, rel); os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, 'wb').write(data if isinstance(data, bytes) else data.encode('utf-8'))
for i in range(300):
    put(A, f'logs/{i // 50:02d}/app_{i:03d}.log', '\n'.join(f'{i} line {k}' for k in range(200)) + '\n')
    put(B, f'logs/{i // 50:02d}/app_{i:03d}.log', '\n'.join(f'{i} line {k}' + (' X' if i % 37 == 0 and k == 5 else '') for k in range(200)) + '\n')
put(A, 'same_size.txt', 'abcdef\n'); put(B, 'same_size.txt', 'abcxef\n')
put(A, 'only_old.txt', 'x'); put(B, 'sub/only_new.txt', 'y')
put(A, '.git/HEAD', 'ref'); put(B, '.git/HEAD', 'other')
put(A, 'skip.tmp', '1'); put(B, 'skip.tmp', '2')
put(A, 'table/points.csv', '点名,X\nP1,1\nP2,2\n'); put(B, 'table/points.csv', '点名,X\nP2,2.5\nP1,1\nP3,3\n')
p = run(A, B, '-exclude', '.git,*.tmp', '-o', f'{WORK}/folder.csv', '-json', f'{WORK}/folder.json', '-detail', f'{WORK}/detail', '-key', '点名')
want = {('違う', f'logs/{i // 50:02d}/app_{i:03d}.log') for i in range(300) if i % 37 == 0}
want |= {('違う', 'same_size.txt'), ('旧だけ', 'only_old.txt'), ('新だけ', 'sub/only_new.txt'), ('違う', 'table/points.csv')}
got = set()
if p.returncode in (0, 1):
    with open(f'{WORK}/folder.csv', encoding='utf-8', newline='') as f:
        r = csv.reader(f); next(r); allrows = list(r)
    got = {(x[0], x[1]) for x in allrows if x[0] != '同じ'}
    same = sum(1 for x in allrows if x[0] == '同じ')
j = json.load(open(f'{WORK}/folder.json', encoding='utf-8')) if p.returncode in (0, 1) else {}
ok = got == want and j.get('same') == 300 - len([i for i in range(300) if i % 37 == 0]) and p.returncode == 1
report('フォルダ（除く .git・*.tmp）', ok, f'違い {len(got)}/{len(want)}・同じ {j.get("same")}' if p.returncode in (0, 1) else p.stderr.strip())
# 明細: テキストは .diff（旧に当てると新になる）、-key のときの表は .csv
ok1, _ = check_unified(f'{A}/logs/00/app_037.log', f'{B}/logs/00/app_037.log', f'{WORK}/detail/logs/00/app_037.log.diff')
ok2 = os.path.exists(f'{WORK}/detail/table/points.csv.csv') and len(open(f'{WORK}/detail/table/points.csv.csv', encoding='utf-8').read().splitlines()) == 1 + 2
report('フォルダの明細（.diff と表の .csv）', ok1 and ok2 and j.get('detailed') == len([x for x in want if x[0] == '違う']))
p = run(A, B, '-include', '**/*.csv', '-o', f'{WORK}/folder_csv.csv')
rows_inc = list(csv.reader(open(f'{WORK}/folder_csv.csv', encoding='utf-8')))[1:] if p.returncode in (0, 1) else []
report('フォルダ（含める **/*.csv）', [(x[0], x[1]) for x in rows_inc] == [('違う', 'table/points.csv')])

# 含める・除くの書き方（uvf / uvp と同じ。含める＝ファイルの指定、除く＝.gitignore）
C, D = f'{WORK}/spec_old', f'{WORK}/spec_new'
for root in (C, D):
    for rel in ('a.csv', 'b.log', 'c.txt', 'sub/d.csv', 'sub/e.log', 'sub/deep/f.csv', 'build/g.csv', 'keep/build', 'my dir/h.csv', '.git/HEAD'):
        put(root, rel, root + rel)       # 旧と新で中身が違う（どれも「違う」になる）
def listed(*args):
    p = run(C, D, '-o', f'{WORK}/spec.csv', *args)
    if p.returncode not in (0, 1): return [f'終了コード {p.returncode} {p.stderr.strip()}']
    return sorted(x[1] for x in list(csv.reader(open(f'{WORK}/spec.csv', encoding='utf-8')))[1:] if x[0] != '同じ')
cases = [
    ('含める *.csv は直下だけ', ['-include', '*.csv'], ['a.csv']),
    ('含める **/*.csv は下の階層も', ['-include', '**/*.csv'], ['a.csv', 'build/g.csv', 'my dir/h.csv', 'sub/d.csv', 'sub/deep/f.csv']),
    ('含める {a,b}（*.{csv,log}）', ['-include', '*.{csv,log}'], ['a.csv', 'b.log']),
    ('含める 空白区切り', ['-include', '*.csv sub/*.log'], ['a.csv', 'sub/e.log']),
    ('含める カンマ区切り（空白を含む名前）', ['-include', 'my dir/*.csv,c.txt'], ['c.txt', 'my dir/h.csv']),
    ('含める ; 区切り（以前の書き方）', ['-include', '*.csv;*.txt'], ['a.csv', 'c.txt']),
    ('含める sub/** はフォルダの下すべて', ['-include', 'sub/**'], ['sub/d.csv', 'sub/deep/f.csv', 'sub/e.log']),
    ('除く 名前はどの深さにも（*.log）', ['-include', '**/*', '-exclude', '*.log,.git'], ['a.csv', 'build/g.csv', 'c.txt', 'keep/build', 'my dir/h.csv', 'sub/d.csv', 'sub/deep/f.csv']),
    ('除く 末尾 / はフォルダだけ（build/）', ['-exclude', 'build/,.git'], ['a.csv', 'b.log', 'c.txt', 'keep/build', 'my dir/h.csv', 'sub/d.csv', 'sub/deep/f.csv', 'sub/e.log']),
    ('除く 先頭 / は直下から（/sub/deep）', ['-exclude', '/sub/deep .git'], ['a.csv', 'b.log', 'build/g.csv', 'c.txt', 'keep/build', 'my dir/h.csv', 'sub/d.csv', 'sub/e.log']),
    ('除く ! で取り消し（*.csv を除くが a.csv は残す）', ['-exclude', '*.csv,!a.csv,.git'], ['a.csv', 'b.log', 'c.txt', 'keep/build', 'sub/e.log']),
]
for name, args, want in cases:
    got = listed(*args)
    report(f'フォルダの指定: {name}', got == want, '' if got == want else f'得た {got}')
ign = f'{WORK}/my.ignore'
open(ign, 'w', encoding='utf-8').write('# uvf の --ignore-file と同じ書き方\n*.log\nsub/\n.git\n')
got = listed('--ignore-file', ign)
want = ['a.csv', 'build/g.csv', 'c.txt', 'keep/build', 'my dir/h.csv']
report('フォルダの指定: --ignore-file（.gitignore の書き方のファイル）', got == want, '' if got == want else f'得た {got}')

# ---------- 読めない形式（圧縮・Word・PDF）----------
R, S = f'{WORK}/ref_old', f'{WORK}/ref_new'
def docx(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with zipfile.ZipFile(path, 'w') as z: z.writestr('word/document.xml', f'<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>')
for root, word in ((R, 'old'), (S, 'new')):
    docx(f'{root}/a.docx', word); docx(f'{root}/same.docx', 'same')
    put(root, 'b.log.gz', gzip.compress(word.encode(), mtime=0)); put(root, 'app.log.1', gzip.compress(word.encode(), mtime=0))
    with zipfile.ZipFile(f'{root}/z.zip', 'w') as z: z.writestr('a.txt', word)
    put(root, 'c.pdf', f'%PDF-1.7 {word}'); put(root, 'd.txt', word + '\n')
shutil.copyfile(f'{R}/same.docx', f'{S}/same.docx')
for name in ('a.docx', 'b.log.gz', 'app.log.1', 'c.pdf'):
    p = run(f'{R}/{name}', f'{S}/{name}')
    report(f'断る: {name}', p.returncode == 2 and name in p.stderr and 'UwVCmp' in p.stderr and 'このアプリでは' in p.stderr and p.stdout == '', p.stderr.strip())
p = run(f'{R}/z.zip', f'{S}/z.zip')
report('断る: z.zip（展開を案内し、ほかの製品は案内しない）', p.returncode == 2 and '展開してから' in p.stderr and 'UwVCmp' not in p.stderr and p.stdout == '', p.stderr.strip())
p = run(R, S, '-o', f'{WORK}/ref.csv', '-detail', f'{WORK}/ref_detail')
got = {(x[0], x[1]) for x in list(csv.reader(open(f'{WORK}/ref.csv', encoding='utf-8')))[1:]}
want = {('違う', n) for n in ('a.docx', 'b.log.gz', 'app.log.1', 'c.pdf', 'z.zip', 'd.txt')} | {('同じ', 'same.docx')}
report('フォルダでは同じ・違うを出す', p.returncode == 1 and got == want, str(got ^ want))
report('明細を作れない理由は日本語で出す', 'このアプリでは' in p.stderr and 'This app' not in p.stderr, p.stderr.strip())
report('明細は平文の分だけ', os.listdir(f'{WORK}/ref_detail') == ['d.txt.diff'], str(os.listdir(f'{WORK}/ref_detail')))
p = run('apply', f'{R}/d.txt', f'{S}/d.txt', f'{WORK}/ref.csv', '-o', f'{WORK}/applied.txt')
report('反映（apply）は断る', p.returncode == 2 and 'UwVCmp' in p.stderr and not os.path.exists(f'{WORK}/applied.txt'), p.stderr.strip())

print('すべて一致' if all(results) else '不一致あり')
sys.exit(0 if all(results) else 1)

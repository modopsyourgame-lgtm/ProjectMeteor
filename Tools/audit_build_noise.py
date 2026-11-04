#!/usr/bin/env python3
"""
`unity-run.ps1 -Mode build` 가 다시 쓴 Unity YAML 에셋(프리팹 · 씬)이 의미 있는 변경인지, fileID 재부여 · 문서 순서 변경 같은 소음인지 가른다.

방법: 파일을 문서(`--- !u!클래스 &fileID`)로 나눠 각 문서에 '경로 기반 이름'을 준다.
  - GameObject  : 부모 Transform 사슬의 (이름 # 형제 번호) 경로
  - 컴포넌트    : 소유 GameObject 경로 | 클래스 # 같은 클래스 안의 순번
  - 그 밖의 문서: 클래스 @ 같은 클래스 안의 파일 순서
그다음 같은 파일 안의 `{fileID: N}` 참조(guid 없는 것)를 그 이름으로 바꾸고, 문서를 이름순으로 정렬해 HEAD 의 같은 파일과 글자 단위로 견준다.
이름이 같은데 내용이 다르면 진짜 변경이다. 외부 참조(`guid:` 가 붙은 것)는 그대로 둔다.

사용: python Tools/audit_build_noise.py [--ref HEAD] [--json 결과.json] [파일 ...]
      파일을 안 주면 `git diff --name-only` 중 .prefab / .unity / .mat / .asset 을 모두 본다.
종료 코드: 0 = 전부 소음(또는 줄바꿈 차이뿐), 1 = 진짜 변경이 있다, 2 = 사용 오류.
"""
import json
import re
import subprocess
import sys

HEADER = re.compile(r'^--- !u!(\d+) &(-?\d+)( stripped)?\s*$')
REF = re.compile(r'\{fileID: (-?\d+)\}')
TRANSFORM_CLASSES = (4, 224)


def read_head(ref, path):
    out = subprocess.run(['git', 'show', '%s:%s' % (ref, path)], capture_output=True)
    if out.returncode != 0:
        return None
    return out.stdout.decode('utf-8-sig', errors='replace').replace('\r\n', '\n')


def split_documents(text):
    prologue, docs, current = [], [], None
    for line in text.split('\n'):
        match = HEADER.match(line)
        if match:
            current = {'cls': int(match.group(1)), 'id': match.group(2), 'stripped': bool(match.group(3)), 'lines': []}
            docs.append(current)
        elif current is None:
            prologue.append(line)
        else:
            current['lines'].append(line)
    return prologue, docs


def field(doc, name):
    prefix = '  %s: ' % name
    for line in doc['lines']:
        if line.startswith(prefix):
            return line[len(prefix):].strip()
    return None


def ref_of(value):
    match = REF.search(value or '')
    return match.group(1) if match else None


def list_refs(doc, name, item_prefix):
    """`  name:` 아래 `  - item_prefix{fileID: N}` 목록의 N 들."""
    refs, inside = [], False
    for line in doc['lines']:
        if line.startswith('  %s:' % name):
            inside = line.rstrip().endswith(':')
            continue
        if inside:
            if line.startswith('  - '):
                match = REF.search(line)
                if match:
                    refs.append(match.group(1))
            elif not line.startswith('    '):
                inside = False
    return refs


def canonical_names(docs):
    by_id = {d['id']: d for d in docs}
    names = {}
    # GameObject -> (부모 GameObject, 형제 번호) 를 Transform 으로 구한다.
    transform_of_go = {}
    for d in docs:
        if d['cls'] in TRANSFORM_CLASSES:
            go = ref_of(field(d, 'm_GameObject'))
            if go:
                transform_of_go[go] = d
    parent_of_transform = {}
    for d in docs:
        if d['cls'] in TRANSFORM_CLASSES:
            for index, child in enumerate(list_refs(d, 'm_Children', '')):
                parent_of_transform[child] = (d['id'], index)
    root_index = {}  # 씬의 최상위 Transform 순서 (SceneRoots.m_Roots)
    for d in docs:
        if d['cls'] == 1660057539:
            for index, root in enumerate(list_refs(d, 'm_Roots', '')):
                root_index[root] = index
    go_path = {}

    def path_of(go_id, depth=0):
        if go_id in go_path:
            return go_path[go_id]
        go = by_id.get(go_id)
        if go is None or depth > 64:
            return '?%s' % go_id
        name = (field(go, 'm_Name') or '').strip()
        transform = transform_of_go.get(go_id)
        parent_path, sibling = '', 0
        if transform is not None and transform['id'] in root_index:
            sibling = root_index[transform['id']]
        elif transform is not None and transform['id'] in parent_of_transform:
            parent_transform, sibling = parent_of_transform[transform['id']]
            parent_go = ref_of(field(by_id[parent_transform], 'm_GameObject')) if parent_transform in by_id else None
            parent_path = path_of(parent_go, depth + 1) if parent_go else ''
        go_path[go_id] = '%s/%s#%d' % (parent_path, name, sibling)
        return go_path[go_id]

    class_counter = {}
    for d in docs:
        if d['cls'] == 1:
            names[d['id']] = 'GO:' + path_of(d['id'])
    for d in docs:
        if d['cls'] == 1:
            continue
        go = ref_of(field(d, 'm_GameObject'))
        if go and go in by_id and by_id[go]['cls'] == 1:
            order = [c for c in list_refs(by_id[go], 'm_Component', '') if c in by_id and by_id[c]['cls'] == d['cls']]
            index = order.index(d['id']) if d['id'] in order else -1
            if index < 0:  # m_Component 에 없는 이상 문서
                key = (d['cls'], 'orphan')
                class_counter[key] = class_counter.get(key, 0) + 1
                names[d['id']] = 'ORPHAN:%d:%s#%d' % (d['cls'], path_of(go), class_counter[key])
            else:
                names[d['id']] = 'C:%s|%d#%d' % (path_of(go), d['cls'], index)
        else:
            class_counter[d['cls']] = class_counter.get(d['cls'], 0) + 1
            names[d['id']] = 'D:%d@%d' % (d['cls'], class_counter[d['cls']])
    return names


def canonicalize(text):
    prologue, docs = split_documents(text)
    names = canonical_names(docs)
    def swap(match):
        return '{fileID: %s}' % names[match.group(1)] if match.group(1) in names else match.group(0)

    groups = {}
    for d in docs:
        name = names[d['id']] + ('|stripped' if d['stripped'] else '')
        body = [REF.sub(swap, line) for line in d['lines']]  # 목록 순서(m_Component · m_Children)는 의미라서 그대로 둔다
        groups.setdefault(name, []).append('--- !u!%d &%s\n%s' % (d['cls'], names[d['id']], '\n'.join(body)))
    rendered = {}
    for name, texts in groups.items():
        if len(texts) == 1:
            rendered[name] = texts[0]
        else:  # 이름이 겹치는 문서(경로가 같은 형제 등)는 내용순으로 번호를 붙여 파일 안 순서와 무관하게 한다
            for index, text in enumerate(sorted(texts)):
                rendered['%s~%d' % (name, index)] = text
    return '\n'.join(prologue), rendered


def compare(path, ref):
    old_text = read_head(ref, path)
    try:
        new_text = open(path, 'rb').read().decode('utf-8-sig', errors='replace').replace('\r\n', '\n')
    except OSError:
        return {'path': path, 'status': 'missing-on-disk'}
    if old_text is None:
        return {'path': path, 'status': 'new-file'}
    if old_text == new_text:
        return {'path': path, 'status': 'identical'}
    if not (path.endswith('.prefab') or path.endswith('.unity')):
        old_norm, new_norm = [l.rstrip() for l in old_text.split('\n')], [l.rstrip() for l in new_text.split('\n')]
        return {'path': path, 'status': 'whitespace-only' if old_norm == new_norm else 'changed',
                'sample': [] if old_norm == new_norm else difference(old_norm, new_norm)}
    old_prologue, old_docs = canonicalize(old_text)
    new_prologue, new_docs = canonicalize(new_text)
    only_old = sorted(set(old_docs) - set(new_docs))
    only_new = sorted(set(new_docs) - set(old_docs))
    changed = sorted(k for k in set(old_docs) & set(new_docs) if old_docs[k] != new_docs[k])
    status = 'noise-only' if not (only_old or only_new or changed) and old_prologue == new_prologue else 'changed'
    sample = []
    for key in changed[:3]:
        sample.append({'doc': key, 'diff': difference(old_docs[key].split('\n'), new_docs[key].split('\n'))})
    return {'path': path, 'status': status, 'docs': len(old_docs), 'newDocs': len(new_docs), 'onlyOld': only_old[:5], 'onlyNew': only_new[:5],
            'changedDocs': len(changed), 'sample': sample}


def difference(a, b, limit=6):
    out = []
    for index in range(max(len(a), len(b))):
        x = a[index] if index < len(a) else '<none>'
        y = b[index] if index < len(b) else '<none>'
        if x != y:
            out.append('%d: %s  ->  %s' % (index, x, y))
            if len(out) >= limit:
                break
    return out


def main(argv):
    ref, json_path, files = 'HEAD', None, []
    index = 0
    while index < len(argv):
        if argv[index] == '--ref':
            ref = argv[index + 1]; index += 2
        elif argv[index] == '--json':
            json_path = argv[index + 1]; index += 2
        else:
            files.append(argv[index]); index += 1
    if not files:
        listed = subprocess.run(['git', 'diff', '--name-only', ref], capture_output=True, text=True).stdout.split('\n')
        files = [f for f in listed if f.endswith(('.prefab', '.unity', '.mat', '.asset'))]
    results = [compare(f, ref) for f in files]
    for r in results:
        extra = ''
        if r['status'] in ('noise-only', 'changed') and 'docs' in r:
            extra = ' docs=%d/%d changed=%d onlyOld=%d onlyNew=%d' % (r['docs'], r['newDocs'], r['changedDocs'], len(r['onlyOld']), len(r['onlyNew']))
        print('%-14s %s%s' % (r['status'], r['path'], extra))
        for s in r.get('sample', []):
            print('    ', s if isinstance(s, str) else s['doc'], '' if isinstance(s, str) else s['diff'])
        if r['status'] == 'changed':
            for k in r.get('onlyOld', []): print('     only in HEAD :', k)
            for k in r.get('onlyNew', []): print('     only on disk :', k)
    bad = [r for r in results if r['status'] in ('changed', 'missing-on-disk')]
    print('files=%d noise-or-identical=%d changed=%d' % (len(results), len(results) - len(bad), len(bad)))
    if json_path:
        json.dump(results, open(json_path, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))

"""Package sanitized open-source codebase and documentation. Run from any directory."""

import argparse
import os
from pathlib import Path
import tempfile
import zipfile


ROOT = Path(__file__).resolve().parents[1]
ROOT_TYPES = {'.py', '.ps1', '.cmd', '.md'}
ROOT_NAMES = {'roles.json', 'LICENSE', '.gitignore'}
INTERNAL_EXCLUDES = {'设计交接.md', 'docs/接口与复验.md'}
COMPONENT_TYPES = {
    '.antigravity-plugin': {'.json'},
    'android': {'.java', '.js', '.py', '.xml'},
    'assets': {'.ico', '.svg', '.png'},
    'docs': {'.md', '.png'},
    'qa': {'.py', '.cjs'},
    'sidecars': {'.mjs', '.json'},
    'tests': {'.py'},
    'tools': {'.py'},
    'web': {'.html', '.css', '.js', '.svg', '.png', '.webp', '.woff2'},
    'windows_native': {'.csproj', '.cs'},
}
OMIT = {
    'node_modules', '__pycache__', '.git', '.venv', 'venv', 'build', 'dist',
    'bin', 'obj', 'EmbeddedEngine', 'credentials', 'data', 'lib',
    'uploads', 'checkpoints', 'browser-profile', 'artifacts', 'logs',
    'baseline', 'redesign',
}
FORBIDDEN_SUFFIXES = {
    '.sqlite3', '.db', '.dpapi', '.env', '.key', '.pem', '.jks',
    '.keystore', '.p12', '.pfx', '.exe', '.dll', '.apk', '.jsonl', '.log',
}


def files(prefix='starbot/'):
    for folder, dirs, names in os.walk(ROOT):
        parent = Path(folder)
        dirs[:] = sorted(
            d for d in dirs
            if d not in OMIT
            and (parent != ROOT or d in COMPONENT_TYPES)
            and not (parent / d).is_symlink()
            and (parent / d).resolve().is_relative_to(ROOT)
        )
        for name in sorted(names):
            file = parent / name
            if file.is_symlink() or not file.resolve().is_relative_to(ROOT):
                continue
            if file.suffix.lower() in FORBIDDEN_SUFFIXES or name.lower().startswith('.env'):
                continue
            relative = file.relative_to(ROOT)
            rel_posix = relative.as_posix()
            if rel_posix in INTERNAL_EXCLUDES:
                continue
            if parent == ROOT:
                include = file.suffix in ROOT_TYPES or name in ROOT_NAMES
            else:
                top = relative.parts[0]
                if top == 'docs' and file.suffix.lower() == '.png':
                    include = len(relative.parts) >= 2 and relative.parts[1] == 'screenshots'
                else:
                    include = file.suffix in COMPONENT_TYPES[top]
            if include:
                yield file, prefix + rel_posix


def main():
    parser = argparse.ArgumentParser(description='打包脱敏后的开源工程源码、文档与示例截图')
    parser.add_argument('output', type=Path)
    parser.add_argument(
        '--prefix',
        default='starbot/',
        help='ZIP 内部根目录前缀（传空字符串 "" 可平铺为 Git 仓库根目录）',
    )
    args = parser.parse_args()
    target = args.output.resolve()
    if target.suffix.lower() != '.zip':
        parser.error('输出路径须为 ZIP 文件。')
    prefix = args.prefix
    if prefix and not prefix.endswith('/'):
        prefix += '/'
    target.parent.mkdir(exist_ok=True, parents=True)
    items = list(files(prefix=prefix))
    with tempfile.TemporaryDirectory(dir=target.parent) as work:
        draft = Path(work) / 'source.zip'
        with zipfile.ZipFile(draft, 'w', zipfile.ZIP_DEFLATED) as archive:
            for source, name in items:
                archive.write(source, name)
        with zipfile.ZipFile(draft) as archive:
            for source, name in items:
                if archive.read(name) != source.read_bytes():
                    raise ValueError('压缩内容与原文件不符：' + name)
        os.replace(draft, target)
    print(f'{len(items)} 个脱敏工程文件 → {target}')


if __name__ == '__main__':
    main()

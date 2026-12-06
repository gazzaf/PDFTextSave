#!/usr/bin/env python3
"""Stage a self-contained publish with the native Tesseract executable and its libraries."""

import argparse
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import struct
import subprocess
import tarfile
import tempfile


PROJECT = Path(__file__).resolve().parent
ROOT = PROJECT.parent
LINUX_SYSTEM = re.compile(r'^(lib(c|m|dl|pthread|rt|resolv|util|anl)\.so\.\d+|ld-linux-.*)$')
MACH_LOAD_DYLIB = {0xC, 0x80000018, 0x8000001F, 0x20, 0x80000023}
SYSTEM_MAC = ('/usr/lib/', '/System/Library/')


def mach_commands(path):
    """Read dependency and rpath commands from the thin Conda Mach-O binaries."""
    data = path.read_bytes()
    signature, cpu, _, _, commands, command_bytes, _, _ = struct.unpack_from('<8I', data)
    if signature != 0xFEEDFACF or 32 + command_bytes > len(data):
        raise ValueError(f'Expected a valid 64-bit Mach-O binary: {path}')
    libraries, rpaths = [], []
    pos = 32
    for _ in range(commands):
        kind, size = struct.unpack_from('<2I', data, pos)
        if size < 8 or pos + size > 32 + command_bytes:
            raise ValueError(f'Invalid Mach-O load command: {path}')
        if kind in MACH_LOAD_DYLIB or kind == 0x8000001C:
            offset = struct.unpack_from('<I', data, pos + 8)[0]
            value = data[pos + offset:pos + size].split(b'\0', 1)[0].decode()
            (rpaths if kind == 0x8000001C else libraries).append(value)
        pos += size
    return cpu, libraries, rpaths


def direct_libraries(path, rid):
    if rid.startswith('osx-'):
        cpu, libraries, _ = mach_commands(path)
        if cpu != (0x0100000C if rid == 'osx-arm64' else 0x01000007):
            raise ValueError(f'Wrong Mach-O architecture in {path}')
        for entry in libraries:
            if entry.startswith(SYSTEM_MAC):
                continue
            if not entry.startswith(('@rpath/', '@loader_path/', '@executable_path/')):
                raise ValueError(f'Nonrelocatable dependency on {entry} in {path}')
            yield Path(entry).name
    else:
        expected = 183 if rid == 'linux-arm64' else 62
        with path.open('rb') as binary:
            header = binary.read(20)
        if header[:6] != b'\x7fELF\x02\x01' or struct.unpack_from('<H', header, 18)[0] != expected:
            raise ValueError(f'Wrong ELF architecture in {path}')
        dynamic = subprocess.check_output(['readelf', '-d', str(path)], text=True)
        for entry in re.findall(r'\(NEEDED\).*?\[(.*?)\]', dynamic):
            if not LINUX_SYSTEM.fullmatch(entry):
                yield entry


def copy_ocr(prefix, target, rid):
    executable = prefix / 'bin/tesseract'
    if rid.startswith('osx-'):
        _, _, rpaths = mach_commands(executable)
        if not {'@loader_path/../lib', '@executable_path/../lib'}.intersection(rpaths):
            raise ValueError(f'Tesseract cannot locate its packaged Mac libraries: {rpaths}')
    files = {Path('bin/tesseract')}
    pending = list(files)
    while pending:
        file = pending.pop()
        for name in direct_libraries(prefix / file, rid):
            library = Path('lib') / name
            if library not in files:
                files.add(library)
                pending.append(library)
    for file in sorted(files):
        destination = target / file
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(prefix / file, destination)
    shutil.copytree(ROOT / 'TesseractModel/tessdata', target / 'tessdata')
    licenses = target / 'licenses'
    matched = set()
    manifest = []
    for record in sorted((prefix / 'conda-meta').glob('*.json')):
        package = json.loads(record.read_text(encoding='utf-8'))
        installed = {Path(file) for file in package['files']}
        included = files.intersection(installed)
        if not included:
            continue
        name = package['name']
        matched.update(included)
        manifest.append({key: package.get(key) for key in ('name', 'version', 'build', 'license', 'url', 'sha256')})
        cached_licenses = Path(package['link']['source']) / 'info/licenses'
        if cached_licenses.is_dir():
            shutil.copytree(cached_licenses, licenses / name)
        else:
            installed_licenses = [file for file in installed if file.parts[:2] == ('share', 'licenses')]
            if not installed_licenses:
                raise ValueError(f'No license file found for {name}')
            for file in installed_licenses:
                destination = licenses / name / file.relative_to('share/licenses')
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(prefix / file, destination)
        if 'GCC-exception' in (package.get('license') or ''):
            shutil.copy2(PROJECT / 'Notices/GPL-3.0.txt', licenses / name)
    if matched != files:
        raise ValueError(f'Bundled OCR files without package provenance: {sorted(files - matched)}')
    licenses.mkdir(exist_ok=True)
    (licenses / 'packages.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')


def copy_dotnet_licenses(target, rid):
    assets = json.loads((PROJECT / 'obj/project.assets.json').read_text(encoding='utf-8'))
    folders = [Path(path) for path in assets['packageFolders']]
    paths = {package['path'] for package in assets['libraries'].values() if package['type'] == 'package'}
    for folder in folders:
        runtime = folder / ('microsoft.netcore.app.runtime.' + rid)
        if runtime.is_dir():
            paths.update(str(path.relative_to(folder)) for path in runtime.iterdir())
    for package in sorted(paths):
        directory = next((folder / package for folder in folders if (folder / package).is_dir()), None)
        if directory is None:
            continue
        for notice in directory.iterdir():
            if notice.is_file() and ('license' in notice.name.lower() or 'notice' in notice.name.lower()):
                destination = target / package / notice.name
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(notice, destination)


def mac_bundle(root):
    bundle = root / 'PDFTextSave.app/Contents'
    resources = bundle / 'Resources'
    resources.mkdir(parents=True)
    shutil.copy2(PROJECT / 'Assets/AppIcon.icns', resources)
    with (bundle / 'Info.plist').open('wb') as plist:
        plistlib.dump({
            'CFBundleDisplayName': 'PDFTextSave', 'CFBundleName': 'PDFTextSave',
            'CFBundleIdentifier': 'org.pdftextsave.desktop', 'CFBundleExecutable': 'PDFTextSave',
            'CFBundlePackageType': 'APPL', 'CFBundleIconFile': 'AppIcon',
            'CFBundleVersion': '1', 'CFBundleShortVersionString': '0.1.0',
            'LSMinimumSystemVersion': '14.0', 'NSHighResolutionCapable': True
        }, plist)
    return bundle / 'MacOS'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rid', choices=['linux-x64', 'linux-arm64', 'osx-arm64', 'osx-x64'])
    parser.add_argument('publish', type=Path, help='Directory from dotnet publish --self-contained')
    parser.add_argument('ocr_prefix', type=Path, help='Conda prefix containing tesseract=5.5.3')
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    name = 'PDFTextSave-' + args.rid
    with tempfile.TemporaryDirectory(prefix='pdftextsave-package-') as temp:
        root = Path(temp) / name
        app = mac_bundle(root) if args.rid.startswith('osx-') else root
        shutil.copytree(args.publish, app, ignore=shutil.ignore_patterns('*.pdb', 'createdump'))
        (app / 'PDFTextSave').chmod(0o755)
        copy_ocr(args.ocr_prefix, app / 'Tesseract', args.rid)
        shutil.copy2(ROOT / 'LICENSE.txt', root)
        shutil.copytree(ROOT / 'Windows-x64/PdfLicenses', root / 'ThirdParty/PdfRendering')
        shutil.copy2(PROJECT / 'Notices/Avalonia-LICENSE.md', root / 'ThirdParty')
        copy_dotnet_licenses(root / 'ThirdParty', args.rid)
        if args.rid.startswith('osx-') and os.uname().sysname == 'Darwin':
            for binary in (app / 'Tesseract/lib').glob('*.dylib'):
                subprocess.run(['codesign', '--force', '--sign', '-', str(binary)], check=True)
            subprocess.run(['codesign', '--force', '--deep', '--sign', '-', str(root / 'PDFTextSave.app')], check=True)
        archive = args.output / (name + '.tar.gz')
        with tarfile.open(archive, 'w:gz', compresslevel=6) as package:
            package.add(root, arcname=name)
        print(archive)


if __name__ == '__main__':
    main()

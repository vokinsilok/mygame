"""Безопасное извлечение предоставленного владельцем неизменяемого архива."""
import hashlib
import json
import stat
import zipfile
from pathlib import Path, PurePosixPath

archive = Path('/Users/vokinsilok/Downloads/Telegram Desktop/VaranBan_KolyaGastroler.zip')
package = Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
destination = package / 'source'

def digest(path):
    result = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b''):
            result.update(chunk)
    return result.hexdigest()

records = []
with zipfile.ZipFile(archive) as source:
    entries = source.infolist()
    if len(entries) > 200 or sum(entry.file_size for entry in entries) > 2_000_000_000:
        raise ValueError('ARCHIVE_LIMIT_EXCEEDED')
    names = set()
    for entry in entries:
        relative = PurePosixPath(entry.filename)
        mode = entry.external_attr >> 16
        if relative.is_absolute() or '..' in relative.parts or '\\' in entry.filename or stat.S_ISLNK(mode):
            raise ValueError(f'UNSAFE_ENTRY: {entry.filename}')
        if relative.as_posix() in names:
            raise ValueError(f'DUPLICATE_ENTRY: {entry.filename}')
        names.add(relative.as_posix())
        target = destination.joinpath(*relative.parts)
        if not target.resolve().is_relative_to(destination.resolve()):
            raise ValueError('OUTSIDE_DESTINATION')
        if entry.is_dir():
            target.mkdir(parents=True, exist_ok=True)
            continue
        if target.exists():
            raise FileExistsError(target)
        target.parent.mkdir(parents=True, exist_ok=True)
        with source.open(entry) as incoming, target.open('xb') as outgoing:
            for chunk in iter(lambda: incoming.read(1024 * 1024), b''):
                outgoing.write(chunk)
        records.append({'path': target.relative_to(package).as_posix(), 'bytes': target.stat().st_size, 'sha256': digest(target), 'zip_crc32': f'{entry.CRC:08x}'})
manifest = {'asset_id': 'owner-kolya-v1', 'task_id': 'CHAR-OWNER-001', 'component': 'source character art', 'contour': 'N/A', 'server_id': 'N/A', 'source_archive': str(archive), 'archive_bytes': archive.stat().st_size, 'archive_sha256': digest(archive), 'archive_entries': len(entries), 'files': records, 'rights': {'basis': 'Прямое подтверждение владельца в текущем чате', 'quote': 'Наша/заказная модель, права есть', 'date_msk': '2026-10-23', 'license': 'Собственная/заказная модель; отдельная публичная лицензия не заявлена', 'author': 'Имя автора не установлено из предоставленных данных'}, 'safety': {'traversal_and_symlink_check': 'passed', 'crc_read_check': 'passed', 'scripts_treated_as_instructions': False}}
(package / 'source_manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n')
print(json.dumps({'archive_sha256': manifest['archive_sha256'], 'entries': len(entries), 'files': records}, ensure_ascii=False, indent=2))

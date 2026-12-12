#!/bin/zsh
set -eu
cd "$(dirname "$0")/../../.."
evidence_name="${1:-manual}"
case "$evidence_name" in (*[!a-zA-Z0-9_-]*|'') print -u2 'Недопустимое имя evidence'; exit 2;; esac
evidence="work/s3-t3-domain/$evidence_name"
mkdir -p "$evidence" tests/s3/DomainProbe/empty-feed
dotnet_binary="${DEVGAME_DOTNET:-/Users/vokinsilok/.dotnet/dotnet}"
snapshot_sources() {
  python3 - "$1" <<'PY'
from pathlib import Path
import hashlib, json, sys, xml.etree.ElementTree as ET
project=Path('tests/s3/DomainProbe/DomainProbe.csproj')
paths=set([project,project.with_name('Program.cs')])
paths.update(p for p in project.with_name('Fixtures').glob('*') if p.is_file())
for entry in ET.parse(project).iter('Compile'):
    included=project.parent/entry.attrib['Include']
    paths.update(included.parent.glob(included.name))
content={str(p.resolve().relative_to(Path.cwd())):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}
Path(sys.argv[1]).write_text(json.dumps(content,indent=2)+'\n')
PY
}
snapshot_sources "$evidence/sources-before.json"
"$dotnet_binary" --version > "$evidence/dotnet-version.txt"
"$dotnet_binary" restore tests/s3/DomainProbe/DomainProbe.csproj --source tests/s3/DomainProbe/empty-feed > "$evidence/restore.log" 2>&1
set +e
"$dotnet_binary" run --no-restore --project tests/s3/DomainProbe/DomainProbe.csproj -- "$evidence/results.json" "${2:-}" > "$evidence/run.log" 2>&1
probe_exit=$?
set -e
snapshot_sources "$evidence/sources-after.json"
if ! cmp -s "$evidence/sources-before.json" "$evidence/sources-after.json"; then
  print -u2 'Исходники изменились во время проверки: результат требует адресного повтора.'
  exit 3
fi
rg 'FAIL|ИТОГ' "$evidence/run.log" || true
exit "$probe_exit"

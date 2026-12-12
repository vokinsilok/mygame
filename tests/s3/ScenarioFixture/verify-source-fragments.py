from pathlib import Path
import hashlib,json
D=Path(__file__).parent;R=D.parents[2];H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
for row in json.loads((D/'SourceFragments/SCOPE.json').read_text())['files']:
 assert H(R/row['source'])==row['sourceSha256'],'FIXTURE_FRAGMENT_SOURCE_CHANGED:'+row['source']
 assert H(D/'SourceFragments'/row['fragment'])==row['fragmentSha256'],'FIXTURE_FRAGMENT_BYTES_CHANGED:'+row['fragment']

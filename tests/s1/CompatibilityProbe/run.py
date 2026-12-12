#!/usr/bin/env python3
# Bounded public immutable file fixture, no common/DB/Unity processes.
import http.server,json,subprocess,threading,hashlib
from pathlib import Path
root=Path(__file__).resolve().parents[3];out=root/'work/s1-t1-review/compat3';source=Path('/Users/vokinsilok/DevGame-local-s1/releases')
class Handler(http.server.SimpleHTTPRequestHandler):
 def __init__(self,*args,**kw):super().__init__(*args,directory=str(source),**kw)
 def translate_path(self,path):
  if path.startswith('/releases/'):path=path[len('/releases'):]
  return super().translate_path(path)
 def log_message(self,*args):pass
server=http.server.ThreadingHTTPServer(('127.0.0.1',0),Handler);thread=threading.Thread(target=server.serve_forever,daemon=True);thread.start()
try:
 p=subprocess.run(['dotnet','run','--project',str(Path(__file__).parent/'CompatibilityProbe.csproj'),'--',str(source),str(out/'install'),f'http://127.0.0.1:{server.server_port}/'],text=True,capture_output=True,timeout=300)
 (out/'probe.log').write_text(p.stdout+p.stderr);(out/'result.json').write_text(json.dumps({'exit_code':p.returncode,'passed_checks':p.stdout.count('PASS '),'no_common_or_db_or_unity_started':True,'temporary_public_fixture_stopped':True},indent=2))
 files=[source/'selected.json',source/'s1.0.3-dev-macos-r8/manifest.json',source/'s1.0.2-dev-macos-r7/manifest.json']+list((root/'apps/launcher/DevGame.Launcher').glob('Install*.cs'))+[root/'apps/launcher/DevGame.Launcher/ReleaseManifest.cs']
 (out/'baseline-sha256.json').write_text(json.dumps({str(x):hashlib.sha256(x.read_bytes()).hexdigest() for x in files},indent=2))
 print(json.dumps({'exit_code':p.returncode,'passed_checks':p.stdout.count('PASS ')}))
finally:server.shutdown();server.server_close();thread.join()
raise SystemExit(p.returncode)

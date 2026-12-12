#!/usr/bin/env python3
"""Explicit bounded native build of the isolated art sample."""
from pathlib import Path
import argparse,datetime,json,subprocess,sys

root=Path(__file__).resolve().parents[2]
unity=Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
project=root/'work/art-sample/PreviewProject'
stamp=datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=3))).strftime('%Y%m%d-%H%M%S')
log=root/f'work/art-sample/build-{stamp}.log'
parser=argparse.ArgumentParser();parser.add_argument('--first-person',default='first-person');parser.add_argument('--version',default='ART001-v1');parser.add_argument('--vegetation');parser.add_argument('--optic',action='store_true');args=parser.parse_args()
prepare=[sys.executable,str(root/'tools/art-sample/prepare.py'),'--first-person',args.first_person,'--version',args.version]
if args.vegetation:prepare+=['--vegetation',args.vegetation]
if args.optic:prepare.append('--optic')
subprocess.run(prepare,cwd=root,check=True,timeout=120)
command=[str(unity),'-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(project),'-executeMethod','DevGame.RealismSample.Editor.RealismSampleBuilder.Build','-logFile',str(log)]
print(json.dumps({'log':str(log),'project':str(project)},ensure_ascii=False),flush=True)
try:
    result=subprocess.run(command,cwd=root,timeout=900)
except subprocess.TimeoutExpired:
    print('ART_BUILD_TIMEOUT; own Editor subprocess terminated; inspect log',file=sys.stderr)
    raise SystemExit(2)
print(json.dumps({'exit_code':result.returncode,'log':str(log)},ensure_ascii=False))
raise SystemExit(result.returncode)

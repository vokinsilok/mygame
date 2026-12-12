#!/usr/bin/env python3
"""Preparation only: emits commands; never launches Editor/native/container/services."""
from pathlib import Path
import argparse, json
HERE=Path(__file__).resolve().parent
ROOT=next(p for p in HERE.parents if (p/'CURRENT.md').is_file() and (p/'apps/unity/DevGame').is_dir())
parser=argparse.ArgumentParser();parser.add_argument('--unity',required=True);parser.add_argument('--label',default='actual-001');args=parser.parse_args()
if not args.label or any(c not in 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_' for c in args.label):parser.error('label must be a simple new identifier')
p=HERE/'production';linux=p/(args.label+'-linux-arm64');mac=p/(args.label+'-mac');logs=p/(args.label+'-logs')
if any(q.exists() for q in [linux,mac,logs]):parser.error('output already exists; use a new label')
base=[str(Path(args.unity).resolve()),'-batchmode','-nographics','-quit','-projectPath',str(ROOT/'apps/unity/DevGame'),'-job-worker-count','2']
scene=base+['-executeMethod','DevGame.S4.SceneAuthoring.S4AnimatorNativeProbeBuilder73.CreateDiagnosticScene','-logFile',str(logs/'scene.log')]
def build(target,subtarget,method,out):return base+['-buildTarget',target,'-standaloneBuildSubtarget',subtarget,'-executeMethod','DevGame.S4.SceneAuthoring.S4AnimatorNativeProbeBuilder73.'+method,'-anim73Output',str(out),'-logFile',str(logs/(target+'.log'))]
print(json.dumps({'mode':'PREP_ONLY_NOT_EXECUTED','createLogDirectoryFirst':str(logs),'editorCommandsInOrder':[scene,build('Linux64','Server','BuildLinuxArm64Server',linux)],'optionalMacBuild':build('OSXUniversal','Player','BuildMacPlayer',mac),'nativeLinuxCommand':['<LinuxARM64 entrypoint from BUILD.json>','-batchmode','-nographics','--anim73-proof','<writable mounted production directory>/PROOF.json','-logFile','<writable mounted production directory>/native.log'],'nativeMacCommand':['<Mac entrypoint from BUILD.json>','-batchmode','-nographics','--anim73-proof',str(mac/'PROOF.json'),'-logFile',str(mac/'native.log')],'nativeHardTimeoutSeconds':30,'runtimeInternalDeadlineSeconds':25,'editorBuildDeadlineSeconds':1200,'linuxHost':'Existing actual Linux ARM64 native runner; macOS cannot directly execute ELF. No DB, credentials, network ports or game args needed.','doNotApplyProposedFixBeforeMeasurements':True,'readProofFlags':['allUnboundGraphsHaveRequiredFive','allPrefabAssetsHaveRequiredFive','allReboundInstancesHaveRequiredFive'],'noProcessesStartedByThisDriver':True},ensure_ascii=False,indent=2))

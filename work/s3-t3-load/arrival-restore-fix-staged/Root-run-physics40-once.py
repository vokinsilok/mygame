from pathlib import Path
import hashlib,json,subprocess,os,uuid,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s3-t3-load/arrival-restore-fix-staged';C=R/'work/s3-t3-integration/candidate-40-arrival-restore';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2)
pins=json.loads((C/'source-pins.json').read_text());assert len(pins)==587 and all(sha(R/p)==h for p,h in pins.items())
source=D/'S3ArrivalRestorePhysicsRegression.cs';assert sha(source)=='f98e922307c372d84f95e084b2408a5f08b97635b3cc14bb420eecd39f78634d'
project=R/'apps/unity/DevGame';temp=project/'Assets/DevGame/S1/Editor/S3ArrivalRestorePhysicsRegression.cs';meta=Path(str(temp)+'.meta');assert not temp.exists() and not meta.exists()
run=D/'runs'/('root-'+uuid.uuid4().hex);run.mkdir(mode=0o700,parents=True);resultfile=run/'summary.json';log=D/('Root-physics40-'+uuid.uuid4().hex+'-Editor.log');assert not log.exists()
textmeta='fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
for p,raw in [(temp,source.read_bytes()),(meta,textmeta.encode())]:
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw)
metasha=sha(meta);began=time.monotonic();exitcode=None;failure=None
try:
 env=os.environ.copy();env['DEVGAME_S3_ARRIVAL_RESTORE_QA']='1';env['DEVGAME_S3_ARRIVAL_RESTORE_QA_OUTPUT']=str(resultfile)
 p=subprocess.run(['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(project),'-buildTarget','osxuniversal','-executeMethod','DevGame.S1.Editor.S3ArrivalRestorePhysicsRegression.Run','-logFile',str(log)],env=env,capture_output=True,timeout=240);exitcode=p.returncode
 assert len(p.stdout)<=65536 and len(p.stderr)<=65536
except Exception as e:failure=type(e).__name__
finally:
 assert sha(temp)==sha(source) and sha(meta)==metasha,'OWN_TEMP_IMPORT_DRIFT_REQUIRES_REVIEW'
 temp.unlink();meta.unlink();assert all(sha(R/p)==h for p,h in pins.items()),'SOURCE587_DRIFT'
 audit={'scope':'actual production restore physics only, not CommitS3Work/Ready/nativeACK','unity_exit_code':exitcode,'failure':failure,'elapsed_seconds':time.monotonic()-began,'summary':str(resultfile),'summary_sha256':sha(resultfile) if resultfile.exists() else None,'log':str(log),'log_sha256':sha(log) if log.exists() else None,'source587_exact_after':True,'only_own_temporary_CS_and_meta_removed':True,'temporary_source_sha256':sha(source),'product_rebuilt_by_this_test':False}
 save(D/'Root-physics40-import-run-cleanup.json',audit)
print(json.dumps(audit))
if failure or exitcode!=0:raise SystemExit(1)

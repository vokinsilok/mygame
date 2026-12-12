from pathlib import Path
import subprocess,time,os,json,hashlib,signal
D=Path(__file__).parent;started=time.monotonic();wall=time.time();deadline=started+2700
p=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(os.getpid())]);status='BOUNDED_WINDOW_ELAPSED'
def save(path,value):
 fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,indent=2)
save(D/'owned.json',{'purpose':'Root bounded QA preparation and load window only','pid':os.getpid(),'caffeinate_pid':p.pid,'seconds':2700,'started_unix_seconds':wall,'started_monotonic':started,'source_sha256':hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),'only_idle_inhibition':True,'caffeinate_target_only_own_QA_window_pid':True,'security_display_settings_changed':False,'no_game_or_service_actions_by_this_process':True})
def done(*_):raise KeyboardInterrupt
signal.signal(signal.SIGTERM,done);signal.signal(signal.SIGINT,done)
try:
 while time.monotonic()<deadline:time.sleep(1)
except KeyboardInterrupt:status='ROOT_ENDED_OWN_QA_WINDOW'
finally:
 if p.poll() is None:p.terminate();p.wait(timeout=5)
 save(D/'complete.json',{'status':status,'elapsed_seconds':time.monotonic()-started,'own_caffeinate_exit_code':p.returncode})

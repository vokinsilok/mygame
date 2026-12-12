"""Явное ограниченное окно подготовки QA: только idle inhibitor собственного PID."""
from pathlib import Path
import hashlib,json,os,signal,subprocess,sys,time,uuid

HERE=Path(__file__).absolute().parent
SECONDS=900

def save(path,value):
    data=(json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode()
    if len(data)>16384:raise ValueError('AUDIT16K')
    fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as stream:stream.write(data)

def main():
    if sys.argv[1:]!=['--execute-bounded-root-qa']:raise ValueError('EXPLICIT_QA_ONLY')
    if any(p.is_symlink() for p in (HERE,*HERE.parents)):raise ValueError('NO_SYMLINK')
    out=HERE/('window-'+uuid.uuid4().hex);out.mkdir(mode=0o700)
    mono=time.monotonic();wall=time.time();child=None;status='BOTH_CLOCK_WINDOW_ELAPSED';result=0
    def stopped(*_):raise KeyboardInterrupt
    signal.signal(signal.SIGINT,stopped);signal.signal(signal.SIGTERM,stopped)
    try:
        child=subprocess.Popen(['/usr/bin/caffeinate','-d','-i','-w',str(os.getpid())])
        save(out/'owned.json',{'purpose':'ROOT_BOUNDED_GUI_DISPLAY_IDLE_WINDOW_V1','pid':os.getpid(),'caffeinate_pid':child.pid,'seconds':SECONDS,'started_unix_seconds':wall,'started_monotonic':mono,'source_sha256':hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),'temporary_display_and_idle_inhibition':True,'caffeinate_target_only_own_qa_pid':True,'security_display_settings_changed':False,'no_game_or_service_actions_by_this_process':True,'scope':'short_GUI_compile_install_show_only_not_load_measurement','both_wall_and_monotonic_deadlines':True,'max_wall_monotonic_skew_seconds':5})
        print(json.dumps({'output':str(out),'seconds':SECONDS}),flush=True)
        while True:
            now=time.monotonic();current=time.time()
            if now<mono or abs((current-wall)-(now-mono))>5:raise ValueError('WALL_MONOTONIC_CLOCK_JUMP')
            if now>=mono+SECONDS or current>=wall+SECONDS:break
            if child.poll() is not None:raise ValueError('OWN_INHIBITOR_EXITED_EARLY')
            time.sleep(.5)
    except KeyboardInterrupt:
        status='ROOT_ENDED_OWN_QA_WINDOW'
    except Exception as error:
        status=str(error) if type(error) is ValueError else type(error).__name__;result=1
    finally:
        signal.signal(signal.SIGINT,signal.SIG_IGN);signal.signal(signal.SIGTERM,signal.SIG_IGN)
        if child is not None and child.poll() is None:
            child.terminate()
            try:child.wait(timeout=5)
            except subprocess.TimeoutExpired:status='OWN_INHIBITOR_MANUAL_CLEANUP_REQUIRED';result=1
        save(out/'complete.json',{'status':status,'exit_code':result,'elapsed_monotonic_seconds':time.monotonic()-mono,'elapsed_wall_seconds':time.time()-wall,'own_caffeinate_exit_code':child.returncode if child is not None else None})
    return result

if __name__=='__main__':raise SystemExit(main())

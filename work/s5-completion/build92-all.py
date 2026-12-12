from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r75','Mac92','Windows68','finish']:
 print('S5_BUILD92_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build92.py'),phase],check=True,cwd=R)

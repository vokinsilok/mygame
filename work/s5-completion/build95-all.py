from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r78','Mac95','Windows71','finish']:
 print('S5_BUILD95_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build95.py'),phase],check=True,cwd=R)

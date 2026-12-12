from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r66','Mac83','Windows59','finish']:
 print('S5_BUILD83_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build83.py'),phase],check=True,cwd=R)

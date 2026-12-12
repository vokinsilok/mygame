from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r72','Mac89','Windows65','finish']:
 print('S5_BUILD89_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build89.py'),phase],check=True,cwd=R)

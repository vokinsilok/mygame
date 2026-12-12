from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r71','Mac88','Windows64','finish']:
 print('S5_BUILD88_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build88.py'),phase],check=True,cwd=R)

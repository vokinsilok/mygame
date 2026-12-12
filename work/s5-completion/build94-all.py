from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r77','Mac94','Windows70','finish']:
 print('S5_BUILD94_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build94.py'),phase],check=True,cwd=R)

from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r84','Mac101','Windows77','finish']:
 print('S5_BUILD101_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build101.py'),phase],check=True,cwd=R)

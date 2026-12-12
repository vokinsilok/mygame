from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r67','Mac84','Windows60','finish']:
 print('S5_BUILD84_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build84.py'),phase],check=True,cwd=R)

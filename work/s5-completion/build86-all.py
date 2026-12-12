from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r69','Mac86','Windows62','finish']:
 print('S5_BUILD86_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build86.py'),phase],check=True,cwd=R)

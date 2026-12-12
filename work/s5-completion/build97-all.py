from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r80','Mac97','Windows73','finish']:
 print('S5_BUILD97_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build97.py'),phase],check=True,cwd=R)

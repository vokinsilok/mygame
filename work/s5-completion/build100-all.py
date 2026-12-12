from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r83','Mac100','Windows76','finish']:
 print('S5_BUILD100_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build100.py'),phase],check=True,cwd=R)

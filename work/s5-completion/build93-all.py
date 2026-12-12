from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r76','Mac93','Windows69','finish']:
 print('S5_BUILD93_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build93.py'),phase],check=True,cwd=R)

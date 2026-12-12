from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r74','Mac91','Windows67','finish']:
 print('S5_BUILD91_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build91.py'),phase],check=True,cwd=R)

from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r79','Mac96','Windows72','finish']:
 print('S5_BUILD96_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build96.py'),phase],check=True,cwd=R)

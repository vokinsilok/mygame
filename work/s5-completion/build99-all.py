from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r82','Mac99','Windows75','finish']:
 print('S5_BUILD99_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build99.py'),phase],check=True,cwd=R)

from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r85','Mac102','Windows78','finish']:
 print('S5_BUILD102_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build102.py'),phase],check=True,cwd=R)

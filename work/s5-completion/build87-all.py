from pathlib import Path
import subprocess
R=Path('/Users/vokinsilok/DevGame')
for phase in ['freeze','LinuxARM64r70','Mac87','Windows63','finish']:
 print('S5_BUILD87_PHASE '+phase,flush=True)
 subprocess.run(['python3',str(R/'work/s4-integration/build87.py'),phase],check=True,cwd=R)

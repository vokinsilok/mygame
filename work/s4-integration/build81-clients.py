from pathlib import Path
import subprocess
root=Path("/Users/vokinsilok/DevGame")
for phase in ["Mac81","Windows57","finish"]:
 print("S4_CLIENT_BUILD_PHASE "+phase,flush=True)
 subprocess.run(["python3",str(root/"work/s4-integration/build81.py"),phase],check=True,cwd=root)

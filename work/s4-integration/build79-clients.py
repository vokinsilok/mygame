from pathlib import Path
import subprocess
root=Path("/Users/vokinsilok/DevGame")
for phase in ["Mac79","Windows55","finish"]:
 print("S4_CLIENT_BUILD_PHASE "+phase,flush=True)
 subprocess.run(["python3",str(root/"work/s4-integration/build79.py"),phase],check=True,cwd=root)

from pathlib import Path
import json,subprocess
R=Path("/Users/vokinsilok/DevGame")
j=json.loads((R/"work/s4-integration/launcher-install79/FILES.json").read_text())
subprocess.run(["python3",str(R/"tools/s4/gameplay-probe.py"),"--run","t4-world-migration-r1","--ordinal","0","--client",j["entrypoint"],"--route",str(R/"work/s4-integration/t4-native/routes79/recovery-found-replay-headless.json"),"--headless","--seconds","240"],check=True,cwd=R)

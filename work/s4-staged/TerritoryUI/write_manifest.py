"""Pins only: читает назначенные source inputs и собственные outputs, не компилирует/не тестирует."""
from pathlib import Path
import datetime, hashlib, json
OUT=Path(__file__).resolve().parent
ROOT=OUT.parents[2]
inputs=[
    'CURRENT.md','docs/tasks/S4.md','agents/game/AGENTS.md','docs/ui/STYLE.md',
    'packages/com.devgame.presentation/Runtime/PresentationTheme.cs',
    'packages/com.devgame.presentation/Runtime/ApprovedUi.cs',
    'packages/com.devgame.presentation/Runtime/PresentationNavigation.cs',
    'packages/com.devgame.presentation/Runtime/CommercePresentation.cs',
    'packages/com.devgame.presentation/Runtime/PresentationModels.cs',
    'packages/com.devgame.presentation/Runtime/DevGame.Presentation.asmdef',
    'apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs',
    'apps/unity/DevGame/Assets/DevGame/S3/Presentation/DevGame.S3.Presentation.asmdef',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ProjectionServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommunicationServer.cs',
    'work/s4-staged/WorldIntegration/HANDOFF.md',
    'work/s4-staged/WorldIntegration/source/Assets/DevGame/S1/Server/S4TerritoryServer.cs',
    'work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4Territories.cs',
    'work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4TerritoryRewards.cs',
    'work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4TerritoryRules.cs',
]
def pin(p):
    data=p.read_bytes()
    return {'path':p.relative_to(ROOT).as_posix(),'bytes':len(data),'sha256':hashlib.sha256(data).hexdigest()}
outputs=[]
for p in sorted(OUT.rglob('*')):
    if not p.is_file() or p.name=='MANIFEST.json': continue
    row=pin(p)
    if p.is_relative_to(OUT/'source'):
        rel=p.relative_to(OUT/'source').as_posix()
        row['destination']=rel if rel.startswith('packages/') else 'apps/unity/DevGame/'+rel
    outputs.append(row)
manifest={'package':'S4 TerritoryUI','wireContract':'TERRITORY_UI_1','wireVersion':'1.1','createdUtc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'mode':'source-only','writeScope':'work/s4-staged/TerritoryUI/','written':True,'integrated':False,'compiled':False,'tested':False,'gameVerified':False,'independentReview':False,'ownerAccepted':False,'inputs':[pin(ROOT/p) for p in inputs],'outputs':outputs,'patch':json.loads((OUT/'PATCH_BASELINES.json').read_text()),'remaining':['Root/Main server-additions for TERRITORY_UI_1 v1.1','guarded promotion/activation after T3 and resource window','unified T4 compilation, review, integration/game validation and real versioned owner demonstration']}
(OUT/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'package':manifest['package'],'inputs':len(inputs),'outputs':len(outputs),'manifestSha256':hashlib.sha256((OUT/'MANIFEST.json').read_bytes()).hexdigest(),'compiled':False,'gameVerified':False}))

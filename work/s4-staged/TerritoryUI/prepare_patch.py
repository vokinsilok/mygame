"""Source-only: читает один active target, пишет patch/baselines внутри TerritoryUI."""
from pathlib import Path
import difflib, hashlib, json
ROOT = Path(__file__).resolve().parents[3]
OUT = Path(__file__).resolve().parent
TARGET = 'apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs'
raw = (ROOT / TARGET).read_bytes()
before = raw.decode('utf-8')
after = before

def replace(old, new):
    global after
    if after.count(old) != 1:
        raise SystemExit('Unique anchor missing: ' + old[:90])
    after = after.replace(old, new, 1)

replace('        CommercePresentation commerce;','        CommercePresentation commerce;\n        TerritoryPresentation territoryView;\n        S4TerritoryPresentationBridge territoryBridge;')
replace('bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen);','bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen || (territoryBridge?.IsOpen ?? false));')
replace('                commerce.Initialize((RectTransform)canvasRoot.transform, font);','''                commerce.Initialize((RectTransform)canvasRoot.transform, font);
                territoryView = canvasRoot.AddComponent<TerritoryPresentation>();
                territoryView.Initialize((RectTransform)canvasRoot.transform, font);
                territoryBridge = canvasRoot.AddComponent<S4TerritoryPresentationBridge>();
                territoryBridge.Initialize(game, territoryView);
                territoryView.CloseRequested += CloseAll;
                territoryView.ModalChanged += ModalChanged;''')
replace('                if (Input.GetKeyDown(KeyCode.Escape) && HasModal) CloseAll();','''                if (Input.GetKeyDown(KeyCode.Escape) && HasModal)
                { if (!(territoryBridge?.IsOpen == true && territoryBridge.Back())) CloseAll(); }''')
replace('        public void CloseAll()\n', '''        public void ShowTerritories()
        {
            if (!IsActive || Capturing || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
            CloseViews();
            game.GetComponent<S2Hud>()?.Close();
            territoryBridge?.Show();
        }
        public void CloseAll()
''')
replace('            commerce.Close();\n        }\n        void OpenLegacy()', '            commerce.Close();\n            territoryBridge?.Close();\n        }\n        void OpenLegacy()')
replace('            if (actor.Life.Value != (int)S2LifeState.Conscious) return "Персонаж не в сознании";', '            if (territoryBridge?.HasPendingMutation == true) return "Дождитесь подтверждения действия с территорией";\n            if (actor.Life.Value != (int)S2LifeState.Conscious) return "Персонаж не в сознании";')
replace('            NavigationButton(rect, "Другие действия · F8", 2, OpenLegacy);','            NavigationButton(rect, "Территории", 2, ShowTerritories);\n            NavigationButton(rect, "Другие действия · F8", 3, OpenLegacy);')
replace('rect.anchorMin = new Vector2(column / 3f, 0); rect.anchorMax = new Vector2((column + 1) / 3f, 1);','rect.anchorMin = new Vector2(column / 4f, 0); rect.anchorMax = new Vector2((column + 1) / 4f, 1);')
replace('            go.GetComponent<Image>().color = new Color(.10f, .13f, .14f, .98f);', '            go.GetComponent<Image>().color = PresentationTheme.Raised;\n            go.AddComponent<ApprovedFocusRing>();')
replace('var tmp = text.GetComponent<TextMeshProUGUI>(); tmp.font = font; tmp.text = label;', 'var tmp = text.GetComponent<TextMeshProUGUI>(); tmp.richText = false; tmp.font = font; tmp.text = label;')
patch = ''.join(difflib.unified_diff(before.splitlines(True), after.splitlines(True), fromfile='a/'+TARGET, tofile='b/'+TARGET))
(OUT/'integration.patch').write_text(patch)
sha = lambda x: hashlib.sha256(x).hexdigest()
(OUT/'PATCH_BASELINES.json').write_text(json.dumps({'applied': False, 'targets': [{'path': TARGET, 'baselineSha256': sha(raw), 'proposedSha256': sha(after.encode())}]}, ensure_ascii=False, indent=2)+'\n')

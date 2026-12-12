"""Source-only clones46→47. No partial replacements inside unrelated digest literals."""
from pathlib import Path
import ast,hashlib,json,re
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
D0=R/'work/s3-t3-load/candidate46-load-adapters-staged'
C0=R/'work/s3-t3-integration/candidate-46-arrival-keyboard';C=R/'work/s3-t3-integration/candidate-47-sale-preview'
G=D/'generated47-r1';G.mkdir()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
f0=json.loads((C0/'FROZEN_BUILD_HASHES.json').read_bytes());f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_bytes())
mapping={'candidate-46-arrival-keyboard':'candidate-47-sale-preview','candidate46':'candidate47','generated46':'generated47','canonical46':'canonical47','current46':'current47','CURRENT46':'CURRENT47','ROOT46':'ROOT47','SOURCE46':'SOURCE47','BUILD46':'BUILD47','GA46':'GA47','C46':'C47','s46':'s47','Mac46':'Mac47','Windows24':'Windows25','LinuxARM64r31':'LinuxARM64r32','LINUX31':'LINUX32','Linux31':'Linux32','coherent46':'coherent47','canonical41_to46':'canonical41_to47','prepare-awake46':'prepare-awake47'}
# Keep local variable f46 unchanged: the same text can occur inside an unrelated SHA.
mapping.update({sha(C0/n):sha(C/n) for n in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']})
mapping[f0['builds']['LinuxARM64r31']['game_assembly_sha256']]=f['builds']['LinuxARM64r32']['game_assembly_sha256']
changes=[]
def clone(old,new):
    before=old.read_text();used={}
    def replace(match):used[match[0]]=mapping[match[0]];return mapping[match[0]]
    after=re.compile('|'.join(map(re.escape,sorted(mapping,key=len,reverse=True)))).sub(replace,before)
    inverse={v:k for k,v in used.items()};assert len(inverse)==len(used)
    assert re.compile('|'.join(map(re.escape,sorted(inverse,key=len,reverse=True)))).sub(lambda m:inverse[m[0]],after)==before
    oldhex=set(re.findall(r'\b[0-9a-f]{64}\b',before));newhex=set(re.findall(r'\b[0-9a-f]{64}\b',after))
    allowed={v for k,v in used.items() if re.fullmatch('[0-9a-f]{64}',k) and re.fullmatch('[0-9a-f]{64}',v)}
    assert newhex<=oldhex|allowed,'UNRELATED_DIGEST_LITERAL_CHANGED'
    ast.parse(after)
    with new.open('x') as stream:stream.write(after)
    changes.append({'old':ref(old),'new':ref(new),'full_inverse_exact':True,'unrelated64hex_literals_unchanged':True,'literal_replacements':used})
    return new
reader=clone(D0/'generated46-r1/Root-preflight-current46-workers2-live-pid-v2.py',G/'Root-preflight-current47-workers2-live-pid-v2.py')
mapping[sha(D0/'generated46-r1/Root-preflight-current46-workers2-live-pid-v2.py')]=sha(reader)
common=clone(D0/'generated46-r1/Root-live-common-rate2-candidate46-proof-v4.py',G/'Root-live-common-rate2-candidate47-proof-v4.py')
factory=clone(D0/'prepare-awake46-v13.py',D/'prepare-awake47-v13.py')
bindings={}
for node in ast.parse(common.read_text()).body:
    if isinstance(node,ast.Assign):
        for target in node.targets:
            if isinstance(target,ast.Name) and target.id in {'WORLD_READER','WORLD_READER_SHA','SOURCE47','BUILD47','SOURCE_REF'}:
                bindings[target.id]=eval(compile(ast.Expression(node.value),'constant','eval'),{'__builtins__':{}},{'ROOT':R,'Path':Path})
assert bindings['WORLD_READER']==reader and bindings['WORLD_READER_SHA']==sha(reader)
assert bindings['SOURCE47']==sha(C/'source-pins.json') and bindings['BUILD47']==sha(C/'FROZEN_BUILD_HASHES.json')
assert bindings['SOURCE_REF']['sha256']==sha(Path(bindings['SOURCE_REF']['path']))
(D/'producer-crossref-proof.json').write_text(json.dumps({'producer':ref(common),'reader':ref(reader),'source':ref(C/'source-pins.json'),'build':ref(C/'FROZEN_BUILD_HASHES.json'),'both_actual_source_path_and_sha_verified':True,'common_source_ref_sha_exact':True},indent=2)+'\n')
(D/'clone-source-proof.json').write_text(json.dumps(changes,indent=2)+'\n')
print(json.dumps({'reader':ref(reader),'common':ref(common),'factory':ref(factory),'unrelated64hex_literals_unchanged':True}))

from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/recoil-context';D.mkdir(exist_ok=True);assert not any(D.iterdir())
files=['apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs']
add='''    // BAL: игровые углы, не паспорт реального оружия. Камера не возвращается сама.
    public static class S5WeaponRecoil
    {
        public static float Degrees(S1ItemTemplate weapon, byte stance, int grams, int capacityGrams, float h, float m, float armInstability)
        {
            if(!S3WeaponCatalog.IsFirearm(weapon)||stance>2||grams<0||capacityGrams<=0||
                !float.IsFinite(h)||!float.IsFinite(m)||!float.IsFinite(armInstability)||h<=0||m<=0)return 0;
            float baseline=weapon==S1ItemTemplate.M700?2.1f:1.1f;
            float posture=stance==2?.55f:stance==1?.78f:1;
            float load=1+.25f*Math.Clamp((float)grams/capacityGrams,0,2);
            float condition=1+.3f*(1-Math.Clamp(h/m,0,1));
            return Math.Clamp(baseline*posture*load*condition*Math.Clamp(armInstability,1,4),0,8);
        }
    }
'''
rows=[];patch=[]
for p in files:
 old=(R/p).read_text();new=old
 if p.endswith('S1InventoryWeapons.cs'):
  marker='    public sealed partial class ExpeditionState\n';assert old.count(marker)==2;new=old.replace(marker,add+marker,1)
 else:
  a='        void ShotsChanged(uint before,uint after){if(IsOwner&&after>before)Avatar.ApplyWeaponKick(1.1f*WeaponInstability.Value);}'
  b='''        uint pendingRecoilShots;
        void ShotsChanged(uint before,uint after)
        {
            if(IsOwner&&after>before)pendingRecoilShots=(uint)Math.Min(64UL,(ulong)pendingRecoilShots+after-before);
        }
        void ApplyConfirmedRecoil()
        {
            uint count=pendingRecoilShots;pendingRecoilShots=0;
            if(count==0)return;
            var held=ItemViews.FirstOrDefault(x=>x.Id.ToString()==Hands.Value.ToString());
            float kick=S5WeaponRecoil.Degrees((S1ItemTemplate)held.Template,(byte)Avatar.Stance.Value,
                Weight.Value,CarryLimit.Value,held.Condition,held.Maximum,WeaponInstability.Value);
            Avatar.ApplyWeaponKick(Mathf.Min(8,kick*count));
        }'''
  assert old.count(a)==1;new=new.replace(a,b)
  a='if(IsClient&&IsOwner){Avatar.WeaponInstability=WeaponInstability.Value;Avatar.WeaponSwayMultiplier=WeaponSwayMultiplier.Value;return;}'
  b='if(IsClient&&IsOwner){Avatar.WeaponInstability=WeaponInstability.Value;Avatar.WeaponSwayMultiplier=WeaponSwayMultiplier.Value;ApplyConfirmedRecoil();return;}'
  assert new.count(a)==1;new=new.replace(a,b)
  new=new.replace('public override void OnNetworkDespawn(){visualAppearanceAttempted=false;', 'public override void OnNetworkDespawn(){pendingRecoilShots=0;visualAppearanceAttempted=false;')
 for folder,txt in [('before',old),('proposed',new)]:
  out=D/folder/p;out.parent.mkdir(parents=True,exist_ok=True);out.write_text(txt)
 h=lambda s:hashlib.sha256(s.encode()).hexdigest();rows.append({'path':p,'beforeSha256':h(old),'proposedSha256':h(new)})
 patch+=difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile='a/'+p,tofile='b/'+p)
(D/'recoil-context.patch').write_text(''.join(patch));(D/'manifest.json').write_text(json.dumps({'status':'STAGED_NOT_ACTIVE_NOT_COMPILED','files':rows,'scope':'existing K1/M700 client recoil from owner projected pose/load/item H/M/arm condition; no projectile/damage/save/RPC/NV/schema changes','limitations':['not all weapon classes','BAL tuning requires gameplay','coalesced confirmations use current complete owner projection in LateUpdate; max64 counted and max8deg per frame','no automatic return to aim; existing manual pitch control retained']},indent=2)+'\n')
print({'staged':len(rows),'productChanged':False})

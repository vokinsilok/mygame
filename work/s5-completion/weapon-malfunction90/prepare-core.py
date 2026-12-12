from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';rows=[]
def edit(rel,change):
 p=R/rel;b=p.read_bytes();s=change(b.decode());assert s!=b.decode()
 for part,data in [('before',b),('proposed',s.encode())]:
  q=D/part/rel;q.parent.mkdir(parents=True,exist_ok=True);assert not q.exists();q.write_bytes(data)
 rows.append({'path':rel,'beforeSha256':hashlib.sha256(b).hexdigest(),'proposedSha256':hashlib.sha256(s.encode()).hexdigest()})
def replace(s,a,b):
 assert s.count(a)==1,(a,s.count(a));return s.replace(a,b)
def state(s):
 s=replace(s,'public const int Format=7,','public const int Format=8,')
 s=replace(s,'format==5||format==6||format==Format','format==5||format==6||format==7||format==Format')
 s=replace(s,'                    state.Validate();return state;','                    if(format<8&&state.items.Any(i=>i.BoltState==S3BoltState.Jammed))throw new InvalidDataException("S5_LEGACY_WEAPON_MALFUNCTION_STATE");\n                    state.Validate();return state;')
 return replace(s,'LoadFixedRound,AimWeapon,LowerWeapon}','LoadFixedRound,AimWeapon,LowerWeapon,ClearWeaponMalfunction}')
def weapons(s):
 s=replace(s,'public enum S3BoltState : byte { None, Closed, Open }','public enum S3BoltState : byte { None, Closed, Open, Jammed }')
 s=replace(s,'public const float BoltSeconds=1.9f,LoadRoundSeconds=1.9f;','public const float BoltSeconds=1.9f,LoadRoundSeconds=1.9f,MalfunctionClearSeconds=2.5f;')
 s=replace(s,'(weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open)||','(weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open&&weapon.BoltState!=S3BoltState.Jammed)||')
 s=replace(s,'if(weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open||','if(weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open&&weapon.BoltState!=S3BoltState.Jammed||')
 # A failure to fire retains precisely one live chamber round. No other chamber state is a jam.
 anchor='''            if(items.Where(i=>S3WeaponCatalog.IsAmmo(i.Template)).Sum(i=>i.Quantity)>1000)throw new InvalidDataException("S3_AMMO_LIMIT");'''
 s=replace(s,anchor,'''            if(items.Any(i=>S3WeaponCatalog.IsFirearm(i.Template)&&i.BoltState==S3BoltState.Jammed&&i.ChamberState!=S3ChamberState.Live))throw new InvalidDataException("S5_MALFUNCTION_CHAMBER_STATE");
'''+anchor)
 anchor='''            switch(action)
            {
                case ExpeditionAction.OpenBolt:'''
 s=replace(s,anchor,'''            if(w.BoltState==S3BoltState.Jammed&&action!=ExpeditionAction.ClearWeaponMalfunction)throw new InvalidOperationException("Устраните задержку оружия");
            switch(action)
            {
                case ExpeditionAction.ClearWeaponMalfunction:
                    if(w.BoltState!=S3BoltState.Jammed)throw new InvalidOperationException("В оружии нет задержки");
                    // Pure, atomic proposal: reuse the existing tuple/UID/capacity-safe ejection and feed.
                    // If ejection has no space, the original jammed state remains untouched.
                    w.BoltState=S3BoltState.Closed;
                    var opened=Propose(n,ExpeditionAction.OpenBolt,operation);
                    return w.Template==S1ItemTemplate.Rifle?Propose(opened,ExpeditionAction.CloseBolt,operation):opened;
                case ExpeditionAction.OpenBolt:''')
 anchor='''        public static bool IsM700Action(ExpeditionAction a)=>a==ExpeditionAction.OpenBolt||a==ExpeditionAction.CloseBolt||a==ExpeditionAction.LoadFixedRound;'''
 new='''        // The server supplies one private random sample per new accepted Fire proposal. Replay reads
        // the existing operation before reaching this method; no sample is drawn inside durable retries.
        public static ExpeditionState ProposeFire(ExpeditionState current,Guid operation,double sample,out bool projectile)
        {
            if(double.IsNaN(sample)||double.IsInfinity(sample)||sample<0||sample>1)throw new ArgumentOutOfRangeException(nameof(sample));
            var shot=Propose(current,ExpeditionAction.Fire,operation); // all ordinary firing preconditions first
            if(sample>=MalfunctionChance(current)){projectile=true;return shot;}
            var jam=current.Copy();jam.HeldFirearm.BoltState=S3BoltState.Jammed;jam.Validate();projectile=false;return jam;
        }
        public static double MalfunctionChance(ExpeditionState state)
        {
            state.Validate();var weapon=Require(state);
            var magazine=state.Items.SingleOrDefault(i=>i.ParentId==weapon.Id&&i.Slot==S1ItemSlot.Attachment&&
                i.Template==(weapon.Template==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:S1ItemTemplate.Magazine));
            // Game tuning: fully serviced H>=95 has no failures; wear and magazine condition increase
            // the chance smoothly, capped at25%. H is actual remaining condition, including lost M.
            double wear=Math.Clamp((95-Math.Min(weapon.H,magazine?.H??100))/95d,0,1);
            return .25*wear*wear;
        }
        public static bool IsM700Action(ExpeditionAction a)=>a==ExpeditionAction.OpenBolt||a==ExpeditionAction.CloseBolt||a==ExpeditionAction.LoadFixedRound||a==ExpeditionAction.ClearWeaponMalfunction;'''
 s=replace(s,anchor,new)
 return replace(s,'public static string Message(ExpeditionAction a)=>a==ExpeditionAction.OpenBolt?','public static string Message(ExpeditionAction a)=>a==ExpeditionAction.ClearWeaponMalfunction?"Задержка устранена":a==ExpeditionAction.OpenBolt?')
def corpse(s):
 s=replace(s,'public const int Format=5;','public const int Format=6;')
 return replace(s,'list.Add(item);}var space=','if(format<6&&item.BoltState==S3BoltState.Jammed)throw new InvalidDataException("S5_LEGACY_CORPSE_MALFUNCTION_STATE");list.Add(item);}var space=')
base='apps/unity/DevGame/Assets/DevGame/S1/Runtime/'
for file,fn in [('ZoneExpedition.cs',state),('S1InventoryWeapons.cs',weapons),('S2Life.cs',corpse)]:edit(base+file,fn)
(D/'CORE-PROPOSAL.json').write_text(json.dumps({'status':'STAGED_NOT_COMPILED_NOT_APPLIED','changes':rows,'plannedCharacterFormat':8,'plannedCorpseFormat':6,'plannedProtocol':208,'bytesLayoutUnchangedOnlyFormatTagAndNewValidatedBoltValue':True,'unwrittenRandomSamplePolicy':'server-only single private draw before first immutable send; no new draw on replay or accepted retry','chanceTuning':'H>=95 =>0, quadratic wear capped25%, minimum weapon/mag H','newAction':'ClearWeaponMalfunction appended after all previous action IDs','clearBehavior':'existing ejection+feed tuple/UID/capacity-safe pure proposals, K1 closes/feeds, M700 left open empty','runtimeAndFpsAnimationServerGuiReaderMigrationStillPending':True,'dataWritten':False},indent=2)+'\n');print('WPN005_CORE90_PROPOSED_3_FILES_NOT_APPLIED_NOT_GAME_PASS')

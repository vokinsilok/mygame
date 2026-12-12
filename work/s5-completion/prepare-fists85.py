from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/fists-combat';D.mkdir(exist_ok=False);base='apps/unity/DevGame/Assets/DevGame/S1/';changes={}
p=base+'Runtime/S2CombatRules.cs';old=(R/p).read_text();s=old.replace('        public const float KnifeDamage=30,','        public const float FistDamage=12,FistRange=1.25f,FistCooldown=.65f,FistStamina=4,FistArmorFactor=.35f;\n        public const float KnifeDamage=30,')
marker='        public static ExpeditionState ProposeWeaponWear(ExpeditionState current,Guid weaponUid)';assert s.count(marker)==1
add='''        public static ExpeditionState ProposeFistHit(ExpeditionState current,S2BodyPart part,out string message)
        {
            current.Validate();
            bool covered=current.Items.Any(i=>i.H>0&&(part==S2BodyPart.Head?i.Template==S1ItemTemplate.Helmet&&i.Slot==S1ItemSlot.Headgear:
                (part==S2BodyPart.Chest||part==S2BodyPart.Abdomen)&&i.Template==S1ItemTemplate.ArmorVest&&i.Slot==S1ItemSlot.Armor));
            var next=ProposeDamage(current,part,S2CombatCatalog.FistDamage*(covered?S2CombatCatalog.FistArmorFactor:1),0);
            // Ушиб не создаёт новую открытую рану, но сохраняет уже существовавшую.
            next.Vitals.OpenWounds=current.Vitals.OpenWounds;
            next.Vitals.WoundExposureSeconds=(float[])current.Vitals.WoundExposureSeconds.Clone();
            message=covered?"Удар кулаком смягчён защитой":"Удар кулаком";return Done(next);
        }
        public static ExpeditionState ProposeFistCost(ExpeditionState current)
        {
            var next=Edit(current,false);
            if(next.HandsId!=Guid.Empty||next.Vitals.Life!=S2LifeState.Conscious||next.Vitals.Sleeping||next.Vitals.Stamina<S2CombatCatalog.FistStamina)
                throw new InvalidOperationException("Для удара нужны свободные руки и выносливость");
            next.Vitals.Stamina-=S2CombatCatalog.FistStamina;return Done(next);
        }
''';s=s.replace(marker,add+marker);changes[p]=(old,s)
p=base+'Server/S2CombatServer.cs';old=(R/p).read_text();s=old
s=s.replace('            public bool Mutant;','            public bool Mutant,BareHands;\n            public bool IsMelee=>BareHands||Knife!=Guid.Empty;')
a='w.Flush();return stream.ToArray();}';b='if(h.BareHands)w.Write("S5_FISTS_V1");w.Flush();return stream.ToArray();}';assert s.count(a)==1;s=s.replace(a,b)
s=s.replace('void QueueKnife(Session actor,Guid operation)','void QueueMelee(Session actor,Guid operation)')
a='''            var knife=actor.State.Items.FirstOrDefault(i=>i.Id==actor.State.HandsId&&i.Template==S1ItemTemplate.Knife&&i.H>0);if(knife==null){Say(actor,"Возьмите исправный нож в руки");return;}
            if(knifeCooldowns.TryGetValue(actor,out var due)&&now<due)return;knifeCooldowns[actor]=now+S2CombatCatalog.KnifeCooldown;
            Vector3 origin=actor.Player.Avatar.ServerEyePosition,forward=Quaternion.Euler(0,actor.Player.Avatar.Yaw.Value,0)*Vector3.forward;Session selected=null;float nearest=S2CombatCatalog.KnifeRange;Vector3 targetPoint=Vector3.zero;'''
b='''            bool bareHands=actor.State.HandsId==Guid.Empty;
            var knife=actor.State.Items.FirstOrDefault(i=>i.Id==actor.State.HandsId&&i.Template==S1ItemTemplate.Knife&&i.H>0);
            if(!bareHands&&knife==null){Say(actor,"Освободите руки или возьмите исправный нож");return;}
            if(bareHands&&actor.State.Vitals.Stamina<S2CombatCatalog.FistStamina){Say(actor,"Недостаточно выносливости для удара");return;}
            if(knifeCooldowns.TryGetValue(actor,out var due)&&now<due)return;knifeCooldowns[actor]=now+(bareHands?S2CombatCatalog.FistCooldown:S2CombatCatalog.KnifeCooldown);
            Vector3 origin=actor.Player.Avatar.ServerEyePosition,forward=Quaternion.Euler(0,actor.Player.Avatar.Yaw.Value,0)*Vector3.forward;Session selected=null;float nearest=bareHands?S2CombatCatalog.FistRange:S2CombatCatalog.KnifeRange;Vector3 targetPoint=Vector3.zero;''';assert s.count(a)==1;s=s.replace(a,b)
s=s.replace('TryS4PopulationKnife(actor,operation,origin,forward,nearest)','TryS4PopulationMelee(actor,operation,origin,forward,nearest,bareHands)')
s=s.replace('Say(actor,"Нож: цель вне досягаемости");','Say(actor,bareHands?"Кулаки: цель вне досягаемости":"Нож: цель вне досягаемости");')
s=s.replace('Knife=knife.Id,Victim=','Knife=knife?.Id??Guid.Empty,BareHands=bareHands,Victim=')
s=s.replace('Damage=S2CombatCatalog.KnifeDamage,Cos=1','Damage=bareHands?S2CombatCatalog.FistDamage:S2CombatCatalog.KnifeDamage,Cos=1')
s=s.replace('hit.Victim!=null&&hit.Knife==Guid.Empty?hit.Victim.Character:hit.Actor.Character','hit.Victim!=null&&!hit.IsMelee?hit.Victim.Character:hit.Actor.Character')
a='''                var entities=new List<EntityWrite>();ExpeditionState victimNext=null,actorNext=null;S2Corpse corpse=null;string message="";float actualDamage=0;bool killed=false;'''
b='''                if(hit.IsMelee&&(hit.Actor==null||hit.Actor.Player==null||!CurrentS3Admission(hit.Actor)||hit.Actor.State.BodyId!=hit.ActorBody||
                    hit.Actor.State.Vitals.Life!=S2LifeState.Conscious||hit.Actor.State.Vitals.Sleeping||hit.Actor.State.HandsId!=hit.Knife||
                    hit.BareHands&&hit.Actor.State.Vitals.Stamina<S2CombatCatalog.FistStamina))
                {completed=true;return;}
'''+a;assert s.count(a)==1;s=s.replace(a,b)
a='victimNext=hit.Knife==Guid.Empty?S2Rules.ProposeBallisticHit(current,hit.Part,hit.Damage,hit.Penetration,hit.Cos,out message):S2Rules.ProposeKnifeHit(current,hit.Part,out message);';b='victimNext=hit.BareHands?S2Rules.ProposeFistHit(current,hit.Part,out message):hit.Knife==Guid.Empty?S2Rules.ProposeBallisticHit(current,hit.Part,hit.Damage,hit.Penetration,hit.Cos,out message):S2Rules.ProposeKnifeHit(current,hit.Part,out message);';assert s.count(a)==1;s=s.replace(a,b)
s=s.replace('if(hit.Knife!=Guid.Empty){completed=true;return;}','if(hit.IsMelee){completed=true;return;}')
s=s.replace('actorNext=hit.Actor==hit.Victim?victimNext:hit.Knife==Guid.Empty?hit.Actor.State.Copy():S2Rules.ProposeWeaponWear(hit.Actor.State,hit.Knife);','actorNext=hit.Actor==hit.Victim?victimNext:hit.BareHands?S2Rules.ProposeFistCost(hit.Actor.State):hit.Knife==Guid.Empty?hit.Actor.State.Copy():S2Rules.ProposeWeaponWear(hit.Actor.State,hit.Knife);')
s=s.replace('hit.Knife==Guid.Empty?"Попадание сохранено":"Нож: попадание"','hit.BareHands?"Кулаки: попадание":hit.Knife==Guid.Empty?"Попадание сохранено":"Нож: попадание"');changes[p]=(old,s)
p=base+'Server/S2SurvivalServer.cs';old=(R/p).read_text();s=old.replace('QueueKnife(s,op)','QueueMelee(s,op)');assert s!=old;changes[p]=(old,s)
p=base+'Server/S4PopulationCombatServer.cs';old=(R/p).read_text();s=old.replace('bool TryS4PopulationKnife(Session actor,Guid operation,Vector3 origin,Vector3 forward,float nearest)','bool TryS4PopulationMelee(Session actor,Guid operation,Vector3 origin,Vector3 forward,float nearest,bool bareHands)')
s=s.replace('            var knife=actor.State.Items.Single(i=>i.Id==actor.State.HandsId);','            Guid tool=actor.State.HandsId;')
s=s.replace('Knife=knife.Id,PopulationAgent=','Knife=tool,BareHands=bareHands,PopulationAgent=').replace('Damage=S2CombatCatalog.KnifeDamage,Cos=1','Damage=bareHands?S2CombatCatalog.FistDamage:S2CombatCatalog.KnifeDamage,Cos=1')
s=s.replace('if(hit.Knife!=Guid.Empty&&(offline||','if(hit.IsMelee&&(offline||')
s=s.replace('var character=hit.Knife==Guid.Empty?before.Copy():S2Rules.ProposeWeaponWear(before,hit.Knife);','var character=hit.BareHands?S2Rules.ProposeFistCost(before):hit.Knife==Guid.Empty?before.Copy():S2Rules.ProposeWeaponWear(before,hit.Knife);')
# Avoid a queue that retries a spent melee action forever.
a='before.HandsId!=hit.Knife||!CurrentS3Admission(actor)))return true;';b='before.HandsId!=hit.Knife||hit.BareHands&&before.Vitals.Stamina<S2CombatCatalog.FistStamina||!CurrentS3Admission(actor)))return true;';assert s.count(a)==1;s=s.replace(a,b);changes[p]=(old,s)
p=base+'Runtime/S1Game.cs';old=(R/p).read_text();s=old.replace('if((S1ItemTemplate)handItem.Template==S1ItemTemplate.Knife)local.Request(S2Action.Melee);','if(local.Hands.Value.ToString()==Guid.Empty.ToString("D")||(S1ItemTemplate)handItem.Template==S1ItemTemplate.Knife)local.Request(S2Action.Melee);');assert s!=old;changes[p]=(old,s)
rows=[];patch=[]
for p,(old,new) in changes.items():
 for folder,txt in [('before',old),('proposed',new)]:
  q=D/folder/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_text(txt)
 H=lambda s:hashlib.sha256(s.encode()).hexdigest();rows.append({'path':p,'beforeSha256':H(old),'proposedSha256':H(new)});patch+=difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile='a/'+p,tofile='b/'+p)
(D/'fists-combat.patch').write_text(''.join(patch));(D/'manifest.json').write_text(json.dumps({'status':'STAGED_NOT_ACTIVE_NOT_COMPILED_NOT_COMPLETE_WEAPON_CLASS','files':rows,'scope':'unarmed server-authoritative PvP/population melee with range/facing/LOS/space/protection/cooldown/body/admission guards; atomic stamina+damage+corpse/events; blunt damage preserves old wounds, no new wound. Knife receipt bytes unchanged; new fist marker binds accepted request style.','stillRequired':['pure invariants and exact legacy receipt check','scoped compile','confirmed animation/counter + protocol rollout','first-person hands and remote animation using licensed existing rig','actual two-client damage/armor/LOS/no-item-loss/replay game route'],'newTemplateSaveSchemaFields':False},indent=2)+'\n');print({'staged':len(rows),'productChanged':False})

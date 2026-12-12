using System;
using System.Linq;
namespace DevGame.S1
{
    // Единственный каталог начальных S2 рецептов. Время непрерывных действий проверяет authority.
    public static class S2Catalog
    {
        public const float OxygenCapacitySeconds=30,DrowningChestHpPerSecond=10;
        public const float FoodRelief=30,WaterRelief=25,MedkitHp=20;
        public const int WaterPortionMl=250;
        public const int BandageCloth=2;
        public const float HandsSeconds=.6f,FoodSeconds=5,BandageSeconds=5,CraftSeconds=15,FieldRepairSeconds=30;
        public const float MedkitSeconds=10; // Рецепт малой аптечки, HP-002/BAL-029; не реанимация.
        public static float CraftDuration(int xp)=>CraftSeconds*(1-.3f*S2Skills.Level(xp)/100f);
        public static float RepairDuration(int xp)=>FieldRepairSeconds*(1-.3f*S2Skills.Level(xp)/100f);
    }
    public sealed class S2AidProposal
    {
        public ExpeditionState Actor {get;}
        public ExpeditionState Target {get;}
        internal S2AidProposal(ExpeditionState actor,ExpeditionState target){Actor=actor;Target=target;}
    }
    public struct S2Environment
    {
        public bool Sprinting,HeavyLoad,Sleeping,Raining,Swimming,Submerged;
        public float AmbientTemperature;
        // Только server exposure sample, включённый в тот же единственный physiology tick.
        public bool PsiSource;
        public float RadiationPerSecond,PsiPerSecond,RadiationReliefPerSecond,PsiReliefPerSecond;
        public float ArtifactStaminaRecovery,ArtifactTemperatureResistance,ArtifactBleedingReduction;
    }
    public static partial class S2Rules
    {
        private static ExpeditionState Edit(ExpeditionState state,bool conscious=true,bool allowSleeping=false)
        {state.Validate();if(state.Vitals.Life==S2LifeState.Dead||conscious&&state.Vitals.Life!=S2LifeState.Conscious||conscious&&!allowSleeping&&state.Vitals.Sleeping)throw new InvalidOperationException("Действие недоступно в этом состоянии");return state.Copy();}
        private static S1InventoryItem Item(ExpeditionState s,Guid id)=>s.Items.SingleOrDefault(i=>i.Id==id)??throw new InvalidOperationException("Предмет не найден");
        private static void Free(ExpeditionState s,Guid id){if(s.Craft!=null&&s.Craft.IngredientId==id)throw new InvalidOperationException("Предмет закреплён за изготовлением");}
        private static ExpeditionState Done(ExpeditionState s){s.SyncHealth();s.Validate();return s;}
        public static ExpeditionState ProposeHands(ExpeditionState current,Guid uid)
        {
            var n=Edit(current);if(uid==n.HandsId)return n;
            var item=uid==Guid.Empty?null:Item(n,uid);if(item!=null){Free(n,uid);if(item.ParentId!=Guid.Empty||item.Slot!=S1ItemSlot.Storage&&item.Slot!=S1ItemSlot.Weapon)throw new InvalidOperationException("Сначала снимите предмет с крепления");}
            var old=n.Items.SingleOrDefault(i=>i.Slot==S1ItemSlot.Hands);if(old!=null)old.Slot=S3WeaponCatalog.IsFirearm(old.Template)&&!n.Items.Any(i=>i.Id!=old.Id&&i.Id!=uid&&i.Slot==S1ItemSlot.Weapon)?S1ItemSlot.Weapon:S1ItemSlot.Storage;
            if(item!=null)item.Slot=S1ItemSlot.Hands;return Done(n);
        }
        // Вызывать только после авторитетного завершения порции; сам proposal I/O не производит.
        public static ExpeditionState ProposeUse(ExpeditionState current,Guid uid,S2BodyPart part,out string result)
        {var n=Edit(current);ApplyUse(n,n,uid,part,out result);return Done(n);}
        public static S2AidProposal ProposeAid(ExpeditionState actor,ExpeditionState target,Guid uid,S2BodyPart part,out string result)
        {
            if(actor.CharacterId==target.CharacterId)throw new InvalidOperationException("Для помощи нужен другой персонаж");
            var a=Edit(actor);var t=Edit(target,false);ApplyUse(a,t,uid,part,out result);Done(a);Done(t);return new S2AidProposal(a,t);
        }
        private static void ApplyUse(ExpeditionState actor,ExpeditionState target,Guid uid,S2BodyPart part,out string result)
        {
            S2Vitals.Maximum(part);var item=Item(actor,uid);Free(actor,uid);if(actor.HandsId!=uid)throw new InvalidOperationException("Вещь нужно взять в руки");
            var v=target.Vitals;int p=(int)part;bool useful=false;
            switch(item.Template)
            {
                case S1ItemTemplate.Food:
                    if(actor!=target)throw new InvalidOperationException("Кормление другого не поддерживается этим рецептом");useful=v.Hunger<100;v.Hunger=Math.Min(100,v.Hunger+S2Catalog.FoodRelief);result="Порция еды съедена";break;
                case S1ItemTemplate.Water:
                    if(actor!=target)throw new InvalidOperationException("Поение другого не поддерживается этим рецептом");useful=v.Thirst<100;v.Thirst=Math.Min(100,v.Thirst+S2Catalog.WaterRelief*Math.Min(item.WaterMl,S2Catalog.WaterPortionMl)/S2Catalog.WaterPortionMl);result="Вода выпита";break;
                case S1ItemTemplate.Bandage:useful=v.Bleeding[p]>0;v.Bleeding[p]=0;result="Кровотечение остановлено";break;
                case S1ItemTemplate.Medkit:
                    float h=Math.Min(S2Vitals.Maximum(part)*.6f,v.Parts[p]+S2Catalog.MedkitHp);useful=h>v.Parts[p];if(useful)v.Parts[p]=h;result="Рана обработана";break;
                default:ApplyMedicalItem(actor,target,item,part,out result);return;
            }
            if(!useful)throw new InvalidOperationException("Применение не даст результата");if((item.Template==S1ItemTemplate.Food||item.Template==S1ItemTemplate.Water)&&item.Contaminated)ExposeFood(target);
            if(item.Template==S1ItemTemplate.Water)actor.DrinkS2(uid);else actor.ConsumeS2(uid,1);
            if(item.Template==S1ItemTemplate.Bandage||item.Template==S1ItemTemplate.Medkit)actor.Skills.Reward(ref actor.Skills.MedicineXp);
            v.Evaluate();
        }
        public static ExpeditionState ProposeDamage(ExpeditionState current,S2BodyPart part,float amount,byte bleeding=0,bool fracture=false)
        {
            S2Vitals.Range(amount,0,500);if(bleeding>2)throw new ArgumentOutOfRangeException(nameof(bleeding));S2Vitals.Maximum(part);
            var n=Edit(current,false);int p=(int)part;n.Vitals.Parts[p]=Math.Max(0,n.Vitals.Parts[p]-amount);n.Vitals.Sleeping=false;if(amount>0&&(n.Vitals.OpenWounds&(1<<p))==0){n.Vitals.OpenWounds|=(byte)(1<<p);n.Vitals.WoundExposureSeconds[p]=0;}n.Vitals.Pain=Math.Min(100,n.Vitals.Pain+amount*.5f);n.Vitals.Shock=Math.Min(100,n.Vitals.Shock+amount*.4f);n.Vitals.Bleeding[p]=Math.Max(n.Vitals.Bleeding[p],bleeding);if(fracture||S2InjuryProfile.CausesFracture(part,amount,n.Vitals.Parts[p])){n.Vitals.Fractures|=(byte)(1<<p);n.Vitals.StabilizedFractures&=(byte)~(1<<p);}n.Vitals.Evaluate();n.Craft=null;return Done(n);
        }
        internal static float ClothingInsulation(ExpeditionState state)
        {
            float total=0;
            foreach(var item in state.Items)
            {
                float layer=item.Template==S1ItemTemplate.Torso&&item.Slot==S1ItemSlot.Torso?.25f:
                    item.Template==S1ItemTemplate.Pants&&item.Slot==S1ItemSlot.Pants?.15f:
                    item.Template==S1ItemTemplate.Boots&&item.Slot==S1ItemSlot.Boots?.1f:
                    item.Template==S1ItemTemplate.EmissionProtection&&item.Slot==S1ItemSlot.Armor?.35f:0;
                total+=layer*Math.Max(0,Math.Min(1,item.H/100));
            }
            return Math.Min(.75f,total);
        }
        // Pure simulation: root supplies elapsed only for a body currently simulated in this world.
        public static ExpeditionState ProposeTick(ExpeditionState current,float seconds,S2Environment env)
        {
            S2Vitals.Range(seconds,0,10);if(env.Submerged&&!env.Swimming)throw new ArgumentException("Погружённая голова требует водного объёма");S2Vitals.Range(env.AmbientTemperature,-60,60);foreach(float rate in new[]{env.RadiationPerSecond,env.PsiPerSecond})S2Vitals.Range(rate,0,500);foreach(float rate in new[]{env.RadiationReliefPerSecond,env.PsiReliefPerSecond})S2Vitals.Range(rate,0,25f/60);foreach(float benefit in new[]{env.ArtifactStaminaRecovery,env.ArtifactTemperatureResistance,env.ArtifactBleedingReduction})S2Vitals.Range(benefit,0,.5f);var n=Edit(current,false);var v=n.Vitals;float dryInsulation=ClothingInsulation(n);
            // Шаг <=1с ограничивает ошибку пересечения порогов; не зависит от renderer FPS.
            float left=seconds;while(left>0){float dt=Math.Min(1,left);left-=dt;float load=env.HeavyLoad?2:1;
                float drowning=0;if(env.Submerged){drowning=Math.Max(0,dt-v.OxygenSeconds);v.OxygenSeconds=Math.Max(0,v.OxygenSeconds-dt);}else v.OxygenSeconds=Math.Min(S2Catalog.OxygenCapacitySeconds,v.OxygenSeconds+dt*10);
                v.Parts[(int)S2BodyPart.Chest]=Math.Max(0,v.Parts[(int)S2BodyPart.Chest]-drowning*S2Catalog.DrowningChestHpPerSecond);
                v.Hunger=Math.Max(0,v.Hunger-dt*load*(1+Math.Max(0,10-env.AmbientTemperature)/70*(1-dryInsulation))/60);v.Thirst=Math.Max(0,v.Thirst-dt*load*(v.Diseases.HasFlag(S2Disease.FoodPoisoning)?3:1.5f)*(1+Math.Max(0,env.AmbientTemperature-30)/30*(.5f+.5f*dryInsulation))/60);v.Fatigue=Math.Max(0,Math.Min(100,v.Fatigue+dt*(v.Sleeping?-15:1)/60));
                if(env.Sprinting&&v.Life==S2LifeState.Conscious){v.Stamina=Math.Max(0,v.Stamina-15*dt);v.RestSeconds=0;}else{float eligible=Math.Max(0,dt-Math.Max(0,2-v.RestSeconds));v.RestSeconds=Math.Min(2,v.RestSeconds+dt);v.Stamina=Math.Min(n.StaminaMaximum,v.Stamina+12*eligible*(1+env.ArtifactStaminaRecovery)*v.FatigueRecoveryMultiplier());}
                float bleed=v.Bleeding.Sum(b=>b==2?60:b==1?20:0);v.BloodMl=Math.Max(0,v.BloodMl-bleed*dt/60*(1-env.ArtifactBleedingReduction));
                // Стартовый климатический профиль: внешний холод/жара тянут температуру постепенно.
                v.Wetness=Math.Max(0,Math.Min(100,v.Wetness+dt*(env.Swimming?10:env.Raining?1:-.1f)));
                // Own gameplay profile: worn, damaged and wet layers lose thermal protection.
                // No new save fields; Wetness remains the simulated body's existing saved value.
                float wet=v.Wetness/100f,insulation=dryInsulation*(1-.8f*wet);
                float cold=Math.Max(0,10-env.AmbientTemperature)/30,heat=Math.Max(0,env.AmbientTemperature-35)/15;
                float target=37-cold*(2+wet)*(1-insulation)+heat*2*(1+.5f*dryInsulation);
                v.Temperature=Math.Max(20,Math.Min(45,v.Temperature+(target-v.Temperature)*dt/600*(1-env.ArtifactTemperatureResistance)));
                if(v.Temperature<35)v.Diseases|=S2Disease.Hypothermia;
                v.Radiation=Math.Max(0,Math.Min(100,v.Radiation+(env.RadiationPerSecond-env.RadiationReliefPerSecond)*dt));
                v.Psi=Math.Max(0,Math.Min(100,v.Psi+(env.PsiPerSecond-env.PsiReliefPerSecond-(env.PsiSource?0:2f/60))*dt));
                // Health=sum(parts)/5: 1 part-HP/s распределённо = 1 displayed HP/5s на критическую шкалу.
                float hazardCriticalDamage=(v.Radiation>=100?1f:0)+(v.Psi>=100?1f:0);
                if(hazardCriticalDamage>0){v.Shock=Math.Min(100,v.Shock+hazardCriticalDamage*.2f*dt);v.Sleeping=false;}
                float damage=(v.Diseases.HasFlag(S2Disease.WoundInfection)?.01f:0)+(v.Hunger==0?.02f:0)+(v.Thirst==0?.03f:0)+(v.Temperature<33||v.Temperature>41?.1f:0)+hazardCriticalDamage;
                for(int i=0;i<7;i++)v.Parts[i]=Math.Max(0,v.Parts[i]-damage*dt*S2Vitals.Maximum((S2BodyPart)i)/500);
                TickWounds(n,dt);v.Evaluate();if(v.Life==S2LifeState.Unconscious)v.UnconsciousSeconds=Math.Min(31536000,v.UnconsciousSeconds+dt);if(v.Life==S2LifeState.Dead)break;
            }
            if(v.Life!=S2LifeState.Conscious)n.Craft=null;return Done(n);
        }
        public static ExpeditionState StartCraftBandage(ExpeditionState current,Guid jobId,Guid clothId,Guid resultId)
        {
            var n=Edit(current);if(n.Craft!=null||jobId==Guid.Empty||resultId==Guid.Empty||jobId==resultId||n.Items.Any(i=>i.Id==resultId||i.Id==jobId))throw new InvalidOperationException("Неверная задача изготовления");var cloth=Item(n,clothId);if(cloth.Template!=S1ItemTemplate.Cloth||cloth.Quantity<2)throw new InvalidOperationException("Нужно две единицы ткани");n.Craft=new S2CraftJob{Id=jobId,IngredientId=clothId,ResultId=resultId};return Done(n);
        }
        public static ExpeditionState CancelCraft(ExpeditionState current,Guid jobId)
        {var n=Edit(current,false);if(n.Craft==null||n.Craft.Id!=jobId)throw new InvalidOperationException("Задача не найдена");n.Craft=null;return Done(n);}
        public static ExpeditionState CompleteCraft(ExpeditionState current,Guid jobId)
        {
            var n=Edit(current);if(n.Craft==null||n.Craft.Id!=jobId)throw new InvalidOperationException("Задача не найдена");n.RequireAdditionAllowed();var job=n.Craft;var source=Item(n,job.IngredientId);string origin=source.Origin;n.Craft=null;n.ConsumeS2(source.Id,2);n.AddS2(S1ItemTemplate.Bandage,job.ResultId,1,origin);n.RequireAdditionAllowed();n.Skills.Reward(ref n.Skills.CraftingXp);if(n.SurvivalQuest==1)n.MissionCraftedItem=job.ResultId;return Done(n);
        }
        public static ExpeditionState ProposeFieldRepair(ExpeditionState current,Guid rifleId,Guid kitId,Guid metalId)
        {
            var n=Edit(current);var rifle=Item(n,rifleId);var kit=Item(n,kitId);var metal=Item(n,metalId);Free(n,metalId);Free(n,kitId);
            if(n.HandsId!=kitId)throw new InvalidOperationException("Ремонтный набор нужно взять в руки");
            if(!S3WeaponCatalog.IsFirearm(rifle.Template)||kit.Template!=S1ItemTemplate.RepairKit||metal.Template!=S1ItemTemplate.Metal||rifle.H<=0||rifle.M<20)throw new InvalidOperationException("Полевой ремонт недоступен");
            float target=Math.Max(rifle.H,rifle.M*.6f);float loss=(target-rifle.H)*.1f*(1-.5f*S2Skills.Level(n.Skills.RepairXp)/100f);float h=Math.Min(target,rifle.M-loss);
            if(h<=rifle.H)throw new InvalidOperationException("Ремонт не улучшит состояние");rifle.M-=loss;rifle.H=h;n.ConsumeS2(metalId,1);n.ConsumeS2(kitId,1);n.Skills.Reward(ref n.Skills.RepairXp);return Done(n);
        }
        // Планы — серверный резерв конкретных UID. Не сериализуются в Format4 и не меняют вход.
        // Authority удерживает резерв, проверяет станцию/дистанцию/окно/прерывания; отмена отбрасывает план.
        public static S2RepairPlan StartProfessionalRepair(ExpeditionState current,Guid targetUid,Guid toolUid,Guid clothUid,Guid metalUid)
        {
            var n=Edit(current);if(n.Craft!=null)throw new InvalidOperationException("Сначала завершите или отмените изготовление");
            var target=Item(n,targetUid);Free(n,targetUid);var variant=S2RepairCatalog.Variant(target.Template);
            int required=target.H==0?S2RepairCatalog.ComplexSkill:variant.MinimumSkill;
            if(S2Skills.Level(n.Skills.RepairXp)<required)throw new InvalidOperationException("Недостаточный навык профессионального ремонта");
            if(target.M<S2RepairCatalog.MinimumMaximum)throw new InvalidOperationException("Вещь утратила ремонтопригодность");
            float skill=S2Skills.Level(n.Skills.RepairXp)/100f;
            float t=Math.Max(target.H,Math.Min(target.M*(.7f+.3f*skill),target.M));
            float m=target.M-(t-target.H)*S2RepairCatalog.MaximumLoss*(1-.5f*skill),h=Math.Min(t,m);
            if(h<=target.H)throw new InvalidOperationException("Ремонт не улучшит состояние");
            var plan=new S2RepairPlan(n,target,toolUid,clothUid,metalUid,variant,required,h,m);
            ValidateProfessionalRepair(n,plan);return plan;
        }
        static void Material(ExpeditionState state,Guid uid,S1ItemTemplate type,int quantity)
        {
            if(quantity==0){if(uid!=Guid.Empty)throw new InvalidOperationException("Для варианта не нужен этот материал");return;}
            var item=Item(state,uid);Free(state,uid);
            if(item.Template!=type||item.Quantity<quantity||item.ParentId!=Guid.Empty)throw new InvalidOperationException("Недостаточно выбранного материала");
        }
        static void ValidateProfessionalRepair(ExpeditionState state,S2RepairPlan plan)
        {
            if(plan==null||state.CharacterId!=plan.CharacterId||state.BodyId!=plan.BodyId)throw new InvalidOperationException("Резерв ремонта другого персонажа или тела");
            var target=Item(state,plan.TargetUid);var tool=Item(state,plan.ToolUid);Free(state,plan.TargetUid);Free(state,plan.ToolUid);
            if(target.Template!=plan.Template||target.H!=plan.OriginalH||target.M!=plan.OriginalM)throw new InvalidOperationException("Исходная вещь изменилась; начните ремонт заново");
            if(tool.Template!=S1ItemTemplate.RepairKit||tool.H<=0||state.HandsId!=plan.ToolUid)throw new InvalidOperationException("Нужен ремонтный набор в руках");
            if(S2Skills.Level(state.Skills.RepairXp)<plan.RequiredSkill||state.Money<plan.MoneyCost)throw new InvalidOperationException("Не хватает навыка или денег на ремонт");
            Material(state,plan.ClothUid,S1ItemTemplate.Cloth,plan.ClothCount);Material(state,plan.MetalUid,S1ItemTemplate.Metal,plan.MetalCount);
        }
        public static ExpeditionState CompleteProfessionalRepair(ExpeditionState current,S2RepairPlan plan)
        {
            var n=Edit(current);if(n.Craft!=null)throw new InvalidOperationException("Предметы заняты изготовлением");ValidateProfessionalRepair(n,plan);
            var target=Item(n,plan.TargetUid);target.H=plan.ResultH;target.M=plan.ResultM;
            if(plan.ClothCount>0)n.ConsumeS2(plan.ClothUid,plan.ClothCount);if(plan.MetalCount>0)n.ConsumeS2(plan.MetalUid,plan.MetalCount);
            n.ConsumeS2(plan.ToolUid,1);n.Money-=plan.MoneyCost;n.Skills.Reward(ref n.Skills.RepairXp);return Done(n);
        }
        public static S2RecipePlan StartRecipe(ExpeditionState current,S2CraftRecipe recipe,Guid clothUid,Guid metalUid,Guid resultUid)
        {
            var n=Edit(current);var definition=S2RecipeCatalog.Definition(recipe);
            var plan=new S2RecipePlan(n,definition,clothUid,metalUid,resultUid);ValidateRecipe(n,plan);return plan;
        }
        static void ValidateRecipe(ExpeditionState state,S2RecipePlan plan)
        {
            if(plan==null||state.CharacterId!=plan.CharacterId||state.BodyId!=plan.BodyId||state.Craft!=null)throw new InvalidOperationException("Резерв рецепта недоступен");
            var definition=S2RecipeCatalog.Definition(plan.Recipe);
            if(S2Skills.Level(state.Skills.CraftingXp)<definition.MinimumSkill)throw new InvalidOperationException("Недостаточный навык изготовления");
            if(plan.ResultUid==Guid.Empty||state.Items.Any(i=>i.Id==plan.ResultUid))throw new InvalidOperationException("Неверный UID результата");
            Material(state,plan.ClothUid,S1ItemTemplate.Cloth,plan.ClothCount);Material(state,plan.MetalUid,S1ItemTemplate.Metal,plan.MetalCount);state.RequireAdditionAllowed();
        }
        public static ExpeditionState CompleteRecipe(ExpeditionState current,S2RecipePlan plan)
        {
            var n=Edit(current);ValidateRecipe(n,plan);var definition=S2RecipeCatalog.Definition(plan.Recipe);
            n.ConsumeS2(plan.ClothUid,plan.ClothCount);n.ConsumeS2(plan.MetalUid,plan.MetalCount);n.AddS2(definition.Result,plan.ResultUid,1,"ordinary");n.RequireAdditionAllowed();n.Skills.Reward(ref n.Skills.CraftingXp);return Done(n);
        }
        // Возврат общего harvest proposal: истощение источника root фиксирует вместе с этим состоянием.
        public static ExpeditionState ProposeGather(ExpeditionState current,S1ItemTemplate type,Guid itemId,int count)
        {
            if(type!=S1ItemTemplate.Cloth&&type!=S1ItemTemplate.Metal&&type!=S1ItemTemplate.RepairKit)throw new InvalidOperationException("Неизвестный ресурс");var n=Edit(current);n.RequireAdditionAllowed();n.AddS2(type,itemId,count,"ordinary");n.RequireAdditionAllowed();return Done(n);
        }
    }
    public sealed partial class ExpeditionState
    {
        internal void DrinkS2(Guid id){var item=items.Single(i=>i.Id==id);item.WaterMl=Math.Max(0,item.WaterMl-S2Catalog.WaterPortionMl);item.Quantity=(item.WaterMl+999)/1000;if(item.Quantity==0)items.Remove(item);}
        internal void ConsumeS2(Guid id,int count){var item=items.Single(i=>i.Id==id);if(count<=0||item.Quantity<count)throw new InvalidOperationException("Недостаточно материала");item.Quantity-=count;if(item.Quantity==0)items.Remove(item);}
        internal void AddS2(S1ItemTemplate type,Guid id,int count,string origin){if(id==Guid.Empty||items.Any(i=>i.Id==id)||count<=0||count>S1InventoryCatalog.StackLimit(type))throw new InvalidOperationException("Неверный результат");items.Add(new S1InventoryItem{Id=id,Template=type,Quantity=count,Origin=origin,Slot=S1ItemSlot.Storage,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(type)});}
    }
}

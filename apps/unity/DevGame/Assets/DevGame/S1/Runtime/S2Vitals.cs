using System;
using System.IO;
using System.Linq;
namespace DevGame.S1
{
    public enum S2BodyPart:byte { Head, Chest, Abdomen, LeftArm, RightArm, LeftLeg, RightLeg }
    public enum S2LifeState:byte { Conscious, Unconscious, Dead }
    [Flags] public enum S2Disease:byte { None=0, FoodPoisoning=1, WoundInfection=2, Hypothermia=4 }
    public static class S2InjuryProfile
    {
        // Стартовый профиль травм S2; не подмена канонических значений BAL.
        public const float FractureDamage=30,FractureRemainingFraction=.5f;
        public static bool CausesFracture(S2BodyPart part,float damage,float remainingHealth)
            =>part>=S2BodyPart.LeftArm&&part<=S2BodyPart.RightLeg&&damage>=FractureDamage&&remainingHealth<=S2Vitals.Maximum(part)*FractureRemainingFraction;
    }
    public sealed class S2Vitals
    {
        public float[] Parts={40,100,80,60,60,80,80};
        public byte[] Bleeding=new byte[7]; // 0/1/2: нет/малое/большое, BAL-027.
        public byte Fractures,StabilizedFractures,OpenWounds;
        public float[] WoundExposureSeconds=new float[7];
        public int[] WoundExposureCount=new int[7];
        public int FoodExposureCount;
        public bool Sleeping;
        public S2Disease Diseases;
        public float BloodMl=5000,Pain,Shock,Hunger=100,Thirst=100,Stamina=100,Temperature=37,Wetness,Fatigue,Radiation,Psi;
        public float UnconsciousSeconds,RestSeconds,OxygenSeconds=30;
        public S2LifeState Life;
        public S2Vitals Copy(){var n=(S2Vitals)MemberwiseClone();n.Parts=(float[])Parts.Clone();n.Bleeding=(byte[])Bleeding.Clone();n.WoundExposureSeconds=(float[])WoundExposureSeconds.Clone();n.WoundExposureCount=(int[])WoundExposureCount.Clone();return n;}
        public static float Maximum(S2BodyPart part){switch(part){case S2BodyPart.Head:return 40;case S2BodyPart.Chest:return 100;case S2BodyPart.Abdomen:case S2BodyPart.LeftLeg:case S2BodyPart.RightLeg:return 80;case S2BodyPart.LeftArm:case S2BodyPart.RightArm:return 60;default:throw new ArgumentOutOfRangeException(nameof(part));}}
        float LimbFunction(S2BodyPart part)
        {
            int p=(int)part;float health=.5f+.5f*Math.Max(0,Math.Min(1,Parts[p]/Maximum(part)));byte bit=(byte)(1<<p);
            if((Fractures&bit)!=0)health*=((StabilizedFractures&bit)!=0?.85f:.6f);return health;
        }
        // Fatigue uses the existing saved 0..100 scale; ordinary movement is unchanged until 60.
        // No forced sleep/unconsciousness: rest remains an explicit player action.
        public float FatigueSeverity()=>Math.Max(0,Math.Min(1,(Fatigue-60f)/40f));
        public float FatigueRecoveryMultiplier()=>1f-.6f*FatigueSeverity();
        public float LegMovementMultiplier()=>(1f-.25f*FatigueSeverity())*Math.Min(LimbFunction(S2BodyPart.LeftLeg),LimbFunction(S2BodyPart.RightLeg));
        // 1 — здоровые руки; большее значение увеличивает качание/отдачу, не урон.
        public float ArmStabilityMultiplier()=>(1f+.5f*FatigueSeverity())/Math.Min(LimbFunction(S2BodyPart.LeftArm),LimbFunction(S2BodyPart.RightArm));
        internal void Evaluate()
        {
            if(Life==S2LifeState.Dead)return;
            // Критическая кровопотеря: нейтральный каталог S2, 0 мл. Порог сознания BAL-021.
            if(Parts[0]<=0||Parts[1]<=0||BloodMl<=0){Life=S2LifeState.Dead;Sleeping=false;Stamina=0;return;}
            if(BloodMl<=2500||Shock>=80){if(Life!=S2LifeState.Unconscious)UnconsciousSeconds=0;Life=S2LifeState.Unconscious;Sleeping=false;}
            // Самостоятельного пробуждения нет (HP-003).
        }
        internal void Validate()
        {
            if(Parts==null||Parts.Length!=7||Bleeding==null||Bleeding.Length!=7||Fractures>127||StabilizedFractures>127||OpenWounds>127||(StabilizedFractures&~Fractures)!=0||WoundExposureSeconds==null||WoundExposureSeconds.Length!=7||WoundExposureCount==null||WoundExposureCount.Length!=7||FoodExposureCount<0||((byte)Diseases&~7)!=0||!Enum.IsDefined(typeof(S2LifeState),Life))throw new InvalidDataException("S2_VITALS_SHAPE");
            for(int i=0;i<7;i++){Range(Parts[i],0,Maximum((S2BodyPart)i));Range(WoundExposureSeconds[i],0,600);if(WoundExposureCount[i]<0)throw new InvalidDataException("S2_WOUND_COUNT");if(Bleeding[i]>2)throw new InvalidDataException("S2_BLEEDING");}
            Range(BloodMl,0,5000);Range(Stamina,0,125);foreach(var f in new[]{Pain,Shock,Hunger,Thirst,Wetness,Fatigue,Radiation,Psi})Range(f,0,100);
            Range(Temperature,20,45);Range(UnconsciousSeconds,0,31536000);Range(RestSeconds,0,2);Range(OxygenSeconds,0,30);
            if(Sleeping&&Life!=S2LifeState.Conscious)throw new InvalidDataException("S2_SLEEP_LIFE");
            if(Life==S2LifeState.Conscious&&(BloodMl<=2500||Shock>=80||Parts[0]==0||Parts[1]==0)||Life!=S2LifeState.Dead&&(BloodMl==0||Parts[0]==0||Parts[1]==0))throw new InvalidDataException("S2_LIFE_INVARIANT");
        }
        internal static void Range(float value,float min,float max){if(float.IsNaN(value)||float.IsInfinity(value)||value<min||value>max)throw new InvalidDataException("S2_RANGE");}
    }
    public sealed class S2Skills
    {
        public int GeneralXp,MedicineXp,CraftingXp,RepairXp;
        public static int Level(int xp)=>Math.Min(100,(int)Math.Sqrt(xp/50d));
        public S2Skills Copy()=>(S2Skills)MemberwiseClone();
        internal void Validate(){if(GeneralXp<0||MedicineXp<0||CraftingXp<0||RepairXp<0)throw new InvalidDataException("S2_SKILL_XP");}
        public void AwardGeneralXp(int amount){GeneralXp=CappedGrowthXp(GeneralXp,amount,ExpeditionState.MaximumGeneralExperience);}
        internal void Reward(ref int skill){AwardGeneralXp(5);skill=CappedGrowthXp(skill,5,ExpeditionState.MaximumSkillExperience);}
        internal static int CappedGrowthXp(int current,int amount,int maximum)
        {if(current<0||amount<0)throw new ArgumentOutOfRangeException(nameof(amount));return current>=maximum?current:(int)Math.Min(maximum,(long)current+amount);}
    }
    public sealed class S2CraftJob
    {
        public Guid Id,IngredientId,ResultId;
        public S2CraftJob Copy()=>(S2CraftJob)MemberwiseClone();
    }
    public sealed partial class ExpeditionState
    {
        public S2Vitals Vitals=new S2Vitals();
        public S2Skills Skills=new S2Skills();
        public S2CraftJob Craft;
        public Guid HandsId=>items.FirstOrDefault(i=>i.Slot==S1ItemSlot.Hands)?.Id??Guid.Empty;
        internal void SyncHealth(){Health=Vitals.Parts.Sum()/5f;}
        private void MigrateS2(){Identity=S2Identity.Create(CharacterId);BodyId=S1InventoryCatalog.DeterministicId(CharacterId,"legacy-body");for(int i=0;i<7;i++)Vitals.Parts[i]=S2Vitals.Maximum((S2BodyPart)i)*Health/100f;Vitals.Evaluate();}
        private void ValidateS2()
        {
            ValidateLifeMetadata();if(Identity==null)throw new InvalidDataException("S2_IDENTITY_MISSING");Identity.Validate();ValidateRadioMetadata();
            if(Vitals==null||Skills==null)throw new InvalidDataException("S2_STATE");Vitals.Validate();Skills.Validate();S2Vitals.Range(Vitals.Stamina,0,StaminaMaximum);
            if(Math.Abs(Health-Vitals.Parts.Sum()/5f)>.001f)throw new InvalidDataException("S2_HEALTH_PROJECTION");
            if(Craft!=null&&(Craft.Id==Guid.Empty||Craft.ResultId==Guid.Empty||Craft.ResultId==Craft.Id||items.Any(i=>i.Id==Craft.ResultId||i.Id==Craft.Id)||!items.Any(i=>i.Id==Craft.IngredientId&&i.Template==S1ItemTemplate.Cloth&&i.Quantity>=2)))throw new InvalidDataException("S2_CRAFT_RESERVE");
        }
        private void WriteS2(BinaryWriter w)
        {
            foreach(float h in Vitals.Parts)w.Write(h);foreach(byte b in Vitals.Bleeding)w.Write(b);w.Write(Vitals.Fractures);w.Write((byte)Vitals.Diseases);w.Write((byte)Vitals.Life);
            foreach(float f in new[]{Vitals.BloodMl,Vitals.Pain,Vitals.Shock,Vitals.Hunger,Vitals.Thirst,Vitals.Stamina,Vitals.Temperature,Vitals.Wetness,Vitals.Fatigue,Vitals.Radiation,Vitals.Psi,Vitals.UnconsciousSeconds,Vitals.RestSeconds,Vitals.OxygenSeconds})w.Write(f);
            w.Write(Skills.GeneralXp);w.Write(Skills.MedicineXp);w.Write(Skills.CraftingXp);w.Write(Skills.RepairXp);w.Write(Craft!=null);if(Craft!=null){w.Write(Craft.Id.ToByteArray());w.Write(Craft.IngredientId.ToByteArray());w.Write(Craft.ResultId.ToByteArray());}WriteLifeMetadata(w);WriteMedicalMetadata(w);
        }
        private void ReadS2(BinaryReader r)
        {
            for(int i=0;i<7;i++)Vitals.Parts[i]=r.ReadSingle();for(int i=0;i<7;i++)Vitals.Bleeding[i]=r.ReadByte();Vitals.Fractures=r.ReadByte();Vitals.Diseases=(S2Disease)r.ReadByte();Vitals.Life=(S2LifeState)r.ReadByte();
            Vitals.BloodMl=r.ReadSingle();Vitals.Pain=r.ReadSingle();Vitals.Shock=r.ReadSingle();Vitals.Hunger=r.ReadSingle();Vitals.Thirst=r.ReadSingle();Vitals.Stamina=r.ReadSingle();Vitals.Temperature=r.ReadSingle();Vitals.Wetness=r.ReadSingle();Vitals.Fatigue=r.ReadSingle();Vitals.Radiation=r.ReadSingle();Vitals.Psi=r.ReadSingle();Vitals.UnconsciousSeconds=r.ReadSingle();Vitals.RestSeconds=r.ReadSingle();Vitals.OxygenSeconds=r.ReadSingle();Skills.GeneralXp=r.ReadInt32();Skills.MedicineXp=r.ReadInt32();Skills.CraftingXp=r.ReadInt32();Skills.RepairXp=r.ReadInt32();if(ReadBool(r))Craft=new S2CraftJob{Id=ReadId(r),IngredientId=ReadId(r),ResultId=ReadId(r)};ReadLifeMetadata(r);ReadMedicalMetadata(r);
        }
    }
}

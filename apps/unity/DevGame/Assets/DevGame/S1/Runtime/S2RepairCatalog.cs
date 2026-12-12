using System;
namespace DevGame.S1
{
    public sealed class S2RepairVariant
    {
        public S1ItemTemplate Template {get;}
        public int MinimumSkill {get;}
        public int ClothCount {get;}
        public int MetalCount {get;}
        public int MoneyCost {get;}
        internal S2RepairVariant(S1ItemTemplate template,int skill,int cloth,int metal,int money)
        {Template=template;MinimumSkill=skill;ClothCount=cloth;MetalCount=metal;MoneyCost=money;}
    }
    public static class S2RepairCatalog
    {
        public const int SimpleSkill=10,ComplexSkill=40;
        public const float MinimumMaximum=20,StationDistance=2,StationSeconds=60,MaximumLoss=.1f;
        public static S2RepairVariant Variant(S1ItemTemplate template)
        {
            // Стартовые варианты S2; материалы/цены — данные профиля, а не числа BAL.
            switch(template)
            {
                case S1ItemTemplate.S9:case S1ItemTemplate.P9:case S1ItemTemplate.M700:case S1ItemTemplate.Rifle:return new S2RepairVariant(template,ComplexSkill,1,2,20);
                case S1ItemTemplate.S9Magazine:case S1ItemTemplate.P9Magazine:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Magazine:return new S2RepairVariant(template,SimpleSkill,0,1,5);
                case S1ItemTemplate.Knife:return new S2RepairVariant(template,SimpleSkill,0,1,5);
                case S1ItemTemplate.ArmorVest:return new S2RepairVariant(template,ComplexSkill,2,1,15);
                case S1ItemTemplate.Helmet:return new S2RepairVariant(template,SimpleSkill,1,1,10);
                default:throw new InvalidOperationException("Для вещи нет профессионального варианта ремонта");
            }
        }
        public static float Duration(int repairXp)=>StationSeconds*(1-.3f*S2Skills.Level(repairXp)/100f);
        public static int MaterialCount(int baseCount,int repairXp)
            =>baseCount==0?0:Math.Max(1,(int)Math.Ceiling(baseCount*(1-.2f*S2Skills.Level(repairXp)/100f)));
    }
    public sealed class S2RepairPlan
    {
        public Guid CharacterId {get;}
        public Guid BodyId {get;}
        public Guid TargetUid {get;}
        public Guid ToolUid {get;}
        public Guid ClothUid {get;}
        public Guid MetalUid {get;}
        public S1ItemTemplate Template {get;}
        public float OriginalH {get;}
        public float OriginalM {get;}
        public float ResultH {get;}
        public float ResultM {get;}
        public float DurationSeconds {get;}
        public int RequiredSkill {get;}
        public int ClothCount {get;}
        public int MetalCount {get;}
        public int MoneyCost {get;}
        internal S2RepairPlan(ExpeditionState state,S1InventoryItem target,Guid tool,Guid cloth,Guid metal,S2RepairVariant variant,int requiredSkill,float h,float m)
        {CharacterId=state.CharacterId;BodyId=state.BodyId;TargetUid=target.Id;ToolUid=tool;ClothUid=cloth;MetalUid=metal;Template=target.Template;OriginalH=target.H;OriginalM=target.M;ResultH=h;ResultM=m;RequiredSkill=requiredSkill;ClothCount=S2RepairCatalog.MaterialCount(variant.ClothCount,state.Skills.RepairXp);MetalCount=S2RepairCatalog.MaterialCount(variant.MetalCount,state.Skills.RepairXp);MoneyCost=variant.MoneyCost;DurationSeconds=S2RepairCatalog.Duration(state.Skills.RepairXp);}
    }
    public enum S2CraftRecipe:byte { Medkit=1 }
    public sealed class S2RecipeDefinition
    {
        public S2CraftRecipe Recipe {get;}
        public S1ItemTemplate Result {get;}
        public int MinimumSkill {get;}
        public int ClothCount {get;}
        public int MetalCount {get;}
        public bool RequiresWorkbench=>true;
        public float BaseSeconds=>60;
        internal S2RecipeDefinition(S2CraftRecipe recipe,S1ItemTemplate result,int skill,int cloth,int metal)
        {Recipe=recipe;Result=result;MinimumSkill=skill;ClothCount=cloth;MetalCount=metal;}
        public float Duration(int craftingXp)=>BaseSeconds*(1-.3f*S2Skills.Level(craftingXp)/100f);
    }
    public static class S2RecipeCatalog
    {
        public static S2RecipeDefinition Definition(S2CraftRecipe recipe)
        {
            if(recipe!=S2CraftRecipe.Medkit)throw new InvalidOperationException("Неизвестный рецепт");
            return new S2RecipeDefinition(recipe,S1ItemTemplate.Medkit,10,2,1);
        }
    }
    public sealed class S2RecipePlan
    {
        public Guid CharacterId {get;}
        public Guid BodyId {get;}
        public S2CraftRecipe Recipe {get;}
        public Guid ClothUid {get;}
        public Guid MetalUid {get;}
        public Guid ResultUid {get;}
        public int ClothCount {get;}
        public int MetalCount {get;}
        public float DurationSeconds {get;}
        internal S2RecipePlan(ExpeditionState state,S2RecipeDefinition recipe,Guid cloth,Guid metal,Guid result)
        {CharacterId=state.CharacterId;BodyId=state.BodyId;Recipe=recipe.Recipe;ClothUid=cloth;MetalUid=metal;ResultUid=result;ClothCount=recipe.ClothCount;MetalCount=recipe.MetalCount;DurationSeconds=recipe.Duration(state.Skills.CraftingXp);}
    }
}

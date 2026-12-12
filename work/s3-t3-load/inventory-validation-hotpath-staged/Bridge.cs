using System.Reflection;
using System.Runtime.ExceptionServices;
using DevGame.S1;

static class InventoryValidationBridge
{
    static readonly FieldInfo Items=typeof(ExpeditionState).GetField("items",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly MethodInfo Weapons=typeof(ExpeditionState).GetMethod("ValidateWeapons",BindingFlags.Instance|BindingFlags.NonPublic);
    public static List<S1InventoryItem> RawItems(ExpeditionState state)=>(List<S1InventoryItem>)Items.GetValue(state);
    public static void ReplaceRawItems(ExpeditionState state,List<S1InventoryItem> items)=>Items.SetValue(state,items);
    public static void ValidateWeapons(ExpeditionState state)
    {
        try{Weapons.Invoke(state,null);}
        catch(TargetInvocationException error)when(error.InnerException!=null)
        {ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}
    }
    // Только отдельные invalid fixtures в памяти. После изменения НЕТ Validate/Encode/Copy до обеих Run.
    public static void Set(S1InventoryItem item,string property,object value)
        =>typeof(S1InventoryItem).GetProperty(property).SetValue(item,value);
}

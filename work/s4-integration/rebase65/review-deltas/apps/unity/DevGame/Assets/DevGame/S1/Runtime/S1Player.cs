--- Mac65
+++ S4-rebased65
@@ -11,4 +11,5 @@
     public sealed class S1Player : NetworkBehaviour
     {
+        public readonly NetworkVariable<FixedString64Bytes> S4WorldSpace=new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Owner);
         public readonly NetworkVariable<uint> Shots = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Owner);
         public readonly NetworkVariable<int> WeaponTemplate=new NetworkVariable<int>(0,NetworkVariableReadPermission.Owner);
@@ -71,4 +72,8 @@
         public readonly NetworkVariable<float> ActionDuration = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
         public readonly NetworkVariable<FixedString64Bytes> Hands = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Owner);
+        // Одна owner-only binding: смешанные body/admission/intensity кадры невозможны.
+        public readonly NetworkVariable<S4PopulationOwnerState> PopulationOwner = new NetworkVariable<S4PopulationOwnerState>(default, NetworkVariableReadPermission.Owner);
+        public void ProjectPopulationOwner(S4PopulationOwnerState state)
+        { if (!IsServer) throw new InvalidOperationException("S4_POPULATION_OWNER_SERVER"); PopulationOwner.Value = state; }
         public NetworkList<S2ItemView> Items;
         public System.Collections.Generic.IEnumerable<S2ItemView> ItemViews { get { for(int i=0;i<Items.Count;i++)yield return Items[i]; } }
@@ -133,4 +138,7 @@
         public void Project(ExpeditionState state, string message)
         {
+            var population = PopulationOwner.Value;
+            if (population.Body.ToString() != state.BodyId.ToString("D") || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping)
+            { population.Body = new FixedString64Bytes(state.BodyId.ToString("D")); population.Intensity = 0; population.RemainingSeconds = 0; PopulationOwner.Value = population; }
             Callsign.Value = new FixedString64Bytes(state.Identity.Callsign); PublicId.Value = new FixedString64Bytes(state.PublicCharacterId);
             EquipmentFlags.Value=(state.Items.Any(i=>i.Template==S1ItemTemplate.ArmorVest&&i.Slot==S1ItemSlot.Armor)?1:0)
@@ -162,4 +170,5 @@
             WeaponSwayMultiplier.Value=state.WeaponInstabilityMultiplier;
             float injury = state.Vitals.LegMovementMultiplier();
+            if(Game!=null&&Game.S4WorldProfile&&Math.Max(state.Vitals.Radiation,state.Vitals.Psi)>=50)injury*=.85f;
             float excess = Mathf.Max(0, state.WeightGrams - state.CarryLimitGrams);
             float load = Mathf.Max(.2f, 1f / (1f + 2f * excess / state.CarryLimitGrams));
@@ -193,5 +202,5 @@
                     case S1ItemTemplate.Battery: name = "Батарея"; break;
                     case S1ItemTemplate.ArtifactCase: name = "Защитный футляр"; break;
-                    default: name = "Артефакт"; break;
+                    default: name = S1InventoryCatalog.IsZoneEquipment(item.Template) ? S1InventoryCatalog.ZoneEquipmentName(item.Template) : Zone.ZonePartCatalog.TryGet(item.Template,out var zonePart) ? zonePart.Name : "Артефакт"; break;
                 }
                 text.Append(name).Append(" ×").Append(item.Quantity).Append(" · ").Append(item.Id.ToString("N").Substring(0, 8));

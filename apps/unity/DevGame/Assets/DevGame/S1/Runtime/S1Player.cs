using System.Linq;
using System;
using System.Text;
using DevGame.Prototype.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.S1
{
    [RequireComponent(typeof(PrototypeAvatar))]
    public sealed partial class S1Player : NetworkBehaviour
    {
        public readonly NetworkVariable<FixedString64Bytes> S4WorldSpace=new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<uint> Shots = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> WeaponTemplate=new NetworkVariable<int>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> WeaponCapacity=new NetworkVariable<int>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<byte> WeaponBolt=new NetworkVariable<byte>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<byte> WeaponChamber=new NetworkVariable<byte>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> WeaponAiming=new NetworkVariable<bool>(false,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<FixedString64Bytes> LastWeaponOperation=new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<byte> LastWeaponResult=new NetworkVariable<byte>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> WeaponAction=new NetworkVariable<int>(-1,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Ammo = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<FixedString4096Bytes> Inventory = new NetworkVariable<FixedString4096Bytes>(default, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> LoadedAmmo = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> LooseAmmo = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Weight = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> CarryLimit = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Battery = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> EquipmentFlags = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> DetectorActive = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Money = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> S3ControlBlocked = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<FixedString64Bytes> LastActionOperation = new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<byte> LastActionResult = new NetworkVariable<byte>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> WeaponInstability = new NetworkVariable<float>(1, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> WeaponSwayMultiplier = new NetworkVariable<float>(1, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> ArrivalSelectionAllowed = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> SurvivalQuest = new NetworkVariable<int>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Quest = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<FixedString512Bytes> Message = new NetworkVariable<FixedString512Bytes>(default, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Hunger = new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Thirst = new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Stamina = new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> StaminaMaximum = new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Blood = new NetworkVariable<float>(5000, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> RadioActive = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> RadioFrequencyKhz = new NetworkVariable<int>(30000, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Shock = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Fatigue = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Temperature = new NetworkVariable<float>(37, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Wetness = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Oxygen = new NetworkVariable<float>(30, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> Sleeping = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Fractures = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> StabilizedFractures = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Diseases = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> MedicineSkill = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> RepairSkill = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> CraftingSkill = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Pain = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Life = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone);
        public readonly NetworkVariable<ulong> InteractionClient = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<FixedString64Bytes> Callsign = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<FixedString64Bytes> PublicId = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<int> Appearance = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> SkinTone = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Hair = new NetworkVariable<int>(0);
        public readonly NetworkVariable<long> RespawnAt = new NetworkVariable<long>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> Level = new NetworkVariable<int>(1, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> ActionEnds = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> ActionDuration = new NetworkVariable<float>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<FixedString64Bytes> Hands = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Owner);
        // Одна owner-only binding: смешанные body/admission/intensity кадры невозможны.
        public readonly NetworkVariable<S4PopulationOwnerState> PopulationOwner = new NetworkVariable<S4PopulationOwnerState>(default, NetworkVariableReadPermission.Owner);
        public void ProjectPopulationOwner(S4PopulationOwnerState state)
        { if (!IsServer) throw new InvalidOperationException("S4_POPULATION_OWNER_SERVER"); PopulationOwner.Value = state; }
        public readonly NetworkVariable<S5MeleeMotion> MeleeMotion = new NetworkVariable<S5MeleeMotion>(default, NetworkVariableReadPermission.Everyone);
        Guid meleeVisualBody, meleeVisualItem;
        public void ProjectFistAttempt(Guid body, double started)
            => ProjectMeleeAttempt(body, Guid.Empty, 1, started);
        public void ProjectMeleeAttempt(Guid body, Guid item, byte style, double started)
        {
            if (!IsServer || body == Guid.Empty || style is < 1 or > 2 || (style == 1) != (item == Guid.Empty) || double.IsNaN(started) || double.IsInfinity(started)) throw new InvalidOperationException("S5_MELEE_VISUAL_SERVER_BINDING");
            uint sequence = unchecked(MeleeMotion.Value.Sequence + 1); if (sequence == 0) sequence = 1;
            meleeVisualBody = body; meleeVisualItem = item; MeleeMotion.Value = new S5MeleeMotion { Sequence = sequence, Started = started, Style = style };
        }
        public NetworkList<S2ItemView> Items;
        public System.Collections.Generic.IEnumerable<S2ItemView> ItemViews { get { for(int i=0;i<Items.Count;i++)yield return Items[i]; } }
        public NetworkList<float> BodyHealth;
        public NetworkList<byte> BodyBleeding;
        public S1Game Game { get; set; }
        public PrototypeAvatar Avatar { get; private set; }
        void Awake() { Avatar = GetComponent<PrototypeAvatar>(); Items = new NetworkList<S2ItemView>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server); BodyHealth = new NetworkList<float>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server); BodyBleeding = new NetworkList<byte>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server); }
        bool visualAppearanceAttempted;
        readonly System.Collections.Generic.List<Renderer> hiddenDead = new System.Collections.Generic.List<Renderer>();
        uint pendingRecoilShots;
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
        }
        void LifeChanged(int before,int after){if(before!=after)visualAppearanceAttempted=false;var visual=GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();if(visual!=null)visual.SuppressVisuals=after==(int)S2LifeState.Dead;if(after==(int)S2LifeState.Dead){foreach(var renderer in GetComponentsInChildren<Renderer>(true))if(renderer.enabled&&renderer.GetComponentInParent<Camera>()==null){hiddenDead.Add(renderer);renderer.enabled=false;}}else{foreach(var renderer in hiddenDead)if(renderer!=null)renderer.enabled=true;hiddenDead.Clear();}}
        public override void OnNetworkSpawn(){visualAppearanceAttempted=false;if(IsClient){var bodyPresentation=GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();if(bodyPresentation!=null)bodyPresentation.KeepPhysicalBodyVisible=true;Shots.OnValueChanged+=ShotsChanged;EquipmentFlags.OnValueChanged+=CosmeticChanged;Appearance.OnValueChanged+=CosmeticChanged;SkinTone.OnValueChanged+=CosmeticChanged;Hair.OnValueChanged+=CosmeticChanged;Life.OnValueChanged+=LifeChanged;ApplyCosmetics();LifeChanged(0,Life.Value);(GetComponent<S5MeleePresentation>()??gameObject.AddComponent<S5MeleePresentation>()).Configure(this);(GetComponent<S5RemoteHeldWeapon>()??gameObject.AddComponent<S5RemoteHeldWeapon>()).Configure(this);(GetComponent<S5KnifePresentation>()??gameObject.AddComponent<S5KnifePresentation>()).Configure(this);(GetComponent<S5P9RemotePose>()??gameObject.AddComponent<S5P9RemotePose>()).Configure(this);(GetComponent<S5S9RemotePose>()??gameObject.AddComponent<S5S9RemotePose>()).Configure(this);}}
        public override void OnNetworkDespawn(){var bodyPresentation=GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();if(bodyPresentation!=null)bodyPresentation.KeepPhysicalBodyVisible=false;pendingRecoilShots=0;visualAppearanceAttempted=false;Shots.OnValueChanged-=ShotsChanged;EquipmentFlags.OnValueChanged-=CosmeticChanged;Appearance.OnValueChanged-=CosmeticChanged;SkinTone.OnValueChanged-=CosmeticChanged;Hair.OnValueChanged-=CosmeticChanged;Life.OnValueChanged-=LifeChanged;}
        void LateUpdate()
        {
            if(IsServer)RefreshFirearmMotion();
            if(IsClient&&IsOwner){Avatar.WeaponInstability=WeaponInstability.Value;Avatar.WeaponSwayMultiplier=WeaponSwayMultiplier.Value;ApplyConfirmedRecoil();return;}
            if(!IsClient||visualAppearanceAttempted)return;
            var visual=GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();
            if(visual==null||!visual.VisualCreated)return;
            visualAppearanceAttempted=true;ApplyCosmetics();LifeChanged(0,Life.Value);
        }
        void CosmeticChanged(int before,int after)=>ApplyCosmetics();
        void ApplyCosmetics()
        {
            if(!IsClient)return;
            DevGame.S2.Content.S2AvatarCosmetics.ApplyToAvatar(gameObject,Appearance.Value,SkinTone.Value,Hair.Value);
            if(!IsOwner)
            {
                var visual=GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>();
                if(visual!=null)visual.VisibleClothingFlags=EquipmentFlags.Value;
            }
            var presentation=NetworkManager!=null?NetworkManager.GetComponent<S2PresentationController>():null;
            presentation?.Equipment?.Apply(gameObject,!IsOwner&&(EquipmentFlags.Value&1)!=0,!IsOwner&&(EquipmentFlags.Value&2)!=0);
            if(IsOwner)GetComponent<DevGame.S2.Content.S2AvatarCosmetics>()?.SetHairCovered(true);
        }
        public void Request(ExpeditionAction action, Vector3 aim,Guid operation=default) => IntentRpc(new FixedString64Bytes((operation==Guid.Empty?Guid.NewGuid():operation).ToString("D")), (int)action, aim);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void IntentRpc(FixedString64Bytes operation, int action, Vector3 aim, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || Game == null || !Avatar.HasServerAuthority()) return;
            Game.Dedicated?.Intent(this, operation.ToString(), action, aim);
        }
        public void Request(S2Action action, Guid item = default, ulong target = ulong.MaxValue, S2BodyPart bodyPart = S2BodyPart.Chest,Guid operation=default)
            => SurvivalRpc(new FixedString64Bytes((operation==Guid.Empty?Guid.NewGuid():operation).ToString("D")), (int)action, new FixedString64Bytes(item.ToString("D")), target, (int)bodyPart);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SurvivalRpc(FixedString64Bytes operation, int action, FixedString64Bytes item, ulong target, int part, RpcParams rpc = default)
        {
            Game?.Dedicated?.ObserveSurvivalRpc("rpc-entry",this,operation.ToString(),action,rpc.Receive.SenderClientId);
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || Game == null || !Avatar.HasServerAuthority()) {Game?.Dedicated?.ObserveSurvivalRpc("rpc-rejected",this,operation.ToString(),action,rpc.Receive.SenderClientId);return;}
            Game?.Dedicated?.ObserveSurvivalRpc("rpc-authorized",this,operation.ToString(),action,rpc.Receive.SenderClientId);
            Game.Dedicated?.SurvivalIntent(this, operation.ToString(), action, item.ToString(), target, part);
        }
        public void RequestProfile(string callsign, string biography, int appearance, int skin, int hair)
            => ProfileRpc(new FixedString64Bytes(Guid.NewGuid().ToString("D")), new FixedString64Bytes(callsign), new FixedString4096Bytes(biography), appearance, skin, hair);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ProfileRpc(FixedString64Bytes operation, FixedString64Bytes callsign, FixedString4096Bytes biography, int appearance, int skin, int hair, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || Game == null || !Avatar.HasServerAuthority()) return;
            Game.Dedicated?.ConfigureProfile(this, operation.ToString(), callsign.ToString(), biography.ToString(), appearance, skin, hair);
        }
        public void Project(ExpeditionState state, string message)
        {
            if (MeleeMotion.Value.Style != 0 && (state.BodyId != meleeVisualBody || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping || state.HandsId != meleeVisualItem))
            { MeleeMotion.Value = new S5MeleeMotion { Sequence = MeleeMotion.Value.Sequence }; meleeVisualBody = meleeVisualItem = Guid.Empty; }
            var population = PopulationOwner.Value;
            if (population.Body.ToString() != state.BodyId.ToString("D") || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping)
            { population.Body = new FixedString64Bytes(state.BodyId.ToString("D")); population.Intensity = 0; population.RemainingSeconds = 0; PopulationOwner.Value = population; }
            Callsign.Value = new FixedString64Bytes(state.Identity.Callsign); PublicId.Value = new FixedString64Bytes(state.PublicCharacterId);
            EquipmentFlags.Value=(state.Items.Any(i=>i.Template==S1ItemTemplate.ArmorVest&&i.Slot==S1ItemSlot.Armor)?1:0)
                |(state.Items.Any(i=>i.Template==S1ItemTemplate.Helmet&&i.Slot==S1ItemSlot.Headgear)?2:0)
                |(state.Items.Any(i=>i.Template==S1ItemTemplate.Torso&&i.Slot==S1ItemSlot.Torso)?EquippedClothingVisibility.TorsoFlag:0)
                |(state.Items.Any(i=>i.Template==S1ItemTemplate.Pants&&i.Slot==S1ItemSlot.Pants)?EquippedClothingVisibility.PantsFlag:0)
                |(state.Items.Any(i=>i.Template==S1ItemTemplate.Boots&&i.Slot==S1ItemSlot.Boots)?EquippedClothingVisibility.BootsFlag:0)
                |S5PublicEquipmentRules.HeldWeaponFlags(state);
            Appearance.Value = state.Identity.Appearance; SkinTone.Value = state.Identity.SkinTone; Hair.Value = state.Identity.Hair;
            if (BodyHealth.Count != 7) { BodyHealth.Clear(); BodyBleeding.Clear(); for (int i=0;i<7;i++) { BodyHealth.Add(state.Vitals.Parts[i]); BodyBleeding.Add(state.Vitals.Bleeding[i]); } }
            else for (int i=0;i<7;i++) { if(BodyHealth[i]!=state.Vitals.Parts[i])BodyHealth[i]=state.Vitals.Parts[i]; if(BodyBleeding[i]!=state.Vitals.Bleeding[i])BodyBleeding[i]=state.Vitals.Bleeding[i]; }
            Hunger.Value = state.Vitals.Hunger; Thirst.Value = state.Vitals.Thirst; Stamina.Value = state.Vitals.Stamina;
            StaminaMaximum.Value=state.StaminaMaximum;
            RadioActive.Value=state.RadioActive;RadioFrequencyKhz.Value=state.RadioFrequencyKhz;
            Shock.Value=state.Vitals.Shock;Fatigue.Value=state.Vitals.Fatigue;Temperature.Value=state.Vitals.Temperature;Wetness.Value=state.Vitals.Wetness;Oxygen.Value=state.Vitals.OxygenSeconds;
            Sleeping.Value=state.Vitals.Sleeping;Fractures.Value=state.Vitals.Fractures;StabilizedFractures.Value=state.Vitals.StabilizedFractures;Diseases.Value=(int)state.Vitals.Diseases;
            MedicineSkill.Value=S2Skills.Level(state.Skills.MedicineXp);RepairSkill.Value=S2Skills.Level(state.Skills.RepairXp);CraftingSkill.Value=S2Skills.Level(state.Skills.CraftingXp);
            Blood.Value = state.Vitals.BloodMl; Pain.Value = state.Vitals.Pain; Life.Value = (int)state.Vitals.Life;
            SurvivalQuest.Value=state.SurvivalQuest;
            RespawnAt.Value = state.Vitals.Life==S2LifeState.Dead?(state.Death?.RespawnAvailableUnixSeconds??0):0;
            Level.Value = Math.Min(50, 1 + (int)Math.Sqrt(state.Skills.GeneralXp / 1000d));
            Hands.Value = new FixedString64Bytes(state.HandsId.ToString("D"));
            var views = new System.Collections.Generic.List<S2ItemView>();
            foreach (var item in state.Items) views.Add(new S2ItemView { Id = new FixedString64Bytes(item.Id.ToString("D")), Parent = new FixedString64Bytes(item.ParentId.ToString("D")), Template = (byte)item.Template, Slot = (byte)item.Slot, Quantity = item.Quantity, Condition = item.H, Maximum = item.M, Charge = item.Template == S1ItemTemplate.Water ? item.WaterMl : item.ChargeSeconds, BoltState=(byte)item.BoltState,ChamberState=(byte)item.ChamberState });
            bool changed = Items.Count != views.Count;
            if (!changed) for (int i = 0; i < views.Count; i++) if (!Items[i].Equals(views[i])) { changed = true; break; }
            if (changed) { Items.Clear(); foreach (var view in views) Items.Add(view); }
            Avatar.ServerMovementAllowed = state.Vitals.Life == S2LifeState.Conscious && !state.Vitals.Sleeping && !ArrivalSelectionAllowed.Value && !S3ControlBlocked.Value;
            WeaponInstability.Value = state.Vitals.ArmStabilityMultiplier();
            WeaponSwayMultiplier.Value=state.WeaponInstabilityMultiplier;
            float injury = state.Vitals.LegMovementMultiplier();
            if(Game!=null&&Game.S4WorldProfile&&Math.Max(state.Vitals.Radiation,state.Vitals.Psi)>=50)injury*=.85f;
            float excess = Mathf.Max(0, state.WeightGrams - state.CarryLimitGrams);
            float load = Mathf.Max(.2f, 1f / (1f + 2f * excess / state.CarryLimitGrams));
            Avatar.ServerRunSpeed = 3.2f * load * injury; Avatar.ServerSprintSpeed = 5.5f * injury; Avatar.ServerSprintAllowed = !state.Overweight && state.Vitals.Stamina > 0 && (state.Vitals.Fractures & ((1<<(int)S2BodyPart.LeftLeg)|(1<<(int)S2BodyPart.RightLeg))) == 0;
            Avatar.ExtendedLocomotion = true;
            Avatar.ProjectServerHealth(state.Vitals.Life==S2LifeState.Dead?0:state.Health, false);
            WeaponTemplate.Value=state.HeldFirearm==null?0:(int)state.HeldFirearm.Template;WeaponCapacity.Value=state.ActiveMagazineCapacity;
            WeaponBolt.Value=(byte)(state.HeldFirearm?.BoltState??S3BoltState.None);WeaponChamber.Value=(byte)(state.HeldFirearm?.ChamberState??S3ChamberState.None);
            if(state.HeldFirearm==null||state.HeldFirearm.Template!=S1ItemTemplate.M700&&state.HeldFirearm.Template!=S1ItemTemplate.P9&&state.HeldFirearm.Template!=S1ItemTemplate.S9||state.Vitals.Life!=S2LifeState.Conscious||state.Vitals.Sleeping)WeaponAiming.Value=false;
            Inventory.Value = default; LoadedAmmo.Value = state.HeldFirearm==null?state.LoadedAmmo:state.ActiveLoadedAmmo; LooseAmmo.Value = state.HeldFirearm==null?state.LooseAmmo:state.ActiveLooseAmmo; Weight.Value = state.WeightGrams; CarryLimit.Value = state.CarryLimitGrams; Battery.Value = state.DetectorChargeSeconds; Ammo.Value = state.HeldFirearm==null?state.Ammunition:state.ActiveAmmunition; Money.Value = state.Money; Quest.Value = state.ArtifactId != Guid.Empty ? 3 : state.Quest; Message.Value = new FixedString512Bytes(message); ProjectFirearmState(state); }
        static string Describe(ExpeditionState state)
        {
            var text = new StringBuilder();
            foreach (var item in state.Items) {
                string name;
                switch (item.Template) {
                    case S1ItemTemplate.S9:case S1ItemTemplate.S9Magazine:case S1ItemTemplate.P9:case S1ItemTemplate.P9Magazine:case S1ItemTemplate.Ammo9x19:case S1ItemTemplate.M700:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Ammo308:name=S3WeaponCatalog.Name(item.Template);break;
                    case S1ItemTemplate.Rifle: name = "Карабин К-1"; break;
                    case S1ItemTemplate.Magazine: name = "Магазин"; break;
                    case S1ItemTemplate.Ammo: name = "Патроны 5,45×39"; break;
                    case S1ItemTemplate.Torso: name = "Куртка"; break;
                    case S1ItemTemplate.Pants: name = "Брюки"; break;
                    case S1ItemTemplate.Boots: name = "Ботинки"; break;
                    case S1ItemTemplate.Backpack: name = "Рюкзак"; break;
                    case S1ItemTemplate.Knife: name = "Нож"; break;
                    case S1ItemTemplate.Food: name = "Еда"; break;
                    case S1ItemTemplate.Water: name = "Вода"; break;
                    case S1ItemTemplate.Bandage: name = "Бинт"; break;
                    case S1ItemTemplate.Medkit: name = "Малый меднабор"; break;
                    case S1ItemTemplate.Detector: name = "Детектор"; break;
                    case S1ItemTemplate.Battery: name = "Батарея"; break;
                    case S1ItemTemplate.ArtifactCase: name = "Защитный футляр"; break;
                    default: name = S1InventoryCatalog.IsZoneEquipment(item.Template) ? S1InventoryCatalog.ZoneEquipmentName(item.Template) : Zone.ZonePartCatalog.TryGet(item.Template,out var zonePart) ? zonePart.Name : "Артефакт"; break;
                }
                text.Append(name).Append(" ×").Append(item.Quantity).Append(" · ").Append(item.Id.ToString("N").Substring(0, 8));
                if (item.ParentId != Guid.Empty) text.Append(" ↳ ").Append(item.ParentId.ToString("N").Substring(0, 8));
                text.AppendLine();
            }
            return text.ToString();
        }
    }
}

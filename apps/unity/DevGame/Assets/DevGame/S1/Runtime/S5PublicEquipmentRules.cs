namespace DevGame.S1
{
    // Additive visual bits in the existing public equipment mask. Never includes an item UID,
    // ammunition, condition, ownership, or any of the owner-only inventory variables.
    public static class S5PublicEquipmentRules
    {
        public const int K1InHands = 1 << 8;
        public const int M700InHands = 1 << 9;
        public const int KnifeInHands = 1 << 10;
        public const int P9InHands = 1 << 11;
        public const int S9InHands = 1 << 12;
        public const int HeldFirearmMask = K1InHands | M700InHands | P9InHands | S9InHands;
        public const int HeldWeaponMask = HeldFirearmMask | KnifeInHands;

        public static int HeldWeaponFlags(ExpeditionState state)
        {
            int firearm = HeldFirearmFlags(state);
            if (firearm != 0) return firearm;
            if (state == null || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping) return 0;
            foreach (var item in state.Items)
                if (item.Id == state.HandsId && item.Template == S1ItemTemplate.Knife && item.H > 0) return KnifeInHands;
            return 0;
        }
        public static bool HoldsKnife(int flags) => (flags & HeldWeaponMask) == KnifeInHands;

        public static int HeldFirearmFlags(ExpeditionState state)
        {
            if (state == null || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping) return 0;
            var held = state.HeldFirearm;
            return held == null ? 0 : held.Template == S1ItemTemplate.Rifle ? K1InHands
                : held.Template == S1ItemTemplate.M700 ? M700InHands : held.Template == S1ItemTemplate.P9 ? P9InHands : held.Template == S1ItemTemplate.S9 ? S9InHands : 0;
        }

        public static S1ItemTemplate HeldFirearmTemplate(int flags)
        {
            switch (flags & HeldWeaponMask)
            {
                case K1InHands: return S1ItemTemplate.Rifle;
                case M700InHands: return S1ItemTemplate.M700;
                case P9InHands: return S1ItemTemplate.P9;
                case S9InHands: return S1ItemTemplate.S9;
                default: return default; // Invalid/mixed flags cannot select a model.
            }
        }
    }
}

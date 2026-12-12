namespace DevGame.S1
{
    // Additive visual bits in the existing public equipment mask. Never includes an item UID,
    // ammunition, condition, ownership, or any of the owner-only inventory variables.
    public static class S5PublicEquipmentRules
    {
        public const int K1InHands = 1 << 8;
        public const int M700InHands = 1 << 9;
        public const int HeldFirearmMask = K1InHands | M700InHands;

        public static int HeldFirearmFlags(ExpeditionState state)
        {
            if (state == null || state.Vitals.Life != S2LifeState.Conscious || state.Vitals.Sleeping) return 0;
            var held = state.HeldFirearm;
            return held == null ? 0 : held.Template == S1ItemTemplate.Rifle ? K1InHands
                : held.Template == S1ItemTemplate.M700 ? M700InHands : 0;
        }

        public static S1ItemTemplate HeldFirearmTemplate(int flags)
        {
            switch (flags & HeldFirearmMask)
            {
                case K1InHands: return S1ItemTemplate.Rifle;
                case M700InHands: return S1ItemTemplate.M700;
                default: return default; // Invalid/mixed flags cannot select a model.
            }
        }
    }
}

using System;
using System.IO;

namespace DevGame.S1
{
    public enum S3Skill { None, Strength, Endurance, Weapons, Medicine, Repair, Crafting, Gathering, Trading, ArtifactSearch }

    public sealed partial class ExpeditionState
    {
        public const int MaximumGeneralExperience = 2401000, MaximumSkillExperience = 500000;

        // Метаданные Format5 принадлежат персонажу, переживают смену тела и не зависят от S3 JSON.
        public long CombatUntilUnixSeconds;
        public int StrengthXp, EnduranceXp, WeaponsXp, GatheringXp, TradingXp, ArtifactSearchXp;

        public int StrengthCarryBonusGrams => checked(S2Skills.Level(StrengthXp) * 100);
        public float StaminaMaximum => 100f * (1f + 0.0025f * S2Skills.Level(EnduranceXp));
        public float WeaponInstabilityMultiplier => 1f - 0.0015f * S2Skills.Level(WeaponsXp);

        public int GetSkillXp(S3Skill skill)
        {
            switch (skill)
            {
                case S3Skill.None: return 0;
                case S3Skill.Strength: return StrengthXp;
                case S3Skill.Endurance: return EnduranceXp;
                case S3Skill.Weapons: return WeaponsXp;
                case S3Skill.Medicine: return Skills.MedicineXp;
                case S3Skill.Repair: return Skills.RepairXp;
                case S3Skill.Crafting: return Skills.CraftingXp;
                case S3Skill.Gathering: return GatheringXp;
                case S3Skill.Trading: return TradingXp;
                case S3Skill.ArtifactSearch: return ArtifactSearchXp;
                default: throw new ArgumentOutOfRangeException(nameof(skill));
            }
        }

        // Применяется только после серверной проверки основания. Устойчивость и повтор operation обеспечивает root.
        public void SetSkillXp(S3Skill skill, int xp)
        {
            if (xp < 0 || xp > MaximumSkillExperience) throw new ArgumentOutOfRangeException(nameof(xp));
            switch (skill)
            {
                case S3Skill.Strength: StrengthXp = xp; break;
                case S3Skill.Endurance: EnduranceXp = xp; ClampStaminaToMaximum(); break;
                case S3Skill.Weapons: WeaponsXp = xp; break;
                case S3Skill.Medicine: Skills.MedicineXp = xp; break;
                case S3Skill.Repair: Skills.RepairXp = xp; break;
                case S3Skill.Crafting: Skills.CraftingXp = xp; break;
                case S3Skill.Gathering: GatheringXp = xp; break;
                case S3Skill.Trading: TradingXp = xp; break;
                case S3Skill.ArtifactSearch: ArtifactSearchXp = xp; break;
                default: throw new ArgumentOutOfRangeException(nameof(skill));
            }
        }

        public void AddSkillXp(S3Skill skill, int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (skill == S3Skill.None) throw new ArgumentOutOfRangeException(nameof(skill));
            int current = GetSkillXp(skill);
            // Старый XP прежних навыков выше cap сохраняется без новых начислений.
            if (current >= MaximumSkillExperience) return;
            SetSkillXp(skill, S2Skills.CappedGrowthXp(current, amount, MaximumSkillExperience));
        }

        public void AwardGeneralXp(int amount) => Skills.AwardGeneralXp(amount);

        // Изменение максимума не восполняет потраченную выносливость. При снижении возможен только clamp.
        public void ClampStaminaToMaximum()
        { if (Vitals != null) Vitals.Stamina = Math.Min(Vitals.Stamina, StaminaMaximum); }

        void WriteCharacter5(BinaryWriter writer)
        {
            writer.Write(CombatUntilUnixSeconds);
            writer.Write(StrengthXp); writer.Write(EnduranceXp); writer.Write(WeaponsXp);
            writer.Write(GatheringXp); writer.Write(TradingXp); writer.Write(ArtifactSearchXp);
        }

        void ReadCharacter5(BinaryReader reader)
        {
            CombatUntilUnixSeconds = reader.ReadInt64();
            StrengthXp = reader.ReadInt32(); EnduranceXp = reader.ReadInt32(); WeaponsXp = reader.ReadInt32();
            GatheringXp = reader.ReadInt32(); TradingXp = reader.ReadInt32(); ArtifactSearchXp = reader.ReadInt32();
        }

        void ValidateCharacter5()
        {
            if (CombatUntilUnixSeconds < 0) throw new InvalidDataException("S3_COMBAT_UNTIL");
            foreach (int xp in new[] { StrengthXp, EnduranceXp, WeaponsXp, GatheringXp, TradingXp, ArtifactSearchXp })
                if (xp < 0 || xp > MaximumSkillExperience) throw new InvalidDataException("S3_CHARACTER_SKILL_XP");
        }
    }
}

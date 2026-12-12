using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.V01.Vitals
{
    /// <summary>Версионируемые параметры сервера; численные значения не являются балансом по умолчанию.</summary>
    public sealed class VitalsConfiguration
    {
        public string Id { get; }
        public decimal MaxHealth { get; }
        public decimal MaxStamina { get; }
        public decimal MaxHunger { get; }
        public decimal MaxThirst { get; }
        public decimal HungerPerSecond { get; }
        public decimal ThirstPerSecond { get; }
        public decimal StaminaRecoveryPerSecond { get; }
        public decimal StaminaDrainPerSecond { get; }
        public decimal HungerDamagePerSecond { get; }
        public decimal ThirstDamagePerSecond { get; }
        public int MaxBleedingEffects { get; }
        public long MaxIntervalMs { get; }

        public VitalsConfiguration(string id, decimal maxHealth, decimal maxStamina, decimal maxHunger,
            decimal maxThirst, decimal hungerPerSecond, decimal thirstPerSecond,
            decimal staminaRecoveryPerSecond, decimal staminaDrainPerSecond,
            decimal hungerDamagePerSecond, decimal thirstDamagePerSecond,
            int maxBleedingEffects = 16, long maxIntervalMs = 86400000)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("VITALS_CONFIG_ID", nameof(id));
            Positive(maxHealth); Positive(maxStamina); Positive(maxHunger); Positive(maxThirst);
            NonNegative(hungerPerSecond); NonNegative(thirstPerSecond); NonNegative(staminaRecoveryPerSecond);
            NonNegative(staminaDrainPerSecond); NonNegative(hungerDamagePerSecond); NonNegative(thirstDamagePerSecond);
            if (maxBleedingEffects < 1 || maxBleedingEffects > 64 || maxIntervalMs < 1 || maxIntervalMs > 86400000)
                throw new ArgumentOutOfRangeException(nameof(maxIntervalMs), "VITALS_CONFIG_LIMIT");
            Id=ConfigurationId(id, maxHealth, maxStamina, maxHunger, maxThirst, hungerPerSecond, thirstPerSecond,
                staminaRecoveryPerSecond, staminaDrainPerSecond, hungerDamagePerSecond, thirstDamagePerSecond, maxBleedingEffects, maxIntervalMs);
            MaxHealth=maxHealth; MaxStamina=maxStamina; MaxHunger=maxHunger; MaxThirst=maxThirst;
            HungerPerSecond=hungerPerSecond; ThirstPerSecond=thirstPerSecond;
            StaminaRecoveryPerSecond=staminaRecoveryPerSecond; StaminaDrainPerSecond=staminaDrainPerSecond;
            HungerDamagePerSecond=hungerDamagePerSecond; ThirstDamagePerSecond=thirstDamagePerSecond;
            MaxBleedingEffects=maxBleedingEffects; MaxIntervalMs=maxIntervalMs;
        }
        private static string ConfigurationId(string name, params decimal[] values)
        {
            // ID связывает имя, численный контракт и все параметры; культура/формальный scale не влияют.
            string canonical=string.Join("|", Array.ConvertAll(values, value=>value.ToString("G29", CultureInfo.InvariantCulture)));
            using(var sha=SHA256.Create())
                return "vitals-v2/"+name+"/"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "").ToLowerInvariant();
        }
        private static void Positive(decimal value)
        {
            NonNegative(value);
            if(value==0) throw new ArgumentOutOfRangeException(nameof(value), "VITALS_CONFIG_POSITIVE");
        }
        private static void NonNegative(decimal value)
        {
            // Предел обеспечивает безопасное decimal-умножение даже на максимальном интервале.
            if(value<0 || value>1000000) throw new ArgumentOutOfRangeException(nameof(value), "VITALS_CONFIG_RANGE");
            if(value % 0.000001m != 0)throw new ArgumentOutOfRangeException(nameof(value), "VITALS_CONFIG_PRECISION");
        }
    }
}

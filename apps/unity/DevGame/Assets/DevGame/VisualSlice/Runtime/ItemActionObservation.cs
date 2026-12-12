namespace DevGame.VisualSlice
{
    public enum ItemActionOutcome { Pending, Confirmed, Unknown }

    // Только состояние экрана: владение и мутацию по-прежнему определяет сервер.
    public static class ItemActionObservation
    {
        public static ItemActionOutcome Evaluate(bool connected, bool dropping, long requestedVersion,
            long? inventoryVersion, long? groundVersion, double now, double deadline)
        {
            if (!connected) return ItemActionOutcome.Unknown;
            bool confirmed = dropping ? !inventoryVersion.HasValue && groundVersion > requestedVersion : inventoryVersion > requestedVersion;
            if (confirmed) return ItemActionOutcome.Confirmed;
            return now >= deadline ? ItemActionOutcome.Unknown : ItemActionOutcome.Pending;
        }
    }
}

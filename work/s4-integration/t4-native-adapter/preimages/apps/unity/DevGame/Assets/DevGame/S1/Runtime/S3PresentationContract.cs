namespace DevGame.S1
{
    // Игровой ввод знает только этот контракт; пакет оформления не владеет правилами мира.
    public interface IS3GameplayPresentation
    {
        bool IsActive { get; }
        bool BlocksInput { get; }
        bool IsTextEditing { get; }
        bool TryWorldInteraction();
        void ShowInventory();
        void ShowTradeCatalog();
        void CloseAll();
    }
}

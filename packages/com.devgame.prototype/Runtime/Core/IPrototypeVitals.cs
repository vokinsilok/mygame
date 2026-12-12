namespace DevGame.Prototype.Core
{
    /// <summary>Серверный владелец ресурсов; avatar только использует результат шага и проекцию здоровья.</summary>
    public interface IPrototypeVitals
    {
        float CurrentHealth { get; }
        bool Advance(float simulationDeltaSeconds, bool moving, bool sprintRequested);
        void Suspend();
    }
}

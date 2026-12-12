namespace DevGame.Prototype.Core
{
    public sealed class NativeInputGate
    {
        public bool Armed { get; private set; }

        public void Disarm() => Armed = false;

        public bool CanRead(bool focused, bool cursorLocked, bool movementKeyHeld)
        {
            if (!focused || !cursorLocked) { Disarm(); return false; }
            if (!Armed)
            {
                // После возврата фокуса удержанная/stale клавиша не становится новым намерением.
                if (!movementKeyHeld) Armed = true;
                return false;
            }
            return true;
        }
    }
}

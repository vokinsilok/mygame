// Только типы для компиляции полного GameProcess.cs в installer probe.
// Bootstrap/process launch здесь не вызывается и не проверяется.
namespace DevGame.Launcher;
internal sealed record BootstrapLeaseIdentity(long Device, ulong Inode);
internal sealed class AdmissionException(string code) : Exception(code);

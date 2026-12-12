using System.Text.RegularExpressions;

namespace DevGame.Launcher;

// На этой фазе ещё нет server launch: target берётся только из captured selection.
internal sealed record LaunchTarget(string Environment, string ServerId);
internal sealed record LaunchPreparedVersion(LaunchTarget Target, long DeploymentGeneration,
    string ProfileLockRevision, string ProfileLockDigest, string RuntimeReleaseId, string RuntimeReleaseDigest)
{
    internal void Validate(LaunchTarget target)
    {
        static bool Digest(string? value) => value is not null && Regex.IsMatch(value, "\\Asha256:[0-9a-f]{64}\\z");
        if (Target != target || DeploymentGeneration is < 1 or > 9007199254740991 ||
            ProfileLockRevision is null || RuntimeReleaseId is null ||
            !AdmissionWire.Scope(ProfileLockRevision) || !AdmissionWire.Scope(RuntimeReleaseId) ||
            !Digest(ProfileLockDigest) || !Digest(RuntimeReleaseDigest))
            throw new AdmissionException("PREPARED_CLIENT_INVALID");
    }
    internal bool Matches(AdmissionTuple tuple) => Target.ServerId == tuple.ServerId &&
        DeploymentGeneration == tuple.DeploymentGeneration && ProfileLockRevision == tuple.ProfileLockRevision &&
        RuntimeReleaseId == tuple.RuntimeReleaseId;
}

internal interface ILaunchReadiness
{
    // Адаптер подтверждает уже verified install и CLIENT_READY, не скачивает/не устанавливает.
    // CatalogRelease без installer/bootstrap proof не даёт права вернуть capability.
    Task<ILaunchPreparedClient> PrepareAsync(LaunchTarget target, CancellationToken token);
}
internal interface ILaunchPreparedClient : IDisposable
{
    // Версия неизменяема на всём lifecycle, включая retry. Revalidate не заменяет клиента.
    LaunchPreparedVersion Version { get; }
    Task RevalidateAsync(CancellationToken token);
    // Dispose обязан быть идемпотентным и не бросать; отменяет/освобождает собственные handles.
}
internal sealed class LaunchReadinessClosed : ILaunchReadiness
{
    public Task<ILaunchPreparedClient> PrepareAsync(LaunchTarget target, CancellationToken token) =>
        throw new AdmissionException("VERIFIED_INSTALLER_REQUIRED");
}

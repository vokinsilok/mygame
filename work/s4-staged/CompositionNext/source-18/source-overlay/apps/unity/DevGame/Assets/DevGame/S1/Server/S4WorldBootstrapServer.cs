using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        bool s4AwaitingFirstCharacter;
        Guid s4FirstAdmissionCoordinator;

        void RequireS4InitialOwnerAdmission(Session session)
        {
            if (!S4WorldEnabled || !s4AwaitingFirstCharacter) return;
            string configured = Environment.GetEnvironmentVariable("DEVGAME_WORLD_OWNER_CHARACTER_ID");
            if (string.IsNullOrEmpty(configured)) return;
            if (!Guid.TryParse(configured, out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("S4_INITIAL_OWNER_CONFIGURATION_INVALID");
            if (session == null || session.Character != owner)
                throw new InvalidOperationException("Новый мир ожидает первого входа владельца сервера");
        }

        void DeferS4PristineWorldBootstrap()
        {
            // Без фиктивного персонажа и сброса осиротевшего/непустого мира.
            if (s3Versions.Values.Any(version => version != 0) || corpses.Count != 0 ||
                s3Realm.Vehicles.Vehicles.Count != 0 || s3Realm.Zone.LegacyFieldImported ||
                field == null || field.Generation != 1 || field.PreparedEventId.HasValue ||
                field.State != WorldResourceState.Unclaimed || field.OwnerCharacterId.HasValue)
                throw new InvalidDataException("S4_EMPTY_CHARACTER_WORLD_NOT_PRISTINE");
            s4AwaitingFirstCharacter = true;
        }

        // WorldLifecycle вызывает после PrepareCharacter, до подтверждения допуска.
        // Порядок блокировок совпадает с обработчиками мира: world gate -> S3 lane.
        async Task EnsureS4FirstWorldForAdmission(Session session)
        {
            if (!S4WorldEnabled || s4ZoneBridge != null) return;
            await s4WorldGate.WaitAsync(lifetime.Token);
            try
            {
                if (s4ZoneBridge != null) return;
                if (!s4AwaitingFirstCharacter || s4WorldFailed || stopping || session?.State == null ||
                    session.Version <= 0 || session.Character != session.State.CharacterId || session.Closing ||
                    session.Authority == null || !session.Authority.IsActive(UnityEngine.Time.realtimeSinceStartupAsDouble))
                    throw new InvalidOperationException("S4_FIRST_CHARACTER_BOOTSTRAP_UNAVAILABLE");
                // Первая строка БД может принадлежать параллельно записываемому допуску.
                // Этот персонаж уже закончил PrepareCharacter и владеет своей версией.
                s4FirstAdmissionCoordinator = session.Character;
                await RestoreS4WorldHost();
                if (s4ZoneBridge == null || s4WorldCoordinator == Guid.Empty)
                    throw new InvalidOperationException("S4_FIRST_CHARACTER_BOOTSTRAP_UNCONFIRMED");
                s4AwaitingFirstCharacter = false;
            }
            finally { s4FirstAdmissionCoordinator = Guid.Empty; s4WorldGate.Release(); }
        }

        void AcceptS4BootstrapCoordinatorVersion(Guid coordinator, long expectedVersion,
            ExpeditionState persisted, WorldTransactionResult result)
        {
            var committed = result.Characters.SingleOrDefault(row => row.Id == coordinator)
                ?? throw new InvalidDataException("S4_BOOT_COORDINATOR_ACK_MISSING");
            byte[] bytes = persisted.Encode();
            foreach (var session in sessions.Values.Where(value => value.Character == coordinator && value.State != null))
            {
                // Допуск уже может удерживать этого персонажа. ACK метаданных повышает
                // версию, сохраняя его тело и состояние без подмены чужой работы.
                if ((session.Version != expectedVersion && session.Version != committed.Version) ||
                    session.State.BodyId != persisted.BodyId || !session.State.Encode().SequenceEqual(bytes))
                    throw new InvalidDataException("S4_BOOT_COORDINATOR_LIVE_FENCE");
                session.Version = committed.Version;
            }
        }
    }
}

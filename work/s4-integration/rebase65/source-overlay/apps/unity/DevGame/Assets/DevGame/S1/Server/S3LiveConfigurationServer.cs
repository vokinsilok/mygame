using System;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Вызывать непосредственно в return уже подготовленного сервером DTO.
        // DTO и все изменяемые дочерние объекты только что созданы этим вызовом;
        // ни клиент, ни другой world не получают ссылку на авторитетный профиль.
        S3SocietySettings ApplyS3SocietyConfiguration(S3Realm realm,S3SocietySettings prepared)
            =>S3LiveConfiguration.ApplySocietyOwned(prepared,realm.Administration);
        S3StorageSettings ApplyS3StorageConfiguration(S3Realm realm,S3StorageSettings prepared)
            =>S3LiveConfiguration.ApplyStorageOwned(prepared,realm.Administration);
        S3SpawnSettings ApplyS3SpawnConfiguration(S3Realm realm,S3SpawnSettings prepared)
            =>S3LiveConfiguration.ApplySpawnOwned(prepared,realm.Administration);

        void ValidateS3LiveConfiguration(S3Realm realm)
        {
            if(realm==null||realm.Administration==null||realm.Administration.ServerId!=worldId)
                throw new InvalidOperationException("Настройки принадлежат другому игровому миру");
            S3LiveConfiguration.Validate(realm.Administration);
            SocietySettings(realm,null).Validate();StorageSettings(realm,null).Validate();
            S3SpawnRules.Validate(realm.Spawn,SpawnSettings(realm,Guid.Empty,null));
        }

        // После admin-change на рабочей копии той же WorldTransaction. Доступ к
        // услугам использует свежие DTO и повторно проверяется правилами при commit.
        // RefreshCalendar обновляет вместимости без очистки UID/содержимого; сроки
        // оснащения и выданных spawn rights он не затрагивает.
        void RefreshS3LiveConfiguration(S3Work work)
        {
            ValidateS3LiveConfiguration(work.Realm);
            var settings=StorageSettings(work.Realm,work.Characters);
            foreach(var combat in work.Realm.Storage.Combat)combat.BlockedUntilUnixSeconds=checked(combat.LastCombatUnixSeconds+settings.CombatPeriodSeconds);
            S3StorageRules.RefreshCalendar(work.Realm.Storage,work.Now,settings);
            S3StorageRules.Validate(work.Realm.Storage);
            RefreshS4LiveConfiguration(work);
        }
    }
}

# S4 ArtifactRestore — разные артефакты и legacy field

07.11.2026. Main. **Написано/не интегрировано/не скомпилировано/не проверено в игре.** Изменена только новая папка ArtifactRestore. БД, runtime, Unity, тесты и active исходники не тронуты.

Исправлена конкретная ошибка restore: старый S3 verifier сравнивал state.ArtifactId (первый Artifact в снаряжении) с единственным legacy field UID. После настоящего S4 Reform у игрока могут быть другие законные UID, и первый из них ошибочно останавливал загрузку мира.

В S4 legacy verifier ищет только точный field.ItemId среди настоящих Artifact items. Прежние found/дубликаты/Owned/owner checks сохранены, corpse/storage/auction custody и итоговая missing-owner проверка не отключены. Поэтому отсутствие или двойное владение legacy ресурсом не изображается исправленным. Вне S4 используется исходный state.ArtifactId и прежнее поведение. Ни UID, ни charge, ни inventory, ни field generation/владелец не меняются.

Это адресная совместимость, а не новый глобальный ledger и не полный аудит всех расширенных артефактов. Их метаданные принадлежат существующим Zone+Catalog custody путям; регистрация всех factory/admin/NPC births, prune после полного census и масштаб требуют общей S4 интеграции/Т4. Здесь неизвестный advanced UID не переиздаётся и не получает выдуманный эффект.

Parent S4_WORLD_LIFECYCLE_1 = WorldLifecycle MANIFEST ce5ae8b7a07fd01361e616e1db1d1c259055158c525c689064bf17958ade1092. Один target S2PersistenceServer; новый C# не добавлен, исходная .meta остаётся. CorpseSpace также меняет этот файл — Main объединяет точные independent hunks, сохраняя replay-before-scope и FreezeDetached hooks. Root43/current WIP не заменяется.

В едином T4: несколько advanced артефактов с legacy UID в разных порядках, legacy UID в другом char/corpse/storage/auction, missing/duplicate/consumed-owner отказы, смерть/перезапуск после Reform/подбора/продажи. Эти проверки пока не выполнялись.

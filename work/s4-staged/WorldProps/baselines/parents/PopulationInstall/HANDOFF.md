# S4 PopulationInstall — исходники популяции и assembly wiring

07.11.2026. Main. **Написано/не импортировано/не скомпилировано/не проверено в игре.** Записана только эта новая папка; active и исторический source03 не менялись. Тесты/сервисы/Unity не запускались.

Найдено конкретное упущение композиции: исторический source03 включал пять catalog patch targets ZonePopulation, но не восемь плоско переданных C# и их metadata. Его COMPOSITION.json честно сохраняется как исторический промежуточный набор. Этот пакет явно добавляет все8 исходников без изменения байтов и с прежними GUID; метод prepare_composition принимает copy_mapping и asmdef/meta, поэтому пропуск больше не должен скрываться за пустым source directory.

- PopulationState/Simulation/Persistence — отдельная нейтральная `DevGame.World.Population` assembly, System-only/noEngineReferences. Настоящие .cs+.meta исходного пакета скопированы точно.
- ZonePopulationProfiles/Projection/PartCatalog/S2PopulationBridge — существующая DevGame.S1 Runtime, т.к. partial S2Rules обязан быть в том же assembly.
- ZonePopulationWorldAdapter — существующая DevGame.S1.Server с Unity NavMesh/LOS/sweep.
- Обе существующие asmdef получают только явную ссылку DevGame.World.Population; GUID старых asmdef/meta сохранены. Новая asmdef имеет стабильный GUID.

Это исправляет сборочный состав, но не реализует Population host/restore/durable impact/harvest/проекции/rigs/NavMesh. Эти реальные lifecycle вызовы остаются следующим связанным шагом. В source PopulationPersistence.MaximumBytes=16MiB — это только лимит encoder, **не разрешение** повысить реальный серверный лимит entity payload4MiB. Host обязан проверять фактический payload и разбивать сохраняемое состояние, если потребуется; нельзя маскировать oversize как PASS.

## Композиция

MANIFEST copy_mapping — только18 новых files:8C#+meta и1asmdef+meta. COMPOSE_BASELINES parent S4_SOURCE_03 меняет2asmdef, которые в source03 ещё равны исходным. Patch ZonePopulation/integration.patch уже находится в историческом source03; повторно применять его не надо. Перед фактическим включением нужен единый guarded rebase к финальному T3 и compile/review/gameplay в T4. Ни support500, ни готовые16мутантов этим пакетом не доказаны.

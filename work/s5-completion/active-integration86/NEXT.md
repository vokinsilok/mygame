# Продолжение С5 после86

С5 открыт, приёмка владельца не присваивается. Массовую/длительную нагрузку оставляем Т5; одновременно только несколько адресных QA клиентов.

85: actual headshot/обычная смерть доказаны (IMPACT-DEATH.json), exact50+corpse audit21fa974c…: все прежние UID в персонажах и одном теле,19 предметов target exact,48 остальных snapshot/state exact, fee100000→95000, shooterammo58→57/mass−11g/H wear иXP+5. Ранее неудачный r1 (не повернули стрелка, rejected без выстрела) сохранён. r2 дошёл до смерти, но respawn завершился отказом всех точек. NLR этим ещё не проверен.

86:5 активных файлов, receipt65771e82…: camp/backup больше не используют два соседних legacy spawn transforms. Они привязаны к существующим измеренным anchors Zastava/Depot; добавлен базовый station. Есть прежние preload/геометрия/occupancy/NLR/death-delay/kit/receipt guards, без save/RPC/UID/денег/авторской сцены. Remote presentation учитывает существующий LifeDead и не включает standing model; cosmetics rearmed при смене life.5 scoped assemblies exit0, actual Editor census/roots exit0. Полная тройка ARM69/Mac86/Windows62 exit0, frozen manifest2cde3825…/witnessdf072cb6…. QA29 подписана и выбрана, установка идёт; затем verify-install86 и native сохранённого dead actor2.

Текущий actor2: Dead/money95000/старыйbody37453972…, DeathOp46d79c04…. Задержка180с давно прошла. Его corpse TTL истёк в11:01UTC10.12; это обычный часовой срок игры. Не восстанавливать истёкшее тело/предметы фикстурой. До expiry они подтверждены точными. Первый NLR активируется от фактического respawn на1800с, не от времени смерти.

Сначала закончить native86-r1 (готов route.json): saved-dead snapshot/capture, ordinary spawn-select backup/base, новыйbody/collision-ready/map/capture. Вход dead не использует arrival-continue. Его новое место — Depot≈2402/3375. Все пути записи через настоящую игру, не ScenarioFixture. Fleet9/71 нужно повторно проверить после последующих транспортных действий.

NLR positive/detach/reentry/restart/admin correction/negative/replay всё ещё нужны. Для контролируемой смерти выбрать место с разумным пешим возвратом от разрешённой spawn точки; смерть рядом с Заставой закрывает весь её300м круг и ведёт в удалённое Depot. Никаких teleport/reset/refund/new found activation. Старое e760 replay только exact original.

Полный С5: fists core staged96pure/receiptchecks, ещё без анимации/rollout/native; прочие WPN классы/боеприпасы/модули/jams/lag compensation и полная матрица систем/контента/GUI/ops открыты. Отдельно проверить legacy fallback выходов bunker/availability и optional road spawn binding —86 исправляет стартовые точки, не все эти пути. Windows runtime С4/С5 не выполнен, исключения владельца только С2/С3. Т5 пока не запускать массово.

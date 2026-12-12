# S4 ZoneUI — встроенный интерфейс поиска и защиты

07.11.2026, МСК. Main. **Написано, не скомпилировано, не интегрировано, не проверено в игре.** Только ZoneUI; active, source03, CURRENT, runtime и сохранения не менялись. Тесты/Unity/UI automation/сервисы не запускались. Изменения входят в будущие единые T4.

Два реальных C# компонента используют общий Canvas, русский bundled TMP font, PresentationTheme, зелёно-тёмную палитру и доступную навигацию мышью/клавиатурой. Три раздела: поиск; артефакты/пояс/футляры; защита/препараты/питание. Список и состояние берутся из настоящего owner inventory и private zone projection. Детектор, подбор проявленного UID, установка/снятие артефактов и экипировки, лекарства/зарядка вызывают существующие серверные команды. Подсказка прямо требует сначала взять препарат/батарею в руки. Скрытые координаты не добавлены. Болт остаётся действием из первого лица; меню не стреляет через заблокированный input. Настройка detector+knife не доказывает готовые offhand combat/FP анимации: эти привязки к существующему melee остаются обязательными до T4.

S4ZoneClient из WorldHost сохраняет только получение/привязку реальных климатических/аномальных rigs и публичные штатные detector/bolt методы; временный OnGUI удалён. Hazard HUD теперь Canvas/TMP, не мешает raycast. Симптомы/опасность/выброс/пси-буря показываются из authoritative projection. Подключение — настоящий adapter Initialize/HasModal OR/ShowZoneEquipment/CloseViews/navigation, отдельного cursor/input writer нет.

Own pending хранит exact operation+immutable JSON и повторяет тот же запрос. При неизвестном исходе новые действия заблокированы, доступен повтор; простое закрытие окна не отменяет отправку. Смена owner/admission/avatar/Life/Ready закрывает окно, очищает private выбор и отменяет только retransmit своего exact operation через **VehicleClient `S3Hud.CancelRequest(Guid)`**. Это зависимость, а не дублированная правка S3Hud. Уже dispatch действие не откатывается; предупреждение требует проверить состояние.

У серверного zone-command добавлен outcome committed/rejected/retry. После durable ACK accepted ставится ДО fallible projection; поздний сбой не изображает отсутствие эффекта. Неопределённый dispatch — retry того же ID. Local queued intent захватывает server body/player/authority ДО первого await, проверяет прежнее тело после receipt lookup, перед apply и на commit fence. Новое тело не получает старую очередь. Gate освобождается и queued уменьшается даже при ошибке SendS3/projection/ожидания. Store/receipt/fingerprint/caps не ослаблены.

## Композиция

- HOST_BASELINES.json / host-integration.patch: parent S4_WORLD_HOST_1 (WorldHost manifest63860b35…), меняет S4ZoneClient/S4ZoneCommandsServer.
- ADAPTER_BASELINES.json / adapter-integration.patch: parent S4_SOURCE_03, меняет только S3GameplayPresentationAdapter. Пересекается с VehicleClient adapter — Main явно объединяет оба HasModal/init/close/nav, не теряя экраны.
- integration.patch — общий читаемый diff; не применять целиком к одному parent. COMPOSE_BASELINES.json содержит per-target parents. MANIFEST copy_mapping только новые2C#+meta. Latest ZoneEvents/WorldStreaming BindScope dependency WorldHost сохраняется.

## Остаток

Ни визуальная композиция, ни фокус, ни async/reconnect/body-change/receipt/данные пока не проверены в запущенном клиенте. Фактические модели, руки/болт/offhand/детектор/артефакты, материалы/VFX/audio rigs, климатические assets, полный world lifecycle/scale и T4 остаются обязательными. Есть выбор detector+bolt или detector+реальный совместимый нож текущего каталога; двуручные Rifle/M700 не выдаются за одноручные. Новые пистолеты/прочие типы требуют полного контента последующих рубежей. После T3 — единый rebase/compile/review и игровой показ в составе полного S4.

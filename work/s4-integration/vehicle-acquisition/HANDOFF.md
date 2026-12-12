# S4: появление и покупка транспорта

21.11.2026. **Source-only предложение: active не менялся, не скомпилировано, не проверено тестами/в игре и не применено.** Unity/build, БД/SQL и сервисы исполнитель не запускал. Writer завершён; Root — единственный интегратор active.

Пакет: `preimages/`, `proposed/`, адресные `patches/`, `BASELINE.json`, `PINS.json`; фактические команды/входы/ID/границы — только `CONTRACT.md`. Изменены9 существующих C#; добавлен один `S4VehicleAcquisitionServer.cs` с .meta (GUID5731cd834806476bb17ed6b849abb1ab). До правки закреплены точные current before SHA; исторический source21 не копировался. В финальной сверке назначенные active9 и их .meta оставались точными, два NEW отсутствовали; новый GUID не найден в авторских active metadata.

Source set **b281a3f76dd425c81c3dbeda936cb59a646bff435e68e481eac945e408528dc3**. `PINS.json` SHA **b52e1a9092969c2949f3bbd655fc73a0a3a44a8a33059acace1ccf7c0a20331b**. Root должен перепроверить все before и отсутствие NEW перед применением; несовпадение требует адресного merge, не полного копирования поверх свежей работы.

Рабочий маршрут исходников: «Транспорт» → реальная станция/модель → смета с полной ценой, узлами и собственником → отдельное подтверждение. Личная/групповая покупка попадает в существующий S3Work/CommitS3Work: деньги+новый UID+все parts/fleet (и group treasury) одним WorldTransaction. Повтор OperationId читает сохранённый result до mutable quote lookup; повтор использованной сметы с новым OperationId блокируется fleet receipt. Нового store/HTTP backend нет.

Admin-only found activation использует конкретный подготовленный набор, локальное Content право, revision/hash и постоянный FoundOperation, совпадающий с request.Operation. Poses только авторские измеренные. RegisterWorldVehicle вызывается из явного command, не из boot. Существующие UID/сохранения/деньги не заменяются; occupied/invalid pose не вызывает resample/skip. Весь набор сохраняется атомарно.

Публикация строго после ACK через S4Plan(work); временный clearance collider заменяется настоящим hull без await между снятием резерва и reconciliation. UNKNOWN держит существующие gate/lane/Busy/pins и immutable request; отмены/refund/respin нет. Отдельно закрыта ошибка после ACK/presentation: quarantine сохраняет уже подтверждённую покупку до restore. Соседняя правка watchdog узкая: receipt replay, не владевший world gate, больше не сбрасывает s4WorldEditRunning чужого незавершённого изменения.

Root/binder должен заполнить реальные6stations и9prefabs.InitialParts; DTO точен и сообщён `/root/s4_content`. `S4VehicleContent.cs` after SHA **3babfa9253017d22944e45f1031b9458d000f97d8f805dfea813ea27a1ccbd17**. DTO/ReadInitialParts не использует PurchasePrice для массы/ёмкости. Для found Root после измерения карты задаёт FoundWorld/FoundOperation/FoundRevision/FoundVehicles. Пока реальные поля не привязаны, входы честно блокируют factory/activation. Изготовление scenes/poses в этот пакет не входит.

Непроверенное/Т4: C# типы/компиляция, истинная коллизия/опоры/вода/9семейств, UI/focus/шрифт после шестой кнопки S4, личная и групповая оплата/отказы, повтор receipt послеTTL/restart, смена прав/body/content, unknown/cancel/postACKfailure, materialization и реальные garage права. Большой fleet всё ещё ограничен существующим4MiB document и другими прежними лимитами; это не capacity claim. Массовые нагрузки/soak —Т5.

S2Combat/S4Population/safezones не менялись. Root отдельно получил фактический collision gap: current StageS4VehicleCollisionDamage изменяет только свой кузов/пассажиров; collision sample не фиксирует immutable driver/source-at-impact для другого player/ownedproperty. Эти файлы/политики — Root scope, не скрытая часть acquisition.

# S3 arrival: клавиатура штатной панели

SOURCE-ONLY, не применено. Единственный target: `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3SpawnPanel.cs`. Точные before/after SHA и unchanged .meta — `MANIFEST.json`. Исходники active/Working45, coherent44, runtime и CURRENT не менялись.

## Установленный путь

`S2Hud.OnGUI:82` вызывает `S3SpawnPanel.DrawArrival`, затем возвращает до `navigation.Begin:108`. Поэтому `S2HudNavigation.ButtonWithKey` в arrival до правки работает как простой `GUILayout.Button`. Legacy Return в `S2Hud.Update:65` включён только при отсутствии `spawns` и не обслуживает эту панель. Tab/Space через native GUILayout source-inspection не подтверждены; причина synthetic click не установлена.

## Изменение

Локальный экземпляр существующего `S2HudNavigation` охватывает только arrival, `End` гарантирован через finally. Первый enabled control получает существующий default focus; ↑↓ выбирают кнопку, Return/KeypadEnter активирует её с существующим enterHeld latch. Названия/порядок/allowed/GUI.enabled и dispatch не меняются. Фокус очищается при смене владельца arrival, навигация сбрасывается при закрытии, утрате фокуса, S3 blocking или отключении компонента. Capture настроек/чата и отсутствие фокуса переданы существующему Begin как блокировка; новый input API/framework не добавлен.

Путь продолжения прежний: `Button("arrival-continue") → Select(hud,"continue") → S3Hud.Request("spawn-select", {point:"continue",kit:selectedKit})`. Request сохраняет BlocksControl/pending: такой же pending повторяет прежнюю operation, другой не заменяет. Сервер и durable commit, Ready/authority/геометрия/сохранения не меняются. AutoEnter/QA backdoor нет.

## Передача Root

Сначала сравнить before SHA target и .meta с MANIFEST. Применять один patch либо заменить один target из proposed; .meta/GUID сохранить. Другие Working45 правки не откатывать. После интеграции нужны независимое review, целевая компиляция и обычный реальный arrival: видимый фокус Continue → один Enter → server ACK/закрытие панели/обычное движение; удержание Enter не повторяет намерение, capture/блокировка не активируют его. Затем проверить ↑↓ и смену владельца/новый arrival. Установленный44 этого изменения не содержит.

Проверено только чтением исходников и SHA. Компиляция, игра, synthetic input и поведение клавиш не проверены; текущий click blocker не объявлен устранённым.

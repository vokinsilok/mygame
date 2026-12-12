# FROZEN — UI 0.3.1 / исправления native r1

30.10.2026. **Код зафиксирован для общей сборки Mac14root. Дальше только docs до нового native evidence.** package.json: 0.3.0 → 0.3.1 по поручению координатора. Новая PresentationViewSignature.cs.meta была создана до начала общей пересборки; отсутствующих C# meta при фиксации — 0. Параллельной генерации metadata после сообщения о Mac14root нет.

## Что записано в активный Runtime

- Персонаж монтируется настоящим RawImage из InventorySnapshot.CharacterPreview в постоянной области 240units. Прокручиваются только слоты ниже. Texture/вид/экипировка не подменяются.
- Справа постоянные preview, название выбранной вещи, место, состояние, масса/количество. Ниже отдельно прокручиваются описание, действия и причины отказов. Доступные действия выше недоступных; решения Allowed/Reason и payload остаются прежними.
- Прокрутка запоминается по пути области. Короткий/ещё пустой старый список не переносит позицию «низ» на новый длинный. Новый выбор сбрасывает только осмотр вверх. Активный неизменённый фокус не перевыбирается.
- Каталог сразу выбирает первый настоящий элемент текущей выборки, без отправки покупки/котировки. Выбор и поиск обновляют сетку/осмотр без уничтожения поля поиска; запрос котировки закреплён внизу справа, refresh перенесён влево.
- Повтор того же видимого снимка не пересоздаёт UI. Новые модели/Revision всё равно принимаются; обработчики намерений читают текущие права/Revision. Ключ учитывает содержимое, Sprite/Texture instanceID; Unity-объекты рекурсивно не сериализуются.
- Декоративные Surface не принимают raycast; интерактивный search target явно принимает. Кнопки остаются штатными uGUI Button/onClick. Обходчиков клика, вызовов ExecuteEvents и опроса кнопки мыши нет.
- Пустые карточки нейтральнее, подписи приглушены, занятые слоты имеют отдельные уровни имени/места. Выделение возвращено к тону approved; верхняя линия зелёная/охристая. UI Canvas использует [vertexColorAlwaysGammaSpace](https://docs.unity.com/zh-cn/engine/6000.3/script-reference/unityengine/canvas/vertexcoloralwaysgammaspace) для точности тёмных тонов. Импортированные TMP SDF/Mobile shaders содержат соответствующую gamma-to-linear ветку. Итог цвета ещё нужен на новом кадре.

## Граница и фактическая проверка

Лично просмотрены r1 inventory/trader/yard и approved10/15/09. В r1 видны потерянный верх осмотра/персонаж, крупные пустые карточки и дубль миникарты; последний уже устраняет root вне UI Runtime. На yard r1 руки свободны — он ещё не подтверждает единый показ FP/M700. Quote16 на native r1 не предъявлен.

**Новый результат не запускался и не проверялся:** Unity, сервисы и тесты UI-исполнитель не запускал; компиляцию/новые кадры делает root общей сборкой. Аппаратный Close не объявлен исправленным/passed. Escape уже подтверждён root; следующий CUA-клик — удержание150ms, по его evidence.

Публичные Initialize/Apply/Show/Close/Resolve-события и intent API сохранены; DTO/модели, pending/quote/consent и серверные проверки не изменялись. Старые GUID/meta сохранены, новый GUID только у нового C#. approved-runtime-v1 frozen Runtime/Resources не менялся. Активные adapter/scene/manifest/CURRENT и staged-поставки UI-исполнитель не правил.

Для следующего адресного просмотра: персонаж и имя/поля осмотра видны при открытии и после выбора; настоящие9Sprite отображаются в карточках; quote CTA остаётся доступна внизу; Close150ms возвращает мир. Визуальные отличия/неподключённые данные отдельно, без фиктивных значений.

## SHA256 на момент code freeze

Таблица содержит только изменённые/новые файлы. Импорт Unity может дополнить служебное оформление новой meta; C# frozen SHA и GUID должны сохраняться.

| Файл | SHA256 |
| --- | --- |
| `packages/com.devgame.presentation/Runtime/ApprovedUi.cs` | `27d92295a8875e9af49d70fda200a95ce5c692ed7da5107d78f229e92a90bffd` |
| `packages/com.devgame.presentation/Runtime/CommercePresentation.cs` | `7ea23dc3feed34453cc7407402665c61bf4bdbbee1071e4ea4188d5d8d39041f` |
| `packages/com.devgame.presentation/Runtime/PresentationNavigation.cs` | `e2f569b1eefb31699a8d8f59356058da0bfe6c2fc80a74bea5c79ab90da6629b` |
| `packages/com.devgame.presentation/Runtime/PresentationTheme.cs` | `d632e94b20363d88015698630f3de12d71ba6245513f18cfc979795733558c8b` |
| `packages/com.devgame.presentation/Runtime/PresentationViewSignature.cs` | `cd02dfd3319547322e595de2c960fd6d637f770deda7c57ed97f64d6778a7ae8` |
| `packages/com.devgame.presentation/Runtime/GameplayPresentation.cs` | `6ac26395e9c93ade9628aa17256bdce3985e51f2cddf27fe4fff908da9e44e83` |
| `packages/com.devgame.presentation/Runtime/PresentationViewSignature.cs.meta` | `f26a186816072354dcf2d45e49ebfde7cc5984b26cdc6afce2f92970bf5e82a6` |
| `packages/com.devgame.presentation/package.json` | `7b80da87e3efb5403f947a6c2c08aa75214d45b6c1c7d849f791c30cbf94ffa3` |


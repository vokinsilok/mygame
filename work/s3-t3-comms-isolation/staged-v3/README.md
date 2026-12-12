# S3/T3 — QA delta v3: собственный профиль и точные документы

**Только STAGED, без compile/runtime PASS.** Два target: helper `S3GameplayProbe.cs` и `tools/s3/comms-isolation-route.py`; before равны frozen v2 after. Frozen v1/v2 и controller packet не переписываются. Product R8 и active файлы этот исполнитель не меняет. Других новых игровых flow нет.

Зависимость — frozen `work/s3-biography-fix/manifest.json`, SHA `0d4e4aa82d361d65dfc213901e6188173406d451d709e23ad274e8bb3e7e2507`. Его public API проверен адресно:

- `S3Hud.OwnerProfileScope(S1Player)` возвращает текущий owner-bound scope либо пустую строку. Непустой scope **не означает**, что snapshot готов.
- `ReadOwnerProfile(owner,expectedScope)` возвращает null либо deep clone ровно `{clientContext,callsign,biography,appearance,skin,hair}`. Пустая biography — допустимое фактическое значение; null не заменяется пустым текстом.

Helper вызывает только эти actual public API на текущем локальном owner. Full snapshot получает `owner_profile={scope,publicId,loaded,data}`; data равен null либо реально возвращённому шестиполевому DTO. В `profile_editor` читаются reflection `GetField/GetValue` ровно семь полей: `loaded`, `confirm`, `callsign`, `biography`, `appearance`, `skin`, `hair`. Типы проверяются; отсутствующие поля не подменяются фиктивными значениями. Object/body/character IDs через reflection не читаются. Нет `SetValue`, private Hydrate вызова, `RequestProfile`, `ProfileRpc`, Save или программного редактирования.

Новый control `{kind:"menu",menu:"profile"}` закрывает presentation и вызывает обычный `S2Hud.OpenTab(5)`. Отсутствие S2Hud — ошибка. Этот hook не подтверждает actual draw/read; штатный editor hydrate происходит только в настоящем product OnGUI. В headless `profile_editor.loaded=false` возможно даже при готовом server-own snapshot и само по себе не доказывает дефект UI.

Runner по-прежнему выполняет только существующий owner-consented documents flow. После fresh own view ACK он читает owner-bound snapshot, проверяет exact scope/clientContext/publicId, ровно6 полей и их типы/границы. Recipient card должна **точно** равняться `{publicId:own publicId,callsign:own snapshot.callsign,biography:own snapshot.biography}`. Editor buffer как truth не используется. Missing/несовпавший snapshot завершает путь ошибкой вместо фиктивного равенства пустых строк.

`comms_route_protocol=3` в helper/runner не позволяет старой QA сборке выдавать новый verdict. Exact biography equality снимается только после фактически успешного runtime сравнения; здесь оно не запускалось. Реальные GUI Save/намеренная очистка и persisted readback остаются проверкой root через CUA; runner не расширен profile write flows. Остаются прежние v2 notice/PM privacy/rebind/network reorder gaps и общий `full_t3_complete=false`.

Runtime source pins этой delta точечно заменяют R8 `S3Hud`, `S2Hud`, `S3ProjectionServer` на присланные frozen after SHA. Другие codec/provenance/R8 readback helpers и их pins не редактируются. Controller explicit opt-in — отдельный уже переданный пакет; v3 его source не меняет.

После того же reviewer и сверки preimage root может применить оба target обычным guarded helper:

```sh
cd /Users/vokinsilok/DevGame
python3 -B work/s3-t3-comms-isolation/staged-v3/apply-staged.py
python3 -B work/s3-t3-comms-isolation/staged-v3/apply-staged.py --apply
```

При drift — адресный merge/review вместо копирования after поверх WIP. Нужен новый coherent build23 с product R8 и QA v3. Runtime команда v2 сохраняется, но source manifest берётся из `staged-v3/manifest.json`; обязательны новый executable SHA, fresh trace-enabled `--world-runtime`, новое route-id и настоящий physical-plan контактов/документов. Menu profile доступен для разрешённого root GUI прогона отдельно; основной runner его не вызывает.

Проведены только AST, безопасные `--help`, source/diff и SHA/overlay проверки. **Не запускались** тесты, компиляция, Unity, native/apps, сеть, БД или сервисы. Editor state и owner snapshot в private evidence не являются кадром экрана или подтверждением человеческого прочтения.

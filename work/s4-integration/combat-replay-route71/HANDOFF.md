# E01-R1 / route71 — RELEASED, inspect-only

Writer освобождён. Продукт/стенд/секреты не изменялись и не запускались; единственная запись — этот NEW HANDOFF. Это подготовка того же T4, не review/PASS. Root сначала завершает native boot71, банк/сохранения и первый игровой показ; описанную ниже delta можно включить только в следующий согласованный кандидат. Frozen71/source8af5d62c… не менять.

**Сейчас через `tools/s4/gameplay-probe.py` детерминированного combat-prior recipe нет.** Fire UUID replay подтверждает другой путь. Достаточен небольшой Melee dispatch в существующем probe для двух из трёх callers; whitelist сам по себе недостаточен. Третий AI→player outbox caller остаётся отдельно непокрытым.

## Почему существующие fire/request/seam не подходят

- `S1/Server/S1Dedicated.cs:445–450`, `508–513`: повтор Fire operation читает уже сохранённый Expedition receipt, Project/Ack и return, без Shoot. Новая Round возникает только `568–570`; обычное первое попадание удаляет Round `632`. `S3/Verification/S3GameplayProbe.cs:343–400` weapon-action Fire использует тот же RPC. Его корректный ACK/нулевой shots delta не означает `ReloadCombatParticipants`.
- Probe `fire:419` дополнительно отвергает owner_nv_commit, если owner уже имеет этот UUID; без этого флага replay ждёт новый shots delta и timeout. `request:312–318` вызывает S3Hud.Request, а не SurvivalRpc; `S3CommandsServer.cs:200` для неизвестного `Melee`/`melee` выдаёт отказ. Новое меню не нужно.
- Combat идёт через `S3EventsServer.cs:46–53`: настоящий ACK → Adopt → fault **phase=event**. Вызова literal `phase=direct` нет; phase=work относится к отдельному generic path. Не переиспользовать bank operation из другого plan.
- Для AI→player `ZoneS2PopulationBridge.cs:43–45` удаляет impact из proposed PendingImpacts; `S4PopulationHostServer.cs:164–172` записывает этот population snapshot и character одним WorldTransaction. Fault после Adopt уже **после durable удаления outbox**. RAMpopulation до возврата commit может быть старым (`173–175`), но quarantine (`S3AcknowledgementServer.cs:184–196`) останавливает simulation. После restart читается новый snapshot без impact. `CombatHit`/Round — RAM, а typed recovery считает hit завершённым/удаляет очередь (`S2CombatServer.cs:143–145`). Такой restart доказывает ACK adoption/сохранность, но не R1 prior-callers. Прямая повторная доставка старого impact без pending entry раньше lookup падает `ZONE_IMPACT_NOT_PENDING`.

## Минимальная будущая delta, только существующий native probe

Все пути C# ниже от `apps/unity/DevGame/Assets/DevGame/`.

1. В `S3/Verification/S3GameplayProbe.cs:443` добавить `"Melee"` в whitelist `item-action`.
2. В `460` разрешить Melee без item UID: в условие требования предмета добавить `action!="Melee"`. Для этого действия `item=Guid.Empty`, `target=ulong.MaxValue`, `part=S2BodyPart.Chest` остаются default. Не вводить client-selected target/part/aim: сервер выбирает нож из текущих Hands и реальную цель через физику.
3. Сразу после **единственного** штатного `player.Request(...)` в `469` добавить узкий выход:

```csharp
if(itemAction==S2Action.Melee){
    response=new JObject{["operation"]=operation.ToString("D"),
        ["owner_intent_submitted"]=true,["ack_observed"]=false};
    Finish("melee_intent_submitted");return;
}
```

Это подтверждает submission, не commit. Иначе `487–513` ждут несуществующий Melee LastActionOperation ACK и повторяют каждые5с. QueueKnife/AcceptSurvivor этот UI ACK не публикуют (`S2CombatServer.cs:63–79,134–138`, `S2SurvivalServer.cs:385–406`).
4. В `tools/s4/gameplay-probe.py:197–199` после основной таблицы expected status добавить:

```python
if kind == 'item-action' and step.get('action') == 'Melee':
    success = 'melee_intent_submitted'
```

Existing Python route whitelist уже разрешает item-action (`411`), общий stable-operation dispatch (`512–518`) передаст UUID. `S1Player.Request(S2Action,…):120–128` → owner-authorized SurvivalRpc → `SurvivalIntent:146` → QueueKnife. Иных product/API/server изменений для этого dispatch не требуется. `trace_item_dispatch` сам по себе не доказывает prior branch.

## Обычный PVP маршрут после этой delta

1. Два обычных login/admission в копии `t4-world-migration-r1`, same world `627b1fae-7420-4177-9128-3ad5e7bab657`, common5380/world8077. Без fault для этого маршрута. Не создавать новых персонажей/ресурсов ради теста. Выбрать имеющиеся живые conscious bodies; взять существующий исправный нож в Hands обычным item-action Hands. Его H должен остаться >0 после первого удара. Меню закрыть.
2. Оба выходят из hub пешком через native `move` (`Probe:535–553`), по реально проходимой видимой земле; waypoint только X/Z, Y оставляет physics. До удара проверить фактические позиции вне **всех** трёх горизонтальных кругов60м: Застава(0,0), Депо(2400,3400), Станция(-2800,6200). Это actual runtime SafeZones; `S4WorldServicesContent.cs:86–90`, `S4WorldServicesServer.cs:17–20`. Условие строго distanceXZ>60 с запасом. Здесь не выдуман проверенный проход/terrain waypoint: маршрут выхода выбирается по реальной сцене/owner positions, проходимость в этом inspect не измерялась.
3. Victim стоит; actor обычным move подходит примерно на1–1.3м, заканчивая движение **в направлении victim**: move задаёт реальный yaw (`553`). Нужны eye→target distance<2м, flat dot≥.65, clear KnifeLine, одинаковый surface space; рядом не должно быть более близкой population-цели (`S2CombatServer.cs:68–79`, `S4PopulationCombatServer.cs:63–67`). Не пересекать тела, не менять stance/body/Hands между dispatch. Если не проходят реальные range/LOS — приблизиться обычным input, не forcepose.
4. Отправить `{"kind":"item-action","id":"melee-first","action":"Melee","operation":"<NEW_SOURCE_UUID_O>"}`. UUID новый для этого опыта, не bank/fire UUID. Сохранить первый реальный ACK в PG для **derived** `H=S1InventoryCatalog.DeterministicId(O,"knife-impact")`. Это SHA256 UTF8 `devgame-s1-inventory-v2:<O:D>:knife-impact`, первые16bytes как .NET Guid (`S1Inventory.cs:77–82`), **не uuid5**. Owner receipt для ножа — actor. Дождаться первого успешного `actor_message="Нож: попадание"`, а не одного submitted status.
5. После завершения первой очереди и cooldown≥.8с отправить второй item-action с **тем же O**, другим step id `melee-prior`. Нож/actor body/victim body/цель/ориентация/stance остаются теми же. В route нужно явное `operation`: иначе разные step id дадут разные UUID. По `SurvivalIntent:136–146` Melee обходит обычный item receipt resolver; новая QueueKnife заявка имеет прежний H. `ApplyCombatHit:103–104` находит сохранённый H и вызывает **ReloadCombatParticipants:164–176** до damage/wear/XP proposal.
6. Нужен свежий переход owner `actor_message` из «Нож: попадание» в **«Попадание уже сохранено»**, снятый snapshot (`Probe:720`), с неизменными PG доказательствами ниже. Это сообщение возникает в readback Accept, обычный early Fire duplicate его не создаёт. Если baseline уже был «Попадание уже сохранено», одного того же текста недостаточно. Binding rejection/timeout не засчитываются.

CombatReceipt fingerprint (`S2CombatServer.cs:32–34`) содержит SourceOperation O, shooter, victim character/body, actor body, KnifeUID, Part, Damage/Penetration/Cos, Mutant и optional PopulationAgent. EventUnix/reputation list в receipt не входят. Для ножа aim/target client-поля не участвуют: важны реальные выбранные body/part; смена цели с тем же O намеренно даёт `S2_COMBAT_OPERATION_BINDING`, не replay.

## Actual PG / same-version доказательство и пределы

Root читает только owned PG: для H ровно одна строка `devgame_world.operations` с прежними `character_id,version,fingerprint,result,world_receipt`; result начинается BinaryWriter string `S2_COMBAT_V1`. Receipt format1 содержит character `(Guid,Int64 version)` set и entity set (`packages/com.devgame.world/Runtime/Server/PostgreSqlWorldTransactions.cs:220–246`). Записывать нужно все receipt-written IDs, не весь read-cache.

Для каждого written character сохранить current `version,format_version,state` и SHA256 exact bytes до/после **повторного readback**; decode проверяет CharacterId/BodyId, Vitals.Parts/bleeding, actor Skills.GeneralXp/GetSkillXp(Weapons), knife H. После первого удара зафиксировать фактическую дельту; второй не должен добавить damage/XP/wear/operation. Не ожидать неизменности до первого удара. Shot/ammo для ножа не меняются.

Trusted helper (`S3AcknowledgementServer.cs:120–174`) сам LoadWorldOperation/LoadAsync, сравнивает minimum versions и canonical bytes, до Accept публикует новый точный note/state. PG unchanged + свежий readback message подтверждают этот путь; успешный submitted status/старый NV ACK/отсутствие error его не подтверждают. Чтобы утверждать **same-version**, actual live/readback version/hash должны совпасть; receipt minimum может быть старее current — это допустимый latest reconciliation, но другая проверка. Обычные S4 body/clock ticks и SavePose остаются включены: если попали между PG snapshots, это видно по версиям/receipts, окно не считать «без второй записи». Не останавливать simulation/Ready/AI ради совпадения. Live→DB и повтор должны измеряться в одном коротком bounded окне; игровой показ сам по себе bytes не доказывает.

Аналогичный Melee маршрут к **той же живой materialized population-цели**, пережившей первый nonlethal30HP hit, сохраняет `H=DeterministicId(O,"population-knife:<Agent:D>")` и покрывает второй caller **ApplyS4PopulationHit:90–96**. Удержать тот же Agent в настоящих range/cone/LOS; dead/despawned/другая ближайшая цель не дают прежний receipt. Это отдельный опыт с отдельным O, не покрытие одним PVP ударом.

Третий caller **DeliverS4PopulationImpact:29–36** существующими owner intents и event fault/restart детерминированно не вызывается на прежнем durable impact. Его coverage остаётся **не проверено**; не реинжектировать outbox/HP/сохранения и не объявлять три ветки покрытыми. Если Root потребует именно этот actual path, нужен отдельный согласованный измерительный replay entry для уже захваченной delivery/binding, а не этот Melee whitelist. Здесь он не реализован и frozen71 не меняется.

V2 адресно закрывает P2 fullprogress. Старые reader5162…/manifest9fe14…/README/inputs неизменны; новыйread-armor-v2.py source-only, execution_ready=false. ActualArmor/typedbeforeafter/runtime/SQL ещё0; никакиеfuturedata несоздаются.

SourceDTO S3ProgressState.Copy/fields проверены: ServerId, Definitions, Runs, RewardRights, Characters, CompletedGroupQuestIds, Provenance, ReputationEvents, ProcessedEvents, ProcessedOperations. Новыйexpected — deepcopy ВСЕГОactualsavedbefore. Только47/48 PlayedSeconds monotonic0..600 иsource2buy Reputation/TradeRemainder/ValueClamp изменяются. OtherCharacters целиком,все Runs/RewardRights/Provenance/Definitions/CompletedGroupQuestIds/Access/CompletedQuestIds/любыепрочиеполя exact. Нормализация порядка ТОЛЬКОдвухsourceHashSets; повторяющиеся/неcanonicalUUID отклоняются.

ProcessedEvents обязан быть exactold∪{2buyop}, безудалений/extraUUID. ProcessedOperations exactold∪2DeterministicId(buyop,"progress")∪actualclockops. Clock UUID невыдумываются: это толькоactualafter-before-set delta минус2tradeprogressIDs, <=128, каждыйдолженсуществоватьвтойжеROcapture. SourceS3ClockServer создаёт Guid.NewGuid иactualresult S3_INTENT_1/intent played-time:op/сообщениеНаигранноевремясохранено; worldreceiptformat1/actor47|48/committedcharacter versions внутриtypedbeforeafter иprogressentity version внутриworldbeforeafter обязательны. Unknown UUID/nonclock/foreignactor/removal fails closed. СуммарныйobservedPlayedDelta≥5*числоclockreceipts, оба0..600; индивидуальныеelapsedargs вreceiptнехранятся, поэтому per-clock exactseconds не заявляются. Worldreceipt можетсодержатьтолькоactor, хотяsourcebatch обновляетplayedsecondsобоих; полномодульноеравенствогарантируетотсутствиеизмененийдругихCharacters.

Дваactualtradeeventpayloads изproductionentities дают полные12полей S3ReputationEvent DTO, сверяютсястрого и append вреальномпорядкеpurchases. Whole normalized expectedProgress==actualAfter обязателен. Нет blanketdrift дляProcessedEvents/Operations/прочегомодуля. Legitimatehistoryprune/другаясистемнаямутация тожеFAIL доадресногоsource-classification, неавтоисключение.

Всёпрочее readerV1 неизменно: fixedt3-r1/47buyer48observer, 2quotes+2buys+4UIACK/S2Equip18Chest1,18→20/17UIDfullfields/Origin/кошелёк/7200г/HP/ammo/точно+10GeneralTrading, sourceS3intent reconstruction(notrawoutbound),productioncodec/storedfingerprint(nofullWtxrehash),readonlystartup+BEGINREPEATABLEREADREADONLY/statement5s/subprocess15s/whole60s/ROLLBACK. Query добавляет только boundedclockUUIDlist/LIMIT129; старые8op/LIMIT9 и2event/LIMIT3 unchanged, rawoutput128KiB/privateCreateNew guards прежние. Никакогоbusiness/native/source изменения.

Root после actualcase/cleanup получает4fixtureinspect+2inspect-world(до/после),actualcase summary/evidence/index/binding и8nativeSHA. Создаёт NEWreviewed sibling inputs-v2.pending.json сexecution_readytrue/exactrefs; template неисполнять. FutureCLI:

```sh
python3 -B /Users/vokinsilok/DevGame/work/s3-t3-visual-armor-staged/typed-reader/read-armor-v2.py --execute-owned-readonly \
 --manifest-sha256 <reviewed-manifest-v2SHA> --inputs <NEW-reviewed-inputs-absolute.json> --inputs-sha256 <its-exactSHA> \
 --output /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/private/armor-durable-<new32hex>
```

SourceAST/hash/reverse-delta проверки только, reader/imports/apps/tests/SQL0. Никакихactor snapshots/receipts/futureoutput неfabricated; humanarmorart/replay/wholeT3 неPASSED. Same-review обязателен передRootactualreader.

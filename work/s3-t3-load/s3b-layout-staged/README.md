Staged2-target delta: `S3NavigationDiagnostics.cs` меняет только CreateNew output на `work/s3-t3-load/load-sites-s3b-r1.json`; `isolated-world.py` меняет только exact scene identity на `Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity`. Existing validator уже сравнивает оба author-hash dictionary с SHA текущих ровно4scene files; новых literalhash constants/fallback/поиска latest не добавлено. Active `S3Builder.PresentationScenePath` уже указывает на S3B.

Ожидаемый tuple на момент prep; actual Editor report обязан иметь эти4ключа/значения в before и after, без лишних ключей:

| Scene | SHA256 |
|---|---|
|Assets/DevGame/S2/Scenes/ZastavaSurvival.unity|75257f5c3748f0e65d5def9be809868f886a774d3b480af787e5ebde87bec7a0|
|Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity|0d2eaf00cf3451bf08b81b353257f4e99d7dd9f84b798c9b1cebf586be3c7cbe|
|Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity|68cef0668429bd41ff4fd651ffb4347bef9ca89be71b8d69becbe32290c1ea52|
|Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity|89a6749dc8d70dd8d4f1451d3a945c41731fe02be6886266fbc838e8dcf86da6|

После same-review и Root exact-before apply, при clean scenes/Root Editor window и явно заданных `UNITY_EDITOR`6000.3.27f1 + новом `S3B_LAYOUT_LOG`, будущая команда:

```sh
"$UNITY_EDITOR" -batchmode -nographics -quit -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.DumpLoadSites -logFile "$S3B_LAYOUT_LOG"
```

Единственный новый output: `/Users/vokinsilok/DevGame/work/s3-t3-load/load-sites-s3b-r1.json` (сейчас отсутствует, SHA неизвестен). CreateNew/dirty/project/author-before-after guards, реальные support/ray/capsule/bidirectional-corridor проверки,55candidates/ordered first50/contract/`runtime_verified=false` сохранены byte-for-byte. Старые `load-sites.json` f52f1d7… и `load-sites-meshy-r1.json`231307… не перезаписываются. Новый helper/asmdef другого writer здесь не вызывается.

Порядок: review→Root apply→actual Editor Dump→readonly проверка exact4hashes/contract/selected50 и сравнение ordered50 pose с прежним2313report→manual reviewed **single literal** `TRAFFIC_LAYOUT_SHA256` rebind в load-clients.py на actual report SHA→полный source freeze с actual count→canonical Mac29/Linux14/Win7. До actual/review нового отчёта этот literal остаётся231307…; automatic rebind нет. Если ordered50/known traffic poses изменились, простая замена SHA не одобряет новый маршрут.14storage roles/FIFO/coverage600s/50active/30cluster/все лимиты и thresholds здесь не менялись. Editor report остаётся static evidence, не runtime/load PASS.

Prep выполнил только reverse-byte comparison/Python AST/SHA/source inspection. Никаких activewrites/Unity/apps/SQL/services/native/seed/load/compile/тестов. Report SHA и driver rebind остаются pending actual.

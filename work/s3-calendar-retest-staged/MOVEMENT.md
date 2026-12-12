# Calendar r1 — адресный movement-only actor3

SOURCE-READY; **не запускалось**. Root разрешил новый обычный admission/movement на существующем сохранении actor3, без reset/reseed и без изменения старых failed evidence/firstpaint receipt. Это отдельный navigation followup, не продолжение полного calendar-r1 и не calendar PASS. Calendar-r2 до полного нового retake не допускается.

Причина исходного отказа: прямой ход от(1.325,.32,10) к(10,10) пересёк сплошную правую стену гаража X2.68..3/Z4.15..13.85. Capsule radius.35+skin.03 остановил центр ровно X2.30. Inputs accepted442/rejected0; после25с истёк unchanged control expiry1793513533.823, poll.838 сообщил `CONTROL_SEQUENCE_OR_DEADLINE`. Seq6/collect RPC не было. Старые summary SHA7e46cb95… и nativeSHA7dc83328… сохраняются.

Новый путь: X.625 на фактическом текущем Z→(.625,5.2)→(.5,3.25)→(7.75,3.25)→(7.75,4)→(9.5,5.75)→(9.5,7.75)→(8.5,8.75)→**(8.5,9)**, walking/tolerance.15. Внутренняя ось.625 имеет запас.395м к workbench/.455м к InteriorCrate после radius+skin+tolerance.53, а к правому front pier.145м. Выход через настоящую дверь. Наружная часть — существующий `SURFACE_FRONT_AUCTION`, с authentic actual ECON R2 steps в diagnosis. Новая внутренняя часть пока только source geometry, не runtime PASS.

PublicId `DG-963be04c3b4cef7554323c3f8f9ba6a1`; деньги99850/18UID и12core полей каждого берутся из настоящего failed freshview step0003. JSON требует то же до/после. Только read-only view, admission/Continue, menu close и movement — **нет auction/storage/bank/item mutations**.

После завершения recovery root переключает собственный controller на сохранённый calendar-r1, подтверждает canonical5280/7977 READY/NGO204, затем выполняет:

```sh
python3 -B /Users/vokinsilok/DevGame/tools/s3/gameplay-probe.py \
  --run t3-calendar-r1 --ordinal 3 \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --route /Users/vokinsilok/DevGame/work/s3-calendar-retest-staged/movement-only-r1-actor3.json \
  --seconds 180 --headless \
  --expected-owner DG-963be04c3b4cef7554323c3f8f9ba6a1
```

Перед запуском root связывает текущий compatible client с фактическим build manifest. Новый native directory/evidence — отдельные; старые failed файлы не перезаписываются. Нормальная новая поза сохранённого тела разрешена. При любом отказе не менять production proximity/таймауты ради PASS.

Native/view не экспортирует `nearAuction` boolean. Никакое такое поле не выдумано: маршрут ограничивает final XYZ и сохраняет actual snapshot. Root проверяет на **последнем actual snapshot** `sqrt((x-10)^2+y^2+(z-10)^2) <= 3.5`, ровно как `RequireS3Auction`; stance(8.5,9) имеет nominal horizontal1.803м. Нижняя/верхняя snapshot проверки ограничивают X8.35..8.65/Z8.85..9.15/Y−.1...5; после останова ввода это даёт консервативную3D дистанцию≤2.073м. Отдельно подтвердить final core по freshview12fields/UID и cleanup/exit0. Это доказательство фактической позы против production радиуса, не fake proximity и не успешный Collect.

`movement-diagnosis.json` содержит точные source/evidence SHA и8 ранее пройденных наружных actual waypoints. Editor load-sites certifies только локальную сетку, не новый проход. Отдельные actor1 arrival/свежий r2 path/firstpaint/collect/rent-recovery/withdraw ещё не проверены.

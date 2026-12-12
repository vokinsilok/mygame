# Actor3 r1 — адресный outside movement v2

**SOURCE-READY, native НЕ ЗАПУСКАЛСЯ.** Только новый подкаталог; старые failed artifacts, parent6QA packet/r2 path, source и данные не менялись. Root одобрил3waypoint outside вариант. Следующий actual запуск — после coherentMac25/Linux12; root связывает фактический client SHA с новым build manifest.

В настоящем native `b732aba24e8d48b084ce99cba137d339` initialstep0 ещё показал saved(2.3,.32,10)/arrival=true, но после обычного Continue snapshot4 и freshview5 уже показали **(3.38,.1728,10)**. Новая position — снаружи rightwall:3.38=wallmax3+radius.35+skin.03. Move в.625 обратно через стену был неверным для этого current anchor; input385accepted/0rejected, затем expiry. Summary SHA `786dc5d2d466e31667bdb27ef0d897ec8eb658faa5cf684cce2ac80539198e5d`, exit0/leaseclean. Freshview5 подтвердил99850/18 UID core; новые ожидания взяты именно оттуда.

Новый путь — **(3.75,currentZ)→(3.75,9)→(8.5,9)**, walking/tolerance.15/20с на move. Никаких операций auction/storage/bank/items. После Continue JSON сначала требует actual outside anchor X3.3..4.1/Z9.8..10.2/Y−.1...5; неизвестная точка отказывает до движения. Первый target сохраняет фактический currentZ, а не возвращает DB pose.

Предлагавшийся спуск X3.75 доZ3.25 отвергнут по реальным коллизиям: steel storage X3.225..4.775/Z6.475..7.125 и rustdrum X3.51..4.09/Z5.61..6.19. На принятой полосеZ9 между storagebackposts(maxZ7.85) и registrar counter(minZ10.35) остаётся.62/.82м после radius+skin+tolerance.53; на вертикалиX3.75 запас к wallmaxX3 —.22м. Source200 expanded AABB overlaps0; первый участок начинается с настоящего wall contact и движется от стены. Ground/динамика/сам новый lateral path ещё не проверены в игре. Endpoint(8.5,9) уже actual ECON R2 legal stance; authentic ссылки сохранены в parent `movement-diagnosis.json`.

Готовый root запуск после actual build/own controller READY5280/7977/NGO204:

```sh
python3 -B /Users/vokinsilok/DevGame/tools/s3/gameplay-probe.py \
  --run t3-calendar-r1 --ordinal 3 \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --route /Users/vokinsilok/DevGame/work/s3-calendar-retest-staged/new-addressed-movement/movement-only-r1-actor3-outside.json \
  --seconds 120 --headless \
  --expected-owner DG-963be04c3b4cef7554323c3f8f9ba6a1
```

15steps: Continue/wait/close, bounded currentstate, fresh core view,3 ordinary moves, fresh core view и final snapshots. До/после — wallet99850,18UID и12полей каждого exact по actualbefore. Native wire8fields также сохраняются. Physiology/pose законно меняются; HP/items/деньги не выдаются. Старые failed receipts/PNG/summary не перезаписываются. Это navigation followup, не calendar continuation/PASS.

Product не экспортирует nearAuction boolean. Root проверяет на **последнем actual `nearAuctionUpper` snapshot** точное `sqrt((x-10)^2+y^2+(z-10)^2) <= 3.5` (production `RequireS3Auction`) и core/cleanup/exit0. Нет выдуманного флага или fake proximity. При target8.5,9 nominalhorizontal1.803м; boundedfinal X8.35..8.65/Z8.85..9.15/Y−.1...5 даёт консервативный максимум2.073м.

Для fresh r2 отдельное основание есть: его seedactor3(.625,.09,10), а **первый** actualr1 initial был(.625,.32,10), Continue выбралinside(1.325,.32,10). Это другая исходная точка, чем поздний wall-adjacent save2.3. Но эти факты **не доказывают**, что dynamic arrival resolver при любых других телах никогда не выберетoutside3.38. Parent6QA/r2 packet здесь не переписан. Actual r2 post-Continue pose обязательно наблюдать; inside path не выдавать за универсальный. Если потребуется общий выбор, минимальная отдельная QA delta должна выбирать один из2обоснованных approach по **наблюдённой стороне** стены и отказывать неизвестному anchor; без такого подтверждения не добавлять новый navigation framework/публиковать гарантию.

`source-geometry.json` содержит authentic SHA и эту границу. Здесь только JSON/файловая source geometry подготовка; noSQL/apps/tests/runtime/service. Никакого actual newpath/compile/Windows/load/soak/T3 PASS.

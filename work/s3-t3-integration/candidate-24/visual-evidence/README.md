# S3 — фактический кадр Mac24

01.11.2026. Версия s3.0.0-dev / NGO204 / Mac24, dedicated LinuxARM64r11. Это игровой функциональный прогон, а не новая художественная приёмка. Coherent manifest рядом: `../BUILD_HASHES.json` (SHA92b3f50e…). Оба PNG взяты настоящим screenreadback1600×900/Metal с focused=true; SHA и исходный native-каталог в `evidence.json`.

Маршрут: вход прежним QA actor8 → Continue → inventory →20сек для вывода окна на передний план → actual snapshot focus/ready →inventoryPNG →close →worldPNG. 7steps/25,027сек/complete/exit0/leasecleanuptrue. Нет movement/itemaction/request, выдачи/лечения/сброса. Баланс10 401 после однократного завершения прежнего workshop в thinfollowup.

Воспроизведение из корня проекта при сохранённых локальных QA БД/PG/Docker: запустить `python3 -B tools/s3/run-isolated.py up --run t3-r1`, дождаться READY. Затем:

```sh
python3 -B tools/s3/gameplay-probe.py --run t3-r1 --ordinal 8 \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --route work/s3-t3-integration/candidate-24/owner-frame-route.json --seconds 90 \
  --expected-owner DG-73e5b8ea724d6440661fc04fab013932
```

В первые20сек вывести окно DevGameS3 на передний план (CUA window SecondaryAction Raise проверен). Новый прогон создаёт собственный private native-каталог, старые PNG не перезаписываются. Не запускать второй controller/занятого actor8; очередной прогон показывает текущее сохранение. Учётные данные читаются helper только из privateQA, в маршрут/этот документ не включены. После работы `quit` собственномуcontroller сохраняет мир; PG/Dockerнеостанавливать.

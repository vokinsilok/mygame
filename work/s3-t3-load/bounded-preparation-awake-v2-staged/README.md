# Ограниченное окно подготовки QA v2

SOURCE-ONLY. Маленький Root helper удерживает только idle inhibitor `caffeinate -i -w` собственного PID во время подготовки обычного возврата/стенда. Он не управляет игрой/сервисами и не меняет security/display.

2700 секунд ограничены одновременно wall и monotonic; cumulative skew>5s завершает окно с FAIL, anchors не сбрасываются. На выходе только свой child inhibitor получает terminate; bounded wait5s/manual cleanup при ошибке. Output новый UUID0700, audit0600/CreateNew, только процессы/времена/sourceSHA. Inhibitor создаётся внутри try и завершается finally, включая ошибку аудита.

После source-review и фактической готовности питания Root запускает явно с --execute-bounded-root-qa. Это временное конечное QA-приложение, не автоматизация; оно не разрешает и не запускает нагрузку само. Для50 используется отдельный atomic source-reviewed runner, который сам начинает inhibitor до collectors и gates traffic на successful setup. Старый mono-only guard/его сон и FAIL сохранены.

# SKY-SAMPLE-v1-r1 — исходники и происхождение

Собственная процедурная работа команды DevGame23.10.2026. PNG-плотность сгенерирована tools/v01/sky-sample/generate_noise.py из seeded periodic value noise; сторонние картинки/DayZ/Tarkov ресурсы не использованы. Палитра/движение — не утверждённый владельцем финал. Лицензия/права: оригинальный проектный код и процедурные данные, внешних приобретённых ассетов нет.

Редактируемые Unity shader/C# sources после проверки сохраняются рядом копией. CloudField512 RGBA: R/G/B независимые periodic fractal fields, alpha255; linear sampling/repeat/mips. Scale метров и тестовые presets — test-configuration.json. Built-in skybox с world-height projection1200/3800м. Никакой cloud volume или вида внутри; local cloud shadows/audio/server clock/reconnect не реализованы. Нижняя граница слоя растворяется в горизонте; это ограниченный художественныйsample, не готовый20км климат.

Формулы низкого порядка солнца — NOAA solar equations, ссылка в config; без рефракции и точных эфемерид. Лунная модель круговая иллюстративная; звёзды синтетические. Дата/Болдер-координаты только тестовые, не канон мира. SPA контрольный пример доступен в https://www.nlr.gov/docs/fy08osti/34302.pdf (прежний nrel endpoint502); дата/координаты взяты из примера, реализацияNOAA не выдаётся заSPA. Проверки equinox/noon/midnight — sanity invariants, не астрономическая сертификация.

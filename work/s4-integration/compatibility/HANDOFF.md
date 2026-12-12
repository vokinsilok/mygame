# Совместимость S4 — интеграция Root

Добавлен единый GameplayProfileCompatibility для common/launcher: S3/204/50 и S4/205/500. Число500 — верхняя граница счётчика, не измеренная вместимость. Common по умолчаниюS3, для S4явно DEVGAME_PROFILE_REVISION=s4.0.0-dev; heartbeat/catalog/release требуют один configuredprofile. Версиянеберётсяизнеподписанногоклиентскогоинпута. SHAпрофилякакпреждеSHA256(UTF8 revision), отдельныйcontentSHAостаётсявrelease.

Installer принимаеттолькоизвестныецелыетройкиid/revision/SHA. VerifiedBridgeпомнитпрофильустановки, отвергаетнесовпавшийкаталогдовыдачиlease; дляS4передаётобязательный--s4-world. Developmentunverifiedrouteсохраняетсясчестнымстатусом. Старыйfrozen65/установленныйQA13/selected/trustнеизменялись.

CURRENTUnitysourceпока3/204: Rootобновитпослеготовностимапы/контентапередactualS4build. Компиляцияcommon/launcherиT4ещёнепроводились. МиграцияБД/сервисы/публикациянетронуты. Beforepins/preimagesрядом.

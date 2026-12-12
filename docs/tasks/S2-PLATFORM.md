# S2 — platform checkpoint

28.10.2026, написано и собирается; live/game/native UI не проверено. Координатор: root; исполнитель platform_s2 завершает кодовый шаг, сервисы не запускал. Активные старые S1 процессы/bundle, DB, аккаунты/сохранения/private keys/releases не менялись.

Готово: строгий s2.0.1-dev/profile_id=s2 в publisher/common/installer/bridge; единый SHA2565cb57a0ff0f3f7bfa8e2522cbdba4603c9d57aef52737e56516ae8e40776098d, NGO201 у Unity root. Старый HTTP/IPC s1-v1 сохранён. Capacity10 ограничена в HTTP/catalog и отложенной schema migration. Lease/single-account/auth/recovery не менялись. Owner-only snapshot view2 с allowlist/bounds и русским read-only отображением; точный контракт только contracts/platform/s1/v1/README.md.

Проверка: common Release RestoreLockedMode=true — 0 ошибок/предупреждений. Launcher publish Release RestoreLockedMode=true, macOS ad-hoc codesign verify --deep --strict и plist lint успешны. Bundle /Users/vokinsilok/DevGame/apps/launcher/Builds/S2/DevGameLauncher.app, framework-dependent .NET10. Активный S1 bundle не перезаписан. Тесты T1/T2 не запускались, новый игровой release не опубликован.

Следующий шаг: root интегрирует snapshot producer и NGO201/capacity10, публикует отдельный S2 dev release и выполняет T2. Не проверены применение migration на live DB, реальные launcher→S2 game/owner snapshot, Windows/macOS UI маршрут и10 активных клиентов. Нельзя выдавать компиляцию/упаковку за passed T2 или приёмку S2.

Адресное согласование HP-003: view2 life_state=conscious|unconscious|dead; blood_ml сохраняет миллилитры. Hands допускает расширяемый bounded ASCII catalog key (1..64), launcher переводит текущие S2 шаблоны, для неизвестного показывает «нет данных». Consumer fixtures в назначенной области отсутствуют; новые тесты не добавлялись. Bundle S2 обновлён отдельно, live не затронут.

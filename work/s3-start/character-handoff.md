# S3Character — устойчивые навыки и боевой календарь

30.10.2026. Пакет реализован и скомпилирован только как чистый домен. Unity, сервисы, тесты и T3 не запускались. Исходники освобождены для координатора.

## Файлы и checkpoint

До правок сохранены полные копии и SHA-256: `work/s3-start/character-before/`, файл `SHA256SUMS`. Шесть существующих файлов: `ZoneExpedition.cs`, `S1Inventory.cs`, `S2Vitals.cs`, `S2Rules.cs`, `S3Progress.cs`, отдельно разрешённый `S2Progression.cs`.

Новый runtime: `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Character.cs`, `.meta` GUID `4e690b2a38784b0497a619b8f4c8f77f`. Область существующих правок совпадает с checkpoint; S2Progression изменён только вызов начисления общего XP.

## Формат сохранения

`ExpeditionState.Format = 5`. Декодирование по-прежнему принимает 1/2/3/4; layout каждого старого формата сохранён. Новый блок записывается **после прежнего WriteProgress** и читается только при `format >= 5`:

| Смещение внутри блока | Поле | Тип |
|---|---|---|
| 0 | CombatUntilUnixSeconds | Int64 |
| 8 | StrengthXp | Int32 |
| 12 | EnduranceXp | Int32 |
| 16 | WeaponsXp | Int32 |
| 20 | GatheringXp | Int32 |
| 24 | TradingXp | Int32 |
| 28 | ArtifactSearchXp | Int32 |

Всего 32 байта, обычный BinaryWriter little endian. При decode1..4 новые поля остаются нулями. Новые деньги/предметы/XP/earned progress не выдаются, боевой календарь не выдумывается. `SourceFormat`/`NeedsMigration` сохранены: следующий Encode пишет5. Существующие поля GeneralXp/MedicineXp/CraftingXp/RepairXp и их прежняя бинарная позиция не менялись.

Новые scalar-поля автоматически копируются существующим MemberwiseClone и сохраняются текущими death/respawn proposals: замена тела их не обнуляет. Структура inventory/UID/смерти/NLR/прогресса не менялась.

## Public API персонажа

`S3Skill` перенесён из S3Progress в S3Character, числовые значения/порядок enum сохранены. Чистым S1/S2-проектам достаточно добавить S3Character без зависимости от всего S3Progress.

- `CombatUntilUnixSeconds`: `public long`, допустимо ≥0. Root устанавливает календарь по успешным серверным fire/damage до атомарного commit.
- `StrengthXp`, `EnduranceXp`, `WeaponsXp`, `GatheringXp`, `TradingXp`, `ArtifactSearchXp`: `public int`, валидация 0..500000.
- `GetSkillXp(S3Skill)`, `SetSkillXp(S3Skill,int)`, `AddSkillXp(S3Skill,int)` — единый доступ ко всем навыкам, включая существующие три поля S2. Set ограничен 0..500000; Add принимает неотрицательную прибавку, saturates cap и сохраняет исторический XP старых навыков выше cap. None читается как0, начисление/Set None отвергаются.
- `AwardGeneralXp(int)` делегирует `Skills.AwardGeneralXp(int)`: cap2401000, прибавка через long без overflow; историческое значение выше cap остаётся прежним. S2Skills.Reward и старое S2-задание используют этот путь.
- `MaximumGeneralExperience=2401000`, `MaximumSkillExperience=500000`.
- `StrengthCarryBonusGrams`: 100 г на уровень силы, до10000 г. **Обычный `CarryLimitGrams` уже включает бонус ровно один раз**, все существующие inventory/overweight проверки получают его автоматически.
- `StaminaMaximum`: `100*(1+0.0025*EnduranceLevel)`, от100 до125. Tick восстанавливает до этого максимума при прежних скорости/паузе; расход спринта не изменён. Vitals.Validate допускает125, ExpeditionState дополнительно проверяет индивидуальный максимум.
- `ClampStaminaToMaximum()`: только снижение при превышении. Set/Add endurance сохраняют текущие абсолютные units, не восстанавливают потраченное при росте максимума и не меняют состояние по доле. Root при live-bind прямых scalar-полей должен вызвать clamp перед валидацией.
- `WeaponInstabilityMultiplier`: float от1 до0.85, применяется к качанию/неустойчивости в root projection. Урон этим коэффициентом не меняется.

## S3Progress и совместная интеграция

`S3CharacterProgress.SkillXp` удалён: S3 ещё не опубликован, перенос earned meta не требуется и не выполняется. `S3ProgressRules.SkillXp/AwardXp` читают и начисляют только в ExpeditionState. Helpers общего развития/репутации/квестов остаются прежними. `S3ProgressRules.CarryLimitGrams` теперь возвращает уже рассчитанный `character.CarryLimitGrams`, без второго strength bonus. Остальные skill helpers используют XP персонажа.

Разделы старого `progress-handoff.md` о хранении дополнительных навыков в JSON meta заменены этим документом. Root не должен держать вторую XP-копию/глобальный cache. Обычный S2/character-код работает по собственному состоянию персонажа.

Существующие эффекты CraftDuration/RepairDuration/рецептов не изменены; повторно умножать их тем же S3 skill helper не нужно. Gathering/helper доступен для серверного маршрута из GatheringXp, сам пакет не меняет UI/server-действия.

## Компиляция и непроверенное

Отдельный compiler-only проект: `/private/tmp/devgame-s3-character-compile/Compile.csproj`. Включены чистые S1/S2, S3Character, S3Progress. `dotnet build` netstandard2.1 завершён: **0 ошибок, 0 предупреждений**, `NuGetAudit=false`; пакеты/версии проекта не изменялись. Общий compiler-проект root не трогался и параллельно не собирался этим исполнителем.

Root должен добавить `S3Character.cs` во все используемые linked compiler/test projects и обновить внешние whitelist формата/инспекторы/совместимость manifest, если они отдельно ожидают Format4. Настоящие decode1..4/roundtrip5/caps/смерть/respawn/weight/stamina/sway сценарии относятся к единому T3 и пока не проверены. Внешние старые binary snapshots/общий сервер/клиентская проекция этим пакетом не проверялись. Root планировал отдельный NetworkVariable максимума выносливости; игровой показ ещё отсутствует.

Адресный product+QA source пакет, не применён и не собран. Два existing targets, по одной изменённой строке; активные исходники, frozen456/Mac29/Linux14 и V10FAIL сохранены.

S3ActionAckServer: только Aid/Revive добавлены в существующий allowlist. Сам ACK/result/operation, owner NetworkVariables, RPC, сериализация/сохранения не меняются. Existing FinishSurvival проверяет durable receipt owner+action+item+target+part при replay; success публикуется в finally лишь после await durable commit/AcceptSurvivor (Version advanced) либо validated replay. Явный отказ даёт result2. Совпавший live retry остаётся pending без ACK; отмена job не создаёт success/потребление. ACK после отказа не является доказательством durable success.

S3GameplayProbe: только final nonproduction retry сохраняет те же sourceTarget/medicalPart, что initial request. Для медицинских действий это фактический target client/publicId и part; для остальных final-retry веток остаются исходные defaults MaxValue/Chest. Gather/CraftBandage раньше возвращаются из production branch; Sleep/Wake имеют прежние отдельные retry. Таймер5с, fresh UUID/owner ACK/target checks, CONTROL_OVERLAPPED, fire/metrics/fullsnapshot не меняются. BodyPart.Chest по-прежнему default Request.

Реальный V10: Bandage committed/bleeding0 без terminal ACK, NATIVE_COMMAND_DEADLINE/оба exit0/leaseclean. Операция f65312f9-d584-41f6-970c-34b4d5dfdc7a и FAIL остаются историческими; этот пакет не дорисовывает им ACK. Root отдельно связывает typed receipt. V11 начинает с fresh after-V10 checkpoint, не повторяет бинт при fresh bleed0.

Root: после same-review — применить оба файла только при exact preimages из manifest, новый coherent client+dedicated build/full inventories/compile witness/source freeze/new owned runtime; затем отдельный reviewed sibling V11 binding. Старая Mac29/Linux14 не годится для проверки исправления. Не применять patch поверх другой правки, не обновлять pins автоматически.

Здесь только offline source/hash/byte reverse checks и Python AST. Unity/Editor/компиляция/SQL/HTTP/native/apps/services не запускались. Исправление не runtime PASS и не завершение rescue/T3.

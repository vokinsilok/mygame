# S3 — нижнее окончание шеи, additive v4

03.11.2026. Main лично увидел в actual Mac36 side0030/0033 прямоугольный задний срез нижней шеи вне воротника. Front/material/helmet/Medkit той же версии нормальные. Исправление готово к Root, в игре ещё не проверено.

PROMOTION.json:2existingfiles, sourceunion остаётся587. HeadSkinNeck.shader плавно сужает только добавленную нижнюю шею приlocalY<−.035 до12%радиуса на−.100. Нижнийcap получает тот жеshader через Head_01.mat, поэтому стык совпадает. Нормали соответствуют taper. До−.035 видимые позиции исходной головы/шеи не меняются; GPU-деформация направлена внутрь, исходные bounds консервативны. Meshassets/.meta/Face/hair/helmet/FP/sharedFPshader/C#/physics/scene/save untouched. Все587base inputs exact перед упаковкой;585прочих inputs сохраняются. Это не спуск головы и не изменение skeleton.

ИзолированнаяUnity compilation/MetalReview exit0, completed/errors0, Main лично просмотрел4headangles из editor-review-20261103-074856-080. Bodypreview использует bindpose/blackcoat, поэтому actualcamo/nape окончательно оценивается native. Builder не запускать — он перепишет headmaterial refs. Все Main процессы завершены, окно Root свободно.

После bounded review/apply/coherentcandidate нужен один адресный side с читаемым стыком с воротником и один совместный MedkitNoUse кадр; обычный restore/cleanup/durableguard сохраняются. Front36 для верхней головы/шлема carry, допустим один finalfront кадр для общего показа новой нижней части. Не повторять4held/medicine/death/business. ПредыдущиеFAIL инеудачныеверсиисохранены. MainличнопросмотритновыеPNG передvisualGO, S3/T3 целиком всёещёHOLD донагрузок.

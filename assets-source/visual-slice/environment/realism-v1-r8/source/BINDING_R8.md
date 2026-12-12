# Передача r8 в Unity

Использовать `../export/r8/Facade_Window_3m_r8.obj` и `../materials-r8.json`. Сохранять scale 1, исходные pivot/оси и имена материалов. В этой версии изменены только winding/normals 10 деталей; импорт не должен пересчитывать нормали или скрывать дефект двусторонним материалом. Применимы неизменные [правила r7](../../realism-v1-r7/source/BINDING_R7.md).

Карты подключать по registry/dependencies SHA256. Packed PNG: R metallic/A smoothness; scalar/AO/packed linear; BaseColor sRGB; normal OpenGL +Y. Не терять packed alpha из-за Opaque режима. Полный набор проверок Unity r7 остаётся отдельным frozen baseline, не доказательством импорта r8.

Следующий этап: новый изолированный Unity sample, тот же Standard culling и шесть сопоставимых daylight/overcast кадров; old-fail/new-pass видимости Casing/Putty, реальный import mesh/UV/normals/material bindings, сохранность frozen r7. Independent review/QA и показ владельцу — отдельные обязательные шаги. Старые Assets/сцены/настройки не заменять.

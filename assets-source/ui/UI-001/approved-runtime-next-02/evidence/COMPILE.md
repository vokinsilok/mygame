# Целевая компиляция связного next-02 переноса

30.10.2026. Команда:
`python3 assets-source/ui/UI-001/approved-runtime-next-02/compile.py --unity /Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app --script-assemblies apps/unity/DevGame/Library/ScriptAssemblies`

**exit0: 13 frozen approved0.3.0 +10 этой поставки +12 остальных next-02 =35 C#.** Unity6000.3.27f1 reference assemblies, фактические UI/TMP/TextCore ссылки. Все файлы foundation0.3.0 совпали с его SUPPLY; Journal/Group/Storage DTO, NAV dependencies совпали с прежними staged.

Выход: `/var/folders/44/lj8ymzqj3_g7_d0vhqfwq9pm0000gn/T/devgame-ui-approved-next-29alweqr`. Два прежних предупреждения GroupManagementPresentation.name/tag относятся к другим staged-компонентам. Ошибок нет. Это временная библиотека, не player build.

Проверка неизменности30управляющих методов/UiPermission и исходных файлов — PRESERVATION.json. Она не заменяет проверку игровых прав/денег/UID сервером или native-прохождение.

Unity Editor/игрок/сервер и новые полные тестовые гейты UI не запускал. Реальный просмотр и ответы адаптера — в существующем T3.

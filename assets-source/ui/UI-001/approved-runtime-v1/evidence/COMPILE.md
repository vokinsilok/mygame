# Целевая компиляция approved runtime v1

30.10.2026. Unity6000.3.27f1 reference assemblies + UnityEngine.UI.dll/Unity.TextMeshPro.dll текущего проекта. Unity Editor, игрок и сервер этим действием не запускались.

Маршрут: `python3 assets-source/ui/UI-001/approved-runtime-v1/compile.py --unity /Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app --script-assemblies apps/unity/DevGame/Library/ScriptAssemblies`.

Результат: **exit0, 13 approved + 21 staged C#**; активный пакет совпал с active-baseline.json. Выход компилятора: `/var/folders/44/lj8ymzqj3_g7_d0vhqfwq9pm0000gn/T/devgame-ui-approved-mh43wiye`. Два прежних предупреждения next-02 GroupManagementPresentation о name/tag не являются ошибками этого комплекта. В approved исходниках ошибок/предупреждений не получено. Артефакт компилятора временный, не игровая сборка.

Roboto Condensed Regular/SemiBold: fvar отсутствует, OS/2 weight400/600, кириллица и `0123456789₽%×•…—` в cmap присутствуют. Runtime TMP atlas/material/кириллица в player ещё не проверены.

Новых полных тестов, native-прогона, независимого интеграционного review и T3 GO в этом checkpoint нет.

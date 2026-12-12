# Локальная совместимость S1

Upstream com.unity.sysroot.base1.1.0, fingerprint3559fe1aa613d71488a800cc1ce582e67d7d806a; лицензии/Third Party Notices сохранены.

Два узких изменения: asmdef versionDefine UNITY_STANDALONE_LINUX_API только для Unity[6000.3,6000.4), чтобы восстановить наследование UnityEditor.Sysroot; PayloadPath использует официальный UPM PackageInfo.resolvedPath вместо физически отсутствующего Packages/<registry-package>. Payload остаётся в оригинальных registry SDK/toolchain пакетах, не копируется сюда. Остальная логика upstream не изменена.

Причина/evidence/rollback — docs/tasks/S1-GAME.md. Для rollback вернуть registry com.unity.sysroot.base1.1.0 в Unity manifest и разрешить UPM lock; пользовательские saves/SDK payload cache не удалять.

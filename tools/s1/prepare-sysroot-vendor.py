#!/usr/bin/env python3
"""Узкая локальная совместимость sysroot.base1.1.0 с Unity6000.3 API. Payload не копируется."""
from pathlib import Path
import json
import shutil
ROOT=Path(__file__).resolve().parents[2]
source=ROOT/'apps/unity/DevGame/Library/PackageCache/com.unity.sysroot.base@3559fe1aa613'
target=ROOT/'tools/s1/vendor/com.unity.sysroot.base'
package=json.loads((source/'package.json').read_text())
if package['version']!='1.1.0' or package['_fingerprint']!='3559fe1aa613d71488a800cc1ce582e67d7d806a':
    raise SystemExit('Неизвестный upstream sysroot.base; автоматическая правка остановлена')
if target.exists():
    raise SystemExit('Vendor уже существует; не перезаписываем локальные правки')
shutil.copytree(source,target)
asmdef=target/'Editor/Unity.SysrootPackage.Editor.asmdef'
value=json.loads(asmdef.read_text())
value['versionDefines']=[{'name':'Unity','expression':'[6000.3,6000.4)','define':'UNITY_STANDALONE_LINUX_API'}]
asmdef.write_text(json.dumps(value,indent=2)+'\n')
# UPM registry packages виртуальны для AssetDatabase, обычный Path.GetFullPath не разрешает их cache location.
cs=target/'Editor/Unity.SysrootPackage.cs'
text=cs.read_text()
old='return new NPath(Path.GetFullPath($"Packages/{packageName}")).Combine("data~/payload.tar.7z");'
new='''var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath($"Packages/{packageName}");
            if (package == null) throw new InvalidOperationException($"UPM package not resolved: {packageName}");
            return new NPath(package.resolvedPath).Combine("data~/payload.tar.7z");'''
if text.count(old)!=1:
    raise SystemExit('Не совпал ожидаемый PayloadPath; проверьте локальный vendor')
cs.write_text(text.replace(old,new))
(target/'LOCAL_PATCH.md').write_text('''# Локальная совместимость S1

Upstream com.unity.sysroot.base1.1.0, fingerprint3559fe1aa613d71488a800cc1ce582e67d7d806a; лицензии/Third Party Notices сохранены.

Два узких изменения: asmdef versionDefine UNITY_STANDALONE_LINUX_API только для Unity[6000.3,6000.4), чтобы восстановить наследование UnityEditor.Sysroot; PayloadPath использует официальный UPM PackageInfo.resolvedPath вместо физически отсутствующего Packages/<registry-package>. Payload остаётся в оригинальных registry SDK/toolchain пакетах, не копируется сюда. Остальная логика upstream не изменена.

Причина/evidence/rollback — docs/tasks/S1-GAME.md. Для rollback вернуть registry com.unity.sysroot.base1.1.0 в Unity manifest и разрешить UPM lock; пользовательские saves/SDK payload cache не удалять.
''')
print('Подготовлен только sysroot.base vendor; SDK/toolchain payload не копировались')

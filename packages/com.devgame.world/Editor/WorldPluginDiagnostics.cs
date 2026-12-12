using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace DevGame.World.Editor
{
    public static class WorldPluginDiagnostics
    {
        private const string Root = "Packages/com.devgame.world/Plugins";
        private static readonly BuildTarget[] Targets = { BuildTarget.StandaloneLinux64, BuildTarget.StandaloneOSX, BuildTarget.StandaloneWindows64 };

        // Без записи: исполнять -executeMethod DevGame.World.Editor.WorldPluginDiagnostics.Inspect
        public static void Inspect()
        {
            Debug.Log("S1_PLUGIN_DIAGNOSTIC target=" + EditorUserBuildSettings.activeBuildTarget + " subtarget=" + EditorUserBuildSettings.standaloneBuildSubtarget);
            foreach (var variant in new[] { "Server" })
            {
                string path = Root + "/" + variant + "/Npgsql.dll";
                var importer = AssetImporter.GetAtPath(path);
                Debug.Log("S1_PLUGIN path=" + path + " physical=" + File.Exists(PhysicalRoot() + "/" + variant + "/Npgsql.dll") + " guid=" + AssetDatabase.AssetPathToGUID(path) + " importer=" + (importer == null ? "NULL" : importer.GetType().FullName));
                if (importer is PluginImporter plugin) Print(plugin);
            }
            var importers = PluginImporter.GetAllImporters().Where(p => p.assetPath.StartsWith(Root + "/", StringComparison.Ordinal)).ToArray();
            Debug.Log("S1_PLUGIN registered_in_package=" + importers.Length);
            foreach (var plugin in importers) Print(plugin);
        }

        // Меняет только принадлежащие пакету importer settings, затем повторяет диагностику.
        public static void Repair()
        {
            Inspect();
            foreach (var variant in new[] { "Server" })
            {
                foreach (var path in Directory.GetFiles(PhysicalRoot() + "/" + variant, "*.dll"))
                {
                    string assetPath = Root + "/" + variant + "/" + Path.GetFileName(path);
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    var plugin = AssetImporter.GetAtPath(assetPath) as PluginImporter;
                    if (plugin == null) throw new InvalidOperationException("Нет PluginImporter: " + assetPath);
                    bool editor = true;
                    plugin.SetCompatibleWithAnyPlatform(false);
                    plugin.SetCompatibleWithEditor(editor);
                    plugin.SetExcludeEditorFromAnyPlatform(false);
                    foreach (BuildTarget target in Enum.GetValues(typeof(BuildTarget)))
                    {
                        if ((int)target < 0) continue;
                        // Ограничиваем доступные standalone варианты явно, не включаем остальные платформы.
                        if (Targets.Contains(target)) plugin.SetCompatibleWithPlatform(target, true);
                    }
                    plugin.DefineConstraints = new[] { "UNITY_SERVER || UNITY_EDITOR" };
                    plugin.SetEditorData("CPU", "AnyCPU");
                    plugin.SetEditorData("OS", "AnyOS");
                    plugin.SaveAndReimport();
                }
            }
            Inspect();
        }

        // Узкая диагностика registration и выбранной архитектуры, без запуска Editor/build из внешнего процесса.
        public static void InspectToolchains()
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var names = new[] { "UnityEditor.Il2Cpp.SysrootPackage", "UnityEditor.Il2Cpp.SysrootLinuxArm64", "UnityEditor.Il2Cpp.SysrootLinuxX86_64", "UnityEditor.Il2Cpp.ToolchainMacOSArm64" };
            foreach (var name in names)
            {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);
                Debug.Log("S1_TOOLCHAIN type=" + name + " base=" + type?.BaseType?.FullName + " assembly=" + type?.Assembly.GetName().Name);
            }
            var linux = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.LinuxStandalone.UserBuildSettings", false)).FirstOrDefault(t => t != null);
            var architecture = linux?.GetProperty("architecture", flags);
            Debug.Log("S1_TOOLCHAIN architecture_type=" + linux?.FullName + " property=" + architecture?.PropertyType.FullName + " value=" + architecture?.GetValue(null));
            var manager = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditorInternal.SysrootManager");
            Debug.Log("S1_TOOLCHAIN registry=" + manager?.FullName);
            if (manager == null) return;
            var methods = manager.GetMethods(flags).Where(m => m.Name.IndexOf("Sysroot", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            foreach (var method in methods)
                Debug.Log("S1_TOOLCHAIN registry_method=" + method.Name + " parameters=" + string.Join(",", method.GetParameters().Select(p => p.ParameterType.FullName)));
            var enumerate = methods.FirstOrDefault(m => m.Name == "EnumerateSysroots" && m.GetParameters().Length == 0);
            if (enumerate == null) return;
            if (!(enumerate.Invoke(null, null) is IEnumerable items)) return;
            foreach (var item in items)
            {
                if (item == null) continue;
                var type = item.GetType();
                var properties = new[] { "Name", "HostPlatform", "HostArch", "TargetPlatform", "TargetArch" };
                Debug.Log("S1_TOOLCHAIN registered=" + type.FullName + " " + string.Join(" ", properties.Select(n => n + "=" + type.GetProperty(n)?.GetValue(item))));
            }
        }

        private static string PhysicalRoot()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Root);
            if (package == null) throw new InvalidOperationException("Пакет com.devgame.world не зарегистрирован");
            return package.resolvedPath + "/Plugins";
        }

        private static void Print(PluginImporter plugin)
        {
            string targets = string.Join(",", Targets.Select(t => t + "=" + plugin.GetCompatibleWithPlatform(t)));
            Debug.Log("S1_PLUGIN_STATE path=" + plugin.assetPath + " native=" + plugin.isNativePlugin + " any=" + plugin.GetCompatibleWithAnyPlatform() + " editor=" + plugin.GetCompatibleWithEditor() + " constraints=[" + string.Join(",", plugin.DefineConstraints) + "] CPU=" + plugin.GetEditorData("CPU") + " OS=" + plugin.GetEditorData("OS") + " targets=" + targets + " labels=[" + string.Join(",", AssetDatabase.GetLabels(plugin)) + "]");
        }
    }
}

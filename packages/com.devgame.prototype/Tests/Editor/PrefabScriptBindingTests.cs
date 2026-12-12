using DevGame.Prototype.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DevGame.Prototype.Tests
{
    public sealed class PrefabScriptBindingTests
    {
        [Test]
        public void WorldStateHasSerializableMonoScript()
        {
            var root = new GameObject("Проверка привязки компонента");
            try
            {
                var component = root.AddComponent<PrototypeWorldState>();
                // Обычная C# компиляция допускает другое имя файла, но prefab теряет такой компонент.
                MonoScript script = MonoScript.FromMonoBehaviour(component);
                Assert.That(script, Is.Not.Null, "Компонент должен иметь Unity MonoScript");
                Assert.That(script.GetClass(), Is.EqualTo(typeof(PrototypeWorldState)));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

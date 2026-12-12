#if !UNITY_SERVER
using System.Reflection;
using DevGame.Prototype.Composition;
using DevGame.Prototype.Core;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DevGame.VisualSlice.Tests
{
    public sealed class HudReadinessTests
    {
        [Test]
        public void ExistingUnreadyAvatarDoesNotExposeDefaultsOrInventoryBeforeRestore()
        {
            var avatarObject = new GameObject("restoring-avatar");
            var uiObject = new GameObject("hud-readiness-test");
            CursorLockMode previousLock = Cursor.lockState; bool previousVisible = Cursor.visible;
            try
            {
                var avatar = avatarObject.AddComponent<PrototypeAvatar>();
                // EditMode не запускает Awake автоматически; выполняем настоящий lifecycle компонента.
                typeof(PrototypeAvatar).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(avatar, null);
                avatar.Health.Value = 37; avatar.InDanger.Value = true; avatar.Ready.Value = false;
                avatar.Inventory.Add(new InventoryEntry { Id = new FixedString64Bytes("50000000-0000-0000-0000-000000000001"), Type = new FixedString32Bytes("scrap"), Version = 9 });
                var hud = uiObject.AddComponent<VisualSliceHud>(); hud.enabled = false;
                hud.bootstrap = uiObject.AddComponent<PrototypeBootstrap>();
                hud.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Invoke(hud, "CreateUi"); Field("avatar").SetValue(hud, avatar);
                Text health = (Text)Field("health").GetValue(hud); health.text = "100";
                Assert.That((bool)Invoke(hud, "RefreshAvatarPresentation"), Is.False);
                Assert.That(health.text, Is.Empty);
                Assert.That(((Text)Field("danger").GetValue(hud)).text, Is.Empty);
                Assert.That(((Text)Field("prompt").GetValue(hud)).text, Is.Empty);
                Assert.That(((GameObject)Field("inventoryPanel").GetValue(hud)).activeSelf, Is.False);
                Assert.That(((Button)Field("drop").GetValue(hud)).interactable, Is.False);
                hud.SetOpen(true); Assert.That(hud.InventoryOpen, Is.False);
                Assert.That(((RectTransform)Field("rows").GetValue(hud)).childCount, Is.Zero);
                avatar.Ready.Value = true;
                Assert.That((bool)Invoke(hud, "RefreshAvatarPresentation"), Is.True);
                Invoke(hud, "RefreshInventory");
                Assert.That(health.text, Does.Contain("37 / 100"));
                Assert.That(((RectTransform)Field("rows").GetValue(hud)).childCount, Is.EqualTo(1));
                hud.SetOpen(true); Assert.That(hud.InventoryOpen, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(uiObject); Object.DestroyImmediate(avatarObject);
                Cursor.lockState = previousLock; Cursor.visible = previousVisible;
            }
        }
        private static FieldInfo Field(string name) => typeof(VisualSliceHud).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static object Invoke(VisualSliceHud hud, string method) => typeof(VisualSliceHud).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hud, null);
    }
}
#endif

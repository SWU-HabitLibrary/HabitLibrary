using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class StorePurchaseBoundaryTests
    {
        [TestCase(false, 10, 0)]
        [TestCase(true, -10, 0)]
        [TestCase(true, 10, int.MaxValue)]
        [TestCase(true, 10, -1)]
        public void InvalidPurchase_DoesNotChangeGoldOrInventory(bool available, int price, int count)
        {
            Type managerType = RuntimeType("GameManager");
            PropertyInfo singleton = managerType.GetProperty("Instance");
            object previousManager = singleton.GetValue(null);
            GameObject managerHost = new GameObject("Purchase boundary manager");
            GameObject storeHost = new GameObject("Purchase boundary store");
            managerHost.SetActive(false);
            storeHost.SetActive(false);
            try
            {
                Component manager = managerHost.AddComponent(managerType);
                singleton.SetValue(null, manager);
                object character = Activator.CreateInstance(RuntimeType("Character"));
                Set(character, "gold", 100);
                Set(manager, "curCharacter", character);
                object item = Activator.CreateInstance(RuntimeType("CombatItem"));
                Set(item, "id", 123); Set(item, "price", price); Set(item, "storeAvailable", available);
                object ownedItem = Activator.CreateInstance(RuntimeType("ItemData"));
                Set(ownedItem, "id", 123); Set(ownedItem, "count", count);
                IList items = MakeList(item.GetType()); items.Add(item);
                IList inventory = MakeList(ownedItem.GetType()); inventory.Add(ownedItem);
                managerType.GetProperty("CombatItemDatas").SetValue(manager, inventory);
                Component store = storeHost.AddComponent(RuntimeType("StoreItem"));
                Set(store, "combatItems", items); Set(store, "combatPlayerDatas", inventory);
                store.GetType().GetMethod("BuyStoreItem").Invoke(store, new object[] { 0 });
                Assert.That(Get(character, "gold"), Is.EqualTo(100));
                Assert.That(Get(ownedItem, "count"), Is.EqualTo(count));
                Assert.That(inventory.Count, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(storeHost);
                UnityEngine.Object.DestroyImmediate(managerHost);
                singleton.SetValue(null, previousManager);
            }
        }

        [Test]
        public void MissingManagerOrItem_DoesNotThrow()
        {
            Type managerType = RuntimeType("GameManager");
            PropertyInfo singleton = managerType.GetProperty("Instance");
            object previous = singleton.GetValue(null);
            GameObject host = new GameObject("Missing purchase data");
            host.SetActive(false);
            try
            {
                singleton.SetValue(null, null);
                Component store = host.AddComponent(RuntimeType("StoreItem"));
                Assert.DoesNotThrow(() => store.GetType().GetMethod("BuyStoreItem").Invoke(store, new object[] { 0 }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                singleton.SetValue(null, previous);
            }
        }

        private static IList MakeList(Type itemType) => (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(itemType));
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object Get(object target, string field) => target.GetType().GetField(field).GetValue(target);
        private static void Set(object target, string field, object value) => target.GetType().GetField(field).SetValue(target, value);
    }
}

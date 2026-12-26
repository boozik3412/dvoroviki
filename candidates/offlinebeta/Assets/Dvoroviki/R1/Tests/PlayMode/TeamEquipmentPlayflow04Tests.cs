#nullable enable
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed class TeamEquipmentPlayflow04Tests
    {
        private const string ProfileKey = "11111111-1111-4111-8111-111111111111";
        private const string HeroId = "22222222-2222-4222-8222-222222222222";
        private const string OtherHero = "33333333-3333-4333-8333-333333333333";
        private const string Module = "44444444-4444-4444-8444-444444444444";
        private const string Replacement = "55555555-5555-4555-8555-555555555555";
        private const string Talisman = "66666666-6666-4666-8666-666666666666";
        private GameObject? root;
        private static ProfileState Profile() => new ProfileState {
            profile_key = ProfileKey, revision = 10, active_hero_id = HeroId, equipped_item_ids = Array.Empty<string>(),
            inventory = new[] { Module, Replacement, Talisman }, meaningful_days = 7,
            heroes = new[] { new Hero { hero_id = HeroId, archetype = "impulse", level = 4, stage = 1, xp = 900 },
                new Hero { hero_id = OtherHero, archetype = "bastion", level = 1, stage = 1, xp = 0 } } };
        private static E02Inventory Inventory() => new E02Inventory {
            revision = 10, mapping_version = R1E02Session.MappingVersion, item_ids = new[] { Module, Replacement, Talisman },
            items = new[] { new E02Item { item_id = Module, kind = "module", title = "Первый модуль" },
                new E02Item { item_id = Replacement, kind = "module", title = "Другой модуль" },
                new E02Item { item_id = Talisman, kind = "talisman", title = "Талисман" } },
            equipment = new[] { new E02Gear { hero_id = HeroId, module_item_id = Module, talisman_item_id = Talisman } } };

        [Test] public void MissingSlotEntryCannotBecomeEmptyFromOwnedInventory()
        {
            ProfileState profile = Profile(); E02Inventory inventory = Inventory();
            inventory.equipment = Array.Empty<E02Gear>();
            Equipment04Snapshot unknown = Equipment04Snapshot.Read(profile, inventory, HeroId);
            Assert.That(unknown.Known, Is.False);
            Assert.That(unknown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
            inventory.equipment = new[] { new E02Gear { hero_id = HeroId } };
            Equipment04Snapshot empty = Equipment04Snapshot.Read(profile, inventory, HeroId);
            Assert.That(empty.Known, Is.True); Assert.That(empty.ModuleId, Is.Null); Assert.That(empty.TalismanId, Is.Null);
            Assert.That(profile.equipped_item_ids, Is.Empty); // Legacy profile equipment is not typed hero slots.
        }

        [Test] public void ReplacingAndExplicitlyClearingOneSlotPreserveTheOtherWithoutMutatingSnapshot()
        {
            ProfileState profile = Profile(); E02Inventory inventory = Inventory();
            Equipment04Snapshot shown = Equipment04Snapshot.Read(profile, inventory, HeroId);
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out string? module, out string? talisman), Is.True);
            Assert.That(module, Is.EqualTo(Replacement)); Assert.That(talisman, Is.EqualTo(Talisman));
            Assert.That(inventory.equipment[0].module_item_id, Is.EqualTo(Module));
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "talisman", null, out module, out talisman), Is.True);
            Assert.That(module, Is.EqualTo(Module)); Assert.That(talisman, Is.Null);
            Assert.That(inventory.equipment[0].talisman_item_id, Is.EqualTo(Talisman));
        }

        [Test] public void FreshChangedSlotsWrongRecipientOrUnsynchronisedRevisionStopDisplayedIntent()
        {
            ProfileState profile = Profile(); E02Inventory inventory = Inventory();
            Equipment04Snapshot shown = Equipment04Snapshot.Read(profile, inventory, HeroId);
            profile.revision = 11;
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
            inventory.revision = 11;
            inventory.equipment[0].talisman_item_id = null;
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
            Assert.That(shown.TalismanId, Is.EqualTo(Talisman));
            inventory.equipment[0].talisman_item_id = Talisman; profile.profile_key = OtherHero;
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
        }

        [Test] public void OfflinePendingUnsupportedProfileAndRemovedItemDoNotCreateAReplacement()
        {
            ProfileState profile = Profile(); E02Inventory inventory = Inventory();
            Equipment04Snapshot shown = Equipment04Snapshot.Read(profile, inventory, HeroId);
            Assert.That(shown.TryChange(profile, inventory, false, false, false, "module", Replacement, out _, out _), Is.False);
            Assert.That(shown.TryChange(profile, inventory, true, true, false, "module", Replacement, out _, out _), Is.False);
            Assert.That(shown.TryChange(profile, inventory, true, false, true, "module", Replacement, out _, out _), Is.False);
            profile.equipped_item_ids = null!;
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
            profile.equipped_item_ids = Array.Empty<string>();
            inventory.items = inventory.items.Where(item => item.item_id != Replacement).ToArray();
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "module", Replacement, out _, out _), Is.False);
            Assert.That(shown.TryChange(profile, inventory, true, false, false, "decor", Module, out _, out _), Is.False);
        }

        [UnityTest] public IEnumerator HeroCardClickRequestsSelectionWithoutOptimisticActiveHeroChange()
        {
            root = new GameObject("TeamUI");
            R1Panel panel = root.AddComponent<R1Panel>();
            typeof(R1Panel).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, null);
            ProfileState profile = Profile(); int requests = 0;
            MethodInfo card = typeof(R1Panel).GetMethod("Team04HeroCard", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var inactive = (RectTransform)card.Invoke(panel, new object[] { profile, profile.heroes[1], new Action(() => requests++) })!;
            Button choose = inactive.GetComponentsInChildren<Button>().Single();
            Assert.That(choose.interactable, Is.True); choose.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1)); Assert.That(profile.active_hero_id, Is.EqualTo(HeroId));
            var active = (RectTransform)card.Invoke(panel, new object[] { profile, profile.heroes[0], new Action(() => requests++) })!;
            Assert.That(active.GetComponentsInChildren<Button>(), Is.Empty);
            yield return null;
        }
        [UnityTest] public IEnumerator DecorPurchaseWaitsForExplicitConfirmationAndCancelDoesNotInvokeCommand()
        {
            root = new GameObject("DecorUI");
            R1Panel panel = root.AddComponent<R1Panel>();
            typeof(R1Panel).GetMethod("BuildCanvas", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, null);
            var item = new E02DecorItem { item_id = Module, title = "Предмет из каталога", price_sparks = 40, owned = false };
            MethodInfo prompt = typeof(R1Panel).GetMethod("Journey04PurchasePrompt", BindingFlags.Instance | BindingFlags.NonPublic)!;
            int purchases = 0;
            prompt.Invoke(panel, new object[] { item, new Action(() => purchases++) });
            Assert.That(purchases, Is.Zero);
            Button cancel = root.GetComponentsInChildren<Button>(false).Single(button => button.name == "E02CancelBuy");
            cancel.onClick.Invoke();
            Assert.That(purchases, Is.Zero);
            prompt.Invoke(panel, new object[] { item, new Action(() => purchases++) });
            Assert.That(purchases, Is.Zero);
            Button confirm = root.GetComponentsInChildren<Button>(false).Single(button => button.name == "E02ConfirmBuy");
            confirm.onClick.Invoke();
            Assert.That(purchases, Is.EqualTo(1));
            yield return null;
        }
        [UnityTearDown] public IEnumerator Cleanup()
        { if (root != null) UnityEngine.Object.Destroy(root); root = null; yield return null; }
    }
}

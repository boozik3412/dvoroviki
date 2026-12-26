#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace Dvoroviki.R1.Tests
{
    public sealed class C04E02UiTests
    {
        private const string Profile = "X:/Workspace/AppData/LocalLow/Dvoroviki/DvorovikiMVP/R1-v1/proof-f0041c39a32644cb9bd12c2edaf3f6d9";
        private const string Output = "X:/Workspace/BuildTools/builds/dv-r1-android-20261022-c04/builds/DV-R1-ANDROID-C04/ui-playmode";
        private GameObject? root;
        private R1Panel panel = null!;
        private int checks;
        private R1E02Session Session => (R1E02Session)typeof(R1Panel).GetField("e02", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(panel);
        private IEnumerator Open()
        {
            Assert.IsTrue(Directory.Exists(Profile)); Directory.CreateDirectory(Output);
            root = new GameObject("C04_E02_Actual_UI_HTTP_PG"); panel = root.AddComponent<R1Panel>();
            panel.Configure(Output + "/old-empty-fixture", Profile, () => { }); panel.Open("expeditions", "A", 1); yield return null;
        }
        private void Need(bool value, string message) { Assert.IsTrue(value, message); checks++; Debug.Log("C04_UI_PASS " + message); }
        private void Click(string name)
        { Button button = panel.GetComponentsInChildren<Button>(false).Single(x => x.name == name); Assert.IsTrue(button.IsInteractable(), name); button.onClick.Invoke(); }
        private IEnumerator Idle()
        { yield return null; DateTime end = DateTime.UtcNow.AddSeconds(40); while (panel.Busy) { Assert.Less(DateTime.UtcNow, end, "Bounded UI wait"); yield return null; } yield return null; Need(panel.LastErrorCode.Length == 0, "UI_action_no_error"); }
        [UnityTest] public IEnumerator CompleteDecorAndReenterExistingPlayerProfile()
        {
            yield return Open(); Click("E02Reconnect"); yield return Idle();
            Need(Session.State!.regions.All(x => x.state == "completed"), "all12_nodes_and_three_regions_survive_Player_to_PlayMode_reentry");
            Click("E02Inventory"); yield return null;
            Need(Session.Inventory!.equipment.Any(x => x.module_item_id != null && x.talisman_item_id != null), "own_equipment_survives_reentry");
            Click("E02InventoryDecor"); yield return null;
            foreach (var item in Session.Decor!.items.ToArray())
            {
                if (!item.owned) { Click("E02Buy-" + item.item_id); yield return null; Click("E02ConfirmBuy"); yield return Idle(); }
                if (!Session.Headquarters!.placements.Any(x => x.item_id == item.item_id)) { Click("E02Place-" + item.item_id); yield return Idle(); }
                Need(Session.Inventory!.item_ids.Contains(item.item_id), "owned_decor_" + item.item_id);
            }
            Need(Session.Headquarters!.placements.Length == 12, "all12_decor_owned_and_placed_through_actual_UI_HTTP_PG");
            string removed = Session.Decor!.items[0].item_id; Click("E02Remove-" + removed); yield return Idle();
            Need(Session.Headquarters!.placements.Length == 11 && Session.Inventory!.item_ids.Contains(removed), "UI_remove_keeps_permanent_ownership");
            yield return null;
            File.WriteAllText(Output + "/completed.txt", "PASS actual Unity PlayMode/UI callbacks/TCP HTTP/PostgreSQL; checks=" + checks + "; physical=false; walletSeeds=0; existing failure retained");
        }
        [UnityTest] public IEnumerator OfflineCacheDoesNotInventFreshState()
        {
            yield return Open(); Need(Session.State!.regions.All(x => x.state == "completed"), "cached_three_regions_available_offline");
            long before = panel.ServerProfile!.sparks; Click("E02Refresh"); yield return null;
            DateTime end = DateTime.UtcNow.AddSeconds(40); while (panel.Busy) { Assert.Less(DateTime.UtcNow, end); yield return null; }
            Need(panel.LastErrorCode == "network_unavailable" && Session.Offline, "offline_error_explicit");
            Need(panel.ServerProfile!.sparks == before && Session.Headquarters!.placements.Length == 11, "offline_cache_does_not_mint_wallet_or_placements");
            yield return null;
        }
        [UnityTearDown] public IEnumerator Cleanup()
        { if (root != null) UnityEngine.Object.Destroy(root); yield return null; }
    }
}

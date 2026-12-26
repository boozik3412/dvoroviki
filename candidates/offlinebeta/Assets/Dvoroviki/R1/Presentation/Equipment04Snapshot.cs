#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Only a displayed equipment intent. Does not encode/send commands or infer slots from owned items.</summary>
    public sealed class Equipment04Snapshot
    {
        public bool Known { get; }
        public string ProfileKey { get; }
        public string HeroId { get; }
        public long Revision { get; }
        public string? ModuleId { get; }
        public string? TalismanId { get; }
        private Equipment04Snapshot(bool known, string profile, string hero, long revision, string? module, string? talisman)
        { Known = known; ProfileKey = profile; HeroId = hero; Revision = revision; ModuleId = module; TalismanId = talisman; }
        public static Equipment04Snapshot Read(ProfileState? profile, E02Inventory? inventory, string hero)
        {
            Equipment04Snapshot Unknown() => new Equipment04Snapshot(false, profile?.profile_key ?? "", hero, profile?.revision ?? -1, null, null);
            if (profile == null || inventory == null || string.IsNullOrEmpty(profile.profile_key) || string.IsNullOrEmpty(hero) ||
                profile.revision < 0 || profile.heroes == null || profile.equipped_item_ids == null ||
                profile.heroes.Count(h => h != null && h.hero_id == hero) != 1 ||
                inventory.revision != profile.revision || inventory.mapping_version != R1E02Session.MappingVersion ||
                inventory.equipment == null || inventory.items == null || inventory.item_ids == null)
                return Unknown();
            E02Gear[] entries = inventory.equipment.Where(g => g != null && g.hero_id == hero).ToArray();
            if (entries.Length != 1) return Unknown(); // Missing is unknown; explicit row with null IDs is empty.
            E02Gear slots = entries[0];
            bool OwnedSlot(string? id, string kind) => id == null ||
                inventory.item_ids.Contains(id) && inventory.items.Count(i => i != null && i.item_id == id) == 1 &&
                inventory.items.Any(i => i != null && i.item_id == id && i.kind == kind);
            if (!OwnedSlot(slots.module_item_id, "module") || !OwnedSlot(slots.talisman_item_id, "talisman")) return Unknown();
            return new Equipment04Snapshot(true, profile.profile_key, hero, profile.revision, slots.module_item_id, slots.talisman_item_id);
        }
        public bool TryChange(ProfileState freshProfile, E02Inventory? freshInventory, bool ready, bool offline, bool pending,
                              string kind, string? itemId, out string? module, out string? talisman)
        {
            module = talisman = null;
            if (!Known || !ready || offline || pending || (kind != "module" && kind != "talisman")) return false;
            Equipment04Snapshot current = Read(freshProfile, freshInventory, HeroId);
            if (!current.Known || current.ProfileKey != ProfileKey || current.Revision < Revision ||
                current.ModuleId != ModuleId || current.TalismanId != TalismanId) return false;
            if (itemId != null && (freshInventory == null || !freshInventory.item_ids.Contains(itemId) ||
                freshInventory.items.Count(i => i != null && i.item_id == itemId && i.kind == kind) != 1)) return false;
            module = kind == "module" ? itemId : current.ModuleId;
            talisman = kind == "talisman" ? itemId : current.TalismanId;
            return true;
        }
    }
}

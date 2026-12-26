using Npgsql;

namespace Dvoroviki.R1;

public sealed partial class PostgresStore
{
    private static async Task PersistExpeditions(NpgsqlConnection connection,NpgsqlTransaction tx,World before,World next,CancellationToken cancel)
    {
        async Task Execute(string sql,params object?[] values)
        {
            await using var command=new NpgsqlCommand(sql,connection,tx);
            foreach(var value in values)command.Parameters.Add(new NpgsqlParameter{Value=value??DBNull.Value});
            await command.ExecuteNonQueryAsync(cancel);
        }
        foreach(Guid deleted in before.Profiles.Keys.Except(next.Profiles.Keys))
        {
            foreach(string table in new[]{"r1_expedition_sources","r1_expedition_nodes","r1_inventory_items","r1_decor_purchases","r1_hero_equipment","r1_headquarters_decor"})
                await Execute("DELETE FROM "+table+" WHERE profile_id=$1",deleted); // Fixed internal table whitelist; authorized profile deletion only.
        }
        foreach(var player in next.Profiles.Values)
        {
            var old=before.Profiles.GetValueOrDefault(player.Id);var prior=old?.Expedition;var state=player.Expedition;
            if(state is null)continue;
            foreach(var item in player.Inventory.Except(old?.Inventory??[],StringComparer.Ordinal))await Execute("INSERT INTO r1_inventory_items(profile_id,item_id) VALUES($1,$2) ON CONFLICT DO NOTHING",player.Id,item);
            foreach(var source in state.Sources.Where(s=>prior is null||!prior.Sources.ContainsKey(s.Key)))
                await Execute("INSERT INTO r1_expedition_sources(profile_id,receipt_id,lease_id,weighted_delta,region_key,mapped) VALUES($1,$2,$3,$4,$5,$6) ON CONFLICT DO NOTHING",player.Id,source.Key,source.Value.LeaseId,source.Value.WeightedDelta,source.Value.RegionKey,source.Value.Mapped);
            foreach(var node in state.Nodes.Where(n=>prior is null||!prior.Nodes.TryGetValue(n.Key,out var previous)||previous.ReceiptId!=n.Value.ReceiptId))
                await Execute("INSERT INTO r1_expedition_nodes(profile_id,node_id,opened_at,receipt_id,choice_order) VALUES($1,$2,$3,$4,$5) ON CONFLICT(profile_id,node_id) DO UPDATE SET receipt_id=EXCLUDED.receipt_id,choice_order=EXCLUDED.choice_order",player.Id,node.Key,node.Value.Opened,node.Value.ReceiptId,node.Value.ChoiceOrder);
            foreach(var purchase in state.DecorPurchases.Where(p=>prior is null||!prior.DecorPurchases.ContainsKey(p.Key)))
                await Execute("INSERT INTO r1_decor_purchases(profile_id,item_id,receipt_id,spent_sparks) VALUES($1,$2,$3,$4) ON CONFLICT DO NOTHING",player.Id,purchase.Key,purchase.Value,next.Receipts[purchase.Value].Operation!.SpentSparks);
            foreach(var hero in state.Gear.Where(g=>prior is null||!prior.Gear.TryGetValue(g.Key,out var previous)||previous.ModuleItemId!=g.Value.ModuleItemId||previous.TalismanItemId!=g.Value.TalismanItemId))
                await Execute("INSERT INTO r1_hero_equipment(profile_id,hero_id,module_item_id,talisman_item_id) VALUES($1,$2,$3,$4) ON CONFLICT(profile_id,hero_id) DO UPDATE SET module_item_id=EXCLUDED.module_item_id,talisman_item_id=EXCLUDED.talisman_item_id",player.Id,hero.Key,hero.Value.ModuleItemId,hero.Value.TalismanItemId);
            foreach(var item in prior?.Placements.Keys.Except(state.Placements.Keys)??[])await Execute("DELETE FROM r1_headquarters_decor WHERE profile_id=$1 AND item_id=$2",player.Id,item);
            foreach(var placement in state.Placements.Where(p=>prior is null||!prior.Placements.TryGetValue(p.Key,out string? previous)||previous!=p.Value))
                await Execute("INSERT INTO r1_headquarters_decor(profile_id,item_id,placement) VALUES($1,$2,$3) ON CONFLICT(profile_id,item_id) DO UPDATE SET placement=EXCLUDED.placement",player.Id,placement.Key,placement.Value);
        }
    }
}

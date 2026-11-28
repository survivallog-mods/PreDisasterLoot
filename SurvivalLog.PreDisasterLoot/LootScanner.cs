using System;
using System.Collections.Generic;
using System.Text;

namespace SurvivalLog.PreDisasterLoot;

internal sealed class LootSnapshot
{
    public List<GameCore.HotUpdate.Battle.Logic.DropItem> Drops;
    public List<GameCore.HotUpdate.Battle.Logic.Furniture> Boxes;
    public List<RewardEntry> Rewards;
    public int ItemCount;
}

internal static class LootScanner
{
    private static readonly HashSet<int> NonStorageFurnitureIds = new()
    {
        66196,
        330, 384, 389, 9126,
        313, 80033, 80164,
        1026, 42033,
    };

    internal static LootSnapshot Scan(LootContext ctx)
    {
        var snap = new LootSnapshot
        {
            Drops = new List<GameCore.HotUpdate.Battle.Logic.DropItem>(),
            Boxes = new List<GameCore.HotUpdate.Battle.Logic.Furniture>(),
            Rewards = new List<RewardEntry>(),
        };
        try { CollectDrops(ctx, snap.Drops); } catch { }
        try { CollectBoxes(ctx, snap); } catch { }
        try { LootReward.Collect(ctx, snap.Rewards); } catch { }
        return snap;
    }

    private static void CollectDrops(LootContext ctx, List<GameCore.HotUpdate.Battle.Logic.DropItem> drops)
    {
        Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.DropItem> all = null;
        try { all = ctx.Dim?._dropItems; } catch { }
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            GameCore.HotUpdate.Battle.Logic.DropItem d = null;
            try { d = all[i]; } catch { continue; }
            if (d == null) continue;
            try
            {
                if (d.MapConfigId != ctx.MapId || !d.HasItem) continue;
            }
            catch { continue; }
            drops.Add(d);
        }
    }

    private static void CollectBoxes(LootContext ctx, LootSnapshot snap)
    {
        Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.BaseAgent> list = null;
        try { list = ctx.Am?.agentList; } catch { }
        if (list == null) return;
        var dict = LootContextResolver.FurnitureDict();

        for (int i = 0; i < list.Count; i++)
        {
            GameCore.HotUpdate.Battle.Logic.Furniture furn = null;
            try { furn = list[i]?.TryCast<GameCore.HotUpdate.Battle.Logic.Furniture>(); } catch { }
            if (furn == null) continue;

            long ownerId = 0;
            int cfgId = 0, furnMap = 0;
            try { ownerId = furn.InstanceId; cfgId = furn.AgentConfigId; furnMap = furn.MapConfigId; } catch { continue; }
            if (ownerId == 0 || furnMap != ctx.MapId) continue;

            int bagId = 0;
            try
            {
                GameCore.HotUpdate.Config_Furniture cfg = null;
                dict?.TryGetValue(cfgId, out cfg);
                if (cfg != null) bagId = cfg.BagId;
            }
            catch { }
            if (bagId <= 0 || NonStorageFurnitureIds.Contains(cfgId)) continue;

            var ids = ItemIds(ctx.Im, ownerId);
            if (ids.Count == 0) continue;
            snap.ItemCount += ids.Count;
            snap.Boxes.Add(furn);
        }
    }

    internal static string Describe(LootContext ctx)
    {
        var sb = new StringBuilder();
        try
        {
            var all = ctx.Dim?._dropItems;
            int total = 0, withItem = 0, onMap = 0;
            var maps = new StringBuilder();
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    GameCore.HotUpdate.Battle.Logic.DropItem d = null;
                    try { d = all[i]; } catch { }
                    if (d == null) continue;
                    total++;
                    int dm = 0;
                    bool has = false;
                    try { dm = d.MapConfigId; has = d.HasItem; } catch { }
                    if (has) withItem++;
                    if (dm == ctx.MapId) onMap++;
                    if (maps.Length < 60 && ("|" + maps + "|").IndexOf("|" + dm + "|", StringComparison.Ordinal) < 0) maps.Append(dm).Append('|');
                }
            }
            sb.Append("drops total=").Append(total).Append(" hasItem=").Append(withItem).Append(" onMap=").Append(onMap)
                .Append(" maps=[").Append(maps.ToString().TrimEnd('|')).Append(']');
        }
        catch (Exception e) { sb.Append(" drops-error=").Append(e.Message); }
        try
        {
            var list = ctx.Am?.agentList;
            var dict = LootContextResolver.FurnitureDict();
            int bags = 0, withItems = 0;
            var rows = new StringBuilder();
            if (list != null && dict != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    GameCore.HotUpdate.Battle.Logic.Furniture furn = null;
                    try { furn = list[i]?.TryCast<GameCore.HotUpdate.Battle.Logic.Furniture>(); } catch { }
                    if (furn == null) continue;
                    long ownerId = 0;
                    int cfgId = 0, furnMap = 0;
                    try { ownerId = furn.InstanceId; cfgId = furn.AgentConfigId; furnMap = furn.MapConfigId; } catch { continue; }
                    if (ownerId == 0 || furnMap != ctx.MapId) continue;
                    int bagId = 0;
                    try
                    {
                        GameCore.HotUpdate.Config_Furniture cfg = null;
                        dict.TryGetValue(cfgId, out cfg);
                        if (cfg != null) bagId = cfg.BagId;
                    }
                    catch { }
                    if (bagId <= 0) continue;
                    bags++;
                    int n = ItemIds(ctx.Im, ownerId).Count;
                    bool locked = false, searched = false;
                    try { locked = furn.IsBagLocked; searched = furn.HasSearched; } catch { }
                    if (n > 0) withItems++;
                    if (rows.Length < 420) rows.Append(cfgId).Append(':').Append(n).Append(locked ? "L" : "").Append(searched ? "S" : "").Append(' ');
                }
            }
            sb.Append(" bagFurn=").Append(bags).Append(" withItems=").Append(withItems).Append(" [").Append(rows.ToString().Trim()).Append(']');
        }
        catch (Exception e) { sb.Append(" furn-error=").Append(e.Message); }
        return sb.ToString();
    }

    internal static Il2CppSystem.Collections.Generic.List<long> ItemIds(GameCore.HotUpdate.Battle.Logic.ItemManager im, long owner)
    {
        var result = new Il2CppSystem.Collections.Generic.List<long>();
        try
        {
            var list = im?.GetItemDataList(owner);
            if (list == null) return result;
            for (int i = 0; i < list.Count; i++)
            {
                GameCore.HotUpdate.Battle.Logic.ItemData it = null;
                try { it = list[i]; } catch { }
                if (it == null) continue;
                long id = 0;
                try { id = it.InstanceId; } catch { }
                if (id > 0) result.Add(id);
            }
        }
        catch { }
        return result;
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace SurvivalLog.PreDisasterLoot;

internal enum LootReq { Scan, Run }

internal sealed class LootResult
{
    public bool Ok;
    public string Reason;
    public int Ground, Box, Reward;
    public bool HasTrunk;
    public int Bag, TrunkCount, Dropped, Left, Stuck;
    public long Ms;
}

internal static class LootEngine
{
    private static readonly HashSet<string> Warned = new();
    private static readonly Queue<LootReq> Requests = new();
    private static int _calibratedMap = -1;

    internal static void Enqueue(LootReq req)
    {
        if (!PreDisasterLootPlugin.Enabled.Value) return;
        lock (Requests) Requests.Enqueue(req);
        PdlRunner.Wake();
    }

    internal static void Pump()
    {
        if (!PreDisasterLootPlugin.Enabled.Value)
        {
            lock (Requests) Requests.Clear();
            return;
        }
        bool ran = false;
        while (true)
        {
            LootReq req;
            lock (Requests)
            {
                if (Requests.Count == 0) return;
                req = Requests.Dequeue();
            }
            if (req == LootReq.Run)
            {
                if (ran) continue;
                ran = true;
                var run = Run();
                if (run.Ok) Injector.PushResult(run);
                else Injector.PushToast(ReasonText(run.Reason));
            }
            else
            {
                var scan = Scan();
                if (scan.Ok) Injector.PushAsk(scan);
                else Injector.PushToast(ReasonText(scan.Reason));
            }
        }
    }

    private static string ReasonText(string reason)
    {
        switch (reason)
        {
            case "empty": return "没有可拾取的物品";
            case "busy": return "正在拾取中";
            default: return "当前不在商店地图，未执行";
        }
    }

    internal static LootResult Scan()
    {
        var reason = Prepare(out var ctx, out var snap);
        if (reason != null) return Fail(reason);
        if (PreDisasterLootPlugin.Verbose.Value) LogScan(ctx, snap);
        return new LootResult { Ok = true, Ground = snap.Drops.Count, Box = snap.Boxes.Count, Reward = snap.Rewards.Count, HasTrunk = ctx.Trunk > 0 };
    }

    internal static LootResult Run()
    {
        var reason = Prepare(out var ctx, out var snap);
        if (reason != null) return Fail(reason);

        var r = new LootResult { Ok = true, HasTrunk = ctx.Trunk > 0 };
        var sw = Stopwatch.StartNew();
        BatchGuard.Enter(ctx.Dim);
        try
        {
            LootReward.Take(ctx, snap, r);
            TakeGround(ctx, snap, r);
            TakeBoxes(ctx, snap, r);
        }
        catch (Exception e)
        {
            WarnOnce("执行异常: " + e.Message);
        }
        finally
        {
            BatchGuard.Exit(ctx.Dim);
            sw.Stop();
        }
        r.Ms = sw.ElapsedMilliseconds;
        PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 完成 背包=" + r.Bag + " 购物车=" + r.TrunkCount + " 掉落=" + r.Dropped
            + " 留地=" + r.Left + " 无法移动=" + r.Stuck + " 试用=" + r.Reward + " 耗时=" + r.Ms + "ms");
        return r;
    }

    private static string Prepare(out LootContext ctx, out LootSnapshot snap)
    {
        ctx = LootContextResolver.Resolve();
        snap = null;
        LogCalibration(ctx);
        if (LootContextResolver.Check(ctx) != LootAvail.Shop) return "unavailable";
        if (!ctx.HasPos) return "unavailable";
        snap = LootScanner.Scan(ctx);
        if (snap.Drops.Count == 0 && snap.Boxes.Count == 0 && snap.Rewards.Count == 0)
        {
            var detail = "无可拾取 | " + LootScanner.Describe(ctx);
            PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] " + detail);
            Injector.PushDiag(detail);
            return "empty";
        }
        return null;
    }

    private static LootResult Fail(string reason)
    {
        return new LootResult { Ok = false, Reason = reason };
    }

    private static void TakeGround(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        foreach (var d in snap.Drops)
        {
            long id = 0;
            try { id = d.InstanceId; } catch { }
            if (id == 0) continue;
            if (TryPickup(ctx, id, ctx.BagOwner)) { r.Bag++; continue; }
            if (ctx.Trunk > 0 && TryPickup(ctx, id, ctx.Trunk)) { r.TrunkCount++; continue; }
            r.Left++;
        }
    }

    private static void TakeBoxes(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        foreach (var f in snap.Boxes)
        {
            long owner = 0;
            try { owner = f.InstanceId; } catch { }
            if (owner == 0) continue;

            bool locked = false;
            try { locked = f.IsBagLocked; } catch { }
            if (locked)
            {
                try { f.IsBagLocked = false; }
                catch { locked = false; }
            }
            try
            {
                r.Bag += Move(ctx, owner, ctx.BagOwner);
                var rest = LootScanner.ItemIds(ctx.Im, owner);
                if (rest.Count > 0 && ctx.Trunk > 0)
                {
                    r.TrunkCount += Move(ctx, owner, ctx.Trunk);
                    rest = LootScanner.ItemIds(ctx.Im, owner);
                }
                foreach (var id in rest)
                {
                    if (TryDrop(ctx, id)) r.Dropped++;
                    else r.Stuck++;
                }
            }
            finally
            {
                try { if (locked) f.IsBagLocked = true; }
                catch (Exception e) { WarnOnce("恢复锁标志失败 owner=" + owner + ": " + e.Message); }
            }
        }
    }

    private static int Move(LootContext ctx, long from, long to)
    {
        int before = LootScanner.ItemIds(ctx.Im, from).Count;
        if (before == 0) return 0;
        try { ctx.Im.TryMoveBagAll(from, to, false); }
        catch (Exception e)
        {
            WarnOnce("TryMoveBagAll", "TryMoveBagAll 异常 from=" + from + " to=" + to + ": " + e.Message);
        }
        int after = LootScanner.ItemIds(ctx.Im, from).Count;
        if (after < before) return before - after;
        var ids = LootScanner.ItemIds(ctx.Im, from);
        try { return ctx.Im.TryQuickMoveItems(ids, from, to, true, false); }
        catch (Exception e)
        {
            WarnOnce("TryQuickMoveItems", "TryQuickMoveItems 异常 from=" + from + " to=" + to + ": " + e.Message);
            return 0;
        }
    }

    private static bool TryPickup(LootContext ctx, long dropId, long owner)
    {
        try { return ctx.Dim.TryPickupItem(dropId, owner, out _, false); }
        catch (Exception e)
        {
            WarnOnce("TryPickupItem", "TryPickupItem 异常 drop=" + dropId + " owner=" + owner + ": " + e.Message);
            return false;
        }
    }

    private static bool TryDrop(LootContext ctx, long itemId)
    {
        try { return ctx.Dim.DropItemFromBagAt(itemId, ctx.Pos, ctx.MapId, out _); }
        catch (Exception e)
        {
            WarnOnce("DropItemFromBagAt", "DropItemFromBagAt 异常 id=" + itemId + ": " + e.Message);
            return false;
        }
    }

    private static void LogCalibration(LootContext ctx)
    {
        if (!PreDisasterLootPlugin.Verbose.Value || ctx == null || ctx.MapId == _calibratedMap) return;
        _calibratedMap = ctx.MapId;
        long pid = 0;
        try { int mapRedux; LootContextResolver.ReadPlayerRedux(out pid, out mapRedux); } catch { }
        PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 校准 bagOwner(LeadingRole)=" + ctx.BagOwner + " PlayerId=" + pid);
    }

    private static void LogScan(LootContext ctx, LootSnapshot snap)
    {
        var dict = LootContextResolver.FurnitureDict();
        var names = new StringBuilder();
        var rewards = new StringBuilder();
        int locked = 0;
        foreach (var f in snap.Boxes)
        {
            string name = "?";
            try
            {
                GameCore.HotUpdate.Config_Furniture cfg = null;
                dict?.TryGetValue(f.AgentConfigId, out cfg);
                if (cfg != null) name = cfg.Name_Local;
            }
            catch { }
            try { if (f.IsBagLocked) locked++; } catch { }
            names.Append(name).Append('、');
        }
        foreach (var e in snap.Rewards) rewards.Append(e.Label).Append('、');
        PreDisasterLootPlugin.Log.LogInfo("[PdlLoot] 扫描 map=" + ctx.MapId + " 商店=True 地上=" + snap.Drops.Count + " 容器=" + snap.Boxes.Count
            + " 容器内件数=" + snap.ItemCount + " 上锁=" + locked + " 试用奖励=" + snap.Rewards.Count + " bag=" + ctx.BagOwner + " trunk=" + ctx.Trunk
            + " 容器名=" + names + " 奖励名=" + rewards);
    }

    private static void WarnOnce(string what)
    {
        if (!Warned.Add(what)) return;
        PreDisasterLootPlugin.Log.LogWarning("[PdlLoot] " + what);
    }

    internal static void WarnOnce(string key, string what)
    {
        if (!Warned.Add(key)) return;
        PreDisasterLootPlugin.Log.LogWarning("[PdlLoot] " + what);
    }
}

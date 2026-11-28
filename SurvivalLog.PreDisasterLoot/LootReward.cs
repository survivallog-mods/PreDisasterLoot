using System;
using System.Collections.Generic;

namespace SurvivalLog.PreDisasterLoot;

internal sealed class RewardEntry
{
    public GameCore.HotUpdate.Battle.Logic.Furniture Furn;
    public int FuncId;
    public int Items;
    public string Label;
}

internal static class LootReward
{
    private const int FuncTypeDoAction = 2;

    internal static void Collect(LootContext ctx, List<RewardEntry> result)
    {
        Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.BaseAgent> list = null;
        try { list = ctx.Am?.agentList; } catch { }
        if (list == null || ctx.Cm == null) return;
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

            GameCore.HotUpdate.Config_Furniture cfg = null;
            try { dict?.TryGetValue(cfgId, out cfg); } catch { }
            Il2CppSystem.Collections.Generic.List<int> funcs = null;
            try { funcs = cfg?.FurnitureFunc; } catch { }
            if (funcs == null) continue;
            for (int k = 0; k < funcs.Count; k++)
            {
                int funcId = 0;
                try { funcId = funcs[k]; } catch { continue; }
                var entry = Resolve(ctx, furn, cfg, funcId);
                if (entry != null) result.Add(entry);
            }
        }
    }

    private static RewardEntry Resolve(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture furn, GameCore.HotUpdate.Config_Furniture cfg, int funcId)
    {
        GameCore.HotUpdate.Config_FurnitureFunc fn = null;
        try { fn = ctx.Cm.Get_Config_FurnitureFunc(funcId); } catch { return null; }
        if (fn == null || fn.FuncType != FuncTypeDoAction || fn.RewardSetId <= 0) return null;

        long furnId = 0;
        try { furnId = furn.InstanceId; } catch { return null; }
        if (!PassCondition(ctx, fn.ConditionSetId, furnId) || !PassCondition(ctx, fn.VisibilityConditionSetId, furnId)) return null;
        if (UsedUp(ctx, furn, fn)) return null;

        GameCore.HotUpdate.Config_RewardSet rs = null;
        try { rs = ctx.Cm.Get_Config_RewardSet(fn.RewardSetId); } catch { return null; }
        if (rs == null || (!Has(rs.ItemChange) && !Has(rs.ItemPackage) && rs.RandomGroupId <= 0)) return null;
        if (HasSideEffects(rs)) return null;

        string label = null;
        try { label = (cfg?.Name_Local ?? "") + "·" + fn.BtnName_Local; } catch { }
        return new RewardEntry { Furn = furn, FuncId = funcId, Items = Count(rs.ItemChange), Label = label };
    }

    private static bool PassCondition(LootContext ctx, int conditionSetId, long furnId)
    {
        if (conditionSetId <= 0) return true;
        try { return ctx.Csm != null && ctx.Csm.CheckConditionSet(conditionSetId, furnId, false); }
        catch { return false; }
    }

    private static bool UsedUp(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture furn, GameCore.HotUpdate.Config_FurnitureFunc fn)
    {
        if (fn.DailyMax <= 0 && fn.FunCD <= 0) return false;
        GameCore.HotUpdate.Battle.Logic.FurnitureFuncCDComponent cd = null;
        try { cd = GameCore.HotUpdate.Battle.Logic.AgentTools.GetAgentComponent<GameCore.HotUpdate.Battle.Logic.FurnitureFuncCDComponent>(furn); } catch { }
        if (cd == null) return false;
        try
        {
            int used = 0, end = 0;
            if (fn.DailyMax > 0 && cd.GetDailyUsageDict()?.TryGetValue(fn.ID, out used) == true && used >= fn.DailyMax) return true;
            if (fn.FunCD > 0 && cd.GetCDDict()?.TryGetValue(fn.ID, out end) == true && end > (ctx.World?._GameTimeManager?.GetTotalSeconds() ?? 0)) return true;
        }
        catch { }
        return false;
    }

    private static bool Has(Il2CppSystem.Collections.Generic.List<int> list)
    {
        return list != null && list.Count > 0;
    }

    private static bool HasS(Il2CppSystem.Collections.Generic.List<string> list)
    {
        return list != null && list.Count > 0;
    }

    private static int Count(Il2CppSystem.Collections.Generic.List<int> list)
    {
        return list != null ? list.Count : 0;
    }

    private static bool HasSideEffects(GameCore.HotUpdate.Config_RewardSet rs)
    {
        return Has(rs.ItemCost) || Has(rs.ClearFurnitureBag) || Has(rs.FurniturelD) || Has(rs.FurnitureHP)
            || Has(rs.BuffTargetType) || Has(rs.BuffTargetID) || Has(rs.AddBuff) || Has(rs.DelBuff) || Has(rs.ChangeStatus)
            || HasS(rs.AddTag) || HasS(rs.DelTag) || HasS(rs.ForbidTag) || Has(rs.ForbidTime)
            || HasS(rs.AddSymbol) || HasS(rs.DelSymbol)
            || Has(rs.UnlockSystem) || Has(rs.ShowProductionList) || Has(rs.ShowRecipeList)
            || Has(rs.UnlockProductionCraft) || Has(rs.UnlockCookingCraft) || rs.GetAchievemenet > 0
            || Has(rs.ActiveEvent) || Has(rs.ActiveStory) || rs.MoneyAdd > 0
            || Has(rs.ShowGuidanceFurnitureID) || Has(rs.HideGuidanceFurnitureID)
            || rs.ExposureValue != 0 || rs.EventExp != 0 || !string.IsNullOrEmpty(rs.ExpType)
            || rs.ClearFurnitureBagSatiety != 0 || Has(rs.MetNpcIds) || Has(rs.RemoveEvent)
            || !string.IsNullOrEmpty(rs.CounterKey) || rs.CounterAdd != 0;
    }

    internal static void Take(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        if (ctx.Rsm == null) return;
        foreach (var e in snap.Rewards)
        {
            GameCore.HotUpdate.Config_FurnitureFunc fn = null;
            try { fn = ctx.Cm.Get_Config_FurnitureFunc(e.FuncId); } catch { }
            if (fn == null) continue;

            int before = BagCount(ctx);
            try { ctx.Rsm.ExecuteRewardSet(fn.RewardSetId, ctx.BagOwner, 1f, 1f, 1f, 1f, false, false, 0, false, null); }
            catch (Exception ex) { LootEngine.WarnOnce("ExecuteRewardSet", "ExecuteRewardSet 异常 func=" + e.FuncId + ": " + ex.Message); continue; }

            int after = BagCount(ctx);
            int gained = before < 0 || after < 0 ? e.Items : Math.Max(0, after - before);
            r.Bag += gained;
            r.Dropped += Math.Max(0, e.Items - gained);
            r.Reward++;

            try
            {
                var cd = GameCore.HotUpdate.Battle.Logic.AgentTools.GetAgentComponent<GameCore.HotUpdate.Battle.Logic.FurnitureFuncCDComponent>(e.Furn);
                if (cd != null)
                {
                    if (fn.DailyMax > 0) cd.UpdateDailyUsage(fn.ID);
                    if (fn.FunCD > 0) cd.UpdateCD(fn.ID);
                }
            }
            catch (Exception ex) { LootEngine.WarnOnce("UpdateDailyUsage", "记录试用次数失败 func=" + e.FuncId + ": " + ex.Message); }
        }
    }

    private static int BagCount(LootContext ctx)
    {
        try { return ctx.Im?.GetItemDataList(ctx.BagOwner)?.Count ?? -1; } catch { return -1; }
    }
}

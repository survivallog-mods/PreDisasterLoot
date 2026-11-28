using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SurvivalLog.PreDisasterLoot;

internal enum LootAvail { Shop, NotReady, NotPreDisaster, Home, NotShop }

internal sealed class LootContext
{
    public GameCore.HotUpdate.Battle.Logic.BattleLogicWorld World;
    public GameCore.HotUpdate.Battle.Logic.AgentManager Am;
    public GameCore.HotUpdate.Battle.Logic.ItemManager Im;
    public GameCore.HotUpdate.Battle.Logic.DropItemManager Dim;
    public GameCore.HotUpdate.ConfigManager Cm;
    public GameCore.HotUpdate.Battle.Logic.ConditionSetManager Csm;
    public GameCore.HotUpdate.Battle.Logic.RewardSetManager Rsm;
    public int MapId;
    public int MapPlayer;
    public int MapShow;
    public int MapRedux;
    public long BagOwner;
    public Vector3 Pos;
    public bool HasPos;
    public long Trunk;
}

internal static class LootContextResolver
{
    private const int BedroomMapId = 8;
    private const int ShopFuncBuy = 6;
    private const int ShopFuncBuild = 53;
    private static readonly HashSet<int> KnownShopMaps = new();

    internal static LootContext Resolve()
    {
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Logic.BattleLogicWorld>.IsInstanceCreated) return null;
            var world = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Logic.BattleLogicWorld>.Instance;
            var am = world?._AgentManager;
            var im = world?._ItemManager;
            var dim = world?._DropItemManager;
            if (world == null || am == null || im == null || dim == null) return null;

            var ctx = new LootContext { World = world, Am = am, Im = im, Dim = dim };
            try
            {
                if (GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.IsInstanceCreated) ctx.Cm = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance;
                ctx.Csm = world?._ConditionSetManager;
                ctx.Rsm = world?._RewardSetManager;
            }
            catch { }
            try
            {
                if (GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Show.BattleShowWorld>.IsInstanceCreated)
                    ctx.MapShow = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Show.BattleShowWorld>.Instance?._mapConfigId ?? 0;
            }
            catch { }
            try
            {
                var role = am.GetLeadingRole();
                ctx.BagOwner = role?.InstanceId ?? 0;
                var tr = role?._transformComponent?.transform;
                if (tr != null)
                {
                    ctx.Pos = tr.position;
                    ctx.HasPos = true;
                }
                var user = role == null ? null : GameCore.HotUpdate.Battle.Logic.AgentTools.GetAgentComponent<GameCore.HotUpdate.Battle.Logic.UserComponent>(role);
                ctx.MapPlayer = user?.MapConfigId ?? 0;
            }
            catch { }
            try
            {
                long pid;
                int mapRedux;
                ReadPlayerRedux(out pid, out mapRedux);
                ctx.MapRedux = mapRedux;
            }
            catch { }
            ctx.MapId = ctx.MapPlayer > 0 ? ctx.MapPlayer : (ctx.MapShow > 0 ? ctx.MapShow : ctx.MapRedux);
            try
            {
                if (GameCore.HotUpdate.VehicleConfig.HasVehicle()) ctx.Trunk = GameCore.HotUpdate.VehicleConfig.TrunkOwnerId;
            }
            catch { }
            return ctx;
        }
        catch { return null; }
    }

    internal static LootAvail Check(LootContext ctx)
    {
        if (ctx == null) return LootAvail.NotReady;
        try
        {
            if (ctx.BagOwner == 0 || ctx.MapId == 0) return LootAvail.NotReady;
            var gtm = ctx.World?._GameTimeManager;
            if (gtm == null) return LootAvail.NotReady;
            if ((int)gtm.WorldStateType != 1) return LootAvail.NotPreDisaster;
            if (ctx.Am.IsHomeMap(ctx.MapId) || ctx.MapId == BedroomMapId) return LootAvail.Home;
            if (!IsShopMap(ctx.Am, ctx.MapId)) return LootAvail.NotShop;
            return LootAvail.Shop;
        }
        catch { return LootAvail.NotReady; }
    }

    internal static bool IsShopMap(GameCore.HotUpdate.Battle.Logic.AgentManager am, int mapId)
    {
        if (KnownShopMaps.Contains(mapId)) return true;
        if (HasShopFurniture(am, mapId))
        {
            KnownShopMaps.Add(mapId);
            return true;
        }
        return false;
    }

    internal static string Describe(LootContext ctx)
    {
        if (ctx == null) return "ctx=null";
        var sb = new StringBuilder();
        try
        {
            int ws = -1;
            try { ws = (int)ctx.World._GameTimeManager.WorldStateType; } catch { }
            sb.Append("map=").Append(ctx.MapId).Append("(player=").Append(ctx.MapPlayer).Append(",show=").Append(ctx.MapShow).Append(",redux=").Append(ctx.MapRedux).Append(')');
            sb.Append(" ws=").Append(ws);
            try { sb.Append(" home=").Append(ctx.Am.IsHomeMap(ctx.MapId)).Append(" homeId=").Append(ctx.Am.GetHomeMapId()); } catch { }
            sb.Append(" bag=").Append(ctx.BagOwner).Append(" pos=").Append(ctx.HasPos).Append(" trunk=").Append(ctx.Trunk);
            sb.Append(' ').Append(Census(ctx));
        }
        catch (Exception e)
        {
            sb.Append(" describe-error=").Append(e.Message);
        }
        return sb.ToString();
    }

    internal static void ReadPlayerRedux(out long playerId, out int mapId)
    {
        playerId = 0;
        mapId = 0;
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.IsInstanceCreated) return;
            var rus = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.Instance;
            var dataTree = rus?.reduxStoreLayer?.dataTree;
            GameCore.HotUpdate.ReduxUI.BaseReduxState raw = null;
            dataTree?.TryGetValue(Il2CppInterop.Runtime.Il2CppType.From(typeof(GameCore.HotUpdate.ReduxUI.State_Data_Player)), out raw);
            var st = raw?.TryCast<GameCore.HotUpdate.ReduxUI.State_Data_Player>();
            playerId = st?.PlayerId ?? 0;
            mapId = st?.MapConfigId ?? 0;
        }
        catch { }
    }

    private static string Census(LootContext ctx)
    {
        int total = 0, onMap = 0, shopFunc = 0, shopFuncOnMap = 0, shopFuncShow = 0;
        var shopMaps = new StringBuilder();
        try
        {
            var list = ctx.Am?.agentList;
            var dict = FurnitureDict();
            if (list != null && dict != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    GameCore.HotUpdate.Battle.Logic.Furniture furn = null;
                    try { furn = list[i]?.TryCast<GameCore.HotUpdate.Battle.Logic.Furniture>(); } catch { }
                    if (furn == null) continue;
                    total++;
                    int cfgId = 0, furnMap = 0;
                    bool show = false;
                    try { cfgId = furn.AgentConfigId; furnMap = furn.MapConfigId; show = furn.IsShow; } catch { continue; }
                    if (furnMap == ctx.MapId) onMap++;
                    GameCore.HotUpdate.Config_Furniture cfg = null;
                    try { dict.TryGetValue(cfgId, out cfg); } catch { }
                    if (cfg == null || !HasShopFunc(cfg.FurnitureFunc)) continue;
                    shopFunc++;
                    if (furnMap == ctx.MapId) shopFuncOnMap++;
                    if (show) shopFuncShow++;
                    if (shopMaps.Length < 80) shopMaps.Append(furnMap).Append(':').Append(cfgId).Append(show ? "*" : "").Append(' ');
                }
            }
        }
        catch { }
        return "furn=" + total + "/" + onMap + " shopFunc=" + shopFunc + "/" + shopFuncOnMap + " show=" + shopFuncShow + " [" + shopMaps.ToString().Trim() + "]";
    }

    private static bool HasShopFurniture(GameCore.HotUpdate.Battle.Logic.AgentManager am, int mapId)
    {
        try
        {
            var list = am?.agentList;
            if (list == null) return false;
            var dict = FurnitureDict();
            if (dict == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                GameCore.HotUpdate.Battle.Logic.Furniture furn = null;
                try { furn = list[i]?.TryCast<GameCore.HotUpdate.Battle.Logic.Furniture>(); } catch { }
                if (furn == null) continue;
                int cfgId = 0, furnMap = 0;
                try { cfgId = furn.AgentConfigId; furnMap = furn.MapConfigId; } catch { continue; }
                if (furnMap != mapId) continue;
                GameCore.HotUpdate.Config_Furniture cfg = null;
                try { dict.TryGetValue(cfgId, out cfg); } catch { }
                if (cfg == null) continue;
                if (HasShopFunc(cfg.FurnitureFunc)) return true;
            }
        }
        catch { }
        return false;
    }

    private static bool HasShopFunc(Il2CppSystem.Collections.Generic.List<int> funcs)
    {
        if (funcs == null) return false;
        for (int k = 0; k < funcs.Count; k++)
        {
            int f = 0;
            try { f = funcs[k]; } catch { }
            if (f == ShopFuncBuy || f == ShopFuncBuild) return true;
        }
        return false;
    }

    internal static Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_Furniture> FurnitureDict()
    {
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.IsInstanceCreated) return null;
            return GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance?._Config_Furniture_Dict;
        }
        catch { return null; }
    }
}

# 灾前一键拾取 PreDisasterLoot 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 新建独立 mod `PreDisasterLoot`：灾前商店地图里一键把地上和容器中的免费物品收进背包 → 购物车 → 脚下。

**Architecture:** 注入 CoreUI0 的 page.js 提供按钮 / 确认框 / toast；Harmony prefix 挂 `WebUIVm.HandleCallback` 把点击入队；MonoBehaviour 主循环每帧取请求，瞬时编排官方搬运函数，全程包在「通知合并窗」内，批末一次整包同步。

**Tech Stack:** C#（net6.0）+ BepInEx（IL2CPP）+ HarmonyLib + Il2CppInterop；原生 JS（ES5 风格，同底本 page.js）；PowerShell 5.1（发版脚本）。

**Spec:** `docs/superpowers/specs/2026-11-27-pre-disaster-loot-design.md`（下文 § 均指该文档）

## Global Constraints

- 仓根 `E:\Game\Mod\survivallog-mods\PreDisasterLoot\`，工程目录 `SurvivalLog.PreDisasterLoot\`，命名空间 `SurvivalLog.PreDisasterLoot`，日志前缀 `[PdlLoot]`。
- 标识：`Guid = com.local.survivallog.predisasterloot`、`Name = PreDisasterLoot`、`Version = 1.0.0`；csproj `<Version>` 与 Plugin 的 `Version` 常量同字面；版本号由作者定义，不得自增。
- 只调用官方函数；不写 `Data_Item` / 存档；不改配置表；不新增依赖。
- 按作者约定：不写注释、不写测试夹具。每个任务以「构建通过」收口，运行期行为靠 Task 8 的实机核对。
- 按作者 Git 约定：不 commit、不建远程仓、不发版。各任务末尾的「提交点」只是给作者的提交建议，格式 `<type>：<描述>`。
- 不使用 worktree，直接在仓根工作。游戏运行时不碰 `<游戏>\BepInEx\plugins\`（单实例红线）。
- 单个 `.cs` / `.js` 文件 ≤ 500 行。
- **标准构建**（下文各任务引用）：
  ```bash
  "E:/Game/Mod/survivallog-mods/sdk/dotnet/dotnet.exe" build "E:/Game/Mod/survivallog-mods/PreDisasterLoot/SurvivalLog.PreDisasterLoot" -c Release > "$TEMP/pdl_build.log" 2>&1; echo $?
  ```
  通过 = 退出码 `0`。失败时 `grep -n "error" "$TEMP/pdl_build.log" | head`。日志一律落 `$TEMP`，不落仓内。
- Harmony ID：主补丁 = `Guid`；通知合并窗 = `Guid + ".notify"`。
- page.js 的视觉部分动笔前先调用 `ui-ux-pro-max` skill（作者全局约定）；按钮必须用官方类 `ui-btn text-btn interactive-btn`。
- `modcenter.json`：UTF-8 无 BOM、mcSpec 2、`"groups": []`。
- 底本：`E:\Game\Mod\survivallog-mods\PreDisasterSpeed\`（仓骨架、注入骨架、桥）；参照实现：`E:\Game\Mod\survivallog-mods\CabinetEverywhere\SurvivalLog.CabinetEverywhere\`（`MoveNotifyCoalescer.cs` 通知合并、`RailGround.cs` 地上拾取、`ShrinkDrop.cs` 掉落与玩家位置、`CabinetCatalog.cs` 家具枚举）。

## 文件结构

| 文件 | 职责 | 任务 |
|---|---|---|
| `SurvivalLog.PreDisasterLoot/PreDisasterLootPlugin.cs` | 插件入口、cfg、`PatchAll`、主循环 `PdlTicker` | 1 |
| `…/LootContext.cs` | 世界上下文与可用范围判定 | 2 |
| `…/LootScanner.cs` | 地上物品 / 容器快照 | 2 |
| `…/NotifyWindow.cs` | 通知合并窗 | 3 |
| `…/LootEngine.cs` | 扫描 / 执行 / 请求队列 | 4、6 |
| `…/Injector.cs` | 取 WebView、装 page.js、状态与结果推送 | 5 |
| `…/page.js` | 按钮 / 确认框 / toast | 5 |
| `…/LootBridge.cs` | `HandleCallback` prefix | 6 |
| `…/VERIFY.md` | 装机核对清单（逐任务追加） | 2–7 |
| `…/DESIGN.md`、`CHANGELOG.md`、`modcenter.json`；仓根 `README.md`、`ReleaseREADME.md`、`release.ps1`、`LICENSE`、`.gitignore`、`ModShared/WelcomeTip.cs` | 套件惯例件 | 1、7 |

## Review Focus

spec 隐含、但没有自动化测试覆盖、最可能伤到使用者的五种情况。每条在所属任务里落为 `VERIFY.md` 核对项：

1. 确认框开着时玩家已回家或离店——点「确认拾取」必须零搬运，并提示「当前不在商店地图，未执行」。（Task 6）
2. 切图 / 读档瞬间世界未就绪时点击——只提示未执行，无异常、无日志刷屏。（Task 2）
3. 背包和购物车都装满——容器余量全部掉在脚下、地上物品留在原地，对账无丢失无重复。（Task 4）
4. 容器里有受保护 / 不可搬运物品——只搬其余物品，受保护的留在原容器并计入「无法移动」。（Task 4）
5. 执行途中某个游戏调用抛异常——合并窗照常关闭、锁标志照常恢复、已搬件数照常推送。（Task 3、4）

---

### Task 1: 仓骨架与可加载的空插件

**Files:**
- Create: `.gitignore`、`LICENSE`（照抄 `PreDisasterSpeed/` 同名文件）
- Create: `ModShared/WelcomeTip.cs`（镜像 `suite/ModShared/WelcomeTip.cs`）
- Create: `SurvivalLog.PreDisasterLoot/SurvivalLog.PreDisasterLoot.csproj`
- Create: `SurvivalLog.PreDisasterLoot/PreDisasterLootPlugin.cs`
- Create: `SurvivalLog.PreDisasterLoot/modcenter.json`

**Interfaces:**
- Produces：`PreDisasterLootPlugin.Log`（`ManualLogSource`）、`PreDisasterLootPlugin.Enabled` / `.Verbose`（`ConfigEntry<bool>`）；`PdlTicker.Update()` 是后续任务接线的位置。

- [ ] **Step 1: 仓根 `git init`（仅本地初始化，不提交）**

Run: `git -C "E:/Game/Mod/survivallog-mods/PreDisasterLoot" rev-parse --is-inside-work-tree`
Expected: `true`

- [ ] **Step 2: 复制底本文件**

`.gitignore`、`LICENSE` 从 `PreDisasterSpeed/` 复制；`E:/Game/Mod/survivallog-mods/suite/ModShared/WelcomeTip.cs` 复制到 `ModShared/`。
Run: 对三个文件各做一次 `cmp` 与源文件比对。
Expected: 无输出（逐字节一致）

- [ ] **Step 3: 写 csproj**

以 `PreDisasterSpeed/SurvivalLog.PreDisasterSpeed/SurvivalLog.PreDisasterSpeed.csproj` 为底，只改三处：`AssemblyName` / `RootNamespace` → `SurvivalLog.PreDisasterLoot`；`<Version>` → `1.0.0`；删除 `UnityEngine.InputLegacyModule` 的 `<Reference>`。`page.js` 的内嵌行留到 Task 5 加。

- [ ] **Step 4: 写 `PreDisasterLootPlugin.cs`**

签名与常量：

```csharp
[BepInPlugin(Guid, Name, Version)]
public sealed class PreDisasterLootPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.predisasterloot";
    public const string Name = "PreDisasterLoot";
    public const string Version = "1.0.0";
    internal static new ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> Verbose;
    public override void Load() { }
}

internal sealed class PdlTicker : MonoBehaviour
{
    public PdlTicker(IntPtr ptr) : base(ptr) { }
    public PdlTicker() { }
    private void Update() { }
}
```

`Load()` 顺序：绑两条 cfg → `new HarmonyLib.Harmony(Guid)` 并 `PatchAll()` → 注册并挂载 `PdlTicker`（GameObject 名 `"PreDisasterLoot.Ticker"`，写法照 `PreDisasterSpeedPlugin.cs:43-48`）→ `Log.LogInfo("[PdlLoot] loaded（Enabled=" + Enabled.Value + "）")` → `WelcomeTip.Install(Log)`。

cfg 原文：
- `Config.Bind("General", "Enabled", true, "灾前一键拾取总开关（关闭=不注入不执行；对已在档对局下次启动生效）。")`
- `Config.Bind("Debug", "Verbose", false, "扫描与执行明细日志。")`

- [ ] **Step 5: 写 `modcenter.json`（全文，UTF-8 无 BOM）**

```json
{
  "mcSpec": 2,
  "suite": true,
  "id": "com.local.survivallog.predisasterloot",
  "display": "灾前一键拾取",
  "en": "PreDisasterLoot",
  "summary": "灾前逛商店时一键把地上和容器里的免费物品收进背包，放不下的进购物车，再放不下的掉在脚下。",
  "usage": {
    "intro": "逛商店不用再一件件开箱逐个取：HUD 左下点「一键拾取」，确认后一次收完。",
    "sections": [
      {
        "heading": "怎么用",
        "bullets": [
          "进入灾前任意商店（特价超市、农贸市场、装修公司、二手车行、社区便利店、工具店）后，HUD 左下出现「一键拾取」",
          "点击后弹确认框，确认即完成：先装背包，放不下的进购物车（需已购车），再放不下的掉在脚下",
          "地上散落和所有容器里的物品都会收走，不用开箱、不用走近；可以重复点击"
        ]
      },
      {
        "heading": "提示",
        "bullets": [
          "需要花钱的商品不在范围内，商店价格和结账不受影响",
          "只搬运物品，不改存档；删除 dll 即还原",
          "只支持灾前阶段，家里和灾后不显示按钮"
        ]
      }
    ]
  },
  "groups": []
}
```

- [ ] **Step 6: 标准构建**

Expected: 退出码 `0`；`SurvivalLog.PreDisasterLoot/bin/Release/SurvivalLog.PreDisasterLoot.dll` 存在。

- [ ] **Step 7: 校验 `modcenter.json` 无 BOM、是合法 JSON、且已内嵌进 dll**

Run:
```bash
python -I -c "import json,sys; b=open(sys.argv[1],'rb').read(); assert not b.startswith(b'\xef\xbb\xbf'); json.loads(b.decode('utf-8')); d=open(sys.argv[2],'rb').read(); assert b'SurvivalLog.PreDisasterLoot.modcenter.json' in d; print('ok')" "E:/Game/Mod/survivallog-mods/PreDisasterLoot/SurvivalLog.PreDisasterLoot/modcenter.json" "E:/Game/Mod/survivallog-mods/PreDisasterLoot/SurvivalLog.PreDisasterLoot/bin/Release/SurvivalLog.PreDisasterLoot.dll"
```
Expected: `ok`

提交点：`.gitignore`、`LICENSE`、`ModShared/WelcomeTip.cs`、`SurvivalLog.PreDisasterLoot/SurvivalLog.PreDisasterLoot.csproj`、`PreDisasterLootPlugin.cs`、`modcenter.json` → `chore：搭建 PreDisasterLoot 仓骨架与空插件`

---

### Task 2: 上下文判定与扫描

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/LootContext.cs`
- Create: `SurvivalLog.PreDisasterLoot/LootScanner.cs`
- Create: `SurvivalLog.PreDisasterLoot/VERIFY.md`

**Interfaces:**
- Produces：

```csharp
internal enum LootAvail { Shop, NotReady, NotPreDisaster, Home, NotShop }

internal sealed class LootContext
{
    public GameCore.HotUpdate.Battle.Logic.BattleLogicWorld World;
    public GameCore.HotUpdate.Battle.Logic.AgentManager Am;
    public GameCore.HotUpdate.Battle.Logic.ItemManager Im;
    public GameCore.HotUpdate.Battle.Logic.DropItemManager Dim;
    public int MapId;
    public long BagOwner;
    public UnityEngine.Vector3 Pos;
    public long Trunk;
}

internal sealed class LootSnapshot
{
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.DropItem> Drops;
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> Boxes;
    public int ItemCount;
}

internal static class LootContextResolver
{
    internal static LootContext Resolve();
    internal static LootAvail Check(LootContext ctx);
    internal static bool IsShopMap(GameCore.HotUpdate.Battle.Logic.AgentManager am, int mapId);
}

internal static class LootScanner
{
    internal static LootSnapshot Scan(LootContext ctx);
    internal static Il2CppSystem.Collections.Generic.List<long> ItemIds(GameCore.HotUpdate.Battle.Logic.ItemManager im, long owner);
}
```

- [ ] **Step 1: 写 `LootContextResolver`**

`Resolve()`：`BattleLogicWorld` 未建或 `Am` / `Im` / `Dim` 任一为空 → 返回 `null`（判空写法照 `RailGround.cs:41-50`）。字段来源：
- `MapId`：`BaseSingleton<GameCore.HotUpdate.Battle.Show.BattleShowWorld>.Instance?._mapConfigId ?? 0`（`ShrinkDrop.cs:242`）
- `BagOwner`：`am.GetLeadingRole()?.InstanceId ?? 0`
- `Pos`：主角 `_transformComponent.transform.position`，取不到为 `default`（`ShrinkDrop.cs:245-250`）
- `Trunk`：`GameCore.HotUpdate.VehicleConfig.HasVehicle()` 为真时取 `VehicleConfig.TrunkOwnerId`，否则 `0`

`Check(ctx)` 顺序：`BagOwner == 0 || MapId == 0` → `NotReady`；`ctx.World._GameTimeManager.WorldStateType` 的整数值 ≠ 1 → `NotPreDisaster`；`am.IsHomeMap(MapId) || MapId == 8` → `Home`；`!IsShopMap(am, MapId)` → `NotShop`；否则 `Shop`。

`IsShopMap`：按 `mapId` 缓存结果（`Dictionary<int, bool>`）。遍历 `am.agentList`，`TryCast<Furniture>()`，取 `MapConfigId == mapId` 者，用 `ConfigManager.Instance._Config_Furniture_Dict.TryGetValue(AgentConfigId, out cfg)` 查配置，`cfg.FurnitureFunc`（`Il2CppSystem.Collections.Generic.List<int>`）含 6 或 53 即为商店。枚举写法照 `CabinetCatalog.cs:158-185`。

- [ ] **Step 2: 写 `LootScanner`**

`Scan(ctx)`：
- `Drops`：`ctx.Dim._dropItems` 中 `MapConfigId == ctx.MapId && HasItem` 的全部实体（写法照 `RailGround.cs:64-93`，去掉家图判定）。
- `Boxes`：`ctx.Am.agentList` 中 `MapConfigId == ctx.MapId`、`cfg.BagId > 0`、`AgentConfigId` 不在下表、且 `ItemIds(ctx.Im, InstanceId).Count > 0` 的 `Furniture`。
- `ItemCount`：全部容器 `ItemIds` 数量之和。

排除名单（照搬 `CabinetCatalog.cs:104-110`）：`66196, 330, 384, 389, 9126, 313, 80033, 80164, 1026, 42033`。

`ItemIds(im, owner)`：`im.GetItemDataList(owner)` 逐项取非空元素的 `InstanceId`，装进新建的 `Il2CppSystem.Collections.Generic.List<long>`（构造写法照 `RailCommands.cs:277`）。

- [ ] **Step 3: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 4: 新建 `VERIFY.md`**

首部两行照 `PreDisasterSpeed/SurvivalLog.PreDisasterSpeed/VERIFY.md:3-4`（部署方式、日志看 `[PdlLoot]` 打点）。小节与核对项：
- `## 范围与显隐`：家里 / 卧室 / 地下室按钮不出现；进特价超市约 2 秒内出现，位置在「完成准备 / 回家」同排、倍速条之前，样式同款。
- `## 边界`：切图或读档瞬间立刻点击——只提示「当前不在商店地图，未执行」或「没有可拾取的物品」，日志无异常刷屏。

提交点：`LootContext.cs`、`LootScanner.cs`、`VERIFY.md` → `feat：灾前商店判定与地上物品、容器扫描`

---

### Task 3: 通知合并窗

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/NotifyWindow.cs`
- Modify: `SurvivalLog.PreDisasterLoot/PreDisasterLootPlugin.cs`（`Load()` 在 `PatchAll()` 之后调用 `NotifyWindow.Install()`）
- Modify: `SurvivalLog.PreDisasterLoot/VERIFY.md`

**Interfaces:**
- Produces：

```csharp
internal static class NotifyWindow
{
    internal static bool Installed { get; }
    internal static void Install();
    internal static void Enter(long bagOwner, long trunkOwner);
    internal static void Exit();
}
```

- [ ] **Step 1: 写 `NotifyWindow`**

参照 `MoveNotifyCoalescer.cs:34-368` 裁剪，只保留三部分：静默面、手工窗、批末补发。

静默面：`Install()` 自建 `new HarmonyLib.Harmony(PreDisasterLootPlugin.Guid + ".notify")`，用 `AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.LogicAdapter), name)` 逐个挂 prefix。窗激活时 prefix 返回 `false`，否则放行。

| 目标方法 | prefix 签名 | 吞掉的通知 |
|---|---|---|
| `AddOrNotifyItem` | `static bool SwallowAdd()` | 3002 |
| `DelItem` | `static bool SwallowDel()` | 3005 |
| `OnSyncBagItems` | `static bool SwallowSync(long fromOwnerId, long toOwnerId)` | 3031，同时记 `(from, to)` 对 |
| `OnRefreshAllBagViews` | `static bool SwallowRefresh()` | 3027 |
| `OnGroundDockSync` | `static bool SwallowDock()` | 21015 |

手工窗：`Enter` 引用计数加一，从 0 变 1 时清空计数与对集合；记 `(bagOwner, bagOwner)`，`trunkOwner > 0` 时再记 `(bagOwner, trunkOwner)`。`Exit` 引用计数减一，减到 0 时补发。

批末补发（顺序固定；管理器取自 `BattleLogicWorld.Instance`，`Enter` 记下的 `bagOwner` 留作第 2 步用）：
1. 对每个 `(from, to)` 调 `_ItemManager.SyncBothBags(from, to)`。
2. 吞过 3002 / 3005 / 3031 / 3027 但没有任何对 → `SyncBothBags(bag, bag)`，再 `GameCore.HotUpdate.ReduxUI.Ac_Item_RefreshAllBagViews.SendAction()`。
3. 吞过 21015 → `_DropItemManager.PushGroundDock()` 一次。

日志：安装后打 `[PdlLoot] 通知合并：已挂 {n}/5`；单个挂不上打一条 `[PdlLoot] 通知合并：{name} 未挂上（降级为不合并）`；`n == 0` 时 `Installed = false`，`Enter` / `Exit` 变为空操作。首个窗必打、之后 60 秒限频一条：`[PdlLoot] 合并窗 {ms}ms：拦 3002×a 3005×b 3031×c 3027×d 21015×e，批末同步 {n} 对`。

- [ ] **Step 2: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 3: `VERIFY.md` 追加 `## 合并窗`**

- 启动日志有 `[PdlLoot] 通知合并：已挂 5/5`。
- 首次拾取后日志有 `[PdlLoot] 合并窗 …ms：拦 …` 一行，且感知不到卡顿。

提交点：`NotifyWindow.cs`、`PreDisasterLootPlugin.cs`、`VERIFY.md` → `feat：搬运通知合并窗`

---

### Task 4: 执行引擎

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/LootEngine.cs`
- Modify: `SurvivalLog.PreDisasterLoot/VERIFY.md`

**Interfaces:**
- Consumes：Task 2 的 `LootContextResolver` / `LootScanner`，Task 3 的 `NotifyWindow.Enter` / `Exit`。
- Produces：

```csharp
internal sealed class LootResult
{
    public bool Ok;
    public string Reason;
    public int Ground, Box;
    public bool HasTrunk;
    public int Bag, TrunkCount, Dropped, Left, Stuck;
    public long Ms;
}

internal static class LootEngine
{
    internal static LootResult Scan();
    internal static LootResult Run();
}
```

`Reason` 取值：`"unavailable"`、`"empty"`、`"busy"`。

- [ ] **Step 1: 写 `Scan()`**

`Resolve()` 为 `null` 或 `Check()` ≠ `Shop` → `{ Ok = false, Reason = "unavailable" }`。`Scan(ctx)` 的 `Drops` 与 `Boxes` 都为空 → `{ Ok = false, Reason = "empty" }`。否则 `Ok = true`，`Ground = Drops.Count`，`Box = Boxes.Count`，`HasTrunk = ctx.Trunk > 0`。

`Verbose` 开启时打一行扫描摘要：地图 id、是否商店、地上件数、容器数与各自名称、上锁容器数、`BagOwner`、`Trunk`。`Resolve()` 里另打一行校准（每个 `MapId` 只打一次）：`[PdlLoot] 校准 bagOwner(LeadingRole)={BagOwner} PlayerId={pid}`，`pid` 读法照 `RailData.cs:1027-1033`。

- [ ] **Step 2: 写 `Run()`**

前置判定同 `Scan()`。随后 `NotifyWindow.Enter(ctx.BagOwner, ctx.Trunk)`，`try` 中按 §7 的伪代码执行，`finally` 中 `NotifyWindow.Exit()`；`System.Diagnostics.Stopwatch` 计总耗时。

写死的行为：
- 先地上后容器；容器按 `Boxes` 顺序。
- 地上：`ctx.Dim.TryPickupItem(d.InstanceId, ctx.BagOwner, out _, false)` 成功 → `Bag++`；失败且 `ctx.Trunk > 0` → 再试 `TryPickupItem(d.InstanceId, ctx.Trunk, out _, false)`，成功 `TrunkCount++`；仍失败 `Left++`。
- 容器：`locked = f.IsBagLocked`，为真先置 `false`；`try` 内依次 `TryQuickMoveItems(ids, f.InstanceId, ctx.BagOwner, true, false)` → 用 `LootScanner.ItemIds` 重读 ids → `ctx.Trunk > 0` 时 `TryQuickMoveItems(rest, f.InstanceId, ctx.Trunk, true, false)` → 再重读 rest → 逐件 `ctx.Dim.DropItemFromBagAt(id, ctx.Pos, ctx.MapId, out _)`，成功 `Dropped++`，失败 `Stuck++`；`finally` 内 `locked` 为真则恢复 `f.IsBagLocked = true`。首次的 ids 同样取自 `LootScanner.ItemIds`；`TryQuickMoveItems` 的返回值累加进 `Bag` / `TrunkCount`。
- 每次游戏调用各自 `try/catch`；抛异常按该件失败处理（地上计入 `Left`，容器计入 `Stuck`），不中断整批。
- 结束时无条件打一行：`[PdlLoot] 完成 背包={Bag} 购物车={TrunkCount} 掉落={Dropped} 留地={Left} 无法移动={Stuck} 耗时={Ms}ms`。

- [ ] **Step 3: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 4: `VERIFY.md` 追加 `## 去向与对账`**

- 确认后：地上与容器物品进背包；背包满后进购物车（已购车）；再满的掉在脚下。开背包 / 购物车页核对数量，容器与地面清空。
- 背包和购物车都装满时再点：容器余量全部掉在脚下、地上物品留在原地；逐项相加等于拾取前总数，无丢失无重复。
- 容器里有受保护 / 不可搬运物品时：其余物品被搬走，受保护的留在原容器，提示里「X 件无法移动」计数正确。
- 每次拾取后日志有 `[PdlLoot] 完成 … 耗时=…ms` 一行。
- 巨型冷冻柜（非卖品）内物品被取走，重新打开仍显示上锁外观。
- 货架、家具柜台商品与待售车辆完全不受影响；商店结账金额与拾取前一致。
- 离图再进：脚下掉落物仍在。存档 → 读档：背包、购物车、地面、容器状态一致。
- 开 `Debug.Verbose` 后，扫描摘要与 §3.2 / §3.3 的表数据一致。
- 执行途中若有异常：日志有 `[PdlLoot] 完成 …` 行，窗口与锁标志均已复位（后续拾取、开箱正常）。

提交点：`LootEngine.cs`、`VERIFY.md` → `feat：一键拾取执行引擎`

---

### Task 5: 页面脚本与注入器

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/page.js`
- Create: `SurvivalLog.PreDisasterLoot/Injector.cs`
- Modify: `SurvivalLog.PreDisasterLoot/SurvivalLog.PreDisasterLoot.csproj`（加 `<EmbeddedResource Include="page.js" />`）

**Interfaces:**
- Consumes：Task 2 的 `LootContextResolver.Resolve` / `Check`。
- Produces：

```csharp
internal static class Injector
{
    internal static void Tick();
    internal static void PushAsk(LootResult r);
    internal static void PushResult(LootResult r);
    internal static void PushToast(string text);
}
```

- [ ] **Step 1: 调用 `ui-ux-pro-max` skill**

意图：游戏内 HUD 的确认弹窗与 toast。约束：深色半透明；沿用 CoreUI0 官方按钮语言；点击目标不小于 44×44；正文对比度不低于 4.5:1；不处理键盘。只取关于模态确认框（遮罩、层级、按钮主次）与 toast（位置、停留时长、不拦截点击）的结论，用于 Step 3 的 CSS。

- [ ] **Step 2: 写 `Injector.cs`**

骨架照 `PreDisasterSpeed/.../Injector.cs`：取 WebView（`:123-132`）、`page.js` 读成 JSON 字符串字面量（`:86-113`）、安装脚本（`:30-34`，守卫换成 `__pdlInstalled`，回执传 `null`）。

- `Tick()`：`Enabled` 关闭直接返回。WebView 取不到直接返回。装 `page.js` 后计算签名 `"{Check 的枚举名}:{MapId}:{Trunk > 0}"`（`Resolve()` 为 `null` 时用 `"NotReady:0:False"`），签名变化才推 `__pdlState({"on": <Check == Shop>})`。要推 `on = true` 时，若 `w.__pdlInstalled` 已置位而 `w.document.getElementById('pdlLootBtn')` 不存在，打一条一次性 warning `[PdlLoot] 未找到按钮挂载点`。
- `PushAsk(r)`：`__pdlAsk({"ground":r.Ground,"box":r.Box,"trunk":r.HasTrunk})`。
- `PushResult(r)`：`__pdlResult({"bag":r.Bag,"trunk":r.TrunkCount,"dropped":r.Dropped,"left":r.Left,"stuck":r.Stuck,"ms":r.Ms})`。
- `PushToast(text)`：`__pdlToast({"text":<JsEscape 后的字符串>})`。
- 三个 Push 都先判 `w.__pdlInstalled`，未装直接返回；异常各只警告一次。

- [ ] **Step 3: 写 `page.js`**

结构与风格照 `PreDisasterSpeed/.../page.js`（`window.__PdlInstalled` 守卫、`mount()` 重试 250 ms × 40）。写死的内容：

按钮：
- 外层 `div.tooltip-wrapper#pdlWrap`（默认 `display:none`），内含 `button#pdlLootBtn.ui-btn.text-btn.interactive-btn`（文字「一键拾取」）与 `div.btn-tooltip.btn-tooltip--right`（`div.tip-name`「一键拾取」、`div.tip-desc`「拾取本商店地上和容器中的全部免费物品」）。
- 插入 `.action-row`：已存在 `#pdsSpeed` 且是 `.action-row` 的直接子节点时插在它前面，否则追加到末尾。挂载兜底链 `.action-row` → `.bottom-left`；都没有则 10 秒后放弃。
- 点击：按钮置灰，发 `{ type: 'PDL_LOOT_SCAN', data: {}, sourcePageId: 'CoreUI0' }`。

页面全局函数（挂在 `window` 上，参数即 Task 5 Interfaces 所列 JSON）：
- `__pdlState({on})`：`on` 为真去掉 `display:none`，否则加上。
- `__pdlAsk({trunk})`：弹确认框。
- `__pdlResult({bag, trunk, dropped, left, stuck})`：关确认框、恢复按钮、出 toast。
- `__pdlToast({text})`：恢复按钮、关确认框、出 toast。

确认框：`position: fixed` 的全屏遮罩（带 `data-interactive` 与 `pointer-events: auto`，点击遮罩 = 取消）+ 居中卡片，层级 `z-index` 高于 CoreUI0 现有最大值 `9999`。正文两段（原文）：
- `trunk` 为真：「将拾取本商店内地上和所有容器中的物品（不含需要花钱的商品）。背包和购物车都放不下的，会掉在脚下。」
- `trunk` 为假：「将拾取本商店内地上和所有容器中的物品（不含需要花钱的商品）。背包装不下的，会掉在脚下。」

按钮「确认拾取」（发 `{ type: 'PDL_LOOT_RUN', data: {}, sourcePageId: 'CoreUI0' }`）、「取消」。确认框开着时若 `on` 变为假，直接关闭。

toast：顶部居中，`pointer-events: none`，3 秒自动消失，新 toast 替换旧的。文案：
- 主句「拾取 N 件，掉落 M 件」（N = bag + trunk，M = dropped）。
- `left > 0` 追加「，留在地上 K 件」；`stuck > 0` 追加「，X 件无法移动」。
- N 与 M 都为 0 时主句改为「背包已满，物品留在原地」。

- [ ] **Step 4: csproj 加 `page.js` 内嵌行，标准构建；`node --check page.js`**

Expected: 两者退出码均为 `0`

提交点：`page.js`、`Injector.cs`、csproj → `feat：CoreUI0 一键拾取按钮、确认框与提示`

---

### Task 6: 桥接与主循环接线

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/LootBridge.cs`
- Modify: `SurvivalLog.PreDisasterLoot/LootEngine.cs`（加请求队列）
- Modify: `SurvivalLog.PreDisasterLoot/PreDisasterLootPlugin.cs`（`PdlTicker.Update()`）
- Modify: `SurvivalLog.PreDisasterLoot/VERIFY.md`

**Interfaces:**
- Consumes：Task 4 的 `Scan` / `Run`，Task 5 的 `Injector.PushAsk` / `PushResult` / `PushToast` / `Tick`。
- Produces：

```csharp
internal enum LootReq { Scan, Run }

internal static class LootEngine
{
    internal static void Enqueue(LootReq req);
    internal static void Pump();
}
```

- [ ] **Step 1: 写 `LootBridge.cs`**

`[HarmonyPatch(typeof(GameCore.HotUpdate.ReduxUI.WebUIVm), "HandleCallback")]`，内含 `private static void Prefix(string messageType, string jsonData)`：`messageType == "PDL_LOOT_SCAN"` → `LootEngine.Enqueue(LootReq.Scan)`；`"PDL_LOOT_RUN"` → `Enqueue(LootReq.Run)`；其余直接返回。整体 `try/catch`，异常只警告一次 `[PdlLoot] 桥补丁异常（后续静默）`。写法照 `SpeedLink.cs:84-105`。

- [ ] **Step 2: `LootEngine` 加队列**

`Enqueue(req)`：`Enabled` 关闭直接返回，否则入队（`Queue<LootReq>`）。

`Pump()`：`Enabled` 关闭时清空队列并返回。逐个出队：
- `Scan` → `Scan()`；`Ok` 为真 `Injector.PushAsk(r)`，否则 `Injector.PushToast(Text(r))`。
- `Run` → `Run()`；`Ok` 为真 `Injector.PushResult(r)`，否则 `Injector.PushToast(Text(r))`。每帧最多执行一个 `Run`，多余的 `Run` 请求直接丢弃。

`Text(r)`：`unavailable` → 「当前不在商店地图，未执行」；`empty` → 「没有可拾取的物品」；`busy` → 「正在拾取中」。

- [ ] **Step 3: `PdlTicker.Update()` 接线**

每帧先 `LootEngine.Pump()`；再按 `PreDisasterSpeedPlugin.cs:87` 的写法每 2 秒调一次 `Injector.Tick()`。

- [ ] **Step 4: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 5: `VERIFY.md` 追加 `## 交互`**

- 没有可拾取物品时点击：只出「没有可拾取的物品」。
- 有物品时点击：弹确认，文案按有无购物车正确切换；点遮罩或取消不执行。
- 确认框开着时回家或离店：确认框自动关闭；若仍点「确认拾取」，零搬运并提示「当前不在商店地图，未执行」。
- 执行中或连点：不重入，结果只出一条。
- 地面散落刷新后再点：再次完整走「扫描 → 确认 → 执行」。

提交点：`LootBridge.cs`、`LootEngine.cs`、`PreDisasterLootPlugin.cs`、`VERIFY.md` → `feat：点击桥接与主循环接线`

---

### Task 7: 文档与发版脚手架

**Files:**
- Create: `SurvivalLog.PreDisasterLoot/DESIGN.md`、`CHANGELOG.md`
- Create: `README.md`、`ReleaseREADME.md`、`release.ps1`（仓根）
- Modify: `SurvivalLog.PreDisasterLoot/VERIFY.md`

- [ ] **Step 1: 写 `CHANGELOG.md`**

首部两行引用照 `PreDisasterSpeed/.../CHANGELOG.md:1-4`（版本号单源改为本仓 csproj）。唯一版本节：

```markdown
## v1.0.0（2026-11-27，新 MOD：灾前一键拾取）

- **新增**：灾前逛商店时，HUD 左下一键把地上和所有容器里的免费物品收进背包，放不下的进购物车，再放不下的掉在脚下；需要花钱的商品不受影响。
```

- [ ] **Step 2: 写 `DESIGN.md`**

小节顺序照 `PreDisasterSpeed/.../DESIGN.md`：机制、实现（部件 / 文件 / 职责表）、契约（§10 的 JS ↔ C# 两张表）、依赖（§16 全文）、已知边界（§13 校准点与 §14 降级）、迭代维护清单。开头一行指向 spec 作为决策与实证的唯一来源。

- [ ] **Step 3: 写两份 README**

`README.md`（仓根）小节照 `PreDisasterSpeed/README.md`：这是干什么的、功能清单、安全与还原、安装与卸载、配置说明、English。`ReleaseREADME.md` 小节照 `PreDisasterSpeed/ReleaseREADME.md`：功能、安装、配置、怎么知道生效了、注意事项、卸载。内容只取 spec §1、§2、§5、§7、§9；配置只有总开关与 `Debug.Verbose`。

- [ ] **Step 4: 复制 `release.ps1`**

从 `PreDisasterSpeed/release.ps1` 原样复制到仓根，不修改。
Run: `cmp` 两文件。Expected: 无输出。

- [ ] **Step 5: `VERIFY.md` 追加 `## 共存与开关`、`## 回归`**

- 与 CabinetEverywhere、PreDisasterSpeed、BackpackExpand 同装：各自功能正常。
- `General.Enabled = false` 重启：按钮不出现，行为与原版一致。
- 灾后章节与无尽模式不受扰。

- [ ] **Step 6: 打包演练**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File "E:/Game/Mod/survivallog-mods/PreDisasterLoot/release.ps1" -PackageOnly`
Expected: 末行 `package-only done: …SurvivalLog.PreDisasterLoot_v1.0.0.zip`；zip 内含 `BepInEx/plugins/SurvivalLog.PreDisasterLoot.dll` 与 `README.md`，不含 cfg。该步骤不触网、不建 tag。

提交点：`DESIGN.md`、`CHANGELOG.md`、`README.md`、`ReleaseREADME.md`、`release.ps1`、`VERIFY.md` → `docs：PreDisasterLoot 设计文档、更新日志与发版脚手架`

---

### Task 8: 装机验证与校准（作者执行）

**Files:**
- Modify（按核对结果）: `SurvivalLog.PreDisasterLoot/VERIFY.md`；校准命中时改 `LootContext.cs` / `LootEngine.cs` / `Injector.cs` / `page.js`

本任务无法自动化：需要作者进游戏操作。代理只负责部署与按反馈修正。

- [ ] **Step 1: 部署**

确认 SurvivalLog.exe 未运行，把 `bin/Release/SurvivalLog.PreDisasterLoot.dll` 拷到 `E:\SteamLibrary\steamapps\common\Survival Log\BepInEx\plugins\`。游戏在运行则停在此处，交作者处理。

- [ ] **Step 2: 作者按 `VERIFY.md` 逐项核对**

启动方式：`powershell Start-Process 'steam://rungameid/4164790'`。记录每项通过 / 不通过，以及日志里的 `[PdlLoot] 完成 …` 与 `[PdlLoot] 合并窗 …` 行。

- [ ] **Step 3: 按 §13 校准点修正**

每个命中的校准点单独走一轮「改 → 标准构建 → Step 1 → 复测」：
- C1：`bagOwner` 与 `PlayerId` 不一致且拾取不进背包 → 改用 `State_Data_Player.PlayerId`。
- C2：未购车时商店里实际有可用购物车 → `Trunk` 改按 `State_Data_Item.BagCache[VehicleConfig.TrunkOwnerId]` 的现值判定。
- C3：结账金额因免费物品变大 → `Trunk` 恒置 `0`（作者定 Q14 降级）。
- C4：`TryPickupItem(…, Trunk, …)` 对后备箱抛异常或无效 → 该步已是 `try/catch`，确认只体现为 `Left++` 即可，无需改码。
- C5：`TryQuickMoveItems` 在背包放不下时整批拒绝 → 该容器改用 `TryMoveBagAll(f.InstanceId, ctx.BagOwner, false)`，余量仍以重读的 ids 为准。
- C6：拾取逐件飘「获得物品」字 → 仅记录，上报作者。
- C7：`DropItemFromBagAt` 对容器内物品返回 false → 物品已留原容器并计入 `Stuck`，无需改码；上报作者。

- [ ] **Step 4: 若出现可感知卡顿**

把 `[PdlLoot] 完成 … 耗时` 与 `[PdlLoot] 合并窗 …` 行上报作者，由作者决定是否追加「分帧搬运 + 进度条」（§8）。不自行加。

---

## 追记（2026-11-28）：崩溃修复——改为零 Harmony

Task 1–7 交付的版本含两处 Harmony prefix：`LogicAdapter` 五个通知处理器（Task 3）与 `WebUIVm.HandleCallback`（Task 6）。2026-11-28 实机与 CabinetEverywhere、PreDisasterSpeed、TrapPickup 同装时启动必崩（`coreclr.dll` 0xc0000005）。一份取证报告归因于本 mod 的补丁叠加，本追记的改造据此完成；**随后的对照启动否定了这一归因**——零补丁版照样崩，而只移走 TrapPickup 后不崩，崩溃由 TrapPickup 触发。改造保留为加固（不与任何 mod 共用挂点），本节取代 Task 3、Task 6 的补丁部分与 Global Constraints 里的 Harmony ID 条目。

- **删除**：`NotifyWindow.cs`、`LootBridge.cs`；csproj 去掉 `0Harmony` 引用；`Load()` 不再 `PatchAll()`。
- **新增 `BatchGuard.cs`**：`Enter(dim)` 记下并置 `dim._groundDockBatching = true`；`Exit(dim)` 在 `finally` 里恢复原值并 `dim.PushGroundDock()` 一次。依据：反汇编确认 `PushGroundDock` 入口 `_groundDockWatching` 为假或 `_groundDockBatching` 为真即返回，官方脚边批量拾取用的就是它。
- **`LootEngine.Move`**：先 `TryMoveBagAll(from, to, false)`，按余量算搬成件数；一件没动再退 `TryQuickMoveItems`。
- **桥改轮询**：`page.js` 把请求写进 `window.__pdlReq`（`'scan'` / `'run'`）；`Injector.PollRequest()` 每 0.1 s 执行轮询脚本取走并清空，返回 1 / 2 / 0；`PdlTicker.Update` 驱动。
- **推送修正**：`Injector.Push(func, args)` 统一加 `w.` 前缀并返回 0 / 1 / 2，失败警告一次（首版的推送缺前缀，按钮因此永不显示）。
- **判定可观测**：地图 id 改为优先主角 `UserComponent.MapConfigId`（退展示世界、再退 Redux）；可用状态每次变化打一行 `[PdlLoot] 状态 … | …`，并随 `__pdlState.diag` 推到页面。
- **验证**：标准构建 0 警告 0 错误；页面脚本 19 项检查通过（含从 C# 源码抽出的轮询脚本与推送模板）；同装启动是否崩溃的实机结果见台账。

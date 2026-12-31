# SurvivalLog.PreDisasterLoot 设计文档

> 灾前一键拾取：灾前商店地图里，把地上散落物和所有容器中的免费物品瞬时收进背包 → 购物车 → 脚下，并领取家具试用奖励。
> 决策记录与全部实证依据见 `docs/superpowers/specs/2026-11-27-pre-disaster-loot-design.md`（唯一来源，冲突以 spec 为准）。
> 本文档随源码存放；每次迭代改动必须同步更新。

## 1. 机制

- **零 Harmony + 零轮询**：本 mod 不挂任何补丁，也不留常驻 `Update()` 轮询。生命周期与切图订阅游戏原生事件总线 `EventDispatcher`（`LoadingEnd` / `BattleLoadReady` / `MapJumpFinished` / `UpdateMapConfigId` / `DisasterTransitionStart`），页面就绪与重建订阅 `IWebView.MessageEmitted`（`2\x1ECoreUI0`），点击请求经 Root 协议 3 中继到 `WebUI_CoreUI0` 原生回调（`WebUIVm.RegisterCallback`），主线程执行由按需单帧唤醒的 `PdlRunner`（默认 `enabled = false`）承载；非灾前（含主菜单与灾后任意天数）退订 `MessageEmitted` 并保持休眠，0 网页调用、0 定时循环。来由：2026-11-28 实机启动必崩（`coreclr.dll` 0xc0000005），对照启动证明触发者是 TrapPickup，本 mod 仍保持零补丁加固。
- **只编排官方函数**：地上拾取 `DropItemManager.TryPickupItem(dropId, owner, out n, showPopup:false)`、容器搬运 `ItemManager.TryMoveBagAll(from, to, false)`（装不下的余量退回 `TryQuickMoveItems`）、掉落 `DropItemManager.DropItemFromBagAt(itemId, pos, mapId)`。不写 `Data_Item` / 存档，删 dll 即还原。
- 这些函数内部没有距离、搜查、开箱校验；`DropItemFromBagAt` 没有场景门槛（反汇编实证）。上锁容器在搬运期间临时清 `Furniture.IsBagLocked`，`finally` 恢复。
- 需要花钱的商品（货架、柜台、待售车辆）不是容器里的实物，是 `ShopComponent` 库存 / 预购清单，本 mod 的枚举路径碰不到。
- **家具试用奖励**：沙发「休息一会」、飞镖盘「试玩」这类交互给的物品不是容器里的实物，是动作做完时 `RewardSetManager.ExecuteRewardSet` 直接发进背包的（反汇编实证：`ActionManager.TryExecuteFurnitureFuncReward` 以主角 id 调它，`ExecuteItemReward` 内固定 `TryAddItemToBag(主角)`）。本 mod 对当前商店地图上的家具代为领取，条件：功能是执行动作类（`FuncType = 2`）且带奖励集；奖励集里有物品，且除物品与属性点外不含别的效果（花钱、标签、剧情、Buff、解锁等）；条件集通过；每日次数与冷却未用完（与 `ActionManager.IsActionExecutable` 同判定）。领取后按家具实例记每日次数与冷却，与手动交互共用；背包放不下的由官方兜底掉在脚边。
- **卡顿**：逐件搬运最贵的一项是每件地面生成 / 拾取触发一次「脚边横排」全量重扫（`PushGroundDock`，玩家拖放过物品后常驻）。反汇编确认 `PushGroundDock` 入口先查私有标志 `_groundDockBatching`，为真即返回；官方的脚边批量拾取就是靠它压掉逐件同步。本 mod 在整批搬运期间借用同一个标志，结束后恢复并补推一次。容器搬运走官方的 `TryMoveBagAll`（逐件搬数据、批末只发一次整包同步）。
- 可用范围 = 灾前（`GameTimeManager.WorldStateType == 1`）∧ 不在家（`AgentManager.IsHomeMap` 为假且地图 ≠ 8 卧室）∧ 商店（当前地图存在 `Config_Furniture.FurnitureFunc` 含 6 商店购买或 53 建造商店的家具）。

## 2. 实现

| 部件 | 文件 | 职责 |
|---|---|---|
| 入口 | `PreDisasterLootPlugin.cs` | cfg + `PdlRunner`（默认 `enabled = false`，仅由事件/请求单帧唤醒执行 `Injector.FlushSync` 与 `LootEngine.Pump` 后立即休眠）+ WelcomeTip |
| 上下文 | `LootContext.cs` | 世界 / 地图 / 背包 owner / 位置 / 购物车 owner；`Check` 判定 `NotReady / NotPreDisaster / Home / NotShop / Shop`；商店判定只缓存命中结果；`Describe` 输出判定明细 |
| 扫描 | `LootScanner.cs` | 地上 `DropItem` 快照（`MapConfigId` = 当前图且 `HasItem`）+ 容器 `Furniture` 快照（`BagId > 0`、不在特殊家具名单、有物品）+ 可领取的试用奖励快照 |
| 试用奖励 | `LootReward.cs` | 判定家具功能能否代领（`Collect`）；逐个 `ExecuteRewardSet`，再按家具实例记每日次数与冷却（`Take`） |
| 批量标志 | `BatchGuard.cs` | 搬运期间置 `DropItemManager._groundDockBatching = true`，`finally` 恢复并 `PushGroundDock()` 一次 |
| 引擎 | `LootEngine.cs` | 请求队列 `Enqueue / Pump`（入队即唤醒 `PdlRunner`，单次最多执行一个 Run）、`Scan`、`Run` 与计数 |
| 注入 | `Injector.cs` | 订阅 `SceneManager.sceneLoaded`、`EventDispatcher` 生命周期/切图/灾变事件与灾前 `IWebView.MessageEmitted`；绑定 `WebUI_CoreUI0` 原生回调；按需单次合并注入 `page.js` 并推显隐态；非灾前退订 WebView 并休眠 |
| UI | `page.js`（EmbeddedResource） | 按钮 / 确认框 / toast |

### cfg 配置表

| 键 | 默认 | 说明 |
|---|---|---|
| General.Enabled | true | 总开关（ModCenter 面板启停位，仅启停）；关闭 = 不注入不执行，重启级 |
| Debug.Verbose | false | 扫描摘要与校准行 |

去向算法（`LootEngine.Run`）：先试用奖励，再地上，后容器。试用奖励：`ExecuteRewardSet` 发进背包，件数取背包前后差，没进背包的计入「掉落」（此时背包最空，所以排在最前）。地上：`TryPickupItem` 进背包，失败且有购物车再试进购物车，仍失败留在原地。容器：进背包 → 余量进购物车 → 余量 `DropItemFromBagAt` 掉脚下；被搬运函数拒绝的物品（装不下、类别不符等）同样进入后续步骤，只有掉落调用失败才留在原容器并计入「无法移动」（对齐作者「拿不下就掉脚下」）。「件」= 一个 `ItemData` 实例（堆叠算 1 件）。主角位置取不到（`LootContext.HasPos == false`）时整次不执行，回 `unavailable`。

## 3. 契约（改前必读）

页面 → C#：页面调 `window.parent.postMessage({ type: 'PDL_LOOT', data: { kind }, sourcePageId: 'CoreUI0' }, '*')`（`'scan'` / `'run'`），由 Root.html 转发为 Vuplex 协议 3（`3\x1ECoreUI0\x1EPDL_LOOT\x1E...`），命中 `WebUI_CoreUI0` 上通过 `WebUIVm.RegisterCallback` 注册的原生回调（若注册异常则由 `IWebView.MessageEmitted` 兜底识别）。不挂 Harmony `HandleCallback` 补丁，无轮询。

C# → 页面：`ExecuteJavaScript` 进 `#CoreUI0` 的 `contentWindow` 调页面全局函数；脚本返回 0（页面未就绪）/ 1（函数缺失或抛错）/ 2（成功），失败由 C# 警告一次。

| 页面全局函数 | 参数 |
|---|---|
| `__pdlState({on, diag})` | 按钮显隐；`on` 为假时同时关确认框；`diag` 存到 `window.__pdlDiagText` 供调试口读取 |
| `__pdlAsk({ground, box, reward, trunk})` | 弹确认框（`trunk` 决定去向文案；`reward > 0` 时正文多一句「并领取家具试用奖励」） |
| `__pdlResult({bag, trunk, dropped, left, stuck, ms})` | 关确认框、恢复按钮、出结果 toast |
| `__pdlToast({text})` | 恢复按钮、关确认框、出 toast |

- 页面守卫 `window.__PdlInstalled`；页面被游戏重建后由 `IWebView.MessageEmitted` 收到 `2\x1ECoreUI0\x1E`（或 `1\x1E` Root 重载）触发即时重装与状态推送。安装与 `__pdlState` 合并在一次 `ExecuteJavaScript` 中完成；page.js 记住最近一次 `on`，挂载成功时立即套用。
- 请求在 `PdlRunner.Update` 里执行（主线程、不在 WebView 回调栈内，执行完立即 `enabled = false` 休眠）。
- 按钮是官方同款图标方块按钮（`ui-btn icon-sq interactive-btn`，55×55，内联 Material Icons `move_to_inbox`，带 `aria-label`），插在 CoreUI0 `.vertical-tools` 最上方（「查看囤货备忘」之上），悬停出右侧 tooltip；找不到 `.vertical-tools` 时退到 `.bottom-left` 开头。
- 提示文案：`unavailable` → 「当前不在商店地图，未执行」；`empty` → 「没有可拾取的物品」；`busy` → 「正在拾取中」。结果 toast：「拾取 N 件，掉落 M 件」，N 与 M 都为 0 时「背包已满，物品留在原地」，另有「，留在地上 K 件」「，X 件无法移动」。每次执行后打一行 `[PdlLoot] 完成 背包=… 购物车=… 掉落=… 留地=… 无法移动=… 试用=… 耗时=…ms`（`试用` = 领取的功能数，件数已含在背包 / 掉落里）。
- 状态变化时打一行 `[PdlLoot] 状态 <判定>:<地图>:<有购物车> | map=…(player=…,show=…,redux=…) ws=… home=… homeId=… bag=… pos=… trunk=… furn=… shopFunc=… [<地图>:<家具id>…]`，用于排查「按钮不出现」。

## 4. 依赖

本 mod 不使用 Harmony。存在性核对：

- `DropItemManager`：`_dropItems`、`_groundDockBatching`、`TryPickupItem`(4 参)、`DropItemFromBagAt`(4 参)、`PushGroundDock`
- `ItemManager`：`GetItemDataList`、`TryMoveBagAll`、`TryQuickMoveItems`
- `AgentManager`：`agentList`、`GetLeadingRole`、`GetHomeMapId`、`IsHomeMap`
- `AgentTools.GetAgentComponent<UserComponent>`；`UserComponent.MapConfigId`
- `BattleLogicWorld`：`_AgentManager`、`_ItemManager`、`_DropItemManager`、`_GameTimeManager`
- `BattleShowWorld._mapConfigId`；`GameTimeManager.WorldStateType`；Redux `State_Data_Player.{PlayerId, MapConfigId}`
- `Furniture`：`InstanceId`、`AgentConfigId`、`MapConfigId`、`IsBagLocked`、`IsShow`
- `Config_Furniture`：`BagId`、`FurnitureFunc`；`Config_FurnitureFunc` 行 6 / 53
- `VehicleConfig`：`HasVehicle`、`TrunkOwnerId`
- `RewardSetManager.ExecuteRewardSet`；`ConditionSetManager.CheckConditionSet`；`GameTimeManager.GetTotalSeconds`；`BattleLogicWorld._ConditionSetManager`、`_RewardSetManager`
- `AgentTools.GetAgentComponent<FurnitureFuncCDComponent>`；`FurnitureFuncCDComponent`：`GetDailyUsageDict`、`GetCDDict`、`UpdateDailyUsage`、`UpdateCD`
- `ConfigManager`：`Get_Config_FurnitureFunc`、`Get_Config_RewardSet`；`Config_FurnitureFunc`：`FuncType`、`RewardSetId`、`ConditionSetId`、`VisibilityConditionSetId`、`DailyMax`、`FunCD`、`BtnName_Local`；`Config_RewardSet` 的物品字段与副作用字段（`LootReward.HasSideEffects` 逐个列出）
- `EventDispatcher`：`RegisterNotify_Global`（`EnumNotify_Common.LoadingEnd`、`EnumNotify_Lifecycle.BattleLoadReady`、`EnumNotify_MapJump.MapJumpFinished`、`EnumNotify_MapJump.UpdateMapConfigId`、`EnumNotify_Disaster.DisasterTransitionStart`）
- `WebUILayer.PageMap`、`WebUIVm.RegisterCallback`、`Vuplex.WebView.IWebView.MessageEmitted`、`SceneManager.sceneLoaded`
- WebUI：`CoreUI0` 页 `.bottom-left > .vertical-tools`（及其子项全为 `v-show`）、`.icon-svg`、`.btn-tooltip--right`；`Root.html` 协议 2/3 中继；`webui-core.js` clickThrough 选择器

## 5. 已知边界

- 实机校准点（spec §13）：C1 背包 owner、C2 未购车是否有购物车、C3 免费物品进购物车后结账是否算钱、C7 `DropItemFromBagAt` 在本机版本的表现。C4（`TryPickupItem` 放行后备箱 owner）、C5（`TryQuickMoveItems` 逐件处理、返回成功数）、C6（`showPopup:false` 跳过获得飘字）已由反汇编落实，无需实机确认。
- 地图 id 来源：优先主角 `UserComponent.MapConfigId`，退展示世界 `_mapConfigId`，再退 Redux。三者不一致时看状态行。
- `DropItemFromBagAt` 内部顺序是「先从原处移除 → 再生成地面实体」；后一步失败时物品已离开容器，这是唯一可能真丢件的路径，mod 侧只记日志（调用名 + 物品 id），不自行补救。
- 不挂补丁的代价：逐件的 3002 / 3005 通知照常走，HUD 下无背包页时单项开销小；双包全满、大量掉落时的单帧耗时以实机 `耗时=` 为准，出现可感知卡顿再加「分帧搬运 + 进度条」。
- 地上物品背包装不下且没有可用购物车时留在原地，不搬到脚下。官方掉落调用失败的物品留在原容器，不强制生成地面物品。
- 试用奖励按结构判定，不写死功能 id。表数据（11-12 快照）里商店带物品奖励的交互只有装修公司的笔记本样品（1712）、台式电脑（1713）、沙发（1714）、飞镖盘（1717）；马桶（1711）、装饰画（1715 / 1716）没有物品，二手车行洗手台（1107）带剧情标签 `TAG_WASH_42020`，都不代领。代领只发奖励集，不执行那 30 游戏分钟的动作。
- 代领的奖励背包放不下时由官方兜底掉在脚边；它不在本次快照里，本次不会再捡，再点一次可拾。
- 若实机发现免费物品进购物车后被结账算钱：`LootContext.Trunk` 恒置 0（跳过购物车直接掉脚下）。
- 首版只走独立仓 `release.ps1`，未登记套件（名单、安装器、文档、moddeps.json）。

## 6. 迭代维护清单

- 新增 Harmony 补丁前先核对套件内其他 mod 的挂点（CabinetEverywhere 的 `ItemChangeSignal` / `MoveNotifyCoalescer`、PreDisasterSpeed 与 TrapPickup 的 `HandleCallback`）。2026-11-28 的启动崩溃经对照确认：CabinetEverywhere + TrapPickup 在场即崩，与本 mod 是否挂补丁无关；TrapPickup 的 `HandleCallback` 补丁是它与其余套件 mod 的主要结构差异，但未单独验证，机制未查明，在它修好前不要新增同挂点补丁。
- 改 page.js 行为或文案 → 同步 spec §9 / §10、本文 §3 与 `VERIFY.md`。
- 游戏更新后：核对本文 §4 的成员名。
- 发版：版本号由作者定义于 csproj（`PreDisasterLootPlugin.Version` 同字面）；单 mod 发版 = 本仓 `.\release.ps1`。

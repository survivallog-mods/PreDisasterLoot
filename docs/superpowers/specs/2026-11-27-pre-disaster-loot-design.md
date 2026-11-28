# SurvivalLog.PreDisasterLoot — 灾前一键拾取（设计文档）

日期：2026-11-27 ｜ 状态：已批准（2026-11-27，作者进入实现计划阶段）｜ 目标版本：v1.0.0（版本号由作者定义）
修订：v1.1——builder 审阅后补掉落持久化与场景门槛的反汇编取证、掉落失败改为留在原处、版本基线说明。
修订：v1.2（2026-11-28）——**弃用全部 Harmony 补丁**。起因是当天实机启动必崩：一份取证报告把它归因于本 mod 的补丁与 CabinetEverywhere 叠加，本版据此先把补丁全部拿掉；随后的对照启动证明触发者是 TrapPickup（CabinetEverywhere + TrapPickup 在场即崩，与本 mod 是否挂补丁无关，见 §4.2）。零补丁方案保留为加固措施：借用游戏自带的脚边批量标志、容器走官方整包搬运、页面请求由 C# 轮询。§4.2、§8、§10、§11、§14、§16 已按 v1.2 改写。
修订：v1.3（2026-11-28）——**新增家具试用奖励代领**。起因：实机发现装修公司沙发「休息一会」的水果硬糖、飞镖盘「试玩」的可乐、笔记本样品「试用」的材料，一键拾取拿不到；取证确认它们不是容器里的实物，是交互动作完成时奖励集直接发进背包的（§3.6）。作者指示解决，按「只发奖励集、不执行动作」实现。§1、§2、§3、§4.3、§6、§7、§9、§10、§11、§12、§16、附录 A 已按 v1.3 改写。
修订：v1.4（2026-11-28）——**按钮改为图标按钮并换位置**。作者指示：不再放在左下 `.action-row` 的文字按钮，改为官方同款图标方块按钮，放到左侧竖排图标列最上方（「查看囤货备忘」之上）。§3.1、§4.1、§9、§12、§14 已按 v1.4 改写。
依据：gamekb `2026-11-19_new`（dump.cs 行号、反汇编二进制）与 `2026-11-12_26615062`（tables / webui 镜像）。
版本基线：本机游戏已是 build 26943964（2026-11-26，interop 已重生），比上述快照新；`CoreUI0.html` / `webui-core.js` / `Root.html` 与本机一致，文档用到的成员名在本机 interop 里都在。表数据无法离线核对，相关事实以实机扫描日志复核（§12）。【取舍：开工前不跑全量 gamekb 同步——那需要启动游戏采表，走不走由作者定】

决策来源说明：带「作者定」的条目出自 2026-11-27 的逐项确认（附录 A）；带「【取舍】」的条目是设计者代做的技术选择，作者过目即可，不改变功能。

---

## 1. 意图与动机

灾前阶段逛商店（特价超市、农贸市场等）时，地上散落物和家具容器里的物品要一件件走近、开交互、逐个取，重复操作多。

本 mod 在灾前 HUD 上加一个「一键拾取」按钮：点一下，把当前商店地图里地上和所有容器中的**免费物品**瞬时收进背包，并领取家具试用奖励；背包放不下进购物车，再放不下的掉在脚下。需要花钱的商品不在范围内。

只做搬运编排：全程调用游戏自己的搬运 / 掉落函数，不写存档字段，删掉 dll 即完全还原。

## 2. 目标 / 非目标 / 反目标

**目标**
- 灾前、身处商店地图时，HUD 左下出现「一键拾取」按钮；一键完成全图免费物品收集。
- 拾取对象 = 地上散落物 + 当前地图所有带储物格的家具容器内的物品；忽略开锁、搜查、开箱交互，直接取出。
- 家具试用奖励（v1.3）：沙发「休息一会」、飞镖盘「试玩」这类交互给的物品一并领取，不用逐个交互；每件家具的每日次数与手动交互共用。
- 去向顺序固定：背包 → 购物车（已购车时即车后备箱）→ 脚下。
- 瞬时完成，无可感知卡顿；完成后一条结果提示。
- 误触防护：点击后二次确认。

**非目标**
- 不拿需要花钱的东西：货架商品、家具柜台商品、待售车辆等一律不碰。
- 不拿家具本身、不动商店库存、不触发购买或扣钱。
- 不做物品过滤、不做快捷键、不做自动模式（进图自动拾取 / 刷新后自动拾取）、不做进度条（§8 有追加条件）。
- 仅灾前；灾后、家里、NPC 家、未知地点一律不可用。

**反目标（做成了也算失败）**
- 物品丢失或复制：任何一件物品只能出现在「原容器 / 背包 / 购物车 / 脚下地面」四者之一。
- 把免费搬进购物车的物品在结账时算成要付钱的（§13 校准点 C3，命中则按 §7 的降级处理）。
- 代领了带副作用的功能：扣钱、打剧情标签、触发事件 / 剧情、解锁系统、加 Buff（§6 的条件 ③ 就是为了挡住这类）。
- 写存档结构、改配置表、残留 Harmony 状态（窗未关、锁未恢复）。
- 注入或补丁失败导致游戏 UI 崩溃 / 黑屏；失败必须静默降级。
- 单帧冻结超过约 100 ms 仍不处理。

## 3. 事实依据（已核实）

### 3.1 页面与通道
- 灾前 HUD = `UI/CoreUI0/CoreUI0.html`，page id `CoreUI0`。玩家身处灾前各地图时显示的就是它（mapId 2/3/5/9/10 的商店到达旁白在此页渲染；「回家」按钮也在此页）。此点为推断：dump 无方法体，依据是旁白目标地图与「回家」按钮都落在 CoreUI0。
- 左下操作栏：`.bottom-left > .action-row`，官方按钮为「完成准备」（`ui-btn text-btn interactive-btn`）、「回家」「手机」（`ui-btn icon-sq interactive-btn`），`CoreUI0.html:1745-1790`。「回家」由 `v-show="state.goHomeActive"` 控制显隐。
- 左下竖排图标列（v1.4）：`.bottom-left > .vertical-tools`，三个官方按钮「查看囤货备忘」「地图」「背包」都是 `ui-btn icon-sq interactive-btn`（55×55，内联 SVG `.icon-svg`，1em = 24px，`fill: currentColor`），提示为 `.btn-tooltip.btn-tooltip--right`（出现在按钮右侧，`pointer-events: none`）；本机 `CoreUI0.html:1696-1744`。`.bottom-left` 与三个子项全部用 `v-show`，DOM 结构稳定，可安全插入。
- 点击穿透：CoreUI0 调用了 `core.clickThrough.start()`，`webui-core.js:121-205` 的选择器为 `.unity-interactive, button, input, select, a, [data-interactive]`，`MutationObserver` 监听 body 的 childList / style / class 变化后 100 ms 防抖重报；`pointer-events:none`、隐藏、disabled 的元素不计入。
- JS → C#：页面 `window.parent.postMessage({type, data, sourcePageId:'CoreUI0'})` → `Root.html:423-437` 无条件中继为 vuplex 协议 → `WebUIVm.HandleCallback(string messageType, string jsonData)`（dump.cs:257460，虚方法、全 VM 无重写）。注意 `data` 为 `undefined` 时 Root 直接丢弃，必须带 `data`。HandleCallback 拿不到 pageId，只能靠全局唯一的 messageType 区分。
- C# → JS：`ReduxUISystem.Instance.GetWebUILayer().canvasWebViewPrefab.WebView.ExecuteJavaScript(...)`，进 `document.getElementById('CoreUI0').contentWindow` 调页面全局函数（`PreDisasterSpeed/.../Injector.cs:30-56`）。

### 3.2 商店与购物车
- 灾前 14 个地图点（`Config_MapPoint`，`PointCategory==1`）：家(1)、特价超市(2)、装修公司(3)、二手车行(4)、农贸市场(5)、未知地点(6)、NPC邻居家(7)、卧室(8)、社区便利店(9)、工具店(10)、NPC打工仔家(11)、未知地点(12)、地下室(101)、二楼(102)。家组（`HomeGroup==1`）只有家 / 地下室 / 二楼。
- 售卖家具的标识：`Config_Furniture.FurnitureFunc` 含 **6（商店购买）** 或 **53（建造商店）**（`Config_FurnitureFunc` 表）。特价超市货架、农贸市场展架 / 柜台 / 贩卖机、装修公司家具柜台均命中；NPC 家、未知地点在 `Config_GuidanceFurniture` 里没有任何灾前摆件。
- 购物车家具（`Config_Furniture` 315–319、9299）在 6 个商业地图各摆一辆（`Config_GuidanceFurniture`，`ChapterType==3`）；唯一功能 `FurnitureFunc 1650 整理后备箱`（`FuncType 9 = VehicleTrunkOpen`）。即「购物车」不是独立容器，而是打开**后备箱包**的入口。
- 后备箱包：owner = `VehicleConfig.TrunkOwnerId`（dump.cs:75852）；包 id 随车型切换 `GetTrunkBagId(grade)`：自行车 1021（12×10）、小汽车 1022（12×20）、SUV 1023（12×30），负重均 0（不限重）。`Config_Bag` id 3「购物车」12×8 / 18000 g 存在但是否对应「未购车」状态未证实；作者口径是**买了车才有购物车**。
- 商店页的「购物车」页签 = 后备箱包；另有独立的「预购清单」（虚拟商品，`CHECKOUT` 时付款，只能经官方购买 action 填充）。免费搬进后备箱包的实物不属于预购清单。

### 3.3 物品与容器
- 地上物品：实体 `DropItem`（dump.cs:418681），全量列表 `DropItemManager._dropItems`（418875，私有）；带 `MapConfigId`、`HasItem`、`Item`（ItemData）。存档 `DropItemSaveData` 带 `MapConfigId`，按地图恢复——离图不丢（存档结构已核实，实测只做过家地图）。反汇编（11-19 二进制）进一步确认：`DropItemManager.SaveGame` 遍历全部 `_dropItems` 逐件写入 `MapConfigId`，没有「只存家图」的过滤；`ClearGroundLootItems` 只清 `_groundLootIds` 里的地图散落物，玩家丢在地上的不在其中。
- 掉落函数的场景限制：`DropItemFromBagAt`（418930）反汇编只有空值校验，**没有**游戏模式 / 场景门槛，对任意 owner（含家具容器）的物品都可调用。带门槛的是 `DropAllFromBag`（拒绝 `GameMode` = Guide(1) / Explore(2)，对应背包页「一键丢弃」在序章 / 探索副本隐藏），本 mod 不使用它。
- 容器：运行时统一是 `Furniture` 实体，`Config_Furniture.BagId > 0` 即储物容器；物品挂在 `ItemManager` 下、owner id = `furniture.InstanceId`；`HasSearched` / `IsBagLocked` 只是标志位（`IsBagLocked` 会让 `ItemManager.IsLockedBagOwner` 拒绝搬运）。
- 各商业地图的容器与上锁情况（`Config_GuidanceFurniture`）：特价超市 5 个（巨型冷冻柜（非卖品）带 `IsBagLocked=true`，内含 16 件；一箱啤酒、工具箱×2、纸箱子）；装修公司 27；二手车行 27；农贸市场 41；社区便利店 3；工具店 5。家具店容器里放的是普通物品（例：沙发里是水果硬糖）。
- 地面散落：特价超市 / 装修公司 / 农贸市场各 8–9 个散落点（`GroundLootRefreshInterval=5`，会刷新，故按钮可重复点）；二手车行 / 便利店 / 工具店没有地面散落。

### 3.4 可用的官方函数（dump.cs 行号）
| 用途 | 签名 | 行号 |
|---|---|---|
| 地上 → 指定 owner | `bool DropItemManager.TryPickupItem(long instanceId, long ownerId, out int pickedCount, bool showPopup = true)` | 418981 |
| 容器 → 容器批量搬 | `int ItemManager.TryQuickMoveItems(List<long> itemIds, long fromOwnerId, long toOwnerId, bool silent, bool avoidMold = false)`，返回搬成件数 | 430647 |
| 整容器搬 | `bool ItemManager.TryMoveBagAll(long fromOwnerId, long toOwnerId, bool tipOnUntransferred = true)` | 430264 |
| 列出容器内物品 | `List<ItemData> ItemManager.GetItemDataList(long ownerId)` | 430156 |
| 掉落到指定点 | `bool DropItemManager.DropItemFromBagAt(long itemId, Vector3 centerPos, int mapConfigId, out long newItemId)` | 418930 |
| 批末整包同步 | `void ItemManager.SyncBothBags(long fromOwnerId, long toOwnerId)`（私有） | 430255 |
| 脚边横排补发 | `void DropItemManager.PushGroundDock()`（私有） | 419050 |
| 玩家与地图 | `AgentManager.GetLeadingRole()` / `agentList`（383747）/ `IsHomeMap(int)`（383857）；`BattleShowWorld._mapConfigId`；`GameTimeManager.WorldStateType`（426321，`PreDisaster = 1`） | — |

`TryPickupItem` 内部无距离校验，可隔图隔房间取（`CabinetEverywhere/.../RailGround.cs:223` 生产在役）。IL2CPP interop 下游戏私有成员可直接访问（`world._ItemManager`、`dim._dropItems`、`im.SyncBothBags` 均有先例）。

### 3.5 性能（决定 §8 的存在）
`CabinetEverywhere/.../MoveNotifyCoalescer.cs` 头注释与 `RailGround.cs:207-209` 的实测：
- 每搬 1 件触发一次 `NotifyGlobal(3002/3005)`，同步走 reducer → 活跃背包 UI 整包 JSON 重建：官方「全部存入」500 件 = 5649 ms 单帧冻结。
- 每件地面生成 / 拾取触发一次 `21015 OnGroundDockSync`；玩家本局拖放过物品后 `_groundDockWatching` 永不清零，此后每次都是「全量重扫地面 + 递增 JSON + ≤4 次 WebView 推送」：600 件批量拾取 = 142 s 卡死。
- 掉落每件实例化一个 GameObject，碰撞体注册 2–6 ms/件。
- 结论：**不合并通知就不可能「不卡」**；合并后无感。

### 3.6 家具试用奖励（v1.3，已核实）

- 交互功能 `Config_FurnitureFunc`：`FuncType 2 = DoAction`；`RewardSetId > 0` 表示动作完成时发奖励集；另有 `DailyMax`（每日次数）、`FunCD`（冷却秒数）、`ConditionSetId`（执行条件）、`VisibilityConditionSetId`（按钮可见条件）。
- 奖励去向：反汇编 `ActionManager.TryExecuteFurnitureFuncReward`，两条分支都以 `agentId` 调 `RewardSetManager.ExecuteRewardSet(rewardSetId, ownerId)`；`ExecuteItemReward` 不使用入参 `ownerId`，固定 `GetLeadingRole()` 后 `ItemManager.TryAddItemToBag(主角 InstanceId, …)`。物品不经过家具包、不落地。
- 背包放不下：`ExecuteItemReward` 的失败回调 `<ExecuteItemReward>b__5_0` 调 `DropItemManager.DropItem(cfgId, cnt, …)` 掉在脚边，不丢件。
- 次数与冷却记在家具实体自己的 `FurnitureFuncCDComponent`（`DailyUsageDict` / `CDEndTimeDict`，键 = 功能 id）。官方在 `BaseStateReducer.ExecuteFurnitureFunction`（点击按钮、排队动作时）用 `NotifyInstance` 定向发给被点击的家具（通知 1047 / 1048），所以是**每件家具**每天 `DailyMax` 次。可执行判定在 `ActionManager.IsActionExecutable`：`DailyMax > 0` 且 `DailyUsageDict[funcId] >= DailyMax`，或 `FunCD > 0` 且 `CDEndTimeDict[funcId] > GameTimeManager.GetTotalSeconds()`，即不可用；条件集为 `ConditionSetManager.CheckConditionSet(ConditionSetId, 家具 InstanceId, false)`。
- 商店里的带奖励交互（`Config_GuidanceFurniture` 商业地图 × `Config_FurnitureFunc`，11-12 快照）：装修公司 笔记本样品 1712 → 纸片 + 废塑料（另加信念点 2）、台式电脑 1713 → 电器元件（另加信念点 2）、沙发 1714 → 水果硬糖、飞镖盘 1717 → 可乐，均 `DailyMax = 1`、无条件、无冷却；马桶 1711 只有标签 `TAG_TOILET_TRIED`，装饰画 1715 / 1716 只有生存点 + 信念点；二手车行洗手台 1107 → 纸片，但带标签 `TAG_WASH_42020`。
- 沙发（家具 812）另有容器预置的水果硬糖 ×1（`Config_GuidanceFurniture.ItemIdList`），属于 §3.3 的容器物品，与交互奖励是两颗。

## 4. 方案取舍

### 4.1 UI 落点与通道
| 方案 | 取舍 | 结论 |
|---|---|---|
| 注入 CoreUI0 官方页（page.js；页面请求由 C# 轮询取得） | 沿用 PreDisasterSpeed 的注入骨架，按钮与官方竖排图标按钮同款；依赖官方 `.vertical-tools` 结构（v1.4，原为 `.action-row`）。v1.2：桥不挂 Harmony（原因见 §4.2） | **选**（作者定 Q9） |
| 整页自带（mod 内嵌 HTML 新开 iframe） | 不寄生官方 DOM，但套件 16 个 mod 无一先例，点击穿透、层级、生命周期全要自己踩 | 弃 |
| 挂在选图页（「前往并自动拾取」） | 选图页点前往即关闭，与「进图后点击」不符 | 弃（作者定 Q9） |

### 4.2 卡顿对策（性能）【取舍，v1.2 改写】

| 方案 | 取舍 | 结论 |
|---|---|---|
| A. 给 `LogicAdapter` 五个通知处理器挂 Harmony prefix 的「通知合并窗」 | v1.0 的实现，与 CabinetEverywhere 的 `ItemChangeSignal`、`MoveNotifyCoalescer` 同挂一批方法。2026-11-28 当天启动必崩（`coreclr.dll` 0xc0000005，崩在 `ClassLoader::PropagateCovariantReturnMethodImplSlots`），一份取证报告归因于此处的补丁叠加；**对照启动否定了这一归因**：本 mod 改成零补丁后照样崩，而只移走 TrapPickup、保留本 mod（零补丁版）后不崩 | **弃（作为崩溃修复无效；作为加固保留）** |
| B. 不挂补丁：借用 `DropItemManager._groundDockBatching`，容器走 `TryMoveBagAll`，页面请求靠轮询 | 零补丁，与任何 mod 都不叠加。反汇编确认 `PushGroundDock` 入口 `if (!_groundDockWatching) return; if (_groundDockBatching) return;`，官方脚边批量拾取就是用这个标志压掉逐件同步。代价：逐件的 3002 / 3005 通知照常走（HUD 下无背包页时单项开销小），轮询带来 ≤0.1 s 的点击延迟 | **选** |
| C. 只用官方「批末一次同步」的 `TryMoveBagAll`，不碰批量标志 | 地上拾取与掉落仍逐件触发脚边全量重扫 | 弃 |

### 4.3 执行路径
| 方案 | 取舍 | 结论 |
|---|---|---|
| 直接编排官方数据层函数（`TryPickupItem` / `TryQuickMoveItems` / `DropItemFromBagAt`） | 瞬时、无走位、无动作耗时；全在主线程一帧内完成 | **选**（作者定 Q4） |
| 模拟官方动作（角色走位 + 拾取 / 搜索动作） | 保真但非瞬时，等于排队系统 | 弃（作者定 Q4） |
| 走官方 notify handler（`OnRequestPickAll` 等） | 容器没有全图入口；逐件通知；带官方弹窗 | 弃 |
| 试用奖励直接调官方发奖函数 `RewardSetManager.ExecuteRewardSet`（v1.3） | 瞬时、不走位；只发奖励集，不执行动作本身（那 30 游戏分钟）。判定对齐 `IsActionExecutable`，次数按家具实例记 | **选**（作者指示解决） |

## 5. 可用范围判定（作者定 Q7 / Q10）

按钮可用 ⇔ 以下三条同时成立：
1. **灾前**：`world._GameTimeManager.WorldStateType == PreDisaster(1)`。
2. **不在家**：`!am.IsHomeMap(curMap) && curMap != 8`（8 = 卧室，不在家组但属于家）。【取舍：卧室按地图 id 特判】
3. **在商店**（结构判定，作者定 Q16）：当前地图存在 `Furniture` 实体，其 `Config_Furniture.FurnitureFunc` 含 6 或 53。

`curMap` 取 `BattleShowWorld.Instance._mapConfigId`（`ShrinkDrop.cs:242` 先例）。

- 家里、NPC 家、未知地点、灾后：按钮隐藏。
- 购物车可用 ⇔ `VehicleConfig.HasVehicle()`；可用时购物车 owner = `VehicleConfig.TrunkOwnerId`，否则跳过去向链中的购物车一步（作者定 Q11）。

## 6. 拾取对象（作者定 Q1 / Q2 / Q5）

**纳入**
- 地上：`dim._dropItems` 中 `MapConfigId == curMap && HasItem` 的全部 `DropItem`。
- 容器：`am.agentList` 中 `MapConfigId == curMap` 且 `Config_Furniture.BagId > 0` 的 `Furniture`，取其 `GetItemDataList(InstanceId)` 里的全部物品。不区分是否上锁、是否搜查过；上锁容器在搬运期间临时 `IsBagLocked = false`，`finally` 恢复原值。【取舍：锁标志的临时清除方式】
- 家具试用奖励（v1.3）：当前地图 `Furniture` 的 `Config_Furniture.FurnitureFunc` 里，同时满足以下五条的功能。【取舍：结构判定，不写死功能 id】
  1. `FuncType == 2`（DoAction）且 `RewardSetId > 0`；
  2. 奖励集含物品：`ItemChange` / `ItemPackage` 非空，或 `RandomGroupId > 0`；
  3. 奖励集除物品与属性点（`AttriKeyChange` / `AttriValueChange` / `SurvivalPoint` / `BeliefPoint`）外，其余字段全空；
  4. `ConditionSetId` 与 `VisibilityConditionSetId` 为 0，或 `ConditionSetManager.CheckConditionSet(id, 家具 InstanceId, false)` 为真；
  5. 每日次数与冷却未用完（与 `IsActionExecutable` 同判定，见 §3.6）。

**排除**
- 需要花钱的东西：`ShopComponent` / 预购清单里的商品、待售车辆——它们不是容器里的实物，本 mod 的枚举路径根本碰不到。
- 家具本身、其他地图的地面物品与容器、玩家背包和购物车里已有的物品。
- 非「柜子/家具容器」语义的特殊家具（染料桶、材料堆、工具台、载具展示件）：沿用 `CabinetCatalog.cs:104-110` 的家具级排除名单 `NonStorageFurnitureIds`。【取舍：照搬该名单，防止把功能槽里的物品当战利品搬走】
- 不满足 §6 试用奖励五条的交互：没有物品的（马桶 1711、装饰画 1715 / 1716），或带物品以外效果的（二手车行洗手台 1107，带剧情标签 `TAG_WASH_42020`）。

## 7. 去向与执行算法（作者定 Q3 / Q6 / Q11）

去向优先级：**背包 → 购物车（仅已购车）→ 脚下**。除「无法移动」的物品外不留剩余。

记号：`bag` = `am.GetLeadingRole().InstanceId`（与 `State_Data_Player.PlayerId` 对照，§13 校准点 C1）；`trunk` = 已购车时的 `VehicleConfig.TrunkOwnerId`，否则 0；`pos` = 主角 transform 位置；「件」= 一个 `ItemData` 实例（堆叠算 1 件）。

```
扫描（点击时，轻量，只数数）
  drops = 地上物品快照；boxes = 有物品的容器快照；rewards = 可领取的试用奖励快照（v1.3）
  三者皆空 → 提示「没有可拾取的物品」，不弹确认
  否则 → 弹确认框

执行（确认后，重新扫描一次；全程置官方批量标志，见 §8）
  0) 试用奖励（v1.3，排在最前，此时背包最空）：逐个
       ExecuteRewardSet(功能.RewardSetId, bag, 1, 1, 1, 1, false, false, 0, false, null)
       gained = 背包件数前后差（读不到就按奖励集的物品条数计）→ bag += gained
       dropped += 物品条数 − gained（背包放不下的由官方兜底掉在脚边）
       家具的 FurnitureFuncCDComponent：DailyMax > 0 时 UpdateDailyUsage(funcId)，FunCD > 0 时 UpdateCD(funcId)
       发放抛异常 → 不记次数，跳到下一个
  1) 地上：逐件 TryPickupItem(drop.InstanceId, bag, out n, showPopup:false)
       成功 → pickedBag++ 并继续
       失败且 trunk != 0 → 试 TryPickupItem(…, trunk, …)（§13 校准点 C4）
       仍失败 → left++（物品原地留在地上，不额外搬到脚下）
  2) 容器：逐个
       locked = f.IsBagLocked；若 locked 则先置 false
       try：
         ids = GetItemDataList(f.InstanceId) 的全部 InstanceId
         TryQuickMoveItems(ids, f.InstanceId, bag, silent:true, avoidMold:false)
         rest = 重新读 GetItemDataList(f.InstanceId)
         若 trunk != 0 且 rest 非空 → TryQuickMoveItems(rest, f.InstanceId, trunk, …)；再读 rest
         rest 逐件 DropItemFromBagAt(id, pos, curMap, out _) → 成功 dropped++，失败 stuck++
       finally：若 locked 则恢复 IsBagLocked = true
  3) 出窗（补发同步），记耗时，推结果
```

规则：
- 先试用奖励，再地上，后容器；容器之间按 `agentList` 顺序。
- 代领的奖励只发奖励集，不执行动作本身；背包放不下掉在脚边的那部分不在本次快照里，本次不会再捡，再点一次可拾。
- 堆叠能否拆分跟随官方搬运函数的行为，本 mod 不自行拆堆。
- 被官方搬运函数拒绝的物品（装不下、类别不符等）不留在容器：容器余量继续走「购物车 → 掉脚下」，对齐作者「拿不下就掉脚下」。「无法移动」仅指掉落调用也失败（返回 false / 抛异常）的物品：**留在原处**（容器里或地上），计入 `stuck`。绝不绕过官方拒绝强行生成地面物品——万一某场景的存档不保留地面物品，那等于静默丢物品。（2026-11-28 终审裁定：原文字「搬运函数拒绝的物品留在原处」与本节伪代码冲突，以伪代码和作者意向为准。）
- 主角位置取不到（transform 未就绪）时整次不执行，按 `unavailable` 处理，不向 (0,0,0) 掉落。
- 地上物品背包装不下、又没有可用购物车时**留在原地**。【取舍：不把它们搬到脚下——已经在地上，搬动只增加掉落开销】
- 购物车不可用（未购车）时去向链退化为 背包 → 脚下，确认框文案随之变化（§9）。
- 降级预案（作者定 Q14）：若实机校准发现免费搬进购物车的物品在结账时被算钱，改为跳过购物车直接掉脚下（把 `trunk` 恒置 0 即可）。
- 执行为同步、单帧；执行期间忽略新的拾取请求（`busy` 标志）。所有游戏调用逐个 `try/catch`，任何单件失败只计数不中断。

结果计数：`pickedBag`、`pickedTrunk`、`dropped`（掉脚下）、`left`（留在地上）、`stuck`（无法移动）、耗时 ms。

## 8. 卡顿对策：借用官方批量标志（对应 §4.2 方案 B）【取舍】

- **批量标志**（`BatchGuard.cs`）：搬运开始时记下 `DropItemManager._groundDockBatching` 原值并置 `true`；`finally` 里恢复原值，再调一次 `PushGroundDock()`（它自己会按「是否在监听」决定推不推）。整批期间每件地面生成 / 拾取触发的脚边全量重扫被这个官方标志挡住，批末只补推一次。
- **容器搬运**：先 `ItemManager.TryMoveBagAll(from, to, false)`（官方整包搬运：逐件搬数据、批末只发一次整包同步）；按容器内余量计算搬成件数；一件没动时退回 `TryQuickMoveItems(ids, from, to, true, false)` 逐件尝试。
- **地上拾取与掉落**：仍是逐件官方调用，3002 / 3005 通知逐件走，不拦截。
- **不挂任何 Harmony 补丁**。以后若要新增补丁，必须先核对套件内其他 mod 的挂点，同一方法上不再叠第三个。
- **进度条的追加条件**（作者定 Q4b）：实机记录每次执行耗时（`[PdlLoot] 完成 … 耗时=`）；若出现可感知卡顿，再加「分帧搬运 + 进度条」。v1 不做。

## 9. UI 与交互（作者定 Q6 / Q9 / Q15）

全部元素注入 CoreUI0 iframe 内，视觉沿用 CoreUI0 官方按钮类与设计语言。实现 page.js 的视觉部分前先走 `ui-ux-pro-max`（作者全局约定），以其结论为准，按钮使用官方竖排图标按钮同款的 `ui-btn icon-sq interactive-btn` 类（v1.4；v1.0–v1.3 为与「完成准备」同款的 `ui-btn text-btn interactive-btn`）。

- **按钮**：图标方块按钮（v1.4，作者指示换位置并图标化）：`ui-btn icon-sq interactive-btn`，内联 Material Icons `move_to_inbox`（托盘 + 下箭头，取自官方仓库原文），`aria-label="一键拾取"`；包在 `.tooltip-wrapper` 里，插在 `.bottom-left > .vertical-tools` 的最上方——「查看囤货备忘」之上，与它同列同款（55×55、间距 15px）。默认隐藏，C# 推 `on` 时显示。悬停 tooltip（官方 `btn-tooltip btn-tooltip--right`，出现在按钮右侧）：「拾取本商店地上和容器中的全部免费物品，并领取家具试用奖励」。规划模式（`.bottom-left` 被官方隐藏）下自然不可见。
- **点击**：页面写下 scan 请求（`window.__pdlReq`），C# 最迟 0.1 s 内轮询到 → 扫描 → 回 `__pdlAsk`（弹确认）或 `__pdlToast`（没有可拾取的物品）。
- **确认框**：居中卡片 + 全屏半透明遮罩；遮罩带 `data-interactive`（进入点击穿透矩形，点击不会漏到游戏世界），点遮罩 = 取消。正文两段文案：
  - 有购物车：「将拾取本商店内地上和所有容器中的物品（不含需要花钱的商品）。背包和购物车都放不下的，会掉在脚下。」
  - 无购物车：「将拾取本商店内地上和所有容器中的物品（不含需要花钱的商品）。背包装不下的，会掉在脚下。」
  - 有可领取的试用奖励（v1.3）：以上两句在「物品」后插入「，并领取家具试用奖励」。
  - 按钮：「确认拾取」（页面写下 run 请求）/「取消」。确认框期间游戏不暂停；只响应鼠标点击，不处理键盘（避开游戏与倍速条热键）。
- **执行中**：按钮置灰；完成后恢复。
- **结果提示**：顶部居中 toast，3 秒自动消失，不拦截点击。主句「拾取 N 件，掉落 M 件」（N = pickedBag + pickedTrunk，M = dropped）；`left`、`stuck` 非零时追加「，留在地上 K 件」「，X 件无法移动」；N 与 M 都为 0 时主句改为「背包已满，物品留在原地」。
- **可重复点击**：地面散落会刷新，每次点击都是一次完整的「扫描 → 确认 → 执行」。

## 10. JS ↔ C# 契约

页面 → C#（v1.2：轮询，不走 postMessage，不挂 `HandleCallback`）：页面把请求写进 `window.__pdlReq`，取值 `'scan'` 或 `'run'`；C# 每 0.1 s 执行一次轮询脚本，取走并清空，返回 1 = scan、2 = run、0 = 无。

C# → JS（`ExecuteJavaScript` 进 CoreUI0 iframe 调页面全局函数）：

| 函数 | 参数 |
|---|---|
| `window.__pdlState({on:boolean, diag:string})` | 按钮显隐；签名变化才推；`diag` 为判定明细，存到 `window.__pdlDiagText` 供调试口读取 |
| `window.__pdlAsk({ground:int, box:int, reward:int, trunk:boolean})` | 弹确认框（`ground` / `box` 仅备用，v1 文案不展示数量；`trunk` 决定去向文案；`reward > 0` 时正文多一句「并领取家具试用奖励」，v1.3） |
| `window.__pdlResult({bag, trunk, dropped, left, stuck, ms})` | 关确认框、恢复按钮、出 toast |
| `window.__pdlToast({text:string})` | 单条提示 |

页面守卫：`window.__pdlInstalled`；iframe 被游戏重建后标记消失，C# 2 秒巡检自动重装（`Injector.cs` 同款骨架）。安装回执返回 2（本轮新装）时重置状态签名，下一拍强制重推 `__pdlState`；page.js 记住最近一次 `on`，挂载成功时立即套用——保证页面重建后按钮自动回来。请求的执行在 `PdlTicker.Update`（主线程、不在 WebView 回调栈内）；轮询回调只负责入队。【取舍：v1.2 弃用 Harmony 桥，原因见 §4.2】

## 11. 工程结构与配置

新仓 `E:\Game\Mod\survivallog-mods\PreDisasterLoot\`，以 PreDisasterSpeed 仓为底本复制改名。

| 文件 | 职责 |
|---|---|
| `SurvivalLog.PreDisasterLoot/PreDisasterLootPlugin.cs` | `BepInPlugin`；cfg 绑定；`PatchAll`；2 秒巡检 ticker（含 `Update()` 执行队列）；`WelcomeTip.Install(Log)` |
| 注入 | `Injector.cs` | 取 WebView；page.js 幂等安装；每 0.1 s 轮询页面请求；可用状态推送（带判定明细）；结果 / 提示推送 |
| `BatchGuard.cs` | 搬运期间借用官方批量标志，批末恢复并补推一次（v1.2） |
| `LootContext.cs` | §5 判定 + 玩家 / 地图 / 购物车上下文；按地图缓存「是否商店」 |
| `LootScanner.cs` | 地上物品、容器与可领取试用奖励的快照、计数 |
| `LootReward.cs` | v1.3：试用奖励能否代领的判定（`Collect`）与领取（`Take`，发奖励集并记次数） |
| `LootEngine.cs` | §7 执行与计数 |
| `page.js`（EmbeddedResource） | §9 按钮 / 确认框 / toast 与 §10 契约 |
| `modcenter.json` | mcSpec 2，`groups: []`，仅启停（作者定 Q18） |
| `DESIGN.md` / `CHANGELOG.md` / `VERIFY.md` | 套件惯例三件套 |
| 仓根 `README.md` / `ReleaseREADME.md` / `release.ps1` / `LICENSE` / `.gitignore` / `ModShared/WelcomeTip.cs` | 底本照搬（WelcomeTip 镜像须与 `suite/ModShared` 逐字节一致） |

- 标识：`Guid = com.local.survivallog.predisasterloot`，`Name = PreDisasterLoot`，中文名「灾前一键拾取」，`Version = 1.0.0`（csproj 与 Plugin 常量同字面，作者定义）。
- cfg：`General.Enabled`（默认 true，ModCenter 启停位，语义同 PreDisasterSpeed：关闭 = 不注入不执行）、`Debug.Verbose`（默认 false，打印扫描明细 / 耗时）。
- 行数上限按作者全局约定：单个文件 ≤ 500 行，辅助文件 ≤ 300 行。
- 不写测试夹具（作者全局约定）；验证见 §12。
- 首版只走独立仓 `release.ps1`，**不做套件登记**（作者定 Q13）；稳定后再登记，位置：`suite/tools/get_mod_versions.ps1:11`（名单单源）、`suite/version.json` pins、`suite/installer/installer.iss`（4 处）、`suite/README.md`、`suite/docs/00-目录说明.md`、`suite/tools/install_notes.tpl.txt`、`suite/CHANGELOG.md`、`suite/tools/gamekb/moddeps.json`（§16）。
- `release.ps1` 的 gamekb 戳取「日期_数字」命名的最新快照，当前会落 `2026-11-12_26615062`；发版前若已同步 gamekb 则自动更新，不用手改。
- 建远程仓、commit、发版均等作者指示。

## 12. 验证

1. 构建：`E:/Game/Mod/survivallog-mods/sdk/dotnet/dotnet.exe build <工程目录> -c Release`，判退出码（禁管道）。
2. 部署：游戏关闭时把 dll 拷到 `<游戏>\BepInEx\plugins\`；`powershell Start-Process 'steam://rungameid/4164790'` 启动。
3. 实机清单（写入 `VERIFY.md`，作者执行）：
   - 家里 / 卧室 / 地下室：按钮不出现。进特价超市：约 2 秒内出现，位置在左侧竖排图标列最上方（「查看囤货备忘」之上），与官方图标按钮同列同款，悬停出右侧 tooltip（v1.4）。
   - 无可拾取物品时点击：只出「没有可拾取的物品」。有物品时点击：弹确认，文案按有无购物车正确切换；点遮罩 / 取消不执行。
   - 确认后：地上与容器物品进背包；背包满后进购物车（已购车）；再满的掉在脚下。开背包 / 购物车页核对数量，容器与地面清空。
   - 巨型冷冻柜（非卖品）内 16 件被取走，重新打开仍显示上锁外观（锁标志已恢复）。
   - 装修公司（v1.3）：确认后水果硬糖、可乐、纸片、废塑料、电器元件进背包，提示件数相符；当天再点不再出现，手动对飞镖盘「试玩」提示今日次数已用；马桶、装饰画、二手车行洗手台不被代领。背包塞满后领取，奖励掉在脚边。
   - 货架、家具柜台商品与待售车辆完全不受影响；商店结账金额与拾取前一致（§13 C3）。
   - 离图再进：脚下掉落物仍在。存档 → 读档：背包、购物车、地面、容器状态一致，无丢失无重复。
   - 感知不到卡顿；日志有首窗耗时与吞通知计数。
   - 开 `Debug.Verbose` 后，扫描摘要（地图 id、是否商店、地上件数、容器数与名称、上锁容器数）与 §3.2 / §3.3 的表数据一致——表数据基线是 11-12，以此复核本机版本。
   - 连点 / 执行中再点：不重入。
   - `General.Enabled = false` 重启：按钮不出现，行为与原版一致。
   - 与 CabinetEverywhere、PreDisasterSpeed、BackpackExpand 同装：各自功能正常。
4. 游戏更新后：`node suite/tools/gamekb/modcompat_check.js <gamekb>`（登记 moddeps 之后）。

## 13. 实机校准点（dump 无方法体，须实机确认）

| 编号 | 待确认 | 若不成立的处理 |
|---|---|---|
| C1 | 背包 owner = `GetLeadingRole().InstanceId`（与 `State_Data_Player.PlayerId` 对照打日志） | 改用 `State_Data_Player.PlayerId` |
| C2 | 未购车时商店里没有可用购物车（`HasVehicle() == false` 即跳过购物车符合实际） | 按 `State_Data_Item.BagCache[TrunkOwnerId]` 的现值判定；已购车时后备箱内容全局存档（`SaveChildData.VehicleTrunkItems`），离图保留 |
| C3 | 免费搬进购物车的实物在结账时不被算钱 | 启用作者定 Q14 降级：`trunk` 恒 0 |
| C4 | 已由反汇编落实（11-19 二进制）：`TryPickupItem` 的 owner 校验明确放行 `VehicleConfig.TrunkOwnerId` 与门口袋 owner | 实机若仍异常：地上物品不进购物车，装不下即留在地上 |
| C5 | 已由反汇编落实（11-19 二进制）：`TryQuickMoveItems` 逐个 id 调 `TryQuickMoveItem`，返回成功的 id 数，不存在整批拒绝 | 无需备用路径；余量一律以重新读取的容器内容为准 |
| C6 | 已由反汇编落实（11-19 二进制）：`showPopup:false` 时 `TryPickupItem` 内两处获得飘字均跳过（`TryAddItemToBag` 内部未查，实机留意） | 仅记录；若刷屏再找官方开关 |
| C7 | `DropItemFromBagAt` 在本机版本对容器内物品（owner 为家具）可直接掉落（11-19 反汇编无场景门槛）。注意其内部顺序是先移除、后生成，后一步失败时物品已离开容器 | 调用失败的物品留在原容器并计入 `stuck`（§7），不强制生成；mod 记录调用名与物品 id，不自行补救 |

## 14. 风险与降级

| 风险 | 处置 |
|---|---|
| 游戏更新改了 `.vertical-tools` 结构 | 挂载兜底链 `.vertical-tools` → `.bottom-left` 开头；都找不到则按钮不出现，日志一次性 warning（v1.4） |
| 批量标志读写失败 | 不置位即等同不合并（功能不变、可能变慢），恢复放在 `finally` |
| 执行中抛异常 | 整体 `try/finally` 保证出窗与恢复锁标志；结果按已发生的计数推送 |
| 官方 VM 收到未知 messageType | PreDisasterSpeed 的 `PDS_SPEED` 生产在役，原方法内官方丢弃未绑定事件 |
| 与套件内其他 mod 的补丁叠加 | 本 mod 不挂任何 Harmony 补丁，没有叠加面（v1.2 加固）。2026-11-28 的启动崩溃经对照确认由 TrapPickup 触发，与本 mod 的补丁无关 |
| 按钮状态滞后 | 2 秒巡检推状态，进店后最多 2 秒出现；执行前会重新判定 §5，不在商店则回提示不执行 |
| 表数据基线滞后（快照 11-12，本机 11-26 更新） | 不依赖具体物品 / 容器清单，判定全是运行时结构判定；实机扫描日志复核（§12）；作者可随时跑 `gamekb_sync.ps1` 更新基线 |
| 商店地面物品在本机版本不持久（尚未实机确认） | §12 的离图再进 / 存读档核对项；不通过则上报作者，不自行改去向 |

## 15. 留给实现者

- page.js 的具体样式（在 §9 约束与 `ui-ux-pro-max` 结论之内）。
- 扫描与执行的代码组织、日志格式（前缀建议 `[PdlLoot]`）。
- `List<long>` 的 interop 构造方式（参照 `RailCommands.cs:297` 的 `batch`）。
- §13 校准点的具体试探顺序。

## 16. 依赖清单（登记套件时写入 moddeps.json）

本 mod 不使用 Harmony，无补丁依赖。

存在性核对：
- `DropItemManager`：`_dropItems`、`_groundDockBatching`、`TryPickupItem`(4 参)、`DropItemFromBagAt`(4 参)、`PushGroundDock`
- `ItemManager`：`GetItemDataList`、`TryMoveBagAll`、`TryQuickMoveItems`
- `AgentManager`：`agentList`、`GetLeadingRole`、`GetHomeMapId`、`IsHomeMap`；`AgentTools.GetAgentComponent<UserComponent>` → `UserComponent.MapConfigId`
- `BattleLogicWorld`：`_AgentManager`、`_ItemManager`、`_DropItemManager`、`_GameTimeManager`
- `BattleShowWorld._mapConfigId`；`GameTimeManager.WorldStateType`；Redux `State_Data_Player.{PlayerId, MapConfigId}`
- `Furniture`：`InstanceId`、`AgentConfigId`、`MapConfigId`、`IsBagLocked`、`IsShow`
- `Config_Furniture`：`BagId`、`FurnitureFunc`；`Config_FurnitureFunc` 行 6 / 53
- v1.3 试用奖励：`RewardSetManager.ExecuteRewardSet`（11 参）；`ConditionSetManager.CheckConditionSet`；`GameTimeManager.GetTotalSeconds`；`BattleLogicWorld._ConditionSetManager`、`_RewardSetManager`；`AgentTools.GetAgentComponent<FurnitureFuncCDComponent>` 与其 `GetDailyUsageDict` / `GetCDDict` / `UpdateDailyUsage` / `UpdateCD`；`ConfigManager.Get_Config_FurnitureFunc` / `Get_Config_RewardSet`；`Config_FurnitureFunc.{FuncType, RewardSetId, ConditionSetId, VisibilityConditionSetId, DailyMax, FunCD, BtnName_Local}`；`Config_RewardSet` 的物品字段与副作用字段
- `VehicleConfig`：`HasVehicle`、`TrunkOwnerId`、`GetTrunkBagId`
- WebUI：`CoreUI0` 页 `.bottom-left > .vertical-tools`（v1.4，原为 `.action-row`）、`.icon-svg`、`.btn-tooltip--right`；`webui-core.js` clickThrough 选择器

---

## 附录 A 决策记录（2026-11-27 逐项确认）

| 议题 | 结论 |
|---|---|
| 归属 | 新建独立 mod；先独立发版，稳定后再登记套件 |
| 命名 | `PreDisasterLoot` /「灾前一键拾取」/ `com.local.survivallog.predisasterloot`，v1.0.0 |
| 按钮位置 | 灾前 HUD（CoreUI0）左下，与「完成准备 / 回家」同排；不做快捷键 |
| 可用范围 | 仅灾前、仅商店地图（结构判定）；家里不可用 |
| 拾取对象 | 地上散落物 + 所有家具容器内物品；忽略开锁 / 搜查 / 开箱交互（含带锁定标记的巨型冷冻柜（非卖品）） |
| 排除 | 需要花钱的东西（货架商品、家具柜台商品、待售车辆等）；家具本身 |
| 过滤 | 全拿，不提供过滤 |
| 去向 | 背包 → 购物车（已购车才有）→ 掉脚下；不存在剩余 |
| 耗时 | 瞬时完成；出现可感知卡顿再加进度条 |
| 确认与反馈 | 要二次确认；完成后提示「拾取 N 件，掉落 M 件」 |
| 配置页 | ModCenter 仅启停 |
| 结算风险 | 若免费物品进购物车后被结账算钱，改为不进购物车直接掉脚下 |
| 试用奖励（2026-11-28 追加） | 家具交互给的物品一并领取；只发奖励集、不执行动作；带花钱 / 标签 / 剧情 / 解锁等副作用的不领；次数按家具实例记，与手动交互共用 |
| 按钮位置（2026-11-28 追加） | 改为官方同款图标方块按钮，放到左侧竖排图标列最上方（「查看囤货备忘」之上），不再与「完成准备 / 回家」同排 |

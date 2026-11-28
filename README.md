# 灾前一键拾取 PreDisasterLoot（Survival Log MOD）

> 作者 Night · 抖音 166660371 · 免费分享 · 不改存档 / 不改游戏文件
> 版本以本仓 csproj 为准；适配游戏版本以仓库兼容说明为准。

## 一、这是干什么的

灾前逛商店时，地上散落的和柜子、家具容器里的物品要一件件走近、开交互、逐个取。本 mod 在灾前界面左下加一个「一键拾取」按钮，点一下、确认一次，整个商店里的免费物品一次收完。

## 二、功能清单

- 进入灾前任意商店（特价超市、农贸市场、装修公司、二手车行、社区便利店、工具店）后，HUD 左下竖排图标列的最上方出现「一键拾取」图标按钮（在「查看囤货备忘」上方），与官方图标按钮同款，悬停显示说明
- 点击后弹确认框，确认即瞬时完成：先把物品收进背包，背包装不下的进购物车（需已购车），再放不下的掉在脚下
- 地上散落和所有容器里的物品都会收走，不用开箱、不用走近，不受上锁和搜查状态影响
- 家具的试用奖励一并领取：装修公司沙发「休息一会」的水果硬糖、飞镖盘「试玩」的可乐、笔记本电脑「试用」的材料，不用再逐个交互；每件家具每天一次
- 需要花钱的商品不在范围内：货架、家具柜台、待售车辆原样不动，商店价格和结账不受影响
- 完成后一条提示「拾取 N 件，掉落 M 件」；地面散落刷新后可以再点

## 三、安全与还原

- 不改存档 / 不改游戏文件 / 删 dll 即还原
- 工作方式：只调用游戏自己的拾取、搬运、掉落接口——不修改任何游戏文件，也不写存档字段
- 只在灾前阶段的商店地图生效；家里、灾后、NPC 家和未知地点不显示按钮
- 关闭总开关（General.Enabled）后，下次启动游戏完全还原

## 四、安装与卸载

**前置**：Steam 正版《生存日志》（AppID 4164790）+ BepInEx 6（IL2CPP）注入链（套件基座）。
- 把 `SurvivalLog.PreDisasterLoot.dll` 放进 `<游戏目录>\BepInEx\plugins\`，重启游戏。

**卸载** = 删掉该 dll，存档不受影响。游戏更新后失效属正常，等适配新版即可；本 mod 不改任何游戏文件。

## 五、配置说明

配置文件：`BepInEx\config\com.local.survivallog.predisasterloot.cfg`。总开关为重启级；也可以在「MOD 管理中心」的「灾前一键拾取」页启停。用记事本可改。

| 节.键 | 默认 | 说明（人话） |
|---|---|---|
| General.Enabled | true | 总开关（关闭=不注入不执行；对已在档对局下次启动生效）。 |
| Debug.Verbose | false | 扫描与执行明细日志（排查问题用，平时保持关闭）。 |

## 六、English

**Pre-Disaster Loot** — Adds a one-click "Loot All" button to the pre-disaster HUD that gathers every free item lying on the ground or stored in containers across the current shop map.

**Features**
- The button appears in the pre-disaster HUD (at the top of the bottom-left icon column, above the stockpile memo button, same style as the official icon buttons; hover for a description) while you are inside any pre-disaster shop
- Click, confirm, done in an instant: items go into the backpack first, overflow into the shopping cart (requires owning a vehicle), and whatever still does not fit is dropped at your feet
- Ground items and the contents of every container are collected without walking or opening anything; lock and search states are ignored
- Furniture trial rewards are claimed as well (rest on the sofa, play darts, try the laptop / PC at the furniture store) without doing each interaction; once per furniture per day
- Anything that costs money is out of scope: shelf goods, counter goods and vehicles for sale are untouched, and checkout totals do not change
- A short toast reports "Picked N, dropped M"; the button can be used again once ground loot refreshes

**Requirements / Install / Uninstall**
Survival Log (Steam AppID 4164790) + BepInEx 6 IL2CPP. Drop `SurvivalLog.PreDisasterLoot.dll` into `BepInEx\plugins\` and restart the game. Uninstall = delete the DLL; saves are not affected.

**Configuration**
Config file: `BepInEx\config\com.local.survivallog.predisasterloot.cfg`. Master switch (takes effect on the next launch) and a verbose logging toggle.

**Credits**
By Night (Douyin 166660371). Free for personal use. Do NOT re-upload or redistribute anywhere without permission.

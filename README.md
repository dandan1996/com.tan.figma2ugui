# Tan Figma2UGUI

把 Figma 节点树**直接拼成 UGUI 场景**：拉 spec + 切图 → 按模块装配画布 → 烘焙按钮 → 循环滑动列表。

适用：拿设计稿（Figma）出真 UI 预制体，而不是贴整屏图。文本、按钮、列表都是可交互的原生 UGUI 节点。

---

## 安装

`Packages/manifest.json` 任选一种：

```jsonc
// 1) git（推荐，用 tag 锁版本）
"com.tan.figma2ugui": "https://github.com/dandan1996/com.tan.figma2ugui.git#v0.2.0"

// 2) 本地路径（开发期；相对 Packages/ 目录）
"com.tan.figma2ugui": "file:../_pkg/com.tan.figma2ugui"

// 3) 直接拷进 Packages/ 当内嵌包
//    Packages/com.tan.figma2ugui/
```

依赖（自动一起装）：`com.unity.nuget.newtonsoft-json`、`com.unity.textmeshpro`、`com.unity.ugui`。

新工程还要做两件事：

1. `Window > TextMeshPro > Import TMP Essential Resources`
2. 准备一份中文字体（SDF），路径写进配置的 `fonts.main`

---

## 5 步上手

```bash
# 1. 拷出 Node 工具（包内 Tools~ 下的脚本不会被 Unity 导入，需手动拷到工程根）
cp -r Packages/com.tan.figma2ugui/Tools~/FigmaSync  Tools/FigmaSync

# 2. 填 token（只需 file_content:read 权限）
#    Tools/FigmaSync/figma.config.json -> { "token": "figd_xxx" }

# 3. 拉一份画板的 spec + 切图
node Tools/FigmaSync/figma-fetch.mjs --file <fileKey> --node <nodeId> --name Lobby
#    -> Assets/UI/FigmaGen/Lobby/Lobby.spec.json + Art/*.png
```

4. 生成配置模板：菜单 `Tools/Figma/配置/导出当前配置为 JSON 模板`
   → 得到 `Assets/UI/FigmaGen/FigmaImportConfig.json`，把 `specs.lobby`、`groups.modules` 等指到你自己的节点 id
5. 菜单 `Tools/Figma/直接拼到当前场景` → 画布 + 全部节点生成完毕，自动存盘

> 需要的画布形态：**WorldSpace**（本工具按 z 深度做弧线列表；ScreenSpace 也能拼，但列表的透视效果会失效）。

---

## 菜单

| 菜单 | 作用 |
|---|---|
| `Tools/Figma/直接拼到当前场景 (Lobby)` | 按配置拼装 + 存盘 |
| `Tools/Figma/校验场景坐标` | 把场景节点位置和 spec 比一遍，输出偏差报告 |
| `Tools/Figma/配置/重新加载 FigmaImportConfig.json` | 改完 JSON 立刻生效，不用重开工程 |
| `Tools/Figma/配置/导出当前配置为 JSON 模板` | 把内置默认值写成 JSON |

## 配置字段（`FigmaImportConfig.json`）

| 段 | 内容 |
|---|---|
| `specs` | 各状态 spec 的路径（lobby / checklist / confirm / rightEmpty / rightPurchase / download / insets） |
| `scene` | 场景路径、画布名、基准分辨率、画布 z、相机 fov |
| `fonts` | 主字体 + 动态 fallback |
| `assets` | 勾叉图标、灰态价格条/元豆、手柄指导切图目录 |
| `baked` | 烘焙表：按钮 / 双态按钮 / 图标底 / 序号圈 / 装饰矢量 / 结果图标（`figmaId → 资源路径`） |
| `groups` | 模块分组（`modules[].ids` 是画板根级 figmaId 列表）+ 各状态节点 id |
| `lists` | 票区列表（`products[]`：卡片/价格/角色节点 + 初始个数）、游戏列表（模板 + 9 个布局参数 + demo 数据） |

改完 JSON 点一次「重新加载」即可，**不需要域重载**。

## 运行期组件

| 组件 | 说明 |
|---|---|
| `Tan.UI.FixedItemSnapScroll` | 有界定宽滑动列表：松手吸附到整卡、速度阻尼、`SetCount/GetItem/SnapTo` |
| `Tan.UI.LoopingItemCarousel` | 首尾相连的循环列表：z 深度模拟弧线、拖动/吸附、点击居中、左右箭头 |
| `Tan.UI.TicketItemView` | 票卡数据绑定（图标/角标/标题/标签/价格/是否可买） |
| `Tan.UI.TicketPriceTag` | 价格 + 元豆组合居中，自动切换可用/灰态美术 |
| `Tan.UI.GameItemView` | 游戏卡数据绑定（图标/名称/有更新角标/选中框） |

## 已知约束

- Figma 的 `rotation` 是**相对父级**的弧度，切图 `/v1/images` 导出的是**已旋转并按 bbox 裁切**的位图 —— 这两点是整条管线最容易踩的地方，详见 `Tools~/FigmaSync/PORTING.md` 的 13 条踩坑。
- 纯色圆角一律走 `FigmaRoundedSprite` 九宫；`cornerRadius` 会按短边一半收敛（Figma 用 999 表示全圆角）。
- 明显是整体的元素（按钮、角标、勾叉）按「整颗烘焙」处理：从 Figma 节点直出图，**不允许截整屏图**。

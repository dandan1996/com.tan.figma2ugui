# Changelog

## 0.2.0 — 2026-12-02

### 新增
- `Tan.UI.FigmaNavTabGroup`（Runtime）：竖排游戏标签组，点击切换时**整组显隐**高亮底板（无位移动画），支持禁用项（不挂 Button、永远按未选中显示）、选中/未选中文字色、`UnityEvent<int> onChanged`
- `FigmaSceneConfig.NavCfg`：新增 `nav` 配置段（`module` / `slotWidth` / `slotHeight` / `originX,Y` / `defaultIndex` / `selectedColor` / `normalColor` / `tabs[]`），留空 = 不做导航，老配置不受影响
- `FigmaSceneAssembler.BuildNav`：拼装时把平链的导航图重排成 `NavTabs/Tab_i/{Highlight, Label}`，每项自动加透明 `Image` + `Button` 当点击区；高亮组支持两种来源：`highlightId`（已拼进模块的那一组，直接搬）或 `highlightSpec`（另拉一份 spec 现场拼，用于「另一项也选中」这种设计稿里没有的状态）

### 说明
- 切换是整组 `SetActive`，不做位移补间；`defaultIndex` 在编辑器里就会刷成保存态，运行时 `Awake` 只兜底
- 被搬空的旧父节点（如只包一只「敬请期待」的 Frame）会自动清掉

## 0.1.0 — 2026-12-02

首个打包版本，内容来自实际项目（Figma 大厅界面 329 节点）。

### 新增
- `Tan.Figma2UGUI.Editor`：`FigmaSceneAssembler`（装配器）、`FigmaSceneConfig`（配置）、`FigmaVerify`（坐标校验）、`FigmaSceneAutoRun`（标记文件自动跑）、`FigmaRoundedSprite`（纯色圆角九宫生成）
- `Tan.Figma2UGUI.Runtime`：`FixedItemSnapScroll`、`LoopingItemCarousel`、`TicketItemView`、`TicketPriceTag`、`GameItemView`
- `Tools~/FigmaSync`：`figma-api.mjs` / `figma-spec.mjs` / `figma-fetch.mjs` / `selftest.mjs` + `PORTING.md`
- `Samples~/QuickStart`：配置模板 + 上手说明

### 特性
- 配置外置：骨架里 0 个 figmaId 字面量，全部走 `FigmaImportConfig.json`
- 世界空间画布 + z 深度弧线列表（透视 y 补偿）
- 循环列表首尾相连、松手吸附、点击居中、箭头翻页
- 按钮/角标/勾叉整颗烘焙；多态按钮（可用/灰置）
- 富文本 runs（Figma `characterStyleOverrides` → TMP `<color>`/`<b>`）、Figma stroke → TMP outline

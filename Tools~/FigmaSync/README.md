# Figma → UGUI（A 方案：UISpec 管线）

Figma 画板 → `spec.json`（Node 脚本）→ Unity 里一键生成 prefab（编辑器窗口）。
生成的是**活节点** UGUI（Image / TMP_Text / 按钮），可继续手工改；重新生成是新 prefab，不会覆盖旧文件。
工具不依赖任何工程的 UI 基类脚本，也不 `using MixedReality.*`（MRTK 用反射探测），拷到别的 Unity 工程即可编译运行。

## 一、先跑一遍自带示例（不需要 Figma）

1. Unity 里等编译完成，菜单 **Tools → Figma → UGUI/生成 Prefab...**（若报编译错误，先看 Console）。
2. 第一栏选 `Assets/UI/FigmaGen/Sample/demo.spec.json`，会显示画板名 `DemoPanel` / 1080×1920 / 17 节点。
3. 点 **只生成到当前场景（预览）** 可直接在 Scene 里看效果（生成后自动 FrameSelected）。
4. 满意再点 **生成 Prefab**，输出到 `Assets/UI/FigmaGen/DemoPanel.prefab`。
5. 首次生成会自动创建 `Assets/UI/FigmaGen/FigmaImportSettings.asset`，字体按名字自动猜
   `AlibabaPuHuiTi-2-55-Regular / 75-SemiBold / 95-ExtraBold SDF`，可在 Inspector 里改。

## 二、接真实 Figma 画板

前置：Figma 个人 token（Figma 头像 → Settings → Security → Personal access tokens，
只需 file 读取权限），Node 18+。

```bash
cd Tools/FigmaSync
copy figma.config.example.json figma.config.json   # 填 token（或用环境变量 FIGMA_TOKEN）
node figma-fetch.mjs "https://www.figma.com/design/<key>/<名字>?node-id=1-23"
```

- 只给文件地址不给 `node-id`：脚本会**列出所有画板**（页面 / 名称 / node-id / 尺寸），挑一个再跑。
- 也可以 `node figma-fetch.mjs --file <key> --node 1-23 --scale 2`。
- 产物：
  - `Assets/UI/FigmaGen/<画板名>/<画板名>.spec.json` —— 生成器的输入
  - `Assets/UI/FigmaGen/<画板名>/Art/*@2x.png` —— 需要切图的节点（渐变 / 描边 / 阴影 / 图片填充 / 图标）
  - `figma-raw.json` —— 原始节点树，只有加 `--debug-raw` 才写（几 MB，Unity 会当 TextAsset 导入）
- 然后回 Unity 菜单选这个 spec 生成。

参数：`--scale 2` 切图倍率（默认 2）、`--no-images` 不导切图（只出布局）、
`--out <目录>` 换输出根目录、`--name <名字>` 覆盖 prefab/目录名、`--token <token>`、
`--keep-bg` 连整块背景截图一起导、`--skip-bg` 铺满画板的图层全跳过、`--debug-raw` 落原始节点树。

底图策略默认 `auto`：**只跳过「整块 IMAGE 填充」的场景截图**（Figma 里那种 852×393 的照片底），
纯色/渐变的面板底板一律保留 —— 否则面板本体也会被当背景吃掉。

## 三、生成的层级与工程约定对齐

```
Root                (RectTransform, localScale 0.0008 —— 工具不挂任何面板脚本)
└ Canvas            (World Space, sortingOrder 50, GraphicRaycaster + CanvasGroup)
  └ MainObj         (sizeDelta = 画板尺寸)
    └ ...Figma 节点 (anchor/pivot 左上角，rect 直接用 Figma 像素坐标)
```

- 根节点**不再自动挂 `Base2DUIPanel`**：这个工具不依赖任何工程的 UI 基类，方便拷到别的工程。
  需要 `UIManager` 管理时，在生成出来的 prefab 上手挂一次面板脚本即可（生成是新建文件，不会覆盖）。

- 1 Figma px = 1 canvas unit（工程面板没有 CanvasScaler），整体靠根节点 0.0008 缩到约 0.86m 宽。
- 纯色块 → `Image`（+ 圆角时自动生成九宫格贴图 `Assets/UI/FigmaGen/_Generated/round_r*.png`）；
  Figma 胶囊常写 `cornerRadius: 999`，生成前按节点短边收敛到 `min(w,h)/2`。
- **九宫格的 PPU 必须是 `100 × 导出倍率`**（@2x → 200）：UGUI 的边框单位是
  `border(px) × 100 / sprite.pixelsPerUnit`，写成 2 会让 42px 的边框算成 2100 单位、四角撑成椭圆。
- 文字 → `TextMeshProUGUI`，字号 / 颜色 / 行高 / 对齐 / 字距按 Figma 转换，字体按 weight 走三档。
- 交互控件按**「结构优先、命名兜底」**识别（详见第六节）：组件变体 / Auto Layout / Clip content 这类
  结构信号能认出来的直接挂组件，认不出来的看图层名前缀（`btn_` / `toggle_` / `slider_` …）。
  按钮默认拼成简单结构（Image + Collider + 可选 TMP 文本）：目标工程存在 MRTK3 时挂
  `PressableButton`（**反射探测**，工具本身不 `using MixedReality.*`），没有 MRTK3 时自动退回
  UGUI `Button`；`useActionButton` 关掉则直接走 UGUI `Button`。
- 切图导入自动设成 Sprite、关 mipmap、`alphaIsTransparency`；圆角切图设九宫格边框。

## 四、已知限制（会以警告形式汇总在生成结果里）

| 项 | 说明 |
| --- | --- |
| 渐变 / 描边 / 阴影 / 毛玻璃 | 纯 UGUI 还原不了：带这些效果的叶子节点会整块导出成切图 |
| 容器自身背景 | 容器带子节点时**不**导出背景（Figma 导出会把子节点烘进去），只还原纯色填充，其余丢背景并给警告 |
| 隐藏图层 | `opacity = 0` 的图层（常见于叠在一起的变体）直接跳过；`isMask` 蒙版形状不画，改为给容器加 `RectMask2D` |
| 图标实例 | 尺寸 ≤320 且子树里没有文字的 `INSTANCE`/`COMPONENT` 整块导成一张 PNG，避免几百个矢量节点炸开 |
| Auto Layout | 已支持转 `HorizontalLayoutGroup` / `VerticalLayoutGroup` / `GridLayoutGroup` + `ContentSizeFitter` + `LayoutElement`；Figma 的 Wrap 用列数估算，跨行等分会失真（关掉 `respectAutoLayout` 可回到纯绝对坐标） |
| Dropdown | 只生成收起态（框 + 文字 + `captionText`），**Template 样板树不生成**，展开前需人工补（否则运行时报 template 未指定） |
| 字体 | 必须用工程里的 AlibabaPuHuiTi 三档，其余字重按常规近似 |
| 动效 / 变体 | 不做动画；变体只用来判定控件类型（不生成多态 prefab） |

## 五、结构识别与命名规范（对应《Figma 转 UGUI 设计交接规范》）

### 5.1 判定顺序

`semantics.json` 显式 `component` > **结构信号** > **命名前缀** > 按节点类型退化。

结构信号（`figma-spec.mjs` 写进 spec，不靠名字也能认出来）：

| 信号 | spec 字段 | 能认出 |
| --- | --- | --- |
| 组件变体 | `component.variants` | `Normal/Pressed/Hover/Disabled` → Button；`On/Off` 成对 → Toggle |
| 原型连线 | `hasReactions` | 组件 + ON_CLICK → Button |
| Auto Layout | `layout.{mode,spacing,pad*,primaryAlign,counterAlign,sizeH,sizeV}` | HLG / VLG / Grid / ContentSizeFitter / LayoutElement |
| Clip content | `clip` | `RectMask2D`；**Clip + 内部 Auto Layout → ScrollRect** |
| 文本节点 | `type: "text"` | `TextMeshProUGUI` |
| 填充类型 | `fillType` / `hasStroke` | Filled Image / 整块切图 |

### 5.2 命名兜底（结构判不出来时才看）

| 前缀 | 生成 | 前缀 | 生成 |
| --- | --- | --- | --- |
| `btn_` / `button_` | Button | `input_` | TMP_InputField |
| `toggle_` | Toggle | `scroll_` / `list_` | ScrollRect |
| `togglegroup_` | ToggleGroup | `scrollbar_` | Scrollbar |
| `slider_` | Slider | `dropdown_` | TMP_Dropdown（仅收起态） |
| `fill_` / `progress_` | Filled Image | `rawimg_` | RawImage |
| `img_` / `image_` / `icon_` | Image | `aspect_` | AspectRatioFitter |
| `txt_` / `text_` | TMP_Text | `group_` / `panel_` / `state_` / `mask_` / `line_` | 容器（不特殊处理） |

生成名沿用 `Btn_xxx` / `Txt_xxx` 风格（`btn_enterGame` → `Btn_enterGame`）。
**注意**：`group_` 不会被当成 ToggleGroup，避免生成器自己的 `Group_Rows` 被误挂组件。

### 5.3 交接报告

勾选「输出交接报告」后，生成时会在同目录写 `<面板名>.handoff-report.md`，分三档：

1. **结构识别** —— 设计稿已规范，可直接用
2. **命名兜底** —— 靠前缀猜的，建议设计改图层名后升级为结构识别
3. **无法识别** —— 按节点类型退化，需人工确认

末尾还有「待人工处理 / 保真度警告」（如 Dropdown 缺 Template、Slider 缺填充）。

### 5.4 开关

| 开关 | 位置 | 作用 |
| --- | --- | --- |
| `useActionButton` | 工具窗口 / 设置资产 | 勾选=优先 MRTK PressableButton（无 MRTK3 时自动退回 UGUI），取消=直接 UGUI Button |
| `respectAutoLayout` | 工具窗口 / 设置资产 | 勾选=按 Auto Layout 生成布局组件，取消=纯绝对坐标 |
| 输出交接报告 | 工具窗口 | 是否写 `.handoff-report.md` |

## 六、文件一览

| 文件 | 作用 |
| --- | --- |
| `figma-api.mjs` | REST 调用：解析地址、取节点树、批量导出 PNG、下载 |
| `figma-spec.mjs` | Figma 节点树 → UISpec（类型判定、坐标、结构信号、切图清单） |
| `figma-fetch.mjs` | 命令行入口 |
| `selftest.mjs` | 离线自检，`node selftest.mjs [输出目录]` |
| `Assets/Editor/FigmaUGUI/FigmaImporterWindow.cs` | Unity 菜单窗口（含交接报告输出） |
| `Assets/Editor/FigmaUGUI/FigmaPrefabBuilder.cs` | UISpec → prefab（节点、命名、按钮、材质） |
| `Assets/Editor/FigmaUGUI/FigmaNamingRules.cs` | 命名前缀表（唯一真源） |
| `Assets/Editor/FigmaUGUI/FigmaStructureInferrer.cs` | 结构信号 → 控件判定 |
| `Assets/Editor/FigmaUGUI/FigmaLayoutBuilder.cs` | 布局组件 + 复杂控件构建 |
| `Assets/Editor/FigmaUGUI/FigmaUISpec.cs` | spec 数据结构 + 加载 |
| `Assets/Editor/FigmaUGUI/FigmaImportSettings.cs` | 生成设置资产（缩放 / 排序层 / 字体 / 开关） |
| `Assets/Editor/FigmaUGUI/FigmaRoundedSprite.cs` | 圆角九宫格贴图生成 |

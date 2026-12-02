# 移植到新项目（Figma → UGUI 拼装流水线）

这套流程分三段：**Node 拉 spec** → **Editor 拼场景** → **运行时组件**。
所有「项目相关数据」都集中在 `Assets/UI/FigmaGen/FigmaImportConfig.json`，C# 不再需要改。

---

## 0. 前置（新工程一次性）

| 项 | 说明 |
|---|---|
| Unity | 2022.3+（开发环境 2022.3.62f3c1） |
| TextMeshPro Essential Resources | `Window > TextMeshPro > Import TMP Essential Resources`，否则文字全空 |
| Newtonsoft | `com.unity.nuget.newtonsoft-json`（spec 是深嵌套 + 字典，`JsonUtility` 读不了） |
| 中文字体 | 至少一套中文 SDF（静态或动态）；建议再配一套动态 fallback 兜生僻字 |
| 画布 | WorldSpace（z=433 左右）+ 透视相机 fov60；`CanvasScaler = ConstantPixelScale 1` |
| （可选）UI Extensions | `com.unity.uiextensions`，只在用到票区列表时可留 |

> WorldSpace 是这套方案的关键：游戏列表的「弧形」靠 item 的 Z 深度 + 透视投影，ScreenSpace 画布做不到。

---

## 1. 拷贝文件

```
Tools/FigmaSync/                    # Node 拉取层（通用）
Assets/Editor/FigmaScene/           # 装配层 + 自动触发 + 坐标校验
Assets/Scripts/UI/                  # 运行时：循环列表 / 固定步长吸附列表 / 价格标签 / item 视图
```

## 2. 配 token

`Tools/FigmaSync/figma.config.json`：

```json
{ "token": "<你的 Figma PAT，只要 file_content:read>", "outDir": "Assets/UI/FigmaGen", "scale": 2, "exportImages": true }
```

## 3. 拉 spec

```bash
node Tools/FigmaSync/figma-fetch.mjs --file <fileKey> --node <frameNodeId> --name <Name>
```

产出：

- `Assets/UI/FigmaGen/<Name>/<Name>.spec.json` —— 节点树 + 文本样式 + 描边 + 富文本 runs + 图片路径
- `Assets/UI/FigmaGen/<Name>/Art/*.png` —— 每张切图（2x）
- `Assets/UI/FigmaGen/<Name>/<Name>.insets.json` —— **切图不透明主体边界**（见下）

### 关于 insets（必须做）

Figma 导出的 PNG 会带阴影/外发光，导出框比节点框大且不对称。不处理就会出现「蓝框消失」「卡片内容错位」。
用 `scripts/gen_insets.py`（同目录）对 `Art/` 全量算一遍 alpha>200 的包围盒，输出 `<Name>.insets.json`。
装配时按「不透明主体 → 设计矩形」映射，才能像素级对齐。

## 4. 改配置

打开 `Assets/UI/FigmaGen/FigmaImportConfig.json`，按注释改这几块：

| 字段 | 作用 |
|---|---|
| `specs.*` | 各状态对应的 spec 路径（主界面 / 清单 / 弹窗 / 无票 / 购买确认 / 进度条 / insets） |
| `scene.*` | 目标场景、画布名、基准分辨率、画布 z、相机 fov |
| `fonts.*` | 主字体 + fallback |
| `assets.*` | 勾叉图标、灰态价格条、手柄指导切图 |
| `baked.*` | **烘焙表**：figmaId → 整颗烘焙图（按钮 / 序号圈 / 勾叉 / 星标 / 图标底） |
| `groups.modules` | 模块划分：把画板根级节点分组（每组生成一个独立 RectTransform 整体） |
| `groups.*` | 各状态要拼的根节点 id 集合 |
| `lists.products` | 票区两个固定步长列表（卡片根 / 价格行根 / 各角色节点） |
| `lists.gameList` | 循环弧形游戏列表（模板卡 / 图标 / 选中框 / 标签 / 角标 / 箭头 / 布局参数 / demo 数据） |

改完在 Unity 里点 **Tools/Figma/配置/重新加载 FigmaImportConfig.json**，再跑拼装即可，不用重开工程。

> 没有 JSON 也能跑：所有字段都有内置默认值（= 当前项目的值）。

## 5. 拼装 + 校验

- 菜单 **Tools/Figma/直接拼到当前场景 (Lobby)** → 生成 `LobbyCanvas`（4 个模块 + 隐藏的 `LobbyReference` 整图参考）
- 菜单 **Tools/Figma/校验场景坐标** → 逐节点比 spec 绝对坐标，>2px 才报
- `FigmaSceneAssembler.RenderPreview(true)` → 渲染 1920×1077 到 `_ref/unity_lobby.png`，和设计稿逐像素比对
- 无人值守触发：往 `_ref/figma-autorun.flag` 写个文件，编辑器（`FigmaSceneAutoRun`）会自动跑一次并回写 `figma-autorun-result.txt`

---

## 移植时仍可能要改的代码

配置覆盖了 95% 的数据，剩下这些是**逻辑特例**，新项目形状不同才需要动：

1. `BuildGameList` / `BuildProductList` 里的布局算法（步长、视口高度、透视补偿公式）
2. 状态机的挂接（`StateNoTicket` / `StateChecklist` / `StateConfirmUninstall` / `StateConfirmPurchase` 的命名与切换）
3. 极个别的项目特例补丁（例如「手柄指导块」这种 rot180 容器 + 手写坐标的块）

---

## 踩坑清单（结论版）

| 现象 | 原因 / 处理 |
|---|---|
| 卡片/面板错位、蓝框消失 | 切图带阴影留白 → 必须用 insets 对齐主体 |
| 白卡盖住标题 | `/v1/images` 导出的图已经是**旋转后**的，节点不能再叠 rotation |
| 180° 容器里的元素翻转/偏移 | 切图留白按父级旋转镜像（上下、左右互换） |
| 遮罩把该露的边框裁掉 | Figma「Mask group」两种语义：`children>=2` 第 0 个是遮罩形状（不裁它）；1 个孩子时遮罩是组本身 |
| 全圆角矩形被拉变形 | `cornerRadius=999` 这类哨兵值要先按短边一半收敛再生成九宫格 |
| 双色/加粗文字变单色 | 需要导 `characterStyleOverrides` → spec 里的 `runs` |
| 文字描边吃掉字面 | TMP outline 是双向扩，Figma 是 OUTSIDE；按 ~0.7 系数并 clamp |
| 整屏点不动 | Figma 图片默认 `raycastTarget=false`；按钮 targetGraphic 和可交互热区要显式打开 |
| WorldSpace 下点击全失效 | `canvas.worldCamera` 必须非空（`GraphicRaycaster.eventCamera` 只读，= worldCamera） |
| 运行后 item 叠在中间 | 组件先「接管」场景里已有的 `Item_*`，再按需补建；`_items` 不序列化，用 `previewItems` 兜底 |
| 弧形让整排「洼」下去 | 透视会把 +z 物体往屏幕中心吸，需要 `y += rowWorldY * z / camDist` 反补偿 |
| 配置里的 list 变成两份 | Newtonsoft 默认把 JSON 数组**追加**到字段初始化的默认 list，必须 `ObjectCreationHandling.Replace` |

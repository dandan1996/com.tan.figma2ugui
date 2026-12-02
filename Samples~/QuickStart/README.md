# QuickStart

这个 Sample 不含美术资源（整屏切图很大，且每张图都该由你自己从 Figma 现拉），只给**一份可用的配置样例** + 上手步骤。

## 1. 装包 + 前置

`Packages/manifest.json` 加依赖：

```jsonc
"com.tan.figma2ugui": "https://github.com/dandan1996/com.tan.figma2ugui.git#v0.2.0"
```

然后 `Window > TextMeshPro > Import TMP Essential Resources`，再备一份中文字体 SDF。

## 2. 拷 Node 工具

```bash
cp -r Packages/com.tan.figma2ugui/Tools~/FigmaSync  Tools/FigmaSync
```

编辑 `Tools/FigmaSync/figma.config.json`，填 token（Figma → Settings → Security → Personal access tokens，只需勾 **File content: Read only**）。

## 3. 拉 spec

```bash
node Tools/FigmaSync/figma-fetch.mjs --file <fileKey> --node <nodeId> --name Lobby
```

产物：`Assets/UI/FigmaGen/Lobby/Lobby.spec.json` + `Art/*.png`（每张切图带 `sprite` 相对路径）。

想验证工具链是否通，先跑自检：

```bash
node Tools/FigmaSync/selftest.mjs --file <fileKey> --node <nodeId>
```

## 4. 配置

把 `FigmaImportConfig.example.json` 拷到 `Assets/UI/FigmaGen/FigmaImportConfig.json`，然后按你的画板改这三处就够跑通第一屏：

1. `specs.lobby` → 你刚拉的 spec 路径
2. `groups.modules[0].ids` → 你画板根级的 figmaId 列表（`[]` 里填 id，每项一个字符串）
3. `fonts.main` → 你的中文 TMP 字体资源路径

其余段（烘焙表、列表、状态组）可以先留空，装配器会跳过。

## 5. 拼

菜单 `Tools/Figma/直接拼到当前场景`。

想核对位置：菜单 `Tools/Figma/校验场景坐标`，报告写 `_ref/figma-verify.txt`（显示每个节点相对设计的偏差 px）。

---

## 配置样例说明

`FigmaImportConfig.example.json` 是真实项目（一个 329 节点的 Figma 大厅）在用的配置，可以直接当参考：

- `baked.buttons` 形如 `{ "69:3656": "Assets/UI/FigmaGen/Buttons/btn_jinruhui@2x.png" }` —— figmaId → 整颗按钮图
- `baked.buttonStates` 形如 `{ "69:3656": ["..._able@2x.png", "..._disable@2x.png"] }` —— 双态按钮（第一个是默认态）
- `groups.modules` 每项 `{ "name": "LeftPanel", "ids": ["121:6816", "69:3435", ...] }`，`ids` 是**画板根级**的节点 id
- `lists.gameList` 是循环列表：`template`/`icon`/`frameYellow`/`labelBar` 等指向画板里的节点，`cardWidth`/`xStep`/`depthCenter` 决定弧线形状

改完 JSON 点 `Tools/Figma/配置/重新加载 FigmaImportConfig.json` 即可生效，不用重开工程。

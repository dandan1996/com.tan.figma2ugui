using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace FigmaScene
{
    // ---------- spec DTO（只读我们自己产出的字段）----------
    [Serializable]
    public class SpecDoc
    {
        public string name;
        public int version;
        public SpecFrame frame = new SpecFrame();
        public List<SpecNode> children = new List<SpecNode>();
    }

    [Serializable]
    public class SpecFrame
    {
        public float width = 1920f;
        public float height = 1077f;
        public string figmaId;
    }

    [Serializable]
    public class SpecSize
    {
        public float w;
        public float h;
    }

    [Serializable]
    public class SpecRect
    {
        public float x;
        public float y;
        public float w;
        public float h;
    }

    [Serializable]
    public class SpecText
    {
        public string content;
        public float size = 24f;
        public string family;
        public float weight = 400f;
        public float lineHeight;
        public string align = "left";
        public string valign = "top";
        public string color = "#FFFFFFFF";
        public bool wrap = true;
        public float letterSpacing;
        // 富文本片段：Figma 的 characterStyleOverrides（同一段里局部改色/字重）
        public List<SpecTextRun> runs;
        // 文字描边：Figma strokes（999天 这类黄字压深蓝边）
        public SpecStroke stroke;
    }

    [Serializable]
    public class SpecStroke
    {
        public string color;   // #RRGGBBAA
        public float width;    // Figma 描边宽度（设计像素）
    }

    [Serializable]
    public class SpecTextRun
    {
        public int s;      // 起始字符下标
        public int e;      // 结束（不含）
        public string c;   // #RRGGBBAA，可空
        public float w;    // 字重，可空（0=未指定）
    }


    [Serializable]
    public class SpecNode
    {
        public string name;
        public string type = "group";
        public SpecRect rect = new SpecRect();
        public SpecSize size;
        public float rotationDeg;
        public float opacity = 1f;
        public string sprite;
        public string color;
        public bool raycast;
        public bool interactive;
        public float cornerRadius;
        public bool clip;
        public SpecText text;
        public List<SpecNode> children = new List<SpecNode>();
        public string figmaId;
        public string figmaType;
        public string fillType;
        public bool hasStroke;
    }

    /// <summary>
    /// 把 Lobby.spec.json 直接拼成场景里的 UGUI：Canvas + 节点树（Image / TMP / Button / RectMask2D）。
    /// 关键口径：不做任何 LayoutGroup，坐标就是 Figma 的绝对位置；旋转用角度 + 中心 pivot + 节点自身尺寸。
    /// </summary>
    public static class FigmaSceneAssembler
    {
        // ---------- 配置 ----------
        // 项目相关数据（spec 路径 / 字体 / 烘焙表 / 模块划分 / 各状态节点 / 列表 id）全部在外部 JSON：
        //   Assets/UI/FigmaGen/FigmaImportConfig.json
        // 移植到别的项目时只改这份 JSON，不用动 C#。JSON 缺失时用 FigmaSceneConfig 里的内置默认值。
        // 每次访问都取「当前生效的配置」：改了 JSON 只要点一次「重新加载配置」即可，
        // 不需要重开工程（域重载）。配置对象本身在 FigmaSceneConfig.Current 里缓存。
        static FigmaSceneConfig Cfg { get { return FigmaSceneConfig.Current; } }

        public static string SpecPath { get { return Cfg.specs.lobby; } }
        // 左面板第二种状态（已购票后的检查清单）来自另一张画板 126:12301
        public static string ChecklistSpecPath { get { return Cfg.specs.checklist; } }
        // 确认卸载弹窗 + 遮罩，来自画板 126:13254（整屏模态，盖在所有模块之上）
        public static string ConfirmSpecPath { get { return Cfg.specs.confirm; } }
        // 清单第 3 项手柄指导块的三张原始切图目录（由 /v1/images 按 2x 导出）
        public static string HandArtDir { get { return Cfg.assets.handArtDir; } }
        // 右面板「无票状态」文本，来自画板 126:17969（该画板里右面板在 1076,112）
        public static string RightEmptySpecPath { get { return Cfg.specs.rightEmpty; } }
        // 右面板「确认购买」弹窗 + 遮罩，来自画板 126:17577（该画板里右面板在 1074,112）
        public static string RightPurchaseSpecPath { get { return Cfg.specs.rightPurchase; } }

        // 固定文案按钮：整颗烘焙（Figma 节点 id → 工程内切图）。这些都已在 Figma 里核对过文字不会动态变更。
        static Dictionary<string, string> BakedButtons { get { return Cfg.baked.buttons; } }

        // 门票卡里的「图标底 + 票图」按约定整块烘焙（节点直出，不是截图）
        static Dictionary<string, string> BakedIconAreas { get { return Cfg.baked.iconAreas; } }

        // 双态按钮（可用/禁用）：figmaId → { 可用态图, 禁用态图 }，默认显示可用态
        static Dictionary<string, string[]> ButtonStates { get { return Cfg.baked.buttonStates; } }

        // 检查结果图标（勾/叉）：整颗烘焙成两张图，做成 toggle —— 容器下 Result_Ok / Result_Ng 两个 Image 互斥显隐
        // 图源：Figma 节点 126:11504（绿底✓）与 126:11482（红底✗）按 2x 直出
        public static string IconOkPath { get { return Cfg.assets.iconOk; } }
        public static string IconNgPath { get { return Cfg.assets.iconNg; } }

        // 购买按钮的灰置美术：Figma 画板级节点 126:6840 btn_goumai-hui 里的 bar(126:6841) 与元豆(126:6844)
        // 价格文字颜色取 126:6843 的 fill = #4F4F4F
        public static string PriceGrayArtPath { get { return Cfg.assets.priceGrayArt; } }
        public static string PriceGrayBeanPath { get { return Cfg.assets.priceGrayBean; } }
        static Dictionary<string, bool> ResultIcons { get { return Cfg.baked.resultIcons; } }
        static int s_bakedIcons;
        static int s_bakedBadges;
        static int s_strokes;
        static int s_bakedIconAreas;
        static int s_bakedSprites;

        // 检查项的「黄圈 + 数字」：整颗烘焙（数字固定不变）
        static Dictionary<string, string> BakedBadges { get { return Cfg.baked.badges; } }

        // 纯装饰矢量（Figma 里是 STAR/VECTOR、没有图片填充，用纯色+圆角近似会画错）：整组烘成一张图
        static Dictionary<string, string> BakedSprites { get { return Cfg.baked.sprites; } }

        // 行2 的下载/安装进度条（画板 126:15061）：Frame 1611540816 337x18，含底槽、进度填充、正在安装…、100%
        public static string DownloadSpecPath { get { return Cfg.specs.download; } }
        static string[] ProgressIds { get { return Cfg.groups.progress.ToArray(); } }

        static string[] ConfirmIds { get { return Cfg.groups.confirm.ToArray(); } }

        // 清单态里属于「清单本体」的根级节点：3 行条目 + 2 条副文案 + 修复按钮 + 设置按钮
        static string[] ChecklistIds { get { return Cfg.groups.checklist.ToArray(); } }
        // 右面板「无票状态」：画板 126:17969 里卡片内的提示文本
        static string[] RightEmptyIds { get { return Cfg.groups.rightEmpty.ToArray(); } }

        // 右面板「确认购买」弹窗：遮罩 + 弹窗 + 提示文本（画板 126:17577）
        static string[] RightPurchaseIds { get { return Cfg.groups.rightPurchase.ToArray(); } }

        // 切图「不透明主体」边界表（由 Python 预先算好：路径 → [左,上,右,下,宽,高]，单位=切图像素）。
        // Figma 导出的切图四周带阴影/发光留白，且留白不对称；直接把整张图铺到节点尺寸会让主体偏移、变小。
        public static string InsetsPath { get { return Cfg.specs.insets; } }
        public static string ScenePath { get { return Cfg.scene.path; } }
        public static string CanvasName { get { return Cfg.scene.canvasName; } }
        public static string FontPath { get { return Cfg.fonts.main; } }
        public static string FallbackFontPath { get { return Cfg.fonts.fallback; } }

        // Figma 的 rotation 正值 = 屏幕上顺时针；Unity z 正值 = 逆时针，所以取负号。
        const float RotationSign = -1f;

        static int s_created;
        static int s_images;
        static int s_texts;
        static int s_buttons;
        static int s_masks;
        static int s_rounded;
        static int s_shadowExpanded;
        static int s_preRotated;
        static int s_insetApplied;
        // 当前节点是否「自带切图且净旋转≈180」（切图已被 Figma 旋转过，留白上下/左右互换）
        static bool s_spriteMirror;
        static int s_bakedButtons;
        static Dictionary<string, float[]> s_insets = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
        static readonly List<string> s_missing = new List<string>();

        // figmaId → 本次生成的 GameObject（只在 BuildLobby 期间有效，用于给列表 item 里的角色节点改名）
        static readonly Dictionary<string, GameObject> s_built = new Dictionary<string, GameObject>(StringComparer.Ordinal);

        // ---------- 模块划分 ----------
        // 每个模块 = 一组「画板根级节点」的 figmaId。拼装后每个模块是一个独立的 RectTransform 整体：
        // 模块框 = 成员节点 rect 的并集包围盒，模块原点 = 该包围盒左上角；移动/缩放模块时内部元素整体跟随。
        // 划分依据：视觉归属（左卡在左侧、中卡含标题/插画/正文/进出按钮/书脊金环、右卡是购票面板、底部是游戏轮播）。
        class ModuleDef
        {
            public readonly string Name;
            public readonly string[] Ids;
            public ModuleDef(string name, params string[] ids) { Name = name; Ids = ids; }
        }

        // 模块划分来自配置文件：每个模块 = 一组画板根级节点的 figmaId
        static ModuleDef[] Modules
        {
            get
            {
                List<ModuleDef> list = new List<ModuleDef>();
                foreach (FigmaSceneConfig.ModuleCfg m in Cfg.groups.modules)
                {
                    list.Add(new ModuleDef(m.name, m.ids.ToArray()));
                }
                return list.ToArray();
            }
        }

        [MenuItem("Tools/Figma/直接拼到当前场景 (Lobby)", false, 0)]
        public static void BuildFromMenu()
        {
            BuildLobby(true);
        }

        [MenuItem("Tools/Figma/配置/重新加载 FigmaImportConfig.json", false, 20)]
        public static void ReloadConfigMenu()
        {
            FigmaSceneConfig.Reload();
            Debug.Log("[FigmaScene] 配置已重新加载：" + FigmaSceneConfig.DefaultPath);
        }

        [MenuItem("Tools/Figma/配置/导出当前配置为 JSON 模板", false, 21)]
        public static void DumpConfigMenu()
        {
            FigmaSceneConfig.SaveToDisk();
        }

        /// <summary>批处理入口：Unity.exe -batchmode -quit -executeMethod FigmaScene.FigmaSceneAssembler.BuildLobbyBatch</summary>
        public static void BuildLobbyBatch()
        {
            try
            {
                BuildLobby(true);
                RenderPreview(true);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[FigmaScene] 失败: " + e);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildLobby(bool save)
        {
            s_created = s_images = s_texts = s_buttons = s_masks = s_rounded = s_preRotated = s_insetApplied = s_bakedButtons = s_bakedIcons = s_bakedBadges = s_strokes = s_bakedIconAreas = 0;
            s_missing.Clear();
            s_built.Clear();
            LoadInsets();

            SpecDoc spec = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(SpecPath));
            if (spec == null) throw new Exception("spec 解析失败");

            // 已经在编辑器里打开这个场景就直接复用（保留用户未保存的改动、不重载场景）
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            // 清掉上一次生成的东西，避免重复
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == CanvasName || go.name == CanvasName + "Camera")
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }

            // 刚用 figma-fetch 拉下来的切图还没进 AssetDatabase，先刷新一次再 LoadAssetAtPath，否则会全部算“缺图”
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 外部脚本生成的 PNG 默认是 Default 贴图类型，确保手柄指导那三张 + 四张烘焙按钮被导成 Sprite
            var ensureSprites = new List<string>();
            foreach (string handFile in Cfg.assets.handArt)
            {
                ensureSprites.Add(HandArtDir + handFile);
            }
            ensureSprites.AddRange(BakedButtons.Values);
            foreach (string[] sp2 in ButtonStates.Values) ensureSprites.AddRange(sp2);
            ensureSprites.AddRange(BakedBadges.Values);
            ensureSprites.AddRange(BakedSprites.Values);
            ensureSprites.AddRange(BakedIconAreas.Values);
            ensureSprites.Add(IconOkPath);
            ensureSprites.Add(IconNgPath);
            ensureSprites.Add(PriceGrayArtPath);
            ensureSprites.Add(PriceGrayBeanPath);
            foreach (string p in ensureSprites)
            {
                TextureImporter hti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (hti != null && (hti.textureType != TextureImporterType.Sprite || !Mathf.Approximately(hti.spritePixelsPerUnit, 200f)))
                {
                    hti.textureType = TextureImporterType.Sprite;
                    hti.spriteImportMode = SpriteImportMode.Single;
                    hti.spritePixelsPerUnit = 200f;
                    hti.SaveAndReimport();
                }
            }

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

            // 思源黑体是静态图集（7105 字），设计稿里偶尔会出现图集外的字（例如"卸"），
            // 不挂 fallback 就成了方块。这里确保挂上动态的 Noto Sans Hans 兜底。
            if (font != null)
            {
                TMP_FontAsset fb = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FallbackFontPath);
                if (fb != null)
                {
                    if (font.fallbackFontAssetTable == null) font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                    if (!font.fallbackFontAssetTable.Contains(fb))
                    {
                        font.fallbackFontAssetTable.Add(fb);
                        EditorUtility.SetDirty(font);
                        AssetDatabase.SaveAssets();
                        Debug.Log("[FigmaScene] 已给 " + font.name + " 挂 fallback: " + fb.name);
                    }
                }
            }


            // ---- Canvas（世界空间 3D UI）+ 主相机取景 ----
            // UI 要当 3D 用：游戏列表的弧线靠 item 的 Z 深度表现，所以画布必须是 World Space。
            // 不再造专用 UI 相机，直接把场景主相机摆到「正好框住 1920x1077 画布」的位置。
            float canvasZ = Cfg.scene.canvasZ;
            float fov = Cfg.scene.fov;
            float camDist = (spec.frame.height * 0.5f) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);

            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
            }
            cam.orthographic = false;
            cam.fieldOfView = fov;
            cam.transform.rotation = Quaternion.identity;
            cam.transform.position = new Vector3(0f, 0f, canvasZ - camDist);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 3000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            // 预览底色用浅蓝：本工程的 UI 有大量半透明白/蓝图层，压在近黑底上会看成灰色块，
            // 与实际游戏内（水景背景）观感不符，也不利于和设计稿比对。
            cam.backgroundColor = new Color(0.72f, 0.86f, 1.00f, 1f);

            GameObject canvasGo = new GameObject(CanvasName, typeof(RectTransform));
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) canvasGo.layer = uiLayer;
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            RectTransform canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.position = new Vector3(0f, 0f, canvasZ);
            canvasRt.rotation = Quaternion.identity;
            canvasRt.localScale = Vector3.one;
            canvasRt.sizeDelta = new Vector2(spec.frame.width, spec.frame.height);
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();
            // WorldSpace 画布的 GraphicRaycaster 用 canvas.worldCamera 作为 eventCamera（上面已设为 cam），
            // 若这里为 null，射线永远算不出来 → 整屏点不到。

            if (UnityEngine.Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            // ---- UI 根（整图参考，默认隐藏）----
            RectTransform root = NewRect(CanvasName + "Root", canvasGo.transform, "LobbyReference");
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(spec.frame.width, spec.frame.height);

            // ---- 先按模块拆分生成（这是本次的正式产物）----
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            var moduleReport = new StringBuilder();
            var moduleRoots = new Dictionary<string, RectTransform>(StringComparer.Ordinal);
            var moduleOrigins = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            int moduleCount = 0;

            foreach (ModuleDef mod in Modules)
            {
                var members = new List<SpecNode>();
                foreach (SpecNode c in spec.children)
                {
                    if (c == null) continue;
                    for (int k = 0; k < mod.Ids.Length; k++)
                    {
                        if (mod.Ids[k] == c.figmaId) { members.Add(c); assigned.Add(c.figmaId); break; }
                    }
                }
                if (members.Count == 0)
                {
                    Debug.LogWarning("[FigmaScene] 模块 " + mod.Name + " 没有任何匹配节点");
                    continue;
                }

                // 模块框 = 成员节点 rect 的并集（根级 spec 节点的 rect 是画板绝对坐标）
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                foreach (SpecNode m in members)
                {
                    minX = Mathf.Min(minX, m.rect.x);
                    minY = Mathf.Min(minY, m.rect.y);
                    maxX = Mathf.Max(maxX, m.rect.x + m.rect.w);
                    maxY = Mathf.Max(maxY, m.rect.y + m.rect.h);
                }
                float bw = Mathf.Max(1f, maxX - minX);
                float bh = Mathf.Max(1f, maxY - minY);

                RectTransform mr = NewRect(mod.Name, canvasGo.transform, mod.Name);
                mr.anchorMin = new Vector2(0f, 1f);
                mr.anchorMax = new Vector2(0f, 1f);
                mr.pivot = new Vector2(0.5f, 0.5f);
                mr.sizeDelta = new Vector2(bw, bh);
                mr.anchoredPosition = new Vector2(minX + bw * 0.5f, -(minY + bh * 0.5f));

                // GameList 的成员不在这里平铺生成：整块交给 BuildGameList 做成循环弧形列表
                if (mod.Name != "GameList")
                {
                    foreach (SpecNode m in members)
                    {
                        // 把根级绝对坐标改写成模块内局部坐标，建完再还原（spec 还要给参考整图用）
                        float ox = m.rect.x, oy = m.rect.y;
                        m.rect.x -= minX;
                        m.rect.y -= minY;
                        BuildNode(m, mr, font, 0f, 0f, bw, bh, bw, bh, 0f, 0f);
                        m.rect.x = ox;
                        m.rect.y = oy;
                    }
                }

                moduleReport.AppendLine("  " + mod.Name + "  框(" + Mathf.RoundToInt(minX) + "," + Mathf.RoundToInt(minY) + "," + Mathf.RoundToInt(bw) + "x" + Mathf.RoundToInt(bh) + ")  节点 " + members.Count);
                moduleRoots[mod.Name] = mr;
                moduleOrigins[mod.Name] = new Vector2(minX, minY);
                moduleCount++;
            }

            // ---- 右面板商品区：两个「固定步长横向列表」----
            // Figma 里这里是两组静态排 3 张的卡（上排蓝票 116:6286 / 下排黄票 69:4617）+ 两条价格行
            // （121:6754 / 121:6756）。商品数量与内容都会变，所以改成列表：
            //   每个列表 = ScrollRect + RectMask2D + FixedItemSnapScroll，内容只有一份 item 模板，
            //   运行时用 SetCount(N) 动态生成，松手吸附到最近整卡。
            RectTransform rightListRoot = null;
            if (moduleRoots.TryGetValue("RightPanel", out rightListRoot))
            {
                Vector2 ro = moduleOrigins["RightPanel"];
                // 两个固定步长横向列表（配置里定义：卡片根 / 价格行根 / 各角色节点 id）
                foreach (FigmaSceneConfig.ProductListCfg pl in Cfg.lists.products)
                {
                    FigmaSceneConfig.RoleCfg role = pl.roles;
                    BuildProductList(rightListRoot, spec, ro, font, pl, new[]
                    {
                        role.title + "|Title", role.ribbon + "|Ribbon", role.ribbonText + "|RibbonText",
                        role.tagText + "|TagText", role.price + "|Price",
                    });
                }

                // 被列表接管的上/下排卡片与价格行，不算「漏拼」
                foreach (string taken in Cfg.lists.takenOver) assigned.Add(taken);
            }

            // ---- 底部游戏列表：循环 + 弧形（Z 深度）----
            // Figma 里是 5 张手工摆的卡（尺寸各不相同 = 假弧形），这里换成「一份卡模板 + 5 个视觉槽」，
            // 内容按环形索引取，首尾相连；弧形靠 item 的 Z 深度 + 透视相机实现。
            RectTransform gameListRoot = null;
            if (moduleRoots.TryGetValue("GameList", out gameListRoot))
                BuildGameList(gameListRoot, spec, moduleOrigins["GameList"], font);

            // ---- 竖排游戏标签：重排成可切换的 toggle 组 ----
            // Figma 里这条导航是平铺的几张图，只有被选中那一项带高亮底板；
            // 这里给每项建槽位、把高亮组与文案分别挪进去，挂 FigmaNavTabGroup 做整组显隐切换。
            RectTransform navModuleRoot = null;
            if (Cfg.nav != null && Cfg.nav.tabs != null && Cfg.nav.tabs.Count > 0
                && moduleRoots.TryGetValue(Cfg.nav.module, out navModuleRoot))
                BuildNav(navModuleRoot, font);

            // ---- 左面板第二个状态：已购票后的「检查清单」----
            // Figma 里这一态是另一张画板（126:12301）：清单行 / 修复按钮 / 设置按钮 / 副文案都是根级节点。
            // 这里把它们收进 LeftPanel/StateChecklist，和无购票资格的 StateNoTicket 并列，默认隐藏，切换留给代码。
            RectTransform leftRoot = null;
            if (moduleRoots.TryGetValue("LeftPanel", out leftRoot))
            {
                try
                {
                    if (File.Exists(ChecklistSpecPath))
                    {
                        SpecDoc chk = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(ChecklistSpecPath));
                        var chkMembers = new List<SpecNode>();
                        if (chk != null && chk.children != null)
                        {
                            foreach (SpecNode c in chk.children)
                            {
                                if (c != null && Array.IndexOf(ChecklistIds, c.figmaId) >= 0) chkMembers.Add(c);
                            }
                        }
                        if (chkMembers.Count > 0)
                        {
                            Vector2 o = moduleOrigins["LeftPanel"];
                            RectTransform chkRoot = BuildGroupUnder(leftRoot, "StateChecklist", chkMembers, font, o.x, o.y, false);

                            // 给「手柄指导」那一套要替换掉的默认副文案起个可切换的名字（行3 的 *首次匹配手柄…）
                            foreach (Transform t in chkRoot.GetComponentsInChildren<Transform>(true))
                            {
                                var tt = t.GetComponent<TMP_Text>();
                                if (tt != null && tt.text != null && tt.text.Contains("请先短按Home键开机")) t.name = "HintDefault";
                                // 行2 的说明文字：显示进度条时隐藏
                                if (tt != null && tt.text != null && tt.text.Contains("游戏无法正常启动时")) t.name = "HintRepair";

                                // 序号 1/2/3：TMP 框比黄圈小，居左渲染会偏。把文本框撑满 34x34 的圈并居中。
                                var prt = t.parent as RectTransform;
                                if (tt != null && prt != null && Mathf.Abs(prt.rect.width - 34f) < 0.5f && Mathf.Abs(prt.rect.height - 34f) < 0.5f)
                                {
                                    var rtx = (RectTransform)t;
                                    rtx.sizeDelta = new Vector2(34f, 34f);
                                    rtx.anchoredPosition = new Vector2(17f, -17f);
                                    tt.alignment = TextAlignmentOptions.Center;
                                }
                            }

                            // ---- 行2 的下载/安装进度条（来自画板 126:15061），做成可显隐的子节点 ----
                            if (File.Exists(DownloadSpecPath))
                            {
                                SpecDoc dl = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(DownloadSpecPath));
                                var dlMembers = new List<SpecNode>();
                                if (dl != null && dl.children != null) CollectAbsolute(dl.children, 0f, 0f, ProgressIds, dlMembers);
                                if (dlMembers.Count > 0)
                                {
                                    float cx = o.x + chkRoot.anchoredPosition.x - chkRoot.rect.width * 0.5f;
                                    float cy = o.y - chkRoot.anchoredPosition.y - chkRoot.rect.height * 0.5f;
                                    RectTransform prog = BuildGroupUnder(chkRoot, "Progress", dlMembers, font, cx, cy, false);
                                    // 进度条上的「正在安装…」在设计里是白字压在橙色进度上，spec 给的是深灰，这里纠正
                                    foreach (Transform pt in prog.GetComponentsInChildren<Transform>(true))
                                    {
                                        var ptm = pt.GetComponent<TMP_Text>();
                                        if (ptm != null && ptm.text != null && ptm.text.Contains("安装"))
                                        {
                                            ptm.color = Color.white;
                                            pt.name = "ProgressLabel";
                                        }
                                        if (ptm != null && ptm.text != null && ptm.text.Contains("%")) pt.name = "ProgressPercent";
                                    }
                                    Debug.Log("[FigmaScene] 行2 进度条 Progress（隐藏）框(" +
                                        Mathf.RoundToInt(prog.rect.width) + "x" + Mathf.RoundToInt(prog.rect.height) + ")");
                                }
                                else Debug.LogWarning("[FigmaScene] 进度条没匹配到节点，检查 ProgressIds");
                            }

                            // 无资格态文案改名，两个状态并列（代码里按名字 SetActive 切换）
                            foreach (Transform t in leftRoot)
                            {
                                if (t.name.IndexOf("请先购票", StringComparison.Ordinal) >= 0) t.name = "StateNoTicket";
                            }
                            Debug.Log("[FigmaScene] LeftPanel 两个状态：StateNoTicket（启用）/ StateChecklist（隐藏，" + chkMembers.Count + " 个节点）");
                        }
                        else Debug.LogWarning("[FigmaScene] 清单态没有匹配到节点，检查 ChecklistIds");
                    }
                    else Debug.LogWarning("[FigmaScene] 找不到清单态 spec: " + ChecklistSpecPath);
                }
                catch (Exception e)
                {
                    Debug.LogError("[FigmaScene] 清单态生成失败: " + e.Message);
                }
            }

            // ---- 清单第 3 项的手柄指导（*请先关闭手柄 + 手柄线稿 + Home键气泡），默认隐藏 ----
            // 素材全部来自 Figma 原始节点（气道直接调 /v1/images 按 2x 导出）：
            //   126:11528 气泡底、126:11530 气泡尾巴、126:11531 手柄线稿；两段文字用 TMP（126:11526 / 126:11529）。
            // 这块在图里是「rot180 容器 + rot180 子节点」的翻转写法，所以坐标按设计稿的视觉位置直接写死。
            if (leftRoot != null)
            {
                try
                {
                    Vector2 lo = moduleOrigins.ContainsKey("LeftPanel") ? moduleOrigins["LeftPanel"] : Vector2.zero;
                    const float gx = 251f, gy = 564f, gw = 327f, gh = 150f;   // 指导块在设计稿里的包围盒
                    RectTransform hd = NewRect("HintHandleOff", leftRoot, "HintHandleOff");
                    hd.anchorMin = new Vector2(0f, 1f);
                    hd.anchorMax = new Vector2(0f, 1f);
                    hd.pivot = new Vector2(0.5f, 0.5f);
                    hd.sizeDelta = new Vector2(gw, gh);
                    hd.anchoredPosition = new Vector2(gx - lo.x + gw * 0.5f, -(gy - lo.y + gh * 0.5f));

                    AddSpriteChild(hd, "BubbleBg", HandArtDir + "bubble_bg@2x.png", 368f - gx, 578f - gy, 210f, 40f);
                    AddSpriteChild(hd, "BubbleTail", HandArtDir + "bubble_tail@2x.png", 357f - gx, 598f - gy, 22f, 20f);
                    AddSpriteChild(hd, "HandLine", HandArtDir + "hand_line@2x.png", 266f - gx, 601f - gy, 93f, 113f);
                    AddTmpChild(hd, "Label", "*请先关闭手柄", 251f - gx, 564f - gy, 89f, 36f, 14f,
                        new Color32(37, 90, 255, 255), FontStyles.Normal, font);
                    AddTmpChild(hd, "BubbleText", "Home键（凹）长按6秒关机", 389f - gx, 580f - gy, 173f, 36f, 14f,
                        Color.black, FontStyles.Bold, font);

                    hd.gameObject.SetActive(false);
                    Debug.Log("[FigmaScene] 手柄指导 HintHandleOff（隐藏，3 张 Figma 切图 + 2 段 TMP）框(" + gw + "x" + gh + ")");
                }
                catch (Exception e) { Debug.LogError("[FigmaScene] 手柄指导生成失败: " + e.Message); }
            }

            // ---- 确认卸载弹窗 + 遮罩（整屏模态，最后建，盖在所有模块之上）----
            try
            {
                if (File.Exists(ConfirmSpecPath))
                {
                    SpecDoc cf = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(ConfirmSpecPath));
                    var cfMembers = new List<SpecNode>();
                    if (cf != null && cf.children != null)
                    {
                        foreach (SpecNode c in cf.children)
                        {
                            if (c != null && Array.IndexOf(ConfirmIds, c.figmaId) >= 0) cfMembers.Add(c);
                        }
                    }
                    if (cfMembers.Count > 0)
                    {
                        // 按用户要求：不要单独一个面板，作为左面板的第三个状态节点挂进去
                        Vector2 lo = moduleOrigins.ContainsKey("LeftPanel") ? moduleOrigins["LeftPanel"] : Vector2.zero;
                        RectTransform cfRoot = BuildGroupUnder(leftRoot ?? (RectTransform)canvasGo.transform, "StateConfirmUninstall", cfMembers, font, lo.x, lo.y, false);
                        Debug.Log("[FigmaScene] 左面板第三个状态 StateConfirmUninstall（隐藏，" + cfMembers.Count + " 个根节点）框(" +
                            Mathf.RoundToInt(cfRoot.rect.width) + "x" + Mathf.RoundToInt(cfRoot.rect.height) + ")");
                    }
                    else Debug.LogWarning("[FigmaScene] 弹窗态没有匹配到节点，检查 ConfirmIds");
                }
                else Debug.LogWarning("[FigmaScene] 找不到弹窗态 spec: " + ConfirmSpecPath);
            }
            catch (Exception e)
            {
                Debug.LogError("[FigmaScene] 弹窗态生成失败: " + e.Message);
            }

            // ---- 右面板两个补充状态：无票提示文本（126:17969）、确认购买弹窗（126:17577）----
            //      都挂在 RightPanel 下、默认隐藏，切换由代码做。
            RectTransform rightRoot = null;
            if (!moduleRoots.TryGetValue("RightPanel", out rightRoot)) rightRoot = null;
            if (rightRoot != null)
            {
                // 无票状态：卡片中间那句「请先购票，再体验~」
                try
                {
                    if (File.Exists(RightEmptySpecPath))
                    {
                        SpecDoc re = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(RightEmptySpecPath));
                        var reMembers = new List<SpecNode>();
                        if (re != null && re.children != null) CollectAbsolute(re.children, 0f, 0f, RightEmptyIds, reMembers);
                        if (reMembers.Count > 0)
                        {
                            // 该画板里右面板锚在 root 空间 (1268,191)（画板根 192,79 + 面板 1076,112）
                            RectTransform nt = BuildGroupUnder(rightRoot, "StateNoTicket", reMembers, font, 1268f, 191f, false);
                            nt.SetAsLastSibling();
                            Debug.Log("[FigmaScene] 右面板无票态 StateNoTicket（隐藏）框(" +
                                Mathf.RoundToInt(nt.rect.width) + "x" + Mathf.RoundToInt(nt.rect.height) + ")");
                        }
                        else Debug.LogWarning("[FigmaScene] 无票态没有匹配到节点，检查 RightEmptyIds");
                    }
                    else Debug.LogWarning("[FigmaScene] 找不到无票态 spec: " + RightEmptySpecPath);
                }
                catch (Exception e)
                {
                    Debug.LogError("[FigmaScene] 无票态生成失败: " + e.Message);
                }

                // 确认购买弹窗：遮罩 + 弹窗 + 提示文本
                try
                {
                    if (File.Exists(RightPurchaseSpecPath))
                    {
                        SpecDoc rp = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(RightPurchaseSpecPath));
                        var rpMembers = new List<SpecNode>();
                        if (rp != null && rp.children != null) CollectAbsolute(rp.children, 0f, 0f, RightPurchaseIds, rpMembers);
                        if (rpMembers.Count > 0)
                        {
                            // 该画板里右面板锚在 root 空间 (1266,191)（画板根 192,79 + 面板 1074,112）
                            RectTransform cp = BuildGroupUnder(rightRoot, "StateConfirmPurchase", rpMembers, font, 1266f, 191f, false);
                            cp.SetAsLastSibling();
                            Debug.Log("[FigmaScene] 右面板确认购买弹窗 StateConfirmPurchase（隐藏）框(" +
                                Mathf.RoundToInt(cp.rect.width) + "x" + Mathf.RoundToInt(cp.rect.height) + ")");
                        }
                        else Debug.LogWarning("[FigmaScene] 确认购买弹窗没有匹配到节点，检查 RightPurchaseIds");
                    }
                    else Debug.LogWarning("[FigmaScene] 找不到确认购买弹窗 spec: " + RightPurchaseSpecPath);
                }
                catch (Exception e)
                {
                    Debug.LogError("[FigmaScene] 确认购买弹窗生成失败: " + e.Message);
                }
            }

            // 没被任何模块认领的根级节点，报警告（避免漏拼）
            foreach (SpecNode c in spec.children)
            {
                if (c != null && !assigned.Contains(c.figmaId))
                {
                    Debug.LogWarning("[FigmaScene] 根级节点未归入任何模块: " + c.figmaId + " " + c.name);
                }
            }

            // ---- 中心面板插画：Figma 里这张图在遮罩内偏了 (右5.7, 上6.2)，导致白卡只在左/上露边 ——
            //      这里把它在遮罩里摆正（居中），让四周白边等宽。
            {
                Transform cpRoot = canvasGo.transform.Find("CenterPanel");
                if (cpRoot != null)
                {
                    foreach (Transform t in cpRoot.GetComponentsInChildren<Transform>(true))
                    {
                        Image im = t.GetComponent<Image>();
                        if (im == null || im.sprite == null) continue;
                        if (!im.sprite.name.StartsWith("099_", StringComparison.Ordinal)) continue;
                        RectTransform rt = (RectTransform)t;
                        RectTransform p = rt.parent as RectTransform;
                        if (p == null) continue;
                        // 锚点在父级左上、pivot 在中心 → 居中就是放到父级中心
                        rt.anchoredPosition = new Vector2(p.rect.width * 0.5f, -p.rect.height * 0.5f);
                        Debug.Log("[FigmaScene] 插画已在遮罩内居中: " + rt.sizeDelta + " in " + p.rect.size);
                        break;
                    }

                    // 遮罩（连同插画）在白色衬底里也偏了 2.7px：让遮罩中心对齐衬底中心，四周白边等宽
                    Transform card = cpRoot.Find("Rectangle 4355");
                    Transform maskGroup = cpRoot.Find("Mask group");
                    if (card != null && maskGroup != null)
                    {
                        var cardRt = (RectTransform)card;
                        var mgRt = (RectTransform)maskGroup;
                        mgRt.anchoredPosition = cardRt.anchoredPosition;
                        Debug.Log("[FigmaScene] 插画遮罩已对齐白卡中心: " + mgRt.anchoredPosition);
                    }
                }
            }

            Debug.Log(string.Format("[FigmaScene] 完成：节点 {0}，Image {1}，TMP {2}（描边 {12}），Button {3}（烘焙 {4}），结果图标 {10}，序号 {11}，Mask {5}，圆角九宫 {6}，主体对齐 {7}，切图已带旋转 {8}，缺图 {9}",
                s_created, s_images, s_texts, s_buttons, s_bakedButtons, s_masks, s_rounded, s_insetApplied, s_preRotated, s_missing.Count, s_bakedIcons, s_bakedBadges, s_strokes));
            Debug.Log("[FigmaScene] 模块 " + moduleCount + " 个：\n" + moduleReport);

            // ---- 整图参考：同一份 spec 再拼一次，作为对照片（默认隐藏，不动它）----
            int keepCreated = s_created, keepImages = s_images, keepTexts = s_texts, keepButtons = s_buttons,
                keepMasks = s_masks, keepRounded = s_rounded, keepInset = s_insetApplied, keepPre = s_preRotated;
            s_created = s_images = s_texts = s_buttons = s_masks = s_rounded = s_insetApplied = s_preRotated = 0;
            for (int i = 0; i < spec.children.Count; i++)
            {
                BuildNode(spec.children[i], root, font, 0f, 0f, spec.frame.width, spec.frame.height, spec.frame.width, spec.frame.height, 0f, 0f);
            }
            s_created = keepCreated; s_images = keepImages; s_texts = keepTexts; s_buttons = keepButtons;
            s_masks = keepMasks; s_rounded = keepRounded; s_insetApplied = keepInset; s_preRotated = keepPre;
            root.gameObject.SetActive(false);
            Debug.Log("[FigmaScene] 整图参考 LobbyReference 已生成（隐藏），用于和模块对比");
            if (s_missing.Count > 0)
            {
                StringBuilder sb = new StringBuilder("[FigmaScene] 缺 sprite：\n");
                for (int i = 0; i < s_missing.Count && i < 40; i++) sb.AppendLine("  " + s_missing[i]);
                Debug.Log(sb.ToString());
            }

            if (save)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                Debug.Log("[FigmaScene] 场景已保存: " + ScenePath);
            }
        }

        // 递归收集指定 figmaId 的节点，同时把各级 rect 累加成画板绝对坐标
        static void CollectAbsolute(List<SpecNode> children, float dx, float dy, string[] ids, List<SpecNode> into)
        {
            if (children == null) return;
            foreach (SpecNode c in children)
            {
                if (c == null) continue;
                if (Array.IndexOf(ids, c.figmaId) >= 0)
                {
                    c.rect.x += dx;
                    c.rect.y += dy;
                    into.Add(c);
                    continue;
                }
                CollectAbsolute(c.children, dx + c.rect.x, dy + c.rect.y, ids, into);
            }
        }

        // 结果图标子层：铺满父级、中心对齐，只切换显隐
        static void AddResultImage(RectTransform parent, string goName, Sprite sp, Vector2 size, bool active)
        {
            RectTransform rt = NewRect(goName, parent, goName);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.type = Image.Type.Simple;
            img.raycastTarget = false;
            rt.gameObject.SetActive(active);
        }

        // 双态按钮的子层：按切图像素/2 定尺寸（避免把四周的柔光压扁），在容器里居中
        static Image AddStateImage(RectTransform parent, string goName, Sprite sp, bool active)
        {
            RectTransform rt = NewRect(goName, parent, goName);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(sp.rect.width * 0.5f, sp.rect.height * 0.5f);
            rt.anchoredPosition = Vector2.zero;
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.type = Image.Type.Simple;
            // 按钮态贴图是可点击的：必须给 Button.targetGraphic 开 raycastTarget，否则按钮点不动
            img.raycastTarget = true;
            rt.gameObject.SetActive(active);
            return img;
        }

        // 代码里手搭一个小 figma 节点：左上角对齐的 Sprite 图层
        static RectTransform AddSpriteChild(RectTransform parent, string goName, string spritePath,
            float x, float y, float w, float h)
        {
            RectTransform rt = NewRect(goName, parent, goName);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
            UnityEngine.UI.Image img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            img.type = UnityEngine.UI.Image.Type.Simple;
            img.raycastTarget = false;
            if (img.sprite == null) Debug.LogWarning("[FigmaScene] 缺 sprite: " + spritePath);
            return rt;
        }

        // 代码里手搭一个小 figma 节点：左上角对齐的单行文本
        static RectTransform AddTmpChild(RectTransform parent, string goName, string content,
            float x, float y, float w, float h, float size, Color color, FontStyles style, TMP_FontAsset font)
        {
            RectTransform rt = NewRect(goName, parent, goName);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
            var tmp = rt.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = content;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Left;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.richText = false;
            return rt;
        }

        static RectTransform NewRect(string goName, Transform parent, string displayName)
        {
            GameObject go = new GameObject(string.IsNullOrEmpty(displayName) ? goName : displayName, typeof(RectTransform));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        // 把一组「画板根级节点」收进一个分组根下：分组框 = 成员 rect 并集，
        // 分组根放在父节点（parentAbsX/Y 是该父在 Figma 绝对坐标里的左上角）内部，成员坐标转成组内局部坐标。
        // 在 spec 树里按 figmaId 找节点，并顺带算出它在画板里的绝对坐标（不改动 spec）
        static bool FindAbsolute(List<SpecNode> list, string id, float dx, float dy,
            out SpecNode node, out float absX, out float absY)
        {
            node = null; absX = absY = 0f;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                SpecNode c = list[i];
                if (c == null) continue;
                if (c.figmaId == id)
                {
                    node = c;
                    absX = dx + c.rect.x;
                    absY = dy + c.rect.y;
                    return true;
                }
                if (c.children == null) continue;
                if (FindAbsolute(c.children, id, dx + c.rect.x, dy + c.rect.y, out node, out absX, out absY))
                    return true;
                node = null;
            }
            return false;
        }

        /// <summary>
        /// 生成一个「固定步长横向列表」：ScrollRect + RectMask2D + FixedItemSnapScroll。
        /// item 模板 = 卡面（cardId）+ 价格条（priceId）合成的一个节点；松手吸附到最近整卡。
        /// </summary>
        static void BuildProductList(RectTransform parent, SpecDoc spec, Vector2 parentOrigin, TMP_FontAsset font,
            FigmaSceneConfig.ProductListCfg cfg, string[] renames)
        {
            string listName = cfg.name, cardId = cfg.card, priceId = cfg.price;
            int initialCount = Mathf.Max(1, cfg.initialCount);
            SpecNode card; float cardX, cardY;
            SpecNode price; float priceX, priceY;
            if (!FindAbsolute(spec.children, cardId, 0f, 0f, out card, out cardX, out cardY)
                || !FindAbsolute(spec.children, priceId, 0f, 0f, out price, out priceX, out priceY))
            {
                Debug.LogWarning("[FigmaScene] 列表 " + listName + " 找不到模板节点 " + cardId + " / " + priceId);
                return;
            }

            float itemLeft = Mathf.Min(cardX, priceX);
            float itemTop = Mathf.Min(cardY, priceY);
            float itemRight = Mathf.Max(cardX + card.rect.w, priceX + price.rect.w);
            float itemBottom = Mathf.Max(cardY + card.rect.h, priceY + price.rect.h);
            float itemW = Mathf.Max(1f, itemRight - itemLeft);
            float itemH = Mathf.Max(1f, itemBottom - itemTop);

            const float spacing = 12f;                 // 与设计稿行内间距一致
            float step = card.rect.w + spacing;        // 一格 = 卡宽 + 间距
            const int visibleCount = 3;
            float viewW = step * (visibleCount - 1) + itemW;

            RectTransform list = NewRect("node", parent, listName);
            list.anchorMin = new Vector2(0f, 1f);
            list.anchorMax = new Vector2(0f, 1f);
            list.pivot = new Vector2(0.5f, 0.5f);
            list.sizeDelta = new Vector2(viewW, itemH);
            list.anchoredPosition = new Vector2(itemLeft - parentOrigin.x + viewW * 0.5f,
                                                -(itemTop - parentOrigin.y + itemH * 0.5f));
            list.gameObject.AddComponent<RectMask2D>();

            // 拖拽热区：Figma 导出的图 raycastTarget 基本都是 false，列表项点不到，
            // ScrollRect 收不到拖拽事件。这里给列表铺一张全透明 Image 当热区。
            Image hit = list.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;

            RectTransform content = NewRect("node", list, "Content");
            content.anchorMin = new Vector2(0f, 0.5f);
            content.anchorMax = new Vector2(0f, 0.5f);
            content.pivot = new Vector2(0f, 0.5f);
            content.sizeDelta = new Vector2(viewW, itemH);
            content.anchoredPosition = Vector2.zero;

            RectTransform item = NewRect("node", content, "ItemTemplate");
            item.anchorMin = new Vector2(0f, 1f);
            item.anchorMax = new Vector2(0f, 1f);
            item.pivot = new Vector2(0f, 1f);
            item.sizeDelta = new Vector2(itemW, itemH);
            item.anchoredPosition = Vector2.zero;

            BuildSpecChild(item, card, cardX, cardY, itemLeft, itemTop, itemW, itemH, font);
            BuildSpecChild(item, price, priceX, priceY, itemLeft, itemTop, itemW, itemH, font);
            RenameRoles(renames);
            BuildPriceButton(priceId, cfg.priceBg, cfg.priceText, cfg.bean);
            // 模板自身也要挂 View：运行时 SetCount 是克隆这个模板，克隆体会继承组件
            Tan.UI.TicketItemView tplView = item.gameObject.AddComponent<Tan.UI.TicketItemView>();
            tplView.AutoBind();

            ScrollRect sr = list.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = true;
            sr.vertical = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = false;
            sr.viewport = list;
            sr.content = content;

            Tan.UI.FixedItemSnapScroll snap = list.gameObject.AddComponent<Tan.UI.FixedItemSnapScroll>();
            snap.content = content;
            snap.itemTemplate = item;
            snap.spacing = spacing;
            snap.pitch = step;        // 一格 = 卡宽 + 间距（item 实体比卡宽，含价格条外扩）
            item.gameObject.SetActive(false);

            // 编辑器预览和运行时都走组件的 SetCount()，这样 _items 由组件自己维护，吸附直接可用
            snap.SetCount(Mathf.Max(0, initialCount));

            Debug.Log("[FigmaScene] 列表 " + listName + "  item " + itemW.ToString("0.#") + "x" + itemH.ToString("0.#")
                + "  步长 " + step.ToString("0.#") + "  预览 " + initialCount + " 个");
        }

        /// <summary>
        /// 生成「循环横向游戏列表」：
        ///   GameList/Viewport(RectMask2D)/Track/ItemTemplate(243x158：Icon 裁剪 + Badge)
        ///   + SelectionFrame（69:3620 整图 215x153，不被裁切）
        ///   + SelectionLabel（黄条 69:3624 + 名称/星标 69:3651）
        ///   + 左右箭头 Button（69:3617 / 69:3618）。
        /// 循环取模、弧形（Z 深度）、吸附与点击居中由 LoopingItemCarousel 负责。
        /// </summary>
        static void BuildGameList(RectTransform parent, SpecDoc spec, Vector2 parentOrigin, TMP_FontAsset font)
        {
            FigmaSceneConfig.GameListCfg gl = Cfg.lists.gameList;
            SpecNode card, art, frame, bar, label, badge, arrowL, arrowR;
            float cx, cy, ax, ay, fx, fy, bx, by, lx, ly, gx, gy, alx, aly, arx, ary;
            if (!FindAbsolute(spec.children, gl.template, 0f, 0f, out card, out cx, out cy))
            {
                Debug.LogWarning("[FigmaScene] 游戏列表找不到模板卡 " + gl.template);
                return;
            }
            FindAbsolute(spec.children, gl.icon, 0f, 0f, out art, out ax, out ay);
            FindAbsolute(spec.children, gl.frame, 0f, 0f, out frame, out fx, out fy);
            FindAbsolute(spec.children, gl.labelBar, 0f, 0f, out bar, out bx, out by);
            FindAbsolute(spec.children, gl.nameRow, 0f, 0f, out label, out lx, out ly);
            FindAbsolute(spec.children, gl.badge, 0f, 0f, out badge, out gx, out gy);
            FindAbsolute(spec.children, gl.arrowLeft, 0f, 0f, out arrowL, out alx, out aly);
            FindAbsolute(spec.children, gl.arrowRight, 0f, 0f, out arrowR, out arx, out ary);

            // 尺寸取「最外侧那张卡」（243.1x158.3）：它摆在 z=0 平面上，投影后就是设计稿里的大卡；
            // 中间那张往 z+depthCenter 推远，投影自然缩到 ~200x130，与设计稿的「中心小、两侧大」一致。
            float cardW = gl.cardWidth;
            float cardH = gl.cardHeight;
            float xStep = gl.xStep;
            int slots = Mathf.Max(3, gl.visibleSlots);
            float depthCenter = gl.depthCenter;
            float depthEdge = gl.depthEdge;
            float camDist = 1077f * 0.5f / Mathf.Tan(30f * Mathf.Deg2Rad);

            float viewW = xStep * (slots - 1) + cardW;
            float centerX = cx + card.rect.w * 0.5f;
            float centerY = cy + card.rect.h * 0.5f;
            float kCenter = (camDist + depthCenter) / camDist;   // 中心槽投影缩小的倒数

            RectTransform viewport = NewRect("node", parent, "Viewport");
            viewport.anchorMin = new Vector2(0f, 1f);
            viewport.anchorMax = new Vector2(0f, 1f);
            viewport.pivot = new Vector2(0.5f, 0.5f);
            // 视口只用来横向裁切（挡循环瞬移）；纵向要放得下「选中框 + 卡下方的黄条标签」，
            // 标签在卡中心下方 ~68，加上自身高度与 slot 的透视 y 补偿，取 360 足够。
            viewport.sizeDelta = new Vector2(viewW, 360f);
            viewport.anchoredPosition = new Vector2(centerX - parentOrigin.x, -(centerY - parentOrigin.y));
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform track = NewRect("node", viewport, "Track");
            track.anchorMin = new Vector2(0.5f, 0.5f);
            track.anchorMax = new Vector2(0.5f, 0.5f);
            track.pivot = new Vector2(0.5f, 0.5f);
            track.sizeDelta = new Vector2(viewW, cardH);
            track.anchoredPosition = Vector2.zero;

            RectTransform tpl = NewRect("node", track, "ItemTemplate");
            tpl.anchorMin = new Vector2(0.5f, 0.5f);
            tpl.anchorMax = new Vector2(0.5f, 0.5f);
            tpl.pivot = new Vector2(0.5f, 0.5f);
            tpl.sizeDelta = new Vector2(cardW, cardH);
            tpl.anchoredPosition = Vector2.zero;

            // 选中框做成 **每个 item 的子节点**（默认隐藏）：跟着卡片一起移动/缩放，
            // 由 LoopingItemCarousel 在“停稳且处于中心”时打开，滑动过程中全部隐藏。
            SpecNode frameYellow;
            float fyx, fyy;
            FindAbsolute(spec.children, gl.frameYellow, 0f, 0f, out frameYellow, out fyx, out fyy);
            if (frameYellow != null && !string.IsNullOrEmpty(frameYellow.sprite))
            {
                Sprite fs = LoadSprite(frameYellow.sprite);
                GameObject fg = new GameObject("SelectionFrame", typeof(RectTransform), typeof(Image));
                RectTransform frt = (RectTransform)fg.transform;
                frt.SetParent(tpl, false);
                frt.SetSiblingIndex(0);          // 垫在卡片下面：露出来的那圈就是黄环
                frt.anchorMin = new Vector2(0.5f, 0.5f);
                frt.anchorMax = new Vector2(0.5f, 0.5f);
                frt.pivot = new Vector2(0.5f, 0.5f);
                frt.sizeDelta = new Vector2(cardW * 1.075f, cardH * 1.075f);
                frt.anchoredPosition = Vector2.zero;
                Image fi = fg.GetComponent<Image>();
                fi.sprite = fs;
                fi.raycastTarget = false;
                fg.SetActive(false);
            }

            // 卡片图：圆角矩形裁剪 + 等比填充
            RectTransform iconClip = NewRect("node", tpl, "IconClip");
            iconClip.anchorMin = Vector2.zero;
            iconClip.anchorMax = Vector2.one;
            iconClip.offsetMin = Vector2.zero;
            iconClip.offsetMax = Vector2.zero;
            iconClip.gameObject.AddComponent<RectMask2D>();

            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            RectTransform iconRt = (RectTransform)iconGo.transform;
            iconRt.SetParent(iconClip, false);
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = Vector2.zero;
            Sprite artSprite = (art != null && !string.IsNullOrEmpty(art.sprite)) ? LoadSprite(art.sprite) : null;
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = artSprite;
            iconImg.raycastTarget = true;   // 卡片本身要能点（点击弹到中间）
            if (artSprite != null && artSprite.rect.height > 1f)
            {
                float aspect = artSprite.rect.width / artSprite.rect.height;
                iconRt.sizeDelta = new Vector2(cardW, cardW / Mathf.Max(0.01f, aspect));
            }
            else iconRt.sizeDelta = new Vector2(cardW, cardH);

            // 「有更新」角标（画板里挂在第 4 张卡右上，取它相对那张卡的偏移平移到模板上）
            if (badge != null)
            {
                const float card4Left = 1088.2f, card4Top = 836.3f;
                float bAbsX = cx + (gx - card4Left);
                float bAbsY = cy + (gy - card4Top);
                BuildSpecChild(tpl, badge, bAbsX, bAbsY, cx, cy, card.rect.w, card.rect.h, font);
                GameObject badgeGo;
                if (s_built.TryGetValue(gl.badge, out badgeGo) && badgeGo != null) badgeGo.name = "Badge";
            }

            // 选中标签：黄条 + 名称/星标，同样是 **item 的子节点**（默认隐藏），跟着卡片走
            RectTransform selLabel = NewRect("node", tpl, "Label");
            selLabel.anchorMin = new Vector2(0.5f, 0.5f);
            selLabel.anchorMax = new Vector2(0.5f, 0.5f);
            selLabel.pivot = new Vector2(0.5f, 0.5f);
            float lbW = (bar != null ? bar.rect.w : 214.75f) * kCenter;
            float lbH = (bar != null ? bar.rect.h : 47.7f) * kCenter;
            selLabel.sizeDelta = new Vector2(lbW, lbH);
            // 设计稿：卡中心 903、黄条中心 958.85 → 黄条相对卡中心下移 55.85（按卡宽等比换算到模板尺寸）
            float labelDrop = 55.85f * (cardW / 200f);
            selLabel.anchoredPosition = new Vector2(0f, -labelDrop);

            if (bar != null)
            {
                float ox = bar.rect.x, oy = bar.rect.y;
                bar.rect.x = 0f; bar.rect.y = 0f;
                bar.rect.w = lbW; bar.rect.h = lbH;
                BuildNode(bar, selLabel, font, 0f, 0f, lbW, lbH, lbW, lbH, 0f, 0f);
                bar.rect.x = ox; bar.rect.y = oy; bar.rect.w = 214.75f; bar.rect.h = 47.7f;
            }
            if (label != null)
            {
                // 名称/星标：按它在黄条里的相对位置摆
                float relX = lx - bx, relY = ly - by;
                BuildSpecChild(selLabel, label, relX, relY, 0f, 0f, lbW, lbH, font);
                GameObject nameGo;
                if (s_built.TryGetValue(gl.nameText, out nameGo) && nameGo != null) nameGo.name = "Name";
                GameObject starGo;
                if (s_built.TryGetValue(gl.starGroup, out starGo) && starGo != null) starGo.name = "Star";
            }
            selLabel.gameObject.SetActive(false);   // 只有“停稳且居中”的那一项才显示

            // 箭头
            Button prevBtn = null, nextBtn = null;
            if (arrowL != null)
            {
                BuildSpecChild(parent, arrowL, alx, aly, parentOrigin.x, parentOrigin.y, parent.sizeDelta.x, parent.sizeDelta.y, font);
                GameObject go; s_built.TryGetValue(gl.arrowLeft, out go);
                prevBtn = MakeArrowButton(go);
            }
            if (arrowR != null)
            {
                BuildSpecChild(parent, arrowR, arx, ary, parentOrigin.x, parentOrigin.y, parent.sizeDelta.x, parent.sizeDelta.y, font);
                GameObject go; s_built.TryGetValue(gl.arrowRight, out go);
                nextBtn = MakeArrowButton(go);
            }

            // 循环列表组件
            Tan.UI.LoopingItemCarousel car = viewport.gameObject.AddComponent<Tan.UI.LoopingItemCarousel>();
            car.viewport = viewport;
            car.track = track;
            car.itemTemplate = tpl;
            car.arrowPrev = prevBtn;
            car.arrowNext = nextBtn;
            car.visibleSlots = slots;
            car.xStep = xStep;
            car.depthCenter = depthCenter;
            car.depthEdge = depthEdge;
            // 透视补偿用同一套相机参数，保证「Z 推远的卡片在屏幕上仍落在设计基准线上」
            car.perspectiveDistance = camDist;
            // 选中框/选中标签已改为 item 的子节点（见 BuildGameList 里 SelectionFrame / Label），
            // 不再使用全局跟随节点，这里保持为 null。
            car.selectionFrame = null;
            car.selectionLabel = null;
            car.selectionName = null;

            // item 视图组件：模板上挂一个，克隆体自动继承
            Tan.UI.GameItemView tplView = tpl.gameObject.AddComponent<Tan.UI.GameItemView>();
            tplView.AutoBind();
            tpl.gameObject.SetActive(false);

            // 5 条 demo 数据：让编辑器里也能看到弧形与选中框
            var demo = new List<Tan.UI.GameItemData>();
            List<string> names = Cfg.lists.gameList.demoNames;
            int updateIndex = Cfg.lists.gameList.demoUpdateIndex;
            for (int i = 0; i < names.Count; i++)
                demo.Add(new Tan.UI.GameItemData { name = names[i], icon = artSprite, hasUpdate = i == updateIndex });

            // 同一份数据也写进组件的预览列表：运行时没人调 SetItems 时用它兜底，
            // 否则 _items 为空 → Layout 提前 return → 槽位不会摆位（运行后全叠在中间）
            car.previewItems = new List<Tan.UI.GameItemData>(demo);
            car.SetItems(demo, 0);

            Debug.Log("[FigmaScene] 游戏列表：卡 " + cardW.ToString("0.#") + "x" + cardH.ToString("0.#")
                + "  步长 " + xStep + "  槽 " + slots + "  item " + car.Count + " 条");
        }

        static Button MakeArrowButton(GameObject go)
        {
            if (go == null) return null;
            Image img = go.GetComponent<Image>();
            if (img != null) img.raycastTarget = true;
            Button b = go.GetComponent<Button>();
            if (b == null) b = go.AddComponent<Button>();
            if (img != null) b.targetGraphic = img;
            b.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = b.colors;
            cb.normalColor = Color.white;
            cb.disabledColor = Color.white;
            b.colors = cb;
            return b;
        }

        static void BuildSpecChild(RectTransform parent, SpecNode node, float absX, float absY,
            float originX, float originY, float pw, float ph, TMP_FontAsset font)
        {
            float ox = node.rect.x, oy = node.rect.y;
            node.rect.x = absX - originX;
            node.rect.y = absY - originY;
            BuildNode(node, parent, font, 0f, 0f, pw, ph, pw, ph, 0f, 0f);
            node.rect.x = ox;
            node.rect.y = oy;
        }

        /// <summary>
        /// 把「价格行」改造成可点的购买按钮：
        ///   底图（Figma 导出的 anniu1 2）+ Button + TicketPriceTag
        ///   └─ PriceText（TMP + ContentSizeFitter 自适应宽度）
        ///       └─ Bean（元豆图标，锚在文本右侧，随文本宽度移动）
        /// 灰态暂时用 Button.disabledColor 做灰度乘色（真正灰态贴图需要 Figma 重新授权后导出 btn_goumai-hui）。
        /// </summary>
        static void BuildPriceButton(string rowId, string bgId, string textId, string beanId)
        {
            GameObject rowGo, bgGo, txtGo, beanGo;
            if (!s_built.TryGetValue(rowId, out rowGo) || rowGo == null) return;
            RectTransform row = (RectTransform)rowGo.transform;

            Image bg = null;
            if (!string.IsNullOrEmpty(bgId) && s_built.TryGetValue(bgId, out bgGo) && bgGo != null) bg = bgGo.GetComponent<Image>();
            if (bg == null) bg = rowGo.GetComponent<Image>();
            if (bg != null) bg.raycastTarget = true;

            Button btn = rowGo.GetComponent<Button>();
            if (btn == null) btn = rowGo.AddComponent<Button>();
            if (bg != null) btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.96f, 0.96f, 0.96f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.disabledColor = Color.white;   // 灰态由 TicketPriceTag 换美术，不再靠 ColorTint 压暗
            cb.colorMultiplier = 1f;
            btn.colors = cb;
            try { btn.navigation = new Navigation { mode = Navigation.Mode.None }; } catch { }

            TMP_Text txt = null;
            if (!string.IsNullOrEmpty(textId) && s_built.TryGetValue(textId, out txtGo) && txtGo != null)
                txt = txtGo.GetComponent<TMP_Text>();
            RectTransform bean = null;
            if (!string.IsNullOrEmpty(beanId) && s_built.TryGetValue(beanId, out beanGo) && beanGo != null)
                bean = (RectTransform)beanGo.transform;

            if (txt == null) return;

            RectTransform trt = txt.rectTransform;
            trt.SetParent(row, false);
            trt.SetAsLastSibling();
            trt.anchorMin = new Vector2(0.5f, 0.5f);
            trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = Vector2.zero;
            txt.alignment = TextAlignmentOptions.Center;
            txt.enableWordWrapping = false;
            txt.enableAutoSizing = false;
            trt.name = "PriceText";

            ContentSizeFitter fit = trt.gameObject.GetComponent<ContentSizeFitter>();
            if (fit == null) fit = trt.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            if (bean != null)
            {
                bean.SetParent(trt, false);
                bean.SetAsLastSibling();
                bean.name = "Bean";
            }

            Tan.UI.TicketPriceTag tag = rowGo.GetComponent<Tan.UI.TicketPriceTag>();
            if (tag == null) tag = rowGo.AddComponent<Tan.UI.TicketPriceTag>();
            tag.priceText = txt;
            tag.bean = bean;

            // 可用 / 灰置两套美术：底图与元豆各一对，价格文字颜色也成对
            Image beanImg = bean != null ? bean.GetComponent<Image>() : null;
            tag.normalArt = bg != null ? bg.sprite : null;
            tag.disableArt = AssetDatabase.LoadAssetAtPath<Sprite>(PriceGrayArtPath);
            tag.beanNormal = beanImg != null ? beanImg.sprite : null;
            tag.beanDisabled = AssetDatabase.LoadAssetAtPath<Sprite>(PriceGrayBeanPath);
            tag.textNormal = txt.color;
            tag.textDisabled = new Color(0.31f, 0.31f, 0.31f, 1f);   // Figma 126:6843 fill = #4F4F4F
            if (tag.disableArt == null)
                Debug.LogWarning("[FigmaScene] 灰态价格条缺失: " + PriceGrayArtPath);
            tag.Apply();
        }

        static void RenameRoles(string[] renames)
        {
            if (renames == null) return;
            for (int i = 0; i < renames.Length; i++)
            {
                if (string.IsNullOrEmpty(renames[i])) continue;
                int bar = renames[i].IndexOf('|');
                if (bar <= 0) continue;
                string id = renames[i].Substring(0, bar);
                string role = renames[i].Substring(bar + 1);
                GameObject go;
                if (s_built.TryGetValue(id, out go) && go != null) go.name = role;
            }
        }

        /// <summary>
        /// 把竖排「游戏标签」重排成可切换的 toggle 组（配置见 FigmaSceneConfig.NavCfg）。
        ///
        /// 设计稿里这条导航是平铺的几张图：被选中那一项 = 高亮底板 + 箭头装饰 + 白字，
        /// 其余项 = 纯文字。所以不能直接点，得先重排成
        ///   NavTabs/Tab_i/{Highlight, Label}
        /// 每项一个透明 Image + Button 当点击区，高亮组整体显隐，文案换颜色。
        /// </summary>
        static void BuildNav(RectTransform moduleRoot, TMP_FontAsset font)
        {
            FigmaSceneConfig.NavCfg nav = Cfg.nav;
            if (nav == null || nav.tabs == null || nav.tabs.Count == 0 || moduleRoot == null) return;

            float slotW = nav.slotWidth > 1f ? nav.slotWidth : 114f;
            float slotH = nav.slotHeight > 1f ? nav.slotHeight : 125f;
            int count = nav.tabs.Count;

            RectTransform navRoot = NewRect("NavTabs", moduleRoot, "NavTabs");
            navRoot.anchorMin = new Vector2(0f, 1f);
            navRoot.anchorMax = new Vector2(0f, 1f);
            navRoot.pivot = new Vector2(0.5f, 0.5f);
            navRoot.sizeDelta = new Vector2(slotW, slotH * count);
            navRoot.anchoredPosition = new Vector2(nav.originX + slotW * 0.5f, -(nav.originY + slotH * count * 0.5f));

            var group = navRoot.gameObject.AddComponent<Tan.UI.FigmaNavTabGroup>();
            var tabs = new Tan.UI.FigmaNavTabGroup.Tab[count];
            // 挪走子节点后可能变空的旧父节点（Figma 里「敬请期待」那层壳），最后清掉
            var emptied = new List<Transform>();
            var report = new StringBuilder();

            for (int i = 0; i < count; i++)
            {
                FigmaSceneConfig.NavTabCfg def = nav.tabs[i];
                if (def == null) continue;

                string tabName = "Tab_" + i + "_" + (string.IsNullOrEmpty(def.name) ? "tab" : def.name);
                RectTransform item = NewRect(tabName, navRoot, tabName);
                item.anchorMin = new Vector2(0f, 1f);
                item.anchorMax = new Vector2(0f, 1f);
                item.pivot = new Vector2(0.5f, 0.5f);
                item.sizeDelta = new Vector2(slotW, slotH);
                item.anchoredPosition = new Vector2(slotW * 0.5f, -(i * slotH + slotH * 0.5f));

                // 点击区：全透明 Image（必须有 Graphic 才收得到 UI 射线）
                var hit = item.gameObject.AddComponent<Image>();
                hit.color = new Color(1f, 1f, 1f, 0f);
                hit.raycastTarget = true;

                Button btn = null;
                if (!def.disabled)
                {
                    btn = item.gameObject.AddComponent<Button>();
                    btn.targetGraphic = hit;
                    btn.transition = Selectable.Transition.None;
                    s_buttons++;
                }

                // 高亮组：优先用已经拼进模块的那一组，其次用独立 spec 现场拼一份
                GameObject hl = null;
                if (!string.IsNullOrEmpty(def.highlightId)) s_built.TryGetValue(def.highlightId, out hl);
                if (hl == null && !string.IsNullOrEmpty(def.highlightSpec) && File.Exists(def.highlightSpec))
                {
                    try
                    {
                        SpecDoc hs = JsonConvert.DeserializeObject<SpecDoc>(File.ReadAllText(def.highlightSpec));
                        if (hs != null && hs.children != null && hs.children.Count > 0)
                        {
                            RectTransform hr = BuildGroupUnder(item, "Highlight", hs.children, font, 0f, 0f, true);
                            hl = hr.gameObject;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[FigmaScene] 导航高亮 spec 读取失败: " + def.highlightSpec + " → " + e.Message);
                    }
                }
                if (hl != null)
                {
                    Transform oldParent = hl.transform.parent;
                    hl.transform.SetParent(item, true);
                    if (oldParent != null) emptied.Add(oldParent);
                }

                // 文案：挪进槽位，压在高亮底板之上
                TMP_Text label = null;
                GameObject labelGo = null;
                if (!string.IsNullOrEmpty(def.labelId)) s_built.TryGetValue(def.labelId, out labelGo);
                if (labelGo == null)
                {
                    Debug.LogWarning("[FigmaScene] 导航项「" + def.name + "」找不到文案节点 " + def.labelId);
                }
                else
                {
                    Transform oldParent = labelGo.transform.parent;
                    labelGo.transform.SetParent(item, true);
                    labelGo.transform.SetAsLastSibling();
                    if (oldParent != null) emptied.Add(oldParent);
                    label = labelGo.GetComponent<TMP_Text>();
                }

                tabs[i] = new Tan.UI.FigmaNavTabGroup.Tab
                {
                    id = def.name,
                    highlight = hl,
                    label = label,
                    button = btn,
                    disabled = def.disabled,
                };

                report.AppendLine("  Tab_" + i + "  " + (def.name ?? "-")
                    + "   高亮=" + (hl != null ? hl.name : "无")
                    + "   文案=" + (label != null ? label.name : "无")
                    + (def.disabled ? "   [禁用]" : string.Empty));
            }

            group.tabs = tabs;
            group.defaultIndex = Mathf.Clamp(nav.defaultIndex, 0, Mathf.Max(0, count - 1));
            group.selectedColor = ParseColor(nav.selectedColor, new Color(1f, 1f, 1f, 0.655f));
            group.normalColor = ParseColor(nav.normalColor, new Color(0.447f, 0.745f, 0.745f, 1f));
            group.Select(group.defaultIndex);   // 编辑器里直接刷成保存态，运行时 Awake 只兜底

            // 清掉被搬空的外壳（比如只包一句「敬请期待」的那个 Frame）
            foreach (Transform t in emptied)
            {
                if (t != null && t != moduleRoot && t.childCount == 0) UnityEngine.Object.DestroyImmediate(t.gameObject);
            }

            Debug.Log("[FigmaScene] 导航 toggle: " + navRoot.name + " " + count + " 项，默认选中 " + group.defaultIndex
                + "\n" + report);
        }

        static RectTransform BuildGroupUnder(RectTransform parent, string groupName, List<SpecNode> members,
            TMP_FontAsset font, float parentAbsX, float parentAbsY, bool active)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (SpecNode m in members)
            {
                minX = Mathf.Min(minX, m.rect.x);
                minY = Mathf.Min(minY, m.rect.y);
                maxX = Mathf.Max(maxX, m.rect.x + m.rect.w);
                maxY = Mathf.Max(maxY, m.rect.y + m.rect.h);
            }
            float bw = Mathf.Max(1f, maxX - minX);
            float bh = Mathf.Max(1f, maxY - minY);

            RectTransform gr = NewRect(groupName, parent, groupName);
            gr.anchorMin = new Vector2(0f, 1f);
            gr.anchorMax = new Vector2(0f, 1f);
            gr.pivot = new Vector2(0.5f, 0.5f);
            gr.sizeDelta = new Vector2(bw, bh);
            gr.anchoredPosition = new Vector2(minX - parentAbsX + bw * 0.5f, -(minY - parentAbsY + bh * 0.5f));

            foreach (SpecNode m in members)
            {
                float ox = m.rect.x, oy = m.rect.y;
                m.rect.x -= minX;
                m.rect.y -= minY;
                BuildNode(m, gr, font, 0f, 0f, bw, bh, bw, bh, 0f, 0f);
                m.rect.x = ox;
                m.rect.y = oy;
            }

            gr.gameObject.SetActive(active);
            return gr;
        }

        // parentAbs* = 父节点在 Figma 绝对坐标下的 bbox（旋转后 AABB）；parentOwn* = 父节点自身未旋转的尺寸
        // parentRot = 父节点旋转（Figma 度数，顺时针为正）
        static void BuildNode(SpecNode n, Transform parent, TMP_FontAsset font,
            float parentAbsX, float parentAbsY, float parentAbsW, float parentAbsH,
            float parentOwnW, float parentOwnH, float parentNetRot, float parentWorldZ)
        {
            if (n == null) return;
            s_created++;

            float ownW = n.size != null && n.size.w > 0f ? n.size.w : n.rect.w;
            float ownH = n.size != null && n.size.h > 0f ? n.size.h : n.rect.h;
            float bboxW = Mathf.Max(0.01f, n.rect.w);
            float bboxH = Mathf.Max(0.01f, n.rect.h);

            float absX = parentAbsX + n.rect.x;
            float absY = parentAbsY + n.rect.y;
            float absW = Mathf.Max(0.01f, n.rect.w);
            float absH = Mathf.Max(0.01f, n.rect.h);

            RectTransform rt = NewRect("node", parent, CleanName(n));
            if (!string.IsNullOrEmpty(n.figmaId)) s_built[n.figmaId] = rt.gameObject;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(ownW, ownH);

            // Figma 的 rect 是「父级 bbox 差值」。要还原成 Unity 的 anchoredPosition：
            // 1) 先求「子节点中心 - 父节点中心」的向量（Figma 绝对坐标，y 向下）；
            // 2) 换到 Unity 局部坐标（y 向上），再按父节点的**实际世界朝向**反向旋回来；
            // 3) 减掉锚点（父级左上角）的局部位置。
            float pbw = Mathf.Max(0.01f, parentAbsW);
            float pbh = Mathf.Max(0.01f, parentAbsH);
            float pw = parentOwnW > 0.01f ? parentOwnW : pbw;
            float ph = parentOwnH > 0.01f ? parentOwnH : pbh;

            // Figma 的 rotation 是「相对父级」的；沿链路累加得到净旋转。
            float netRot = n.rotationDeg + parentNetRot;

            // 关键：/v1/images 导出的是「已按净旋转画好、再按旋转后 bbox 裁切」的图，
            // 所以带切图的节点在 Unity 里必须保持轴对齐（不再旋转）；文字 / 纯色 / 分组才跟随净旋转。
            bool hasSprite = !string.IsNullOrEmpty(n.sprite);
            float worldZ = hasSprite ? 0f : -netRot;           // Unity 的 z 顺时针为负
            if (hasSprite && Mathf.Abs(netRot) > 0.01f) s_preRotated++;
            // 镜像判定看「父级是否转 180°」：父级翻了，子节点的 rect 落在镜像坐标系里，
            // 切图留白的上/左要取原来的下/右。
            float pNorm = Mathf.Repeat(Mathf.Abs(parentWorldZ), 360f);
            s_spriteMirror = hasSprite && Mathf.Abs(pNorm - 180f) < 1.5f;

            float dx = n.rect.x + absW * 0.5f - pbw * 0.5f;
            float dy = n.rect.y + absH * 0.5f - pbh * 0.5f;
            float vx = dx;
            float vy = -dy;                                    // 转到 y 向上
            // spec 的 rect 本身就是「父级局部坐标」，父级的旋转在 Unity 里会自动叠加到子节点上，
            // 所以这里**不能再**把偏移量反向旋转一次（曾导致 180° 卡片里的蓝色底板整体翻到对面）。
            rt.anchoredPosition = new Vector2(vx + pw * 0.5f, vy - ph * 0.5f);

            float localZ = worldZ - parentWorldZ;
            if (Mathf.Abs(localZ) > 0.001f) rt.localEulerAngles = new Vector3(0f, 0f, localZ);

            // ---- 双态按钮（可用 / 禁用）：容器 + 两张整颗烘焙图互斥显隐，默认可用态 ----
            string[] statePaths;
            if (ButtonStates.TryGetValue(n.figmaId, out statePaths))
            {
                Sprite sAble = AssetDatabase.LoadAssetAtPath<Sprite>(statePaths[0]);
                Sprite sDis = AssetDatabase.LoadAssetAtPath<Sprite>(statePaths[1]);
                if (sAble != null && sDis != null)
                {
                    rt.gameObject.name = "btn_jinruhui";
                    Image able = AddStateImage(rt, "btn_jinruhui_Able", sAble, true);
                    AddStateImage(rt, "btn_jinruhui_Disable", sDis, false);
                    Button sb = rt.gameObject.AddComponent<Button>();
                    sb.targetGraphic = able;
                    sb.transition = Selectable.Transition.None;
                    s_buttons++;
                    s_bakedButtons++;
                    return;
                }
                Debug.LogWarning("[FigmaScene] 双态按钮图缺失: " + statePaths[0]);
            }

            // ---- 固定文案按钮：整颗按约定烘焙成一张图，不拆层级 ----
            // 约定（用户 2026-12-01 指定）：文字不会动态变更的按钮 → 底图+装饰+文字整体出图；
            // 文字要变更的 → 只出底图、文字用 TMP 盖；不确定就问。
            string bakedPath;
            if (BakedButtons.TryGetValue(n.figmaId, out bakedPath))
            {
                Sprite bs = AssetDatabase.LoadAssetAtPath<Sprite>(bakedPath);
                if (bs != null)
                {
                    // 名字直接用切图名（btn_xiufu / btn_shezhi / btn_queding / btn_quxiao），便于外部按名字绑事件
                    rt.gameObject.name = System.IO.Path.GetFileNameWithoutExtension(bakedPath).Replace("@2x", "");
                    Image bi = rt.gameObject.AddComponent<Image>();
                    bi.sprite = bs;
                    bi.type = Image.Type.Simple;
                    bi.raycastTarget = true;
                    Button bb = rt.gameObject.AddComponent<Button>();
                    bb.targetGraphic = bi;
                    bb.transition = Selectable.Transition.ColorTint;
                    ColorBlock bcb = bb.colors;
                    bcb.normalColor = Color.white;
                    bcb.highlightedColor = new Color(1f, 1f, 1f, 0.92f);
                    bcb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
                    bcb.selectedColor = Color.white;
                    bcb.fadeDuration = 0.06f;
                    bb.colors = bcb;
                    s_buttons++;
                    s_bakedButtons++;
                    return;     // 烘焙按钮不再建子节点
                }
                Debug.LogWarning("[FigmaScene] 烘焙按钮图缺失: " + bakedPath);
            }

            // ---- 检查结果图标：整颗烘焙 + Ok/Ng 两个 Image 互斥显隐（当成 toggle 用）----
            if (ResultIcons.ContainsKey(n.figmaId))
            {
                bool ok = ResultIcons[n.figmaId];
                Sprite sOk = AssetDatabase.LoadAssetAtPath<Sprite>(IconOkPath);
                Sprite sNg = AssetDatabase.LoadAssetAtPath<Sprite>(IconNgPath);
                if (sOk != null && sNg != null)
                {
                    rt.gameObject.name = "Result";
                    // 勾叉切图本身是正的：把容器世界朝向拉回 0（父链若带 180°，这里抵消掉），否则图标会翻转
                    rt.localEulerAngles = new Vector3(0f, 0f, -parentWorldZ);
                    Vector2 sz = rt.sizeDelta;
                    AddResultImage(rt, "Result_Ok", sOk, sz, ok);
                    AddResultImage(rt, "Result_Ng", sNg, sz, !ok);
                    s_bakedIcons++;
                    return;     // 勾叉不再由底层圆/线拼
                }
                Debug.LogWarning("[FigmaScene] 勾叉贴图缺失: " + IconOkPath + " / " + IconNgPath);
            }

            // ---- 检查项序号「黄圈 + 数字」：整颗烘焙（数字固定），同样把世界朝向拉回 0 ----
            string badgePath;
            if (BakedBadges.TryGetValue(n.figmaId, out badgePath))
            {
                Sprite bg = AssetDatabase.LoadAssetAtPath<Sprite>(badgePath);
                if (bg != null)
                {
                    rt.gameObject.name = "Badge";
                    rt.localEulerAngles = new Vector3(0f, 0f, -parentWorldZ);
                    Image gi = rt.gameObject.AddComponent<Image>();
                    gi.sprite = bg;
                    gi.type = Image.Type.Simple;
                    gi.raycastTarget = false;
                    s_bakedBadges++;
                    return;     // 圈和数字不再拆
                }
                Debug.LogWarning("[FigmaScene] 序号贴图缺失: " + badgePath);
            }

            // ---- 门票卡「图标底 + 票图」：整块烘焙（Figma 节点直出），不再拆底图/纹理/票面 ----
            string iconAreaPath;
            if (BakedIconAreas.TryGetValue(n.figmaId, out iconAreaPath))
            {
                Sprite ip = AssetDatabase.LoadAssetAtPath<Sprite>(iconAreaPath);
                if (ip != null)
                {
                    rt.gameObject.name = "IconArea";
                    rt.localEulerAngles = new Vector3(0f, 0f, -parentWorldZ);
                    Image ii = rt.gameObject.AddComponent<Image>();
                    ii.sprite = ip;
                    ii.type = Image.Type.Simple;
                    ii.raycastTarget = false;
                    rt.sizeDelta = new Vector2(ip.rect.width * 0.5f, ip.rect.height * 0.5f);
                    s_images++;
                    s_bakedIconAreas++;
                    return;
                }
                Debug.LogWarning("[FigmaScene] 图标底贴图缺失: " + iconAreaPath);
            }

            // ---- 纯装饰矢量（星标等）：整组烘焙成一张图 ----
            string bakedSpritePath;
            if (BakedSprites.TryGetValue(n.figmaId, out bakedSpritePath))
            {
                Sprite bs = AssetDatabase.LoadAssetAtPath<Sprite>(bakedSpritePath);
                if (bs != null)
                {
                    rt.gameObject.name = "Star";
                    rt.localEulerAngles = new Vector3(0f, 0f, -parentWorldZ);
                    Image bi = rt.gameObject.AddComponent<Image>();
                    bi.sprite = bs;
                    bi.type = Image.Type.Simple;
                    bi.raycastTarget = false;
                    s_images++;
                    s_bakedSprites++;
                    return;
                }
                Debug.LogWarning("[FigmaScene] 装饰贴图缺失: " + bakedSpritePath);
            }

            // ---- 文本 ----
            if (n.type == "text" && n.text != null)
            {
                BuildText(rt, n, font);
            }
            else
            {
                BuildGraphic(rt, n);
            }

            if (n.opacity < 0.999f)
            {
                CanvasGroup cg = rt.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = n.opacity;
            }

            if (n.clip)
            {
                // Figma 的 "Mask group" 语义：第一个子节点是**遮罩形状本身**，它自己不被裁剪，其余子节点才被它裁。
                // 所以这里不直接给 rt 挂 RectMask2D（那样会把遮罩形状一起裁掉——左右两张卡的蓝色外框正是这么消失的），
                // 而是稍后建一个满尺寸容器挂 RectMask2D，只包住第 2 个及之后的子节点。
            }

            if (IsButtonName(n.name))
            {
                Image target = rt.GetComponent<Image>();
                if (target == null)
                {
                    target = rt.gameObject.AddComponent<Image>();
                    target.color = new Color(1f, 1f, 1f, 0f);
                }
                // targetGraphic 必须可被射线命中，否则 Button 收不到点击
                target.raycastTarget = true;
                Button btn = rt.gameObject.AddComponent<Button>();
                btn.targetGraphic = target;
                btn.transition = Selectable.Transition.ColorTint;
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1f, 1f, 1f, 0.92f);
                cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
                cb.selectedColor = Color.white;
                cb.fadeDuration = 0.06f;
                btn.colors = cb;
                s_buttons++;
            }

            float childNetRot = netRot;
            float childWorldZ = worldZ;
            int firstChild = 0;
            Transform childParent = rt;

            // Figma 的裁剪组有两种形态：
            //  a) 组内有 ≥2 个子节点：第 0 个是遮罩形状本身，它不被裁剪，其余被它裁；
            //  b) 组内只有 1 个子节点：遮罩就是组自身（isMask 落在组上），子节点全部被裁剪。
            // 两种情况都不能直接给 rt 挂 RectMask2D —— 那会把遮罩形状一起裁掉（左右两张卡的蓝色外框就是这样消失的）。
            // 所以统一改成：建一个满尺寸容器挂 RectMask2D，只把「该被裁的」子节点放进去。
            if (n.clip && n.children.Count > 0)
            {
                if (n.children.Count >= 2)
                {
                    BuildNode(n.children[0], rt, font, absX, absY, absW, absH, ownW, ownH, childNetRot, childWorldZ);
                    firstChild = 1;
                }

                RectTransform maskRt = NewRect("mask", rt, "Mask");
                maskRt.anchorMin = Vector2.zero;
                maskRt.anchorMax = Vector2.one;
                maskRt.offsetMin = Vector2.zero;
                maskRt.offsetMax = Vector2.zero;
                maskRt.localEulerAngles = Vector3.zero;
                maskRt.gameObject.AddComponent<RectMask2D>();
                s_masks++;
                childParent = maskRt;
            }

            for (int i = firstChild; i < n.children.Count; i++)
            {
                BuildNode(n.children[i], childParent, font, absX, absY, absW, absH, ownW, ownH, childNetRot, childWorldZ);
            }
        }

        // 读「不透明主体」边界表：路径 → [左,上,右,下,宽,高]
        static void LoadInsets()
        {
            s_insets.Clear();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + InsetsPath));
            if (!File.Exists(path))
            {
                Debug.LogWarning("[FigmaScene] 找不到 insets 表: " + path + "，切图将按像素/2 还原");
                return;
            }
            Newtonsoft.Json.Linq.JObject jo = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (KeyValuePair<string, Newtonsoft.Json.Linq.JToken> kv in jo)
            {
                Newtonsoft.Json.Linq.JArray arr = kv.Value as Newtonsoft.Json.Linq.JArray;
                if (arr == null || arr.Count < 6) continue;
                s_insets[kv.Key] = new float[]
                {
                    (float)arr[0], (float)arr[1], (float)arr[2],
                    (float)arr[3], (float)arr[4], (float)arr[5]
                };
            }
        }

        static void BuildGraphic(RectTransform rt, SpecNode n)
        {
            Color fill = ParseColor(n.color, new Color(1f, 1f, 1f, 0f));

            if (!string.IsNullOrEmpty(n.sprite))
            {
                Sprite sp = LoadSprite(n.sprite);
                if (sp != null)
                {
                    Image img = rt.gameObject.AddComponent<Image>();
                    img.sprite = sp;
                    img.type = Image.Type.Simple;
                    img.preserveAspect = false;
                    img.raycastTarget = false;
                    img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(fill.a <= 0f ? 1f : fill.a));

                    // Figma 导出的切图四周带阴影/发光留白，而且留白是**不对称**的
                    // （例：032 蓝框切图 1045x1116，主体只占 841x912，上边 29 下边 175）。
                    // 直接把整张图铺满节点会让主体缩小 + 偏移（左右卡蓝框就是这样既偏上又偏扁的）。
                    // 正确口径：把切图的「不透明主体」映射到节点的设计框（rect.w/h），再按主体中心与
                    // 纹理中心的差值把图挪回去。insets 表由 Python 预先算好。
                    float[] ins;
                    if (s_insets.TryGetValue(n.sprite, out ins) && ins != null && ins.Length >= 6)
                    {
                        float tw = ins[4], th = ins[5];
                        // 180° 的节点：切图是「旋转后」的位图，留白跟着翻了 → 上/左要取原来的下/右
                        float inLeft = s_spriteMirror ? ins[2] : ins[0];
                        float inTop = s_spriteMirror ? ins[3] : ins[1];
                        float ow = tw - ins[0] - ins[2];
                        float oh = th - ins[1] - ins[3];
                        float bw = Mathf.Max(0.01f, n.rect.w);
                        float bh = Mathf.Max(0.01f, n.rect.h);
                        if (tw > 1f && th > 1f && ow > 1f && oh > 1f)
                        {
                            float sx = bw / ow;
                            float sy = bh / oh;
                            float rectW = tw * sx;
                            float rectH = th * sy;
                            rt.sizeDelta = new Vector2(rectW, rectH);

                            // 直接按「图里不透明主体要对齐节点设计框」反解整张切图矩形的位置，
                            // 不再用中心差值累加（那样在上下留白不对称时会差 2 倍）。
                            // 父级坐标：x 向右、y 向下；锚点=父级左上，pivot=中心。
                            float artLeft = n.rect.x;
                            float artTop = n.rect.y;
                            float rectLeft = artLeft - inLeft * sx;
                            float rectTop = artTop - inTop * sy;
                            rt.anchoredPosition = new Vector2(rectLeft + rectW * 0.5f,
                                                             -(rectTop + rectH * 0.5f));
                            s_insetApplied++;
                            s_images++;
                            return;
                        }
                    }

                    // 没算过 insets 的退化路径：按 @2x 像素还原尺寸，保持中心不变
                    float dw = sp.rect.width / 2f;
                    float dh = sp.rect.height / 2f;
                    Vector2 cur = rt.sizeDelta;
                    if (dw > 1f && dh > 1f && (Mathf.Abs(dw - cur.x) > 2f || Mathf.Abs(dh - cur.y) > 2f))
                    {
                        rt.sizeDelta = new Vector2(dw, dh);
                        s_shadowExpanded++;
                    }
                    s_images++;
                    return;
                }
                s_missing.Add(n.figmaId + " " + n.sprite);
            }

            if (fill.a > 0.001f || n.cornerRadius > 0f)
            {
                Image img = rt.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.color = fill;
                if (n.cornerRadius > 0.5f)
                {
                    // Figma 里「全圆角」会给 999 这种哨兵值；直接用会让九宫格边框大过图本身，
                    // 拉伸后条状底板的圆角被拉成一整块。按短边一半收敛。
                    float rUse = Mathf.Min(n.cornerRadius, Mathf.Min(rt.sizeDelta.x, rt.sizeDelta.y) * 0.5f);
                    if (rUse < 0.5f) rUse = Mathf.Min(rt.sizeDelta.x, rt.sizeDelta.y) * 0.5f;
                    Sprite rs = FigmaUGUI.FigmaRoundedSprite.Get(rUse);
                    if (rs != null)
                    {
                        img.sprite = rs;
                        img.type = Image.Type.Sliced;
                        s_rounded++;
                    }
                }
                else
                {
                    img.sprite = null;
                    img.color = fill;
                }
                // 纯色块用 Sliced + border 时 PPU 已按口径设好；这里不再改 type
                if (img.sprite == null) img.type = Image.Type.Simple;
                s_images++;
            }
        }

        static void BuildText(RectTransform rt, SpecNode n, TMP_FontAsset font)
        {
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;

            // 富文本：Figma 里「剩余内存空间(深灰粗) + 是否有20G(橙)」这种同段局部样式，
            // REST 用 characterStyleOverrides 表示、spec 导成 runs；这里还原成 TMP 的 <color>/<b> 标签。
            string raw = n.text.content ?? string.Empty;
            bool rich = false;
            if (n.text.runs != null && n.text.runs.Count > 0)
            {
                var sb = new StringBuilder();
                int pos = 0;
                foreach (SpecTextRun run in n.text.runs)
                {
                    if (run == null) continue;
                    int s = Mathf.Clamp(run.s, 0, raw.Length);
                    int e = Mathf.Clamp(run.e, s, raw.Length);
                    if (s > pos) sb.Append(raw.Substring(pos, s - pos));
                    if (e > s)
                    {
                        string seg = raw.Substring(s, e - s);
                        if (!string.IsNullOrEmpty(run.c)) seg = "<color=" + run.c + ">" + seg + "</color>";
                        if (run.w >= 600f) seg = "<b>" + seg + "</b>";
                        sb.Append(seg);
                        rich = true;
                    }
                    pos = Mathf.Max(pos, e);
                }
                if (pos < raw.Length) sb.Append(raw.Substring(pos));
                tmp.text = sb.ToString();
            }
            else
            {
                tmp.text = raw;
            }
            tmp.richText = rich;

            tmp.fontSize = Mathf.Max(1f, n.text.size);
            tmp.color = ParseColor(n.text.color, Color.white);
            if (n.text.weight >= 600f) tmp.fontStyle = FontStyles.Bold;
            // 只有「设计上就是多行」的文本框才允许软换行：
            // 按 lineHeight 算这个框能放几行，1 行就关掉 word wrap —— 否则 TMP 的 CJK 断行规则
            // 会在几乎贴边的字符串上多断一次（例：剩余内存空间是否有20G，preferredWidth 215.6 > 框宽 215）。
            float lh = n.text.lineHeight > 1f ? n.text.lineHeight : Mathf.Max(1f, n.text.size) * 1.35f;
            int designLines = Mathf.Max(1, Mathf.RoundToInt(n.rect.h / Mathf.Max(1f, lh)));
            // 设计稿里已经带显式换行（\n）的段落，按设计断行，不让 TMP 再按框宽重排
            bool explicitLines = raw.IndexOf('\n') >= 0;
            tmp.enableWordWrapping = !explicitLines && n.text.wrap && designLines > 1;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.alignment = AlignOf(n.text.align, n.text.valign);
            if (Mathf.Abs(n.text.letterSpacing) > 0.001f)
            {
                tmp.characterSpacing = n.text.letterSpacing / Mathf.Max(1f, n.text.size) * 100f;
            }
            if (n.text.lineHeight > 1f && n.text.size > 1f)
            {
                tmp.lineSpacing = (n.text.lineHeight / n.text.size - 1f) * 100f;
            }
            tmp.enableAutoSizing = false;
            tmp.margin = Vector4.zero;

            // 文字描边（Figma strokes）：TMP 用材质 outline 还原。
            // Figma 的 width 是设计像素（且是 OUTSIDE，视觉上约等于宽度一半），这里换算成 TMP 的 0~1 权重再折算。
            if (n.text.stroke != null && n.text.stroke.width > 0.01f)
            {
                Color sc = ParseColor(n.text.stroke.color, Color.black);
                // Figma 的描边是 OUTSIDE（只往外扩），TMP 的 outline 是双向扩（会吃掉字面）。
                // 工程里没有 Alibaba PuHuiTi，用的是思源黑体，笔画更细，所以描边宽度要压到 0.7 倍左右，
                // 否则描边会把字面整个盖掉（实测 0.25 时 999天 全变蓝）。
                float w01 = Mathf.Clamp(n.text.stroke.width / Mathf.Max(1f, n.text.size) * 0.7f, 0.02f, 0.14f);
                Material outlineMat = new Material(tmp.fontSharedMaterial);
                outlineMat.EnableKeyword("OUTLINE_ON");
                outlineMat.SetFloat(ShaderUtilities.ID_OutlineWidth, w01);
                outlineMat.SetColor(ShaderUtilities.ID_OutlineColor, sc);
                tmp.fontMaterial = outlineMat;
                tmp.SetMaterialDirty();
                s_strokes++;
            }

            // 中文在 TMP 里的字宽比 Figma 略大，单行文本会溢出到相邻元素（如行文案压到状态图标）。
            // 溢出超过 2% 就等比缩一点点字号（最多缩到 80%），保持单行观感。
            if (!tmp.enableWordWrapping)
            {
                tmp.ForceMeshUpdate();
                float prefW = tmp.preferredWidth;
                float boxW = rt.rect.width;
                if (prefW > boxW * 1.02f && prefW > 1f && boxW > 1f)
                {
                    tmp.fontSize = Mathf.Max(n.text.size * 0.8f, n.text.size * boxW / prefW);
                }
            }
            s_texts++;
        }

        static TextAlignmentOptions AlignOf(string h, string v)
        {
            bool centerV = v == "center";
            bool bottomV = v == "bottom";
            switch (h)
            {
                case "center":
                    return centerV ? TextAlignmentOptions.Center : (bottomV ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Top);
                case "right":
                    return centerV ? TextAlignmentOptions.Right : (bottomV ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.TopRight);
                default:
                    return centerV ? TextAlignmentOptions.Left : (bottomV ? TextAlignmentOptions.BottomLeft : TextAlignmentOptions.TopLeft);
            }
        }

        static bool IsButtonName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string s = name.ToLowerInvariant();
            return s.StartsWith("btn_") || s.StartsWith("button_") || s.StartsWith("toggle_") || s.StartsWith("tab_");
        }

        static string CleanName(SpecNode n)
        {
            string s = n.name;
            if (string.IsNullOrEmpty(s)) s = n.figmaId;
            if (s.Length > 40) s = s.Substring(0, 40);
            foreach (char c in new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) s = s.Replace(c, '_');
            return s.Trim();
        }

        static Sprite LoadSprite(string assetPath)
        {
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                int ppu = assetPath.Contains("@2x") ? 200 : (assetPath.Contains("@3x") ? 300 : 100);
                if (ti.textureType != TextureImporterType.Sprite) { ti.textureType = TextureImporterType.Sprite; dirty = true; }
                if (ti.spriteImportMode != SpriteImportMode.Single) { ti.spriteImportMode = SpriteImportMode.Single; dirty = true; }
                if (ti.mipmapEnabled) { ti.mipmapEnabled = false; dirty = true; }
                if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
                TextureImporterSettings st = new TextureImporterSettings();
                ti.ReadTextureSettings(st);
                if (!Mathf.Approximately(st.spritePixelsPerUnit, ppu)) { st.spritePixelsPerUnit = ppu; dirty = true; }
                if (dirty)
                {
                    ti.SetTextureSettings(st);
                    ti.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        public static Color ParseColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string s = hex.TrimStart('#');
            if (s.Length == 6) s += "FF";
            if (s.Length != 8) return fallback;
            byte r, g, b, a;
            if (!byte.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out r)) return fallback;
            if (!byte.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out g)) return fallback;
            if (!byte.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out b)) return fallback;
            if (!byte.TryParse(s.Substring(6, 2), System.Globalization.NumberStyles.HexNumber, null, out a)) return fallback;
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }

        // ---------- 预览渲染：把画布渲成 1920x1077 PNG，便于逐像素比对设计稿 ----------
        [MenuItem("Tools/Figma/渲染当前场景预览 PNG", false, 20)]
        public static void RenderPreviewFromMenu()
        {
            RenderPreview(true);
        }

        public static void RenderPreview(bool save)
        {
            GameObject canvasGo = GameObject.Find(CanvasName);
            if (canvasGo == null) { Debug.LogError("[FigmaScene] 找不到 " + CanvasName); return; }
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            int w = 1920, h = 1077;
            RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;

            // 世界空间画布：临时造一台透视相机，只渲染 UI 层，取景与主相机一致
            // （这样预览里不会有天空球/地面遮挡，也不会把 3D 场景混进来）
            RectTransform crt = (RectTransform)canvasGo.transform;
            Vector2 size = crt.sizeDelta;
            float fov = 60f;
            float dist = (size.y * 0.5f) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            GameObject tmpCamGo = new GameObject("__FigmaScenePreviewCam");
            Camera cam = tmpCamGo.AddComponent<Camera>();
            cam.orthographic = false;
            cam.fieldOfView = fov;
            cam.transform.rotation = Quaternion.identity;
            cam.transform.position = new Vector3(crt.position.x, crt.position.y, crt.position.z - dist);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 5000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.86f, 1.00f, 1f);
            int uiLayerPreview = LayerMask.NameToLayer("UI");
            cam.cullingMask = uiLayerPreview >= 0 ? (1 << uiLayerPreview) : ~0;

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tmpCamGo);

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../_ref/unity_lobby.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            Debug.Log("[FigmaScene] 预览已写出: " + outPath);
        }
    }
}

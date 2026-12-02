using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace FigmaScene
{
    /// <summary>
    /// 拼装配置：把「项目相关数据」（spec 路径、字体、烘焙表、模块划分、各状态节点集合、列表 id）
    /// 从 FigmaSceneAssembler 里抽出来，放到 Assets/UI/FigmaGen/FigmaImportConfig.json。
    ///
    /// 移植到别的项目时：拷脚本 → 填 token → 拉 spec → 照着改这份 JSON 即可，不用再动 C#。
    /// 所有字段都有内置默认值（就是本项目的值），JSON 缺失 / 某字段没写时自动用默认，不会崩。
    /// </summary>
    [Serializable]
    public class FigmaSceneConfig
    {
        public const string DefaultPath = "Assets/UI/FigmaGen/FigmaImportConfig.json";

        public SpecsCfg specs = new SpecsCfg();
        public SceneCfg scene = new SceneCfg();
        public FontsCfg fonts = new FontsCfg();
        public AssetsCfg assets = new AssetsCfg();
        public BakedCfg baked = new BakedCfg();
        public GroupsCfg groups = new GroupsCfg();
        public ListsCfg lists = new ListsCfg();
        public NavCfg nav = new NavCfg();

        // ---------- 子结构 ----------

        [Serializable]
        public class SpecsCfg
        {
            public string lobby = "Assets/UI/FigmaGen/Lobby/Lobby.spec.json";
            public string checklist = "Assets/UI/FigmaGen/LeftChecklist/LeftChecklist.spec.json";
            public string confirm = "Assets/UI/FigmaGen/ConfirmDialog/ConfirmDialog.spec.json";
            public string rightEmpty = "Assets/UI/FigmaGen/RightEmpty/RightEmpty.spec.json";
            public string rightPurchase = "Assets/UI/FigmaGen/RightPurchase/RightPurchase.spec.json";
            public string download = "Assets/UI/FigmaGen/ChecklistDownload/ChecklistDownload.spec.json";
            public string insets = "Assets/UI/FigmaGen/Lobby/Lobby.insets.json";
        }

        [Serializable]
        public class SceneCfg
        {
            public string path = "Assets/Scenes/SampleScene.unity";
            public string canvasName = "LobbyCanvas";
            public float width = 1920f;
            public float height = 1077f;
            // WorldSpace 画布离相机的 z 距离；fov 用来算相机退多远刚好框住画布
            public float canvasZ = 433f;
            public float fov = 60f;
        }

        [Serializable]
        public class FontsCfg
        {
            public string main = "Assets/TextMesh Pro/Fonts/思源黑体CN-REGULAR SDF.asset";
            public string fallback = "Assets/TextMesh Pro/Fonts/NotoSansHans-Regular SDF.asset";
        }

        [Serializable]
        public class AssetsCfg
        {
            public string iconOk = "Assets/UI/FigmaGen/Buttons/icon_result_ok@2x.png";
            public string iconNg = "Assets/UI/FigmaGen/Buttons/icon_result_ng@2x.png";
            public string priceGrayArt = "Assets/UI/FigmaGen/Buttons/btn_goumai_hui@2x.png";
            public string priceGrayBean = "Assets/UI/FigmaGen/Buttons/bean_hui@2x.png";
            // 手柄指导块的三张原始切图（目录 + 文件名，拼装时按 path 加载）
            public string handArtDir = "Assets/UI/FigmaGen/ChecklistHand/Art/";
            public List<string> handArt = new List<string>
            {
                "bubble_bg@2x.png", "bubble_tail@2x.png", "hand_line@2x.png",
            };
        }

        [Serializable]
        public class ModuleCfg
        {
            public string name;
            public List<string> ids = new List<string>();
        }

        [Serializable]
        public class BakedCfg
        {
            // 固定文案按钮：figmaId → 整颗烘焙图
            public Dictionary<string, string> buttons = new Dictionary<string, string>
            {
                { "126:12419", "Assets/UI/FigmaGen/Buttons/btn_xiufu@2x.png" },
                { "126:12427", "Assets/UI/FigmaGen/Buttons/btn_shezhi@2x.png" },
                { "126:13416", "Assets/UI/FigmaGen/Buttons/btn_queding@2x.png" },
                { "126:13423", "Assets/UI/FigmaGen/Buttons/btn_quxiao@2x.png" },
                { "71:28", "Assets/UI/FigmaGen/Buttons/btn_likai@2x.png" },
                { "126:17835", "Assets/UI/FigmaGen/Buttons/btn_queding@2x.png" },
                { "126:17842", "Assets/UI/FigmaGen/Buttons/btn_quxiao@2x.png" },
            };

            // 双态按钮：figmaId → [可用态图, 禁用态图]
            public Dictionary<string, string[]> buttonStates = new Dictionary<string, string[]>
            {
                { "69:3656", new[]
                    {
                        "Assets/UI/FigmaGen/Buttons/btn_jinruhui_able@2x.png",
                        "Assets/UI/FigmaGen/Buttons/btn_jinruhui@2x.png",
                    } },
            };

            // 门票卡「图标底 + 票图」整块烘焙
            public Dictionary<string, string> iconAreas = new Dictionary<string, string>
            {
                { "121:6693", "Assets/UI/FigmaGen/TicketIcons/icon_121_6693@2x.png" },
                { "121:6710", "Assets/UI/FigmaGen/TicketIcons/icon_121_6710@2x.png" },
                { "121:6727", "Assets/UI/FigmaGen/TicketIcons/icon_121_6727@2x.png" },
                { "116:6292", "Assets/UI/FigmaGen/TicketIcons/icon_116_6292@2x.png" },
                { "116:6333", "Assets/UI/FigmaGen/TicketIcons/icon_116_6333@2x.png" },
                { "116:6359", "Assets/UI/FigmaGen/TicketIcons/icon_116_6359@2x.png" },
            };

            // 检查项「黄圈 + 数字」整颗烘焙
            public Dictionary<string, string> badges = new Dictionary<string, string>
            {
                { "126:12409", "Assets/UI/FigmaGen/Buttons/badge_1@2x.png" },
                { "126:12398", "Assets/UI/FigmaGen/Buttons/badge_2@2x.png" },
                { "126:12387", "Assets/UI/FigmaGen/Buttons/badge_3@2x.png" },
            };

            // 纯装饰矢量整组烘焙（无图片填充的 STAR / VECTOR）
            public Dictionary<string, string> sprites = new Dictionary<string, string>
            {
                { "69:3653", "Assets/UI/FigmaGen/Buttons/label_star@2x.png" },
            };

            // 检查结果图标：figmaId → 默认是否 ✓（true=勾, false=叉）
            public Dictionary<string, bool> resultIcons = new Dictionary<string, bool>
            {
                { "126:12412", true },
                { "126:12401", true },
                { "126:12390", false },
                { "126:11504", true },
                { "126:11493", true },
                { "126:11482", false },
            };
        }

        [Serializable]
        public class GroupsCfg
        {
            // 画板根级节点 → 模块（每个模块是一个独立 RectTransform 整体）
            public List<ModuleCfg> modules = new List<ModuleCfg>
            {
                new ModuleCfg { name = "LeftPanel", ids = new List<string> { "121:6816", "69:3435", "121:6778", "121:6820" } },
                new ModuleCfg
                {
                    name = "CenterPanel",
                    ids = new List<string>
                    {
                        "116:6090", "69:3937", "69:3656", "71:28", "75:705",
                        "69:3441", "69:3448", "69:3456", "69:3463",
                        "69:3471", "69:3478", "69:3486", "69:3493",
                        "69:3916", "116:1291", "146:198",
                    },
                },
                new ModuleCfg { name = "RightPanel", ids = new List<string> { "69:4851", "69:4869", "69:4870", "69:4613", "69:4686" } },
                new ModuleCfg
                {
                    name = "GameList",
                    ids = new List<string>
                    {
                        "69:3617", "69:3618", "69:3619", "69:3624", "69:3629",
                        "69:3633", "69:3637", "69:3641", "69:3645", "69:3651",
                    },
                },
            };

            // 左面板第二种状态（已购票后的检查清单本体）
            public List<string> checklist = new List<string>
            {
                "126:12406", "126:12395", "126:12384", "126:12417",
                "126:12418", "126:12427", "126:12434",
            };

            // 行2 的下载/安装进度条
            public List<string> progress = new List<string> { "126:15154" };

            // 左面板「确认卸载」弹窗
            public List<string> confirm = new List<string>
            {
                "126:13322", "126:13416", "126:13423", "126:13430",
            };

            // 右面板「无票」提示
            public List<string> rightEmpty = new List<string> { "126:18331" };

            // 右面板「确认购买」弹窗
            public List<string> rightPurchase = new List<string>
            {
                "126:17821", "126:17822", "126:17849",
            };
        }

        [Serializable]
        public class RoleCfg
        {
            public string title;
            public string ribbon;
            public string ribbonText;
            public string tagText;
            public string price;
        }

        [Serializable]
        public class ProductListCfg
        {
            public string name;
            public string card;      // 卡片根节点 figmaId
            public string price;     // 价格行根节点 figmaId
            public string priceBg;   // 价格条底图（Button 的 targetGraphic）
            public string priceText; // 价格文字
            public string bean;      // 元豆图标
            public int initialCount = 3;   // 编辑器里预生成几个 item（只是预览，运行时可 SetCount）
            public RoleCfg roles = new RoleCfg();
        }

        [Serializable]
        public class GameListCfg
        {
            public string template = "69:3619";   // 卡片模板（取它的尺寸当 item 尺寸）
            public string icon = "69:3623";       // 卡内游戏图
            public string frame = "69:3621";      // 选中框（黄色底图）
            public string frameYellow = "69:3621";// 选中框的黄色底（与 frame 同款，单独留一个键方便替换）
            public string labelBar = "69:3624";   // 选中标签黄条
            public string nameRow = "69:3651";    // 名称 + 星标
            public string nameText = "69:3652";   // 名称文本（nameRow 的子节点）
            public string starGroup = "69:3653";  // 星标组（nameRow 的子节点）
            public string badge = "69:3645";      // 「有更新」角标
            public string arrowLeft = "69:3617";
            public string arrowRight = "69:3618";
            public int visibleSlots = 5;
            // 布局参数（在世界空间里用 Z 深度做弧线；card* 取「最外侧那张卡」的尺寸）
            public float cardWidth = 243.1f;
            public float cardHeight = 158.3f;
            public float xStep = 238f;
            public float depthCenter = 200f;
            public float depthEdge = 0f;
            // 编辑器里预置的示例数据（运行时会被真实数据覆盖）
            public List<string> demoNames = new List<string>
            {
                "萌鱼抓抓乐", "萌犬指挥家", "今天的冒险家", "伊莫", "寻鲸季",
            };
            public int demoUpdateIndex = 3;
        }

        [Serializable]
        public class ListsCfg
        {
            // 这些根级节点已经被列表接管（列表自己会建），拼装时不再平铺生成、也不报「漏拼」
            public List<string> takenOver = new List<string>
            {
                "116:6286",   // 上排门票卡区
                "69:4617",    // 下排门票卡区
                "121:6754",   // 上排价格行
                "121:6756",   // 下排价格行
            };

            public List<ProductListCfg> products = new List<ProductListCfg>
            {
                new ProductListCfg
                {
                    name = "NormalList",
                    card = "116:6290",
                    price = "69:4730",
                    priceBg = "69:4731",
                    priceText = "69:4733",
                    bean = "69:4734",
                    roles = new RoleCfg { title = "69:4701", ribbon = "69:4703", ribbonText = "69:4704", tagText = "69:4707", price = "69:4733" },
                },
                new ProductListCfg
                {
                    name = "VipList",
                    card = "121:6685",
                    price = "121:6757",
                    priceBg = "121:6758",
                    priceText = "121:6760",
                    bean = "121:6761",
                    roles = new RoleCfg { title = "121:6692", ribbon = "121:6699", ribbonText = "121:6700", tagText = "121:6691", price = "121:6760" },
                },
            };

            public GameListCfg gameList = new GameListCfg();
        }

        // ---------- 游戏切换标签（竖排导航条） ----------
        //
        // 左侧（或右侧）那一条「萌鱼抓抓乐 / 赶海夹夹乐 / 敬请期待」在设计稿里是平铺的几张图：
        // 只有被选中的那一项带高亮底板 + 箭头装饰，其余是纯文字。
        // 这里把每一项描述清楚，拼装时会重排成
        //   NavTabs/Tab_i/{Highlight, Label}
        // 并挂上 Tan.UI.FigmaNavTabGroup，点击时整组显隐切换（无动画）。
        [Serializable]
        public class NavTabCfg
        {
            // 只用于生成节点名 Tab_i_<name>，建议写「萌鱼抓抓乐」这种
            public string name;
            // 文案节点 figmaId（必填）：这个节点的 TMP 会被挪进 NavTabs 当 Label
            public string labelId;
            // 已拼进模块里的高亮组 figmaId（可选）：底板 + 箭头装饰一整组，会被挪进 NavTabs 当 Highlight
            public string highlightId;
            // 另一份独立 spec 当高亮（可选，和 highlightId 二选一）：按 spec 现场拼一个高亮组
            public string highlightSpec;
            // 禁用：不挂 Button、点了没反应、永远按未选中显示（「敬请期待」用这个）
            public bool disabled;
        }

        [Serializable]
        public class NavCfg
        {
            // 标签挂在哪个模块下（groups.modules 里的 name）
            public string module = "LeftPanel";
            // 每个槽位的尺寸与整条导航的左上角（figma 绝对坐标），默认 114x125 竖条
            public float slotWidth = 114f;
            public float slotHeight = 125f;
            public float originX = 0f;
            public float originY = 0f;
            // 初始选中第几项
            public int defaultIndex = 0;
            // 选中 / 未选中态的文字颜色（#RRGGBBAA，注意是 RGBA 不是 Figma 的 ARGB）
            public string selectedColor = "#FFFFFFA7";
            public string normalColor = "#72BEBEFF";
            // 留空 = 不做导航（老项目配置不受影响）
            public List<NavTabCfg> tabs = new List<NavTabCfg>();
        }

        // ---------- 加载 / 保存 ----------

        static FigmaSceneConfig _current;

        /// <summary>当前生效的配置（第一次访问时从 JSON 读，读不到就用内置默认值）。</summary>
        public static FigmaSceneConfig Current
        {
            get
            {
                if (_current == null) Reload();
                return _current;
            }
        }

        public static string AbsPath(string assetPath)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
        }

        public static void Reload()
        {
            string abs = AbsPath(DefaultPath);
            if (!File.Exists(abs))
            {
                _current = new FigmaSceneConfig();
                Debug.Log("[FigmaScene] 未找到配置文件，使用内置默认值：" + DefaultPath);
                return;
            }
            try
            {
                // 注意：必须用 Replace。Newtonsoft 默认会把 JSON 里的 list 追加到字段初始化的默认 list 上，
                // 于是 modules/products 会变成「默认 4 个 + JSON 4 个」，模块被重复拼两套。
                JsonSerializerSettings settings = new JsonSerializerSettings
                {
                    ObjectCreationHandling = ObjectCreationHandling.Replace,
                };
                _current = JsonConvert.DeserializeObject<FigmaSceneConfig>(File.ReadAllText(abs), settings)
                           ?? new FigmaSceneConfig();
                Debug.Log("[FigmaScene] 已加载配置：" + DefaultPath
                    + "（模块 " + _current.groups.modules.Count + " 个，列表 " + _current.lists.products.Count + " 个）");
            }
            catch (Exception e)
            {
                _current = new FigmaSceneConfig();
                Debug.LogError("[FigmaScene] 配置解析失败，回退默认值：" + e.Message);
            }
        }

        /// <summary>把当前内存里的配置写回 JSON（首次运行时用它生成模板）。</summary>
        public static void SaveToDisk()
        {
            string abs = AbsPath(DefaultPath);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            File.WriteAllText(abs, JsonConvert.SerializeObject(Current, Formatting.Indented));
            AssetDatabase.ImportAsset(DefaultPath, ImportAssetOptions.ForceUpdate);
            Debug.Log("[FigmaScene] 配置已写入：" + DefaultPath);
        }
    }
}

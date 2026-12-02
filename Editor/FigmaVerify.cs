// 校验：把场景里 LobbyCanvas/LobbyRoot 下的每个节点与 Figma spec 的绝对坐标逐一比对，
// 直接给出「期望中心 / 实际中心 / 偏差」，不再靠肉眼猜哪块偏了。
// 场景节点是 1:1 按 spec 顺序创建的，所以用「父级 + 兄弟序号」定位，不依赖名字。
// 比较空间用「画布根局部坐标（设计像素）」，与 Game 视图分辨率、CanvasScaler 缩放都无关。
// spec 解析用 Newtonsoft（JsonUtility 有序列化深度 10 的限制，嵌套 8 层会报警/丢字段）。
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace FigmaScene
{
    public static class FigmaVerify
    {
        const string SpecPath = "Assets/UI/FigmaGen/Lobby/Lobby.spec.json";
        const string InnerReportPath = "_ref/figma-verify.txt";
        const string OuterReportPath = @"F:\MyProject\Figma2UguiAutomatic\_ref\figma-verify-result.txt";

        [MenuItem("Tools/Figma/校验场景坐标", false, 20)]
        public static void RunFromMenu()
        {
            Debug.Log(Run());
        }

        static float F(JToken o, string key)
        {
            JToken v = o[key];
            return v == null ? 0f : v.Value<float>();
        }

        public static string Run()
        {
            if (!File.Exists(SpecPath)) return "[verify] 找不到 spec: " + SpecPath;

            GameObject canvasGo = GameObject.Find("LobbyCanvas");
            if (canvasGo == null) return "[verify] 场景里没有 LobbyCanvas";
            Transform root = canvasGo.transform.Find("LobbyRoot");
            if (root == null) return "[verify] LobbyCanvas 下没有 LobbyRoot";

            JObject spec = JObject.Parse(File.ReadAllText(SpecPath));
            JArray topChildren = spec["children"] as JArray;
            if (topChildren == null) return "[verify] spec 解析失败";

            RectTransform rootRt = root as RectTransform;
            if (rootRt == null) return "[verify] LobbyRoot 不是 RectTransform";
            float halfW = rootRt.rect.width * 0.5f;
            float halfH = rootRt.rect.height * 0.5f;

            var sb = new StringBuilder();
            var worst = new List<string>();
            int checkedCount = 0, badCount = 0;
            float worstDist = 0f;

            void Walk(JObject n, Transform parent, float absX, float absY)
            {
                if (n == null || parent == null) return;

                JObject rect = n["rect"] as JObject ?? new JObject();
                float rx = F(rect, "x"), ry = F(rect, "y"), rw = F(rect, "w"), rh = F(rect, "h");
                float expectCx = absX + rx + rw * 0.5f;
                float expectCy = absY + ry + rh * 0.5f;

                string figmaId = (string)n["figmaId"] ?? "?";
                string name = (string)n["name"] ?? "?";
                float rot = F(n, "rotationDeg");

                // spec 的 top 级子节点是「帧内绝对坐标」，其下才是相对父级的坐标；
                // parent 传进来时已经对齐到同一个「父级 + 兄弟序号」位置，所以直接用 JArray 顺序配场景子节点。
                string raw = (string)n["__idx"];
                int idx = raw == null ? 0 : int.Parse(raw, CultureInfo.InvariantCulture);
                var siblings = EffectiveChildren(parent);
                Transform t = idx < siblings.Count ? siblings[idx] : null;
                if (t == null) return; // 场景里缺这一层（被跳过），其子树也无从比对

                RectTransform rt = t as RectTransform;
                if (rt != null)
                {
                    Vector3 world = rt.TransformPoint(rt.rect.center);
                    Vector3 local = root.InverseTransformPoint(world);
                    float expX = expectCx - halfW;
                    float expY = halfH - expectCy;
                    float dx = local.x - expX;
                    float dy = local.y - expY;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    checkedCount++;
                    if (dist > worstDist) worstDist = dist;
                    if (dist > 2f)
                    {
                        badCount++;
                        if (worst.Count < 60)
                        {
                            worst.Add(string.Format(CultureInfo.InvariantCulture,
                                "{0}\t{1}\t期望({2:F1},{3:F1})\t实际({4:F1},{5:F1})\t偏差({6:F1},{7:F1})\td={8:F1}\trot={9:F1}\tsize({10:F1}x{11:F1})",
                                figmaId, name, expX, expY, local.x, local.y, dx, dy, dist, rot, rw, rh));
                        }
                    }
                }

                JArray kids = n["children"] as JArray;
                if (kids != null)
                {
                    for (int i = 0; i < kids.Count; i++)
                    {
                        JObject kid = kids[i] as JObject;
                        if (kid == null) continue;
                        kid["__idx"] = i;
                        Walk(kid, t, absX + rx, absY + ry);
                    }
                }
            }

            for (int i = 0; i < topChildren.Count; i++)
            {
                JObject kid = topChildren[i] as JObject;
                if (kid == null) continue;
                kid["__idx"] = i;
                Walk(kid, root, 0f, 0f);
            }

            sb.AppendLine("[verify] 抽查节点 " + checkedCount + "，偏差 >2px " + badCount + "，最大偏差 " + worstDist.ToString("F1", CultureInfo.InvariantCulture) + "px");
            sb.AppendLine("figmaId\tname\texpect\treal\tdelta\tdist\trot\tsize");
            foreach (string w in worst) sb.AppendLine(w);

            string text = sb.ToString();
            string innerPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + InnerReportPath));
            SafeWrite(innerPath, text);
            SafeWrite(OuterReportPath, text);
            return text;
        }

        // 场景里比 spec 多出一层 «Mask» 容器（裁剪组为了不裁掉遮罩形状而加的），
        // 所以「spec 的第 i 个子节点」对应「场景里第 i 个有效子节点」——Mask 容器本身不算一级，
        // 它的子节点按顺序接在遮罩形状后面，正好与 spec 的 children 顺序一致。
        static System.Collections.Generic.List<Transform> EffectiveChildren(Transform parent)
        {
            var list = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name != "Mask")
                {
                    list.Add(c);
                    continue;
                }
                for (int j = 0; j < c.childCount; j++) list.Add(c.GetChild(j));
            }
            return list;
        }

        static void SafeWrite(string path, string text)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch (System.Exception e)
            {
                Debug.LogError("[verify] 写报告失败 " + path + " : " + e.Message);
            }
        }
    }
}

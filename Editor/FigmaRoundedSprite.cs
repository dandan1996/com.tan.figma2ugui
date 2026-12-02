using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FigmaUGUI
{
    /// <summary>
    /// 纯色圆角矩形的九宫格贴图生成器：Figma 里的圆角纯色块不需要切图，
    /// 这里按圆角半径画一张（4 倍超采样）PNG，导入成 Sprite 后用 Image.Type.Sliced 拉任意尺寸。
    /// 只在用户点菜单生成时才写资产（Assets/UI/FigmaGen/_Generated）。
    /// </summary>
    public static class FigmaRoundedSprite
    {
        const string GenFolder = "Assets/UI/FigmaGen/_Generated";
        const int SuperSample = 4; // 1 canvas px = 4 贴图 px（spritePixelsPerUnit 同步设为 4，画出来仍是 1:1）

        static readonly Dictionary<int, Sprite> Cache = new Dictionary<int, Sprite>();

        public static Sprite Get(float radiusCanvasPx)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(radiusCanvasPx), 1, 400);
            Sprite cached;
            if (Cache.TryGetValue(r, out cached) && cached != null) return cached;

            string path = GenFolder + "/round_r" + r + ".png";
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
            {
                sp = Create(r, path);
            }
            else if (EnsureImporter(r, path))
            {
                // 旧版本生成过的贴图（PPU 写成了 4）需要按新口径重导，否则 Sliced 边框会放大 100 倍
                sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            Cache[r] = sp;
            return sp;
        }

        /// <summary>校正已有圆角贴图的导入参数，返回是否改动过。</summary>
        static bool EnsureImporter(int radiusPx, string assetPath)
        {
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null) return false;
            int border = radiusPx * SuperSample + SuperSample;
            float ppu = 100f * SuperSample;
            TextureImporterSettings st = new TextureImporterSettings();
            ti.ReadTextureSettings(st);
            bool dirty = false;
            if (st.textureType != TextureImporterType.Sprite) { st.textureType = TextureImporterType.Sprite; dirty = true; }
            if (!Mathf.Approximately(st.spritePixelsPerUnit, ppu)) { st.spritePixelsPerUnit = ppu; dirty = true; }
            if (Mathf.RoundToInt(st.spriteBorder.x) != border) { st.spriteBorder = new Vector4(border, border, border, border); dirty = true; }
            if (!st.alphaIsTransparency) { st.alphaIsTransparency = true; dirty = true; }
            if (st.mipmapEnabled) { st.mipmapEnabled = false; dirty = true; }
            if (!dirty) return false;
            ti.SetTextureSettings(st);
            ti.SaveAndReimport();
            return true;
        }

        /// <summary>逐级创建工程内文件夹（包内不依赖外部工具类）。</summary>
        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static Sprite Create(int radiusPx, string assetPath)
        {
            int texRadius = radiusPx * SuperSample;
            int border = texRadius + SuperSample;          // 边框里多留 1 px，避免角落被拉伸
            int size = texRadius * 2 + 8 * SuperSample;    // 中间留 8 px 可拉伸区

            EnsureFolder(GenFolder);

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - texRadius;               // 直边到中心线的距离
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 圆角矩形的有符号距离：内部为负
                    float px = x + 0.5f - half;
                    float py = y + 0.5f - half;
                    float dx = Mathf.Max(Mathf.Abs(px) - inner, 0f);
                    float dy = Mathf.Max(Mathf.Abs(py) - inner, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - texRadius;
                    float a = Mathf.Clamp01(0.5f - dist); // 1px 抗锯齿
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string absolute = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            File.WriteAllBytes(absolute, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                TextureImporterSettings st = new TextureImporterSettings();
                ti.ReadTextureSettings(st);
                st.textureType = TextureImporterType.Sprite;
                st.spriteMode = (int)SpriteImportMode.Single;
                st.spriteBorder = new Vector4(border, border, border, border);
                st.spritePixelsPerUnit = 100f * SuperSample; // UGUI 按 Canvas 的 100 PPU 换算边框，这里必须 ×100
                st.alphaIsTransparency = true;
                st.mipmapEnabled = false;
                st.filterMode = FilterMode.Bilinear;
                st.wrapMode = TextureWrapMode.Clamp;
                ti.SetTextureSettings(st);
                ti.maxTextureSize = 2048;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}

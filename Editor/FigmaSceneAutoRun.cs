using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FigmaScene
{
    /// <summary>
    /// 不关 Unity 也能触发拼装：看到 _ref/figma-autorun.flag 就自动跑一次（编译后 / 编辑器获得焦点时）。
    /// 结果写到 _ref/figma-autorun-result.txt，供外部读取。
    /// </summary>
    [InitializeOnLoad]
    public static class FigmaSceneAutoRun
    {
        const string FlagPath = @"F:\MyProject\Figma2UguiAutomatic\_ref\figma-autorun.flag";
        const string ResultPath = @"F:\MyProject\Figma2UguiAutomatic\_ref\figma-autorun-result.txt";
        const string VerifyFlagPath = @"F:\MyProject\Figma2UguiAutomatic\_ref\figma-verify.flag";
        const string VerifyResultPath = @"F:\MyProject\Figma2UguiAutomatic\_ref\figma-verify-result.txt";
        static bool s_scheduled;

        static FigmaSceneAutoRun()
        {
            EditorApplication.delayCall += Pump;
            EditorApplication.update += Pump;
        }

        static void Pump()
        {
            if (s_scheduled) return;
            bool wantBuild = File.Exists(FlagPath);
            bool wantVerify = File.Exists(VerifyFlagPath);
            if (!wantBuild && !wantVerify) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }
            s_scheduled = true;
            try
            {
                if (wantBuild) File.Delete(FlagPath);
                if (wantVerify) File.Delete(VerifyFlagPath);
            }
            catch
            {
                s_scheduled = false;
                return;
            }
            EditorApplication.delayCall += wantBuild ? (EditorApplication.CallbackFunction)Run : RunVerify;
        }

        static void RunVerify()
        {
            s_scheduled = false;
            string msg;
            try
            {
                msg = "OK " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + FigmaVerify.Run();
            }
            catch (Exception e)
            {
                msg = "FAIL " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + e;
                Debug.LogError("[FigmaScene] verify 失败: " + e);
            }
            try
            {
                File.WriteAllText(VerifyResultPath, msg);
            }
            catch (Exception e)
            {
                Debug.LogError("[FigmaScene] 写 verify 结果失败: " + e);
            }
            Debug.Log("[FigmaScene] verify -> " + msg.Split('\n')[0]);
        }

        static void Run()
        {
            s_scheduled = false;
            string msg;
            try
            {
                FigmaSceneAssembler.BuildLobby(true);
                FigmaSceneAssembler.RenderPreview(true);
                msg = "OK " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch (Exception e)
            {
                msg = "FAIL " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + e;
                Debug.LogError("[FigmaScene] autorun 失败: " + e);
            }
            try
            {
                File.WriteAllText(ResultPath, msg);
            }
            catch
            {
                // ignored
            }
            Debug.Log("[FigmaScene] autorun -> " + msg.Split('\n')[0]);
        }
    }
}

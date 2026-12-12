using System;
using System.IO;
using System.Reflection;
using VPet_Simulator.Windows.Interface;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 数据存放目录：优先走宿主接口，失败回退到 宿主目录\ModData\modName。
    /// 用法：ModStorage.GetPath("VoiceLight")
    /// </summary>
    public static class ModStorage
    {
        public static string GetPath(string modName)
        {
            try
            {
                var method = typeof(ExtensionValue).GetMethod("GetMODStorage", BindingFlags.Public | BindingFlags.Static);
                if (method != null)
                {
                    var path = method.Invoke(null, new object[] { modName }) as string;
                    if (!string.IsNullOrWhiteSpace(path))
                        return path;
                }
            }
            catch { }

            var baseDir = ExtensionValue.BaseDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
            var path2 = Path.Combine(baseDir, "ModData", modName ?? "");
            try { Directory.CreateDirectory(path2); }
            catch { }
            return path2;
        }
    }
}

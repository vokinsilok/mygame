using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice
{
    public static class PresentationPolicy
    {
        public static bool CanCreateInterface => ShouldCreateInterface(Application.isBatchMode,
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null, Environment.GetCommandLineArgs());

        public static bool ShouldCreateInterface(bool batchMode, bool nullGraphics, string[] arguments)
        {
            if (batchMode || nullGraphics) return false;
            int role = Array.IndexOf(arguments, "--prototype-role");
            return role < 0 || role + 1 >= arguments.Length || arguments[role + 1] != "server";
        }
    }
}

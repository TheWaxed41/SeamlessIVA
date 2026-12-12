using UnityEngine;

namespace SeamlessIVA
{
    static class Log
    {
        const string Tag = "[SeamlessIVA] ";
        public static void Info(string msg) => Debug.Log(Tag + msg);
        public static void Warn(string msg) => Debug.LogWarning(Tag + msg);
        public static void Error(string msg) => Debug.LogError(Tag + msg);
    }
}

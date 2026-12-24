// 본 프로그램과 설치 마법사가 함께 쓰는 "관리자만 쓸 수 있는 설치 위치" 판별
using System;
using System.IO;

namespace BootBoxShared
{
    internal static class ProtectedPaths
    {
        // Program Files 하위 폴더일 때만 true (Program Files 자체는 제외)
        public static bool IsUnderProgramFiles(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                string full = Path.GetFullPath(dir).TrimEnd('\\');
                string[] roots = new string[]
                {
                    Environment.GetEnvironmentVariable("ProgramW6432"),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };
                foreach (string r in roots)
                {
                    if (string.IsNullOrWhiteSpace(r)) continue;
                    string root = Path.GetFullPath(r).TrimEnd('\\') + "\\";
                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }
    }
}

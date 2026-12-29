// 설치 마법사와 제거 프로그램이 함께 쓰는 "사용자 파일 보존" 규칙
using System;
using System.IO;
using System.Security.Cryptography;

namespace BootBoxShared
{
    // 사용자 폴더의 바로가기. 관리자 권한으로 쓰거나 지우면 폴더 연결(정션)에 속아 다른 파일을 건드릴 수 있어 일반 권한으로 처리한다.
    internal static class UserShortcuts
    {
        private static string Desktop
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BootBox.lnk"); }
        }

        private static string StartMenu
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "BootBox.lnk"); }
        }

        public static void CopyToDesktop(string link)
        {
            RunCmd("copy /y \"" + link + "\" \"" + Desktop + "\"");
        }

        public static void DeleteFromStartMenu()
        {
            RunCmd("del /f /q \"" + StartMenu + "\"");
        }

        public static void DeleteAll()
        {
            RunCmd("del /f /q \"" + Desktop + "\" \"" + StartMenu + "\"");
        }

        // 바로가기를 처리하지 못해도 설치와 제거는 계속한다
        private static void RunCmd(string command)
        {
            try
            {
                using (StandardUserProcess p = StandardUserProcess.Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c " + command, null))
                {
                    p.WaitForExit();
                }
            }
            catch { }
        }
    }

    internal static class UserData
    {
        private const string HashFile = "apps.default.sha256";
        private const string InstallersReadme = "README_installers.txt";

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(fs));
            }
        }

        // 설치 때 기록한 해시와 다르면(기록이 없으면 안전하게) 사용자가 편집한 것으로 본다
        public static bool IsCatalogEdited(string dir)
        {
            string json = Path.Combine(dir, "apps.json");
            if (!File.Exists(json)) return false;
            string hash = Path.Combine(dir, HashFile);
            return !File.Exists(hash) || File.ReadAllText(hash).Trim() != Sha256(json);
        }

        public static void RecordCatalog(string dir)
        {
            File.WriteAllText(Path.Combine(dir, HashFile), Sha256(Path.Combine(dir, "apps.json")));
        }

        public static void BackupEditedCatalog(string dir)
        {
            if (!IsCatalogEdited(dir)) return;
            File.Copy(
                Path.Combine(dir, "apps.json"),
                Path.Combine(dir, "apps.json.bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")),
                false
            );
        }

        private static bool HasEntries(string path, string ignoredName)
        {
            if (!Directory.Exists(path)) return false;
            foreach (string entry in Directory.GetFileSystemEntries(path))
            {
                if (!Path.GetFileName(entry).Equals(ignoredName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static bool HasUserFiles(string dir)
        {
            return HasEntries(Path.Combine(dir, "installers"), InstallersReadme)
                || HasEntries(Path.Combine(dir, "logs"), "")
                || IsCatalogEdited(dir)
                || (Directory.Exists(dir) && Directory.GetFiles(dir, "apps.json.bak-*").Length > 0);
        }

        private static bool IsPlainDirectory(string path)
        {
            return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }

        private static void DeleteFile(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static void DeleteIfEmpty(string path)
        {
            if (IsPlainDirectory(path) && Directory.GetFileSystemEntries(path).Length == 0) Directory.Delete(path);
        }

        // 제거가 중간에 실패해도 다시 시도할 수 있도록, 마지막에 지우는 해시 파일로도 판단한다
        public static bool IsInstallFolder(string dir)
        {
            return IsPlainDirectory(dir) && (File.Exists(Path.Combine(dir, "BootBox.exe")) || File.Exists(Path.Combine(dir, HashFile)));
        }

        // 폴더 이름을 직접 정했다면 다른 파일이 섞여 있을 수 있으므로 BootBox가 만든 것만 지운다
        public static void DeleteUserFiles(string dir)
        {
            foreach (string name in new string[] { "installers", "logs" })
            {
                string path = Path.Combine(dir, name);
                if (IsPlainDirectory(path)) Directory.Delete(path, true);
            }
            DeleteFile(Path.Combine(dir, "apps.json"));
            foreach (string backup in Directory.GetFiles(dir, "apps.json.bak-*")) DeleteFile(backup);
        }

        // 프로그램 파일만 삭제한다. 실행 중인 Uninstall.exe 는 호출 쪽에서 keepUninstaller 로 남긴다.
        public static void RemoveProgramFiles(string dir, bool keepUninstaller)
        {
            if (!IsCatalogEdited(dir)) DeleteFile(Path.Combine(dir, "apps.json"));
            foreach (string name in new string[] { "BootBox.exe", "bootbox.ico", "README.md", "README.ko.md", "README.txt", HashFile })
            {
                DeleteFile(Path.Combine(dir, name));
            }
            if (!keepUninstaller) DeleteFile(Path.Combine(dir, "Uninstall.exe"));

            string installers = Path.Combine(dir, "installers");
            if (IsPlainDirectory(installers)) DeleteFile(Path.Combine(installers, InstallersReadme));
            DeleteIfEmpty(installers);
            DeleteIfEmpty(Path.Combine(dir, "logs"));
            if (!keepUninstaller) DeleteIfEmpty(dir);
        }
    }
}

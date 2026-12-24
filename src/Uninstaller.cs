using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("BootBox Uninstaller")]

namespace BootBoxUninstaller
{
    public static class Program
    {
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BootBox";
        private const string PrefsRegKey = @"Software\BootBox";

        private static bool IsEnglishPreferred()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PrefsRegKey))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("Language");
                        if (v != null)
                        {
                            string s = v.ToString().Trim();
                            if (s.Equals("en", StringComparison.OrdinalIgnoreCase)) return true;
                            if (s.Equals("ko", StringComparison.OrdinalIgnoreCase)) return false;
                        }
                    }
                }
            }
            catch { }
            return true; // 저장된 언어 설정이 없으면 기본값은 영어
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static bool CanWriteDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".uninst_probe_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static bool HasHklmUninstallKey()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallRegKey))
                {
                    return key != null;
                }
            }
            catch { return false; }
        }

        private static void StopRunningBootBoxAt(string cleanInstallDir)
        {
            string expectedExe = Path.GetFullPath(Path.Combine(cleanInstallDir, "BootBox.exe"));
            try
            {
                Process[] procs = Process.GetProcessesByName("BootBox");
                foreach (Process p in procs)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            string procPath = Path.GetFullPath(p.MainModule.FileName);
                            if (string.Equals(procPath, expectedExe, StringComparison.OrdinalIgnoreCase))
                            {
                                p.Kill();
                                p.WaitForExit(3000);
                            }
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
                if (procs.Length > 0) Thread.Sleep(250);
            }
            catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool silent = false;
            bool elevatedConfirmed = false;
            bool deleteAll = false;
            bool? langOverrideEn = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                else if (a.Equals("--delete-all", StringComparison.OrdinalIgnoreCase)) deleteAll = true;
                else if (a.Equals("--elevated-confirmed", StringComparison.OrdinalIgnoreCase)) elevatedConfirmed = true;
                else if (a.Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    langOverrideEn = args[++i].Equals("en", StringComparison.OrdinalIgnoreCase);
                }
            }

            bool en = langOverrideEn.HasValue ? langOverrideEn.Value : IsEnglishPreferred();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (!silent && !elevatedConfirmed)
            {
                DialogResult ans = MessageBox.Show(
                    en
                        ? "Are you sure you want to uninstall BootBox from your computer?\n(Desktop and Start Menu shortcuts will also be removed.)"
                        : "BootBox를 컴퓨터에서 제거하시겠습니까?\n(바탕화면 및 시작 메뉴 바로가기도 함께 제거됩니다.)",
                    en ? "Uninstall BootBox" : "BootBox 제거",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                );
                if (ans != DialogResult.Yes) return 0;

                if (BootBoxShared.UserData.HasUserFiles(AppDomain.CurrentDomain.BaseDirectory))
                {
                    deleteAll = MessageBox.Show(
                        en
                            ? "Also delete your installer files, logs and edited list?\n\nChoose 'No' to keep them."
                            : "직접 넣은 설치 파일, 로그, 편집한 목록도 모두 삭제하시겠습니까?\n\n'아니요'를 누르면 남겨 둡니다.",
                        en ? "Delete Your Files" : "사용자 파일 삭제",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2
                    ) == DialogResult.Yes;
                }
            }

            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string cleanInstallDir = Path.GetFullPath(installDir).TrimEnd('\\');

            if (!IsAdministrator() && (!CanWriteDirectory(cleanInstallDir) || HasHklmUninstallKey()))
            {
                try
                {
                    ProcessStartInfo elevPsi = new ProcessStartInfo();
                    elevPsi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                    elevPsi.Arguments = "--elevated-confirmed --lang " + (en ? "en" : "ko") + (silent ? " --silent" : "") + (deleteAll ? " --delete-all" : "");
                    elevPsi.WorkingDirectory = Environment.SystemDirectory;
                    elevPsi.Verb = "runas";
                    elevPsi.UseShellExecute = true;
                    Process.Start(elevPsi);
                    return 0;
                }
                catch
                {
                    if (!silent)
                    {
                        MessageBox.Show(
                            en ? "Administrator permission is required to uninstall BootBox." : "BootBox 제거를 위해 관리자 권한 승인이 필요합니다.",
                            en ? "Permission Required" : "권한 필요",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning
                        );
                    }
                    return 1;
                }
            }

            StopRunningBootBoxAt(cleanInstallDir);

            try
            {
                string desktopShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "BootBox.lnk"
                );
                if (File.Exists(desktopShortcut)) File.Delete(desktopShortcut);
            }
            catch { }

            try
            {
                string startMenuShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "BootBox.lnk"
                );
                if (File.Exists(startMenuShortcut)) File.Delete(startMenuShortcut);
            }
            catch { }

            if (IsAdministrator())
            {
                try
                {
                    string commonStartShortcut = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                        "BootBox.lnk"
                    );
                    if (File.Exists(commonStartShortcut)) File.Delete(commonStartShortcut);
                }
                catch { }
            }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(PrefsRegKey, false);
            }
            catch { }

            if (IsAdministrator())
            {
                try
                {
                    Registry.LocalMachine.DeleteSubKeyTree(UninstallRegKey, false);
                }
                catch { }
            }

            if (!silent)
            {
                MessageBox.Show(
                    en ? "BootBox has been uninstalled successfully." : "BootBox 제거가 완료되었습니다.",
                    en ? "BootBox Uninstalled" : "BootBox 제거 완료",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }

            // 안전 가드: 실제 BootBox 설치 폴더이고 심볼릭 링크/특수문자가 없을 때만 지연 삭제 실행
            string folderName = Path.GetFileName(cleanInstallDir) ?? "";
            bool hasBootBoxExe = File.Exists(Path.Combine(cleanInstallDir, "BootBox.exe"));
            bool isReparse = Directory.Exists(cleanInstallDir) &&
                             ((File.GetAttributes(cleanInstallDir) & FileAttributes.ReparsePoint) != 0);
            bool hasUnsafeCmdChars = cleanInstallDir.IndexOfAny(new char[] { '"', '%', '&', '|', ';', '^', '<', '>', '\r', '\n' }) >= 0;

            if (hasBootBoxExe && !isReparse && !hasUnsafeCmdChars &&
                folderName.Equals("BootBox", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    if (deleteAll)
                    {
                        psi.Arguments = string.Format("/d /c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"{0}\"", cleanInstallDir);
                    }
                    else
                    {
                        // 사용자 파일은 남기고, 폴더는 비어 있을 때만 삭제된다
                        BootBoxShared.UserData.RemoveProgramFiles(cleanInstallDir, true);
                        psi.Arguments = string.Format("/d /c ping 127.0.0.1 -n 2 >nul & del /f /q \"{0}\\Uninstall.exe\" & rmdir \"{0}\"", cleanInstallDir);
                    }
                    psi.WorkingDirectory = Environment.SystemDirectory;
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
                    Process.Start(psi);
                }
                catch { }
            }

            return 0;
        }
    }
}

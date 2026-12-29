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

            // 계속하면 실행 중인 BootBox가 종료되므로, 프로그램을 설치하는 중이면 먼저 묻는다
            if (!elevatedConfirmed && BootBoxShared.InstallSignal.IsActive())
            {
                if (silent) return 1;
                DialogResult stop = MessageBox.Show(
                    en
                        ? "BootBox is installing programs right now.\nContinuing closes BootBox and stops the installation.\n\nContinue anyway?"
                        : "BootBox가 지금 프로그램을 설치하고 있습니다.\n계속하면 BootBox가 종료되고 설치가 중단됩니다.\n\n그래도 계속하시겠습니까?",
                    en ? "Installation In Progress" : "설치 진행 중",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2
                );
                if (stop != DialogResult.Yes) return 0;
            }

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

            // 다른 위치의 파일을 관리자 권한으로 지우면 폴더 연결(정션)에 속을 수 있다
            if (IsAdministrator() && !BootBoxShared.ProtectedPaths.IsUnderProgramFiles(cleanInstallDir))
            {
                if (!silent)
                {
                    MessageBox.Show(
                        (en
                            ? "With administrator rights, only a BootBox inside Program Files can be uninstalled. Delete this folder yourself:\n"
                            : "관리자 권한으로는 Program Files 안의 BootBox만 제거할 수 있습니다. 이 폴더는 직접 삭제해 주세요:\n") + cleanInstallDir,
                        en ? "Uninstall BootBox" : "BootBox 제거",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                }
                return 1;
            }

            StopRunningBootBoxAt(cleanInstallDir);

            // 파일을 먼저 지운다. 실패하면 앱 목록에 남겨 두어 다시 제거할 수 있게 한다.
            bool isInstallFolder = BootBoxShared.UserData.IsInstallFolder(cleanInstallDir);
            if (isInstallFolder)
            {
                try
                {
                    if (deleteAll) BootBoxShared.UserData.DeleteUserFiles(cleanInstallDir);
                    BootBoxShared.UserData.RemoveProgramFiles(cleanInstallDir, true);
                }
                catch (Exception ex)
                {
                    if (!silent)
                    {
                        MessageBox.Show(
                            (en
                                ? "Some files could not be deleted. Close any program using this folder, then uninstall again.\n\n"
                                : "일부 파일을 삭제하지 못했습니다. 이 폴더를 사용하는 프로그램을 닫고 다시 제거해 주세요.\n\n") + ex.Message,
                            en ? "Uninstall Not Finished" : "제거를 마치지 못함",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning
                        );
                    }
                    return 1;
                }
            }

            BootBoxShared.UserShortcuts.DeleteAll();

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

            // 실행 중인 Uninstall.exe는 스스로 지울 수 없어 잠시 뒤에 지운다. 폴더는 비어 있을 때만 삭제된다.
            bool hasUnsafeCmdChars = cleanInstallDir.IndexOfAny(new char[] { '"', '%', '&', '|', ';', '^', '<', '>', '\r', '\n' }) >= 0;
            if (isInstallFolder && !hasUnsafeCmdChars)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                    psi.Arguments = string.Format("/d /c ping 127.0.0.1 -n 2 >nul & del /f /q \"{0}\\Uninstall.exe\" & rmdir \"{0}\"", cleanInstallDir);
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

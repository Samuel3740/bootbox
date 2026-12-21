using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BootBoxUninstaller
{
    public static class Program
    {
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BootBox";

        [STAThread]
        public static int Main(string[] args)
        {
            bool silent = false;
            foreach (string a in args)
            {
                if (a.Equals("--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (!silent)
            {
                DialogResult ans = MessageBox.Show(
                    "BootBox를 컴퓨터에서 제거하시겠습니까?\n(바탕화면 및 시작 메뉴 바로가기도 함께 제거됩니다.)",
                    "BootBox 제거",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                );
                if (ans != DialogResult.Yes) return 0;
            }

            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');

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

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
            }
            catch { }

            if (!silent)
            {
                MessageBox.Show("BootBox 제거가 완료되었습니다.", "BootBox 제거 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            // 안전 가드: 실제 BootBox 설치 폴더일 때만 지연 삭제 실행
            string folderName = Path.GetFileName(installDir) ?? "";
            bool hasBootBoxExe = File.Exists(Path.Combine(installDir, "BootBox.exe"));
            if (hasBootBoxExe && folderName.Equals("BootBox", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = string.Format("/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"{0}\"", installDir);
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                }
                catch { }
            }

            return 0;
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BootBoxSetup
{
    public class SetupForm : Form
    {
        private readonly float _dpiScale;
        private TextBox _txtInstallDir;
        private CheckBox _chkDesktopShortcut;
        private CheckBox _chkStartMenuShortcut;
        private CheckBox _chkLaunchAfter;
        private ProgressBar _progressBar;
        private Label _lblStatus;
        private Button _btnInstall;
        private Button _btnCancel;
        private Button _btnBrowse;

        public SetupForm()
        {
            using (Graphics g = this.CreateGraphics())
            {
                _dpiScale = g.DpiX / 96.0f;
            }
            if (_dpiScale < 1.0f) _dpiScale = 1.0f;

            InitializeLayout();
        }

        private int ScalePx(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void InitializeLayout()
        {
            this.Text = "BootBox 설치";
            this.ClientSize = new Size(ScalePx(560), ScalePx(410));
            this.MinimumSize = new Size(ScalePx(520), ScalePx(390));
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(246, 248, 251);
            this.Font = new Font("맑은 고딕", 9.5f, FontStyle.Regular);
            this.AutoScaleMode = AutoScaleMode.None;

            try
            {
                this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 1. Header Banner
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.AutoSize = true;
            header.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.Margin = new Padding(0);
            header.Padding = new Padding(ScalePx(20), ScalePx(16), ScalePx(20), ScalePx(16));
            header.BackColor = Color.FromArgb(24, 36, 56);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            PictureBox picIcon = new PictureBox();
            picIcon.Size = new Size(ScalePx(44), ScalePx(44));
            picIcon.SizeMode = PictureBoxSizeMode.StretchImage;
            picIcon.Margin = new Padding(0, 0, ScalePx(14), 0);
            try
            {
                if (this.Icon != null)
                {
                    picIcon.Image = new Icon(this.Icon, new Size(64, 64)).ToBitmap();
                }
            }
            catch { }

            TableLayoutPanel headerText = new TableLayoutPanel();
            headerText.Dock = DockStyle.Fill;
            headerText.AutoSize = true;
            headerText.ColumnCount = 1;
            headerText.RowCount = 2;
            headerText.Margin = new Padding(0);

            Label lblTitle = new Label();
            lblTitle.Text = "BootBox 설치 마법사";
            lblTitle.UseMnemonic = false;
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("맑은 고딕", 13.5f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Margin = new Padding(0, 0, 0, ScalePx(3));

            Label lblSub = new Label();
            lblSub.Text = "PC 포맷 후 필수 프로그램 & 개발 환경 자동 설치기를 컴퓨터에 설치합니다.";
            lblSub.UseMnemonic = false;
            lblSub.ForeColor = Color.FromArgb(190, 208, 235);
            lblSub.Font = new Font("맑은 고딕", 9.0f, FontStyle.Regular);
            lblSub.AutoSize = true;
            lblSub.Margin = new Padding(0);

            headerText.Controls.Add(lblTitle, 0, 0);
            headerText.Controls.Add(lblSub, 0, 1);

            header.Controls.Add(picIcon, 0, 0);
            header.Controls.Add(headerText, 1, 0);

            // 2. Body Options
            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 1;
            body.RowCount = 5;
            body.Padding = new Padding(ScalePx(22), ScalePx(18), ScalePx(22), ScalePx(10));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            Label lblDirTitle = new Label();
            lblDirTitle.Text = "설치 위치 (다른 프로그램들이 설치되는 표준 경로):";
            lblDirTitle.UseMnemonic = false;
            lblDirTitle.Font = new Font("맑은 고딕", 9.5f, FontStyle.Bold);
            lblDirTitle.ForeColor = Color.FromArgb(30, 41, 59);
            lblDirTitle.AutoSize = true;
            lblDirTitle.Margin = new Padding(0, 0, 0, ScalePx(6));

            TableLayoutPanel dirRow = new TableLayoutPanel();
            dirRow.Dock = DockStyle.Fill;
            dirRow.AutoSize = true;
            dirRow.ColumnCount = 2;
            dirRow.RowCount = 1;
            dirRow.Margin = new Padding(0, 0, 0, ScalePx(18));
            dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            string defaultInstallDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\BootBox"
            );

            _txtInstallDir = new TextBox();
            _txtInstallDir.Dock = DockStyle.Fill;
            _txtInstallDir.Text = defaultInstallDir;
            _txtInstallDir.Margin = new Padding(0, ScalePx(3), ScalePx(8), ScalePx(3));

            _btnBrowse = new Button();
            _btnBrowse.Text = "찾아보기...";
            _btnBrowse.UseMnemonic = false;
            _btnBrowse.AutoSize = true;
            _btnBrowse.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _btnBrowse.Padding = new Padding(ScalePx(10), ScalePx(3), ScalePx(10), ScalePx(3));
            _btnBrowse.Margin = new Padding(0);
            _btnBrowse.Click += OnBrowseClick;

            dirRow.Controls.Add(_txtInstallDir, 0, 0);
            dirRow.Controls.Add(_btnBrowse, 1, 0);

            Label lblOptTitle = new Label();
            lblOptTitle.Text = "추가 작업 선택:";
            lblOptTitle.UseMnemonic = false;
            lblOptTitle.Font = new Font("맑은 고딕", 9.5f, FontStyle.Bold);
            lblOptTitle.ForeColor = Color.FromArgb(30, 41, 59);
            lblOptTitle.AutoSize = true;
            lblOptTitle.Margin = new Padding(0, 0, 0, ScalePx(8));

            TableLayoutPanel chkPanel = new TableLayoutPanel();
            chkPanel.Dock = DockStyle.Fill;
            chkPanel.AutoSize = true;
            chkPanel.ColumnCount = 1;
            chkPanel.RowCount = 3;
            chkPanel.Padding = new Padding(ScalePx(12), ScalePx(10), ScalePx(12), ScalePx(10));
            chkPanel.BackColor = Color.White;
            chkPanel.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;

            _chkDesktopShortcut = new CheckBox();
            _chkDesktopShortcut.Text = "바탕화면에 바로가기 만들기 (BootBox)";
            _chkDesktopShortcut.UseMnemonic = false;
            _chkDesktopShortcut.Checked = true;
            _chkDesktopShortcut.AutoSize = true;
            _chkDesktopShortcut.Margin = new Padding(0, 0, 0, ScalePx(8));

            _chkStartMenuShortcut = new CheckBox();
            _chkStartMenuShortcut.Text = "시작 메뉴에 바로가기 만들기";
            _chkStartMenuShortcut.UseMnemonic = false;
            _chkStartMenuShortcut.Checked = true;
            _chkStartMenuShortcut.AutoSize = true;
            _chkStartMenuShortcut.Margin = new Padding(0, 0, 0, ScalePx(8));

            _chkLaunchAfter = new CheckBox();
            _chkLaunchAfter.Text = "설치 완료 후 BootBox 바로 실행";
            _chkLaunchAfter.UseMnemonic = false;
            _chkLaunchAfter.Checked = true;
            _chkLaunchAfter.AutoSize = true;
            _chkLaunchAfter.Margin = new Padding(0);

            chkPanel.Controls.Add(_chkDesktopShortcut, 0, 0);
            chkPanel.Controls.Add(_chkStartMenuShortcut, 0, 1);
            chkPanel.Controls.Add(_chkLaunchAfter, 0, 2);

            body.Controls.Add(lblDirTitle, 0, 0);
            body.Controls.Add(dirRow, 0, 1);
            body.Controls.Add(lblOptTitle, 0, 2);
            body.Controls.Add(chkPanel, 0, 3);

            // 3. Footer
            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.AutoSize = true;
            footer.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            footer.ColumnCount = 1;
            footer.RowCount = 2;
            footer.Padding = new Padding(ScalePx(22), ScalePx(8), ScalePx(22), ScalePx(16));
            footer.BackColor = Color.FromArgb(236, 240, 246);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            _lblStatus = new Label();
            _lblStatus.Text = "[설치] 버튼을 누르면 지정된 위치에 BootBox가 설치됩니다.";
            _lblStatus.UseMnemonic = false;
            _lblStatus.AutoSize = true;
            _lblStatus.ForeColor = Color.FromArgb(60, 72, 88);
            _lblStatus.Margin = new Padding(0, 0, 0, ScalePx(8));

            TableLayoutPanel btnRow = new TableLayoutPanel();
            btnRow.Dock = DockStyle.Fill;
            btnRow.AutoSize = true;
            btnRow.ColumnCount = 3;
            btnRow.RowCount = 1;
            btnRow.Margin = new Padding(0);
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _progressBar = new ProgressBar();
            _progressBar.Dock = DockStyle.Fill;
            _progressBar.MinimumSize = new Size(80, ScalePx(24));
            _progressBar.Margin = new Padding(0, ScalePx(4), ScalePx(12), ScalePx(4));

            _btnCancel = new Button();
            _btnCancel.Text = "취소";
            _btnCancel.UseMnemonic = false;
            _btnCancel.AutoSize = true;
            _btnCancel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _btnCancel.Padding = new Padding(ScalePx(14), ScalePx(5), ScalePx(14), ScalePx(5));
            _btnCancel.Margin = new Padding(0, 0, ScalePx(8), 0);
            _btnCancel.Click += delegate { this.Close(); };

            _btnInstall = new Button();
            _btnInstall.Text = "설치";
            _btnInstall.UseMnemonic = false;
            _btnInstall.AutoSize = true;
            _btnInstall.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _btnInstall.Padding = new Padding(ScalePx(22), ScalePx(5), ScalePx(22), ScalePx(5));
            _btnInstall.Margin = new Padding(0);
            _btnInstall.BackColor = Color.FromArgb(26, 115, 232);
            _btnInstall.ForeColor = Color.White;
            _btnInstall.FlatStyle = FlatStyle.Flat;
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Font = new Font("맑은 고딕", 10f, FontStyle.Bold);
            _btnInstall.Cursor = Cursors.Hand;
            _btnInstall.Click += OnInstallClick;

            btnRow.Controls.Add(_progressBar, 0, 0);
            btnRow.Controls.Add(_btnCancel, 1, 0);
            btnRow.Controls.Add(_btnInstall, 2, 0);

            footer.Controls.Add(_lblStatus, 0, 0);
            footer.Controls.Add(btnRow, 0, 1);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(body, 0, 1);
            root.Controls.Add(footer, 0, 2);
            this.Controls.Add(root);
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "BootBox를 설치할 상위 폴더를 선택하세요.";
                dlg.SelectedPath = _txtInstallDir.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    string picked = dlg.SelectedPath.TrimEnd('\\');
                    if (!Path.GetFileName(picked).Equals("BootBox", StringComparison.OrdinalIgnoreCase))
                    {
                        picked = Path.Combine(picked, "BootBox");
                    }
                    _txtInstallDir.Text = picked;
                }
            }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string targetDir = (_txtInstallDir.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                MessageBox.Show("설치할 폴더 경로를 입력해 주세요.", "경로 확인", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _btnInstall.Enabled = false;
            _btnBrowse.Enabled = false;
            _txtInstallDir.ReadOnly = true;

            try
            {
                // 쓰기 권한 사전 테스트 (Program Files 등 보호된 경로 선택 시 관리자 승격 처리)
                if (!InstallerEngine.CanWriteToTarget(targetDir))
                {
                    _lblStatus.Text = "관리자 권한이 필요한 설치 경로입니다. 권한 승인을 요청합니다...";
                    Application.DoEvents();

                    string args = string.Format(
                        "--elevated-install --dir \"{0}\" --desktop {1} --startmenu {2} --launch {3}",
                        targetDir,
                        _chkDesktopShortcut.Checked ? "1" : "0",
                        _chkStartMenuShortcut.Checked ? "1" : "0",
                        _chkLaunchAfter.Checked ? "1" : "0"
                    );
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Application.ExecutablePath;
                    psi.Arguments = args;
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    this.Close();
                    return;
                }

                InstallerEngine.PerformInstall(
                    targetDir,
                    _chkDesktopShortcut.Checked,
                    _chkStartMenuShortcut.Checked,
                    true,
                    delegate(int percent, string msg)
                    {
                        _progressBar.Value = Math.Max(0, Math.Min(100, percent));
                        _lblStatus.Text = msg;
                        Application.DoEvents();
                    }
                );

                MessageBox.Show(
                    this,
                    "BootBox 설치가 완료되었습니다!\n\n설치 경로:\n" + targetDir,
                    "BootBox 설치 완료",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );

                if (_chkLaunchAfter.Checked)
                {
                    string exePath = Path.Combine(targetDir, "BootBox.exe");
                    if (File.Exists(exePath))
                    {
                        ProcessStartInfo runPsi = new ProcessStartInfo();
                        runPsi.FileName = exePath;
                        runPsi.WorkingDirectory = targetDir;
                        runPsi.UseShellExecute = true;
                        Process.Start(runPsi);
                    }
                }

                this.Close();
            }
            catch (Exception ex)
            {
                _btnInstall.Enabled = true;
                _btnBrowse.Enabled = true;
                _txtInstallDir.ReadOnly = false;
                _lblStatus.Text = "설치 중 오류가 발생했습니다.";
                MessageBox.Show(this, "설치 중 오류가 발생했습니다:\n" + ex.Message, "설치 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public static class InstallerEngine
    {
        private const string ResourceName = "BootBox.Payload.zip";
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BootBox";

        public static bool CanWriteToTarget(string targetDir)
        {
            try
            {
                Directory.CreateDirectory(targetDir);
                string probe = Path.Combine(targetDir, ".setup_probe_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void PerformInstall(
            string targetDir,
            bool createDesktopShortcut,
            bool createStartMenuShortcut,
            bool registerUninstaller,
            Action<int, string> onProgress)
        {
            if (onProgress != null) onProgress(10, "설치 폴더를 준비하는 중...");
            Directory.CreateDirectory(targetDir);
            Directory.CreateDirectory(Path.Combine(targetDir, "installers"));
            Directory.CreateDirectory(Path.Combine(targetDir, "logs"));

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream(ResourceName))
            {
                if (resStream == null)
                {
                    throw new InvalidOperationException("설치 패키지 내장 리소스를 찾을 수 없습니다 (" + ResourceName + ").");
                }

                using (ZipArchive archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    int total = archive.Entries.Count;
                    int idx = 0;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        idx++;
                        string relPath = entry.FullName.Replace('/', '\\');
                        string destPath = Path.Combine(targetDir, relPath);

                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(destPath);
                            continue;
                        }

                        string parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                        using (Stream inStream = entry.Open())
                        using (FileStream outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                        {
                            inStream.CopyTo(outStream);
                        }

                        int pct = 15 + (int)((idx * 60.0) / Math.Max(1, total));
                        if (onProgress != null) onProgress(pct, "파일 복사 중: " + entry.Name);
                    }
                }
            }

            string mainExe = Path.Combine(targetDir, "BootBox.exe");
            string uninstExe = Path.Combine(targetDir, "Uninstall.exe");

            string desktopLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "BootBox.lnk"
            );
            if (createDesktopShortcut)
            {
                if (onProgress != null) onProgress(82, "바탕화면 바로가기를 생성하는 중...");
                CreateShortcut(desktopLink, mainExe, targetDir, "BootBox — 포맷 후 필수 프로그램 & 개발 환경 자동 설치기");
            }

            string startMenuLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "BootBox.lnk"
            );
            if (createStartMenuShortcut)
            {
                if (onProgress != null) onProgress(90, "시작 메뉴 바로가기를 생성하는 중...");
                CreateShortcut(startMenuLink, mainExe, targetDir, "BootBox — 포맷 후 필수 프로그램 & 개발 환경 자동 설치기");
            }

            if (registerUninstaller)
            {
                if (onProgress != null) onProgress(96, "Windows 설치된 앱 목록에 등록하는 중...");
                RegisterInControlPanel(targetDir, mainExe, uninstExe);
            }

            if (onProgress != null) onProgress(100, "BootBox 설치가 완료되었습니다.");
        }

        private static void CreateShortcut(string shortcutPath, string targetExe, string workingDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath }
            );
            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        private static void RegisterInControlPanel(string installDir, string mainExe, string uninstExe)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                if (key == null) return;
                key.SetValue("DisplayName", "BootBox", RegistryValueKind.String);
                key.SetValue("DisplayVersion", "1.0.0", RegistryValueKind.String);
                key.SetValue("Publisher", "BootBox", RegistryValueKind.String);
                key.SetValue("DisplayIcon", mainExe + ",0", RegistryValueKind.String);
                key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                key.SetValue("UninstallString", "\"" + uninstExe + "\"", RegistryValueKind.String);
                key.SetValue("QuietUninstallString", "\"" + uninstExe + "\" --silent", RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 1. 자동화 테스트 모드 (--test-install <dir>)
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--test-install", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string testDir = args[i + 1];
                    InstallerEngine.PerformInstall(testDir, false, false, false, null);
                    return 0;
                }
            }

            // 2. 관리자 권한 승격 후 자동 설치 모드 (--elevated-install ...)
            bool elevatedInstall = false;
            string targetDir = null;
            bool mkDesktop = true;
            bool mkStart = true;
            bool launchAfter = true;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--elevated-install", StringComparison.OrdinalIgnoreCase)) elevatedInstall = true;
                else if (a.Equals("--dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) targetDir = args[++i];
                else if (a.Equals("--desktop", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) mkDesktop = (args[++i] == "1");
                else if (a.Equals("--startmenu", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) mkStart = (args[++i] == "1");
                else if (a.Equals("--launch", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) launchAfter = (args[++i] == "1");
            }

            if (elevatedInstall && !string.IsNullOrWhiteSpace(targetDir))
            {
                try
                {
                    InstallerEngine.PerformInstall(targetDir, mkDesktop, mkStart, true, null);
                    MessageBox.Show(
                        "BootBox 설치가 완료되었습니다!\n\n설치 경로:\n" + targetDir,
                        "BootBox 설치 완료",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );
                    if (launchAfter)
                    {
                        string exePath = Path.Combine(targetDir, "BootBox.exe");
                        if (File.Exists(exePath))
                        {
                            Process.Start(exePath);
                        }
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("설치 오류:\n" + ex.Message, "BootBox 설치 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            using (SetupForm form = new SetupForm())
            {
                Application.Run(form);
            }
            return 0;
        }
    }
}

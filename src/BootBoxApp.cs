using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BootBox
{
    [DataContract]
    public class AppItem
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "category")] public string Category;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "description")] public string Description;
        [DataMember(Name = "defaultChecked")] public bool DefaultChecked;
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "wingetIds")] public string[] WingetIds;
        [DataMember(Name = "overrideArgs")] public string OverrideArgs;
        [DataMember(Name = "fallbackScript")] public string FallbackScript;
        [DataMember(Name = "fallbackNpmPackage")] public string FallbackNpmPackage;
        [DataMember(Name = "pacmanPackages")] public string[] PacmanPackages;
        [DataMember(Name = "pipPackages")] public string[] PipPackages;
        [DataMember(Name = "extensions")] public string[] Extensions;
        [DataMember(Name = "filePattern")] public string FilePattern;
        [DataMember(Name = "url")] public string Url;
        [DataMember(Name = "postPathAdd")] public string[] PostPathAdd;
        [DataMember(Name = "detectPaths")] public string[] DetectPaths;
        [DataMember(Name = "detectCommands")] public string[] DetectCommands;
        [DataMember(Name = "detectRegistryPattern")] public string DetectRegistryPattern;
        [DataMember(Name = "detectPipPackages")] public string[] DetectPipPackages;
        [DataMember(Name = "detectVscodeExtensions")] public string[] DetectVscodeExtensions;
    }

    public class StepResult
    {
        public bool Success;
        public string StatusText;
        public StepResult(bool success, string statusText)
        {
            this.Success = success;
            this.StatusText = statusText;
        }
    }

    public class MainForm : Form
    {
        private readonly string _appDir;
        private readonly string _dataDir;
        private readonly string _appsJsonPath;
        private readonly string _installersDir;
        private readonly string _logsDir;
        private readonly string _currentLogFile;
        private readonly bool _dryRun;
        private readonly float _dpiScale;

        private List<AppItem> _appItems;
        private volatile bool _isInstalling;
        private volatile bool _cancelRequested;

        private ListView _listView;
        private Label _lblCount;
        private Label _lblStatus;
        private ProgressBar _progressBar;
        private Button _btnStart;
        private Button _btnCancel;
        private Button _btnSelectAll;
        private Button _btnUnselectAll;
        private Button _btnSelectMissing;
        private Button _btnScanStatus;
        private Button _btnOpenInstallers;
        private Button _btnEditJson;
        private TextBox _txtLog;

        public MainForm(bool dryRun)
        {
            _dryRun = dryRun;
            _appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            _dataDir = ResolveWritableBaseDir(_appDir);

            string localJson = Path.Combine(_appDir, "apps.json");
            string userJson = Path.Combine(_dataDir, "apps.json");
            if (_dataDir.Equals(_appDir, StringComparison.OrdinalIgnoreCase))
            {
                _appsJsonPath = localJson;
            }
            else
            {
                if (!File.Exists(userJson) && File.Exists(localJson))
                {
                    Directory.CreateDirectory(_dataDir);
                    File.Copy(localJson, userJson, true);
                }
                _appsJsonPath = File.Exists(userJson) ? userJson : localJson;
            }

            _installersDir = Path.Combine(_dataDir, "installers");
            _logsDir = Path.Combine(_dataDir, "logs");
            Directory.CreateDirectory(_installersDir);
            Directory.CreateDirectory(_logsDir);

            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            _currentLogFile = Path.Combine(_logsDir, "install_" + ts + ".log");

            using (Graphics g = this.CreateGraphics())
            {
                _dpiScale = g.DpiX / 96.0f;
            }
            if (_dpiScale < 1.0f) _dpiScale = 1.0f;

            LoadAppsJson();
            InitializeLayout();
            PopulateItems();
        }

        private static string ResolveWritableBaseDir(string baseDir)
        {
            try
            {
                string probe = Path.Combine(baseDir, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return baseDir;
            }
            catch
            {
                string fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BootBox"
                );
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        private int ScalePx(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void LoadAppsJson()
        {
            if (!File.Exists(_appsJsonPath))
            {
                throw new FileNotFoundException("apps.json 설정 파일을 찾을 수 없습니다: " + _appsJsonPath);
            }
            byte[] bytes = File.ReadAllBytes(_appsJsonPath);
            // UTF-8 BOM 제거 처리
            int offset = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                offset = 3;
            }
            using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(List<AppItem>));
                _appItems = (List<AppItem>)ser.ReadObject(ms);
            }
            if (_appItems == null) _appItems = new List<AppItem>();
        }

        private void InitializeLayout()
        {
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(ScalePx(1140), (int)(workArea.Width * 0.92));
            int initH = Math.Min(ScalePx(800), (int)(workArea.Height * 0.90));
            int minW = Math.Min(ScalePx(840), (int)(workArea.Width * 0.72));
            int minH = Math.Min(ScalePx(580), (int)(workArea.Height * 0.72));

            this.Text = "BootBox — 포맷 후 필수 프로그램 & 개발 환경 자동 설치기";
            this.Size = new Size(initW, initH);
            this.MinimumSize = new Size(minW, minH);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(245, 247, 250);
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
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 1. Header
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.AutoSize = true;
            header.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            header.ColumnCount = 1;
            header.RowCount = 2;
            header.Margin = new Padding(0);
            header.Padding = new Padding(ScalePx(18), ScalePx(12), ScalePx(18), ScalePx(12));
            header.BackColor = Color.FromArgb(24, 36, 56);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label title = new Label();
            title.Text = "BootBox — PC 포맷 후 필수 프로그램 & 개발 패키지 자동 설치기";
            title.UseMnemonic = false;
            title.ForeColor = Color.White;
            title.Font = new Font("맑은 고딕", 13.5f, FontStyle.Bold);
            title.AutoSize = true;
            title.Margin = new Padding(0, 0, 0, ScalePx(4));

            string adminBadge = Program.IsAdministrator() ? "[관리자 권한 실행 중]" : "[일반 권한 실행 중]";
            string dryBadge = _dryRun ? " [테스트 모드(DryRun)]" : "";

            Label subTitle = new Label();
            subTitle.Text = "원격 개발(Tailscale + ORCA / Penpot) · AI CLI(agy / claude / copilot) · C/C++ · Python 올인원 셋업  " + adminBadge + dryBadge;
            subTitle.UseMnemonic = false;
            subTitle.ForeColor = Color.FromArgb(190, 208, 235);
            subTitle.Font = new Font("맑은 고딕", 9.0f, FontStyle.Regular);
            subTitle.AutoSize = true;
            subTitle.Margin = new Padding(0);

            header.Controls.Add(title, 0, 0);
            header.Controls.Add(subTitle, 0, 1);

            // 2. Toolbar
            TableLayoutPanel toolbar = new TableLayoutPanel();
            toolbar.Dock = DockStyle.Fill;
            toolbar.AutoSize = true;
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            toolbar.ColumnCount = 2;
            toolbar.RowCount = 1;
            toolbar.Margin = new Padding(0);
            toolbar.Padding = new Padding(ScalePx(14), ScalePx(6), ScalePx(16), ScalePx(6));
            toolbar.BackColor = Color.FromArgb(234, 238, 244);
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            FlowLayoutPanel btnFlow = new FlowLayoutPanel();
            btnFlow.Dock = DockStyle.Fill;
            btnFlow.AutoSize = true;
            btnFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btnFlow.WrapContents = true;
            btnFlow.FlowDirection = FlowDirection.LeftToRight;
            btnFlow.Margin = new Padding(0);

            _btnSelectAll = CreateToolbarButton("전체 선택");
            _btnUnselectAll = CreateToolbarButton("전체 해제");
            _btnSelectMissing = CreateToolbarButton("미설치 항목만 선택");
            _btnScanStatus = CreateToolbarButton("설치 상태 새로고침");
            _btnOpenInstallers = CreateToolbarButton("installers 폴더 열기");
            _btnEditJson = CreateToolbarButton("목록(apps.json) 편집");

            _btnSelectAll.Click += delegate { if (!_isInstalling) SetAllChecked(true); };
            _btnUnselectAll.Click += delegate { if (!_isInstalling) SetAllChecked(false); };
            _btnSelectMissing.Click += delegate
            {
                if (_isInstalling) return;
                ScanInstalledStatus();
                foreach (ListViewItem lvi in _listView.Items)
                {
                    lvi.Checked = (lvi.SubItems[1].Text != "설치됨");
                }
                UpdateCheckedCounter();
            };
            _btnScanStatus.Click += delegate { if (!_isInstalling) ScanInstalledStatus(); };
            _btnOpenInstallers.Click += delegate { Process.Start("explorer.exe", "\"" + _installersDir + "\""); };
            _btnEditJson.Click += delegate
            {
                if (_isInstalling) return;
                Process.Start("notepad.exe", "\"" + _appsJsonPath + "\"");
                MessageBox.Show(
                    "apps.json 파일을 수정하고 저장하셨다면, BootBox를 다시 실행하면 변경된 목록이 반영됩니다.",
                    "목록 편집 안내",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            };

            btnFlow.Controls.AddRange(new Control[] {
                _btnSelectAll, _btnUnselectAll, _btnSelectMissing,
                _btnScanStatus, _btnOpenInstallers, _btnEditJson
            });

            _lblCount = new Label();
            _lblCount.Text = "선택됨: 0 / 0개";
            _lblCount.UseMnemonic = false;
            _lblCount.Font = new Font("맑은 고딕", 9.5f, FontStyle.Bold);
            _lblCount.ForeColor = Color.FromArgb(30, 64, 120);
            _lblCount.AutoSize = true;
            _lblCount.Anchor = AnchorStyles.Right;
            _lblCount.Margin = new Padding(ScalePx(8), 0, 0, 0);

            toolbar.Controls.Add(btnFlow, 0, 0);
            toolbar.Controls.Add(_lblCount, 1, 0);

            // 3. Center ListView
            Panel centerPanel = new Panel();
            centerPanel.Dock = DockStyle.Fill;
            centerPanel.Margin = new Padding(0);
            centerPanel.Padding = new Padding(ScalePx(14), ScalePx(8), ScalePx(14), ScalePx(4));

            _listView = new ListView();
            _listView.Dock = DockStyle.Fill;
            _listView.View = View.Details;
            _listView.CheckBoxes = true;
            _listView.FullRowSelect = true;
            _listView.GridLines = true;
            _listView.ShowGroups = true;
            _listView.HideSelection = false;
            _listView.BackColor = Color.White;
            _listView.Font = new Font("맑은 고딕", 9.5f, FontStyle.Regular);

            ImageList rowHeightImg = new ImageList();
            rowHeightImg.ImageSize = new Size(1, ScalePx(24));
            _listView.SmallImageList = rowHeightImg;

            _listView.Columns.Add("프로그램 / 패키지명", ScalePx(320));
            _listView.Columns.Add("현재 상태", ScalePx(110));
            _listView.Columns.Add("설치 방식", ScalePx(130));
            _listView.Columns.Add("설명", ScalePx(450));

            _listView.SizeChanged += delegate { UpdateColumnWidths(); };
            _listView.ItemChecked += delegate { UpdateCheckedCounter(); };

            centerPanel.Controls.Add(_listView);

            // 4. Bottom Panel
            TableLayoutPanel bottom = new TableLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.AutoSize = true;
            bottom.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bottom.ColumnCount = 1;
            bottom.RowCount = 3;
            bottom.Margin = new Padding(0);
            bottom.Padding = new Padding(ScalePx(14), ScalePx(6), ScalePx(14), ScalePx(12));
            bottom.BackColor = Color.FromArgb(245, 247, 250);
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePx(155)));

            _lblStatus = new Label();
            _lblStatus.Text = "설치할 항목을 확인한 뒤 우측의 [선택 항목 자동 설치 시작] 버튼을 눌러주세요.";
            _lblStatus.UseMnemonic = false;
            _lblStatus.AutoSize = true;
            _lblStatus.Font = new Font("맑은 고딕", 9.5f, FontStyle.Bold);
            _lblStatus.Margin = new Padding(0, 0, 0, ScalePx(6));

            TableLayoutPanel actionRow = new TableLayoutPanel();
            actionRow.Dock = DockStyle.Fill;
            actionRow.AutoSize = true;
            actionRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            actionRow.ColumnCount = 3;
            actionRow.RowCount = 1;
            actionRow.Margin = new Padding(0, 0, 0, ScalePx(8));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _progressBar = new ProgressBar();
            _progressBar.Dock = DockStyle.Fill;
            _progressBar.MinimumSize = new Size(100, ScalePx(26));
            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Margin = new Padding(0, ScalePx(4), ScalePx(10), ScalePx(4));

            _btnCancel = new Button();
            _btnCancel.Text = "중단 요청";
            _btnCancel.UseMnemonic = false;
            _btnCancel.AutoSize = true;
            _btnCancel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _btnCancel.Padding = new Padding(ScalePx(12), ScalePx(5), ScalePx(12), ScalePx(5));
            _btnCancel.Margin = new Padding(0, 0, ScalePx(8), 0);
            _btnCancel.Enabled = false;
            _btnCancel.Click += delegate
            {
                if (_isInstalling)
                {
                    _cancelRequested = true;
                    _btnCancel.Enabled = false;
                    AppendLog(">>> 사용자 중단 요청이 접수되었습니다. 현재 진행 중인 항목이 끝나면 멈춥니다...");
                    _lblStatus.Text = "현재 항목 완료 후 중단 대기 중...";
                }
            };

            _btnStart = new Button();
            _btnStart.Text = "선택 항목 자동 설치 시작";
            _btnStart.UseMnemonic = false;
            _btnStart.AutoSize = true;
            _btnStart.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _btnStart.Padding = new Padding(ScalePx(16), ScalePx(6), ScalePx(16), ScalePx(6));
            _btnStart.Margin = new Padding(0);
            _btnStart.BackColor = Color.FromArgb(26, 115, 232);
            _btnStart.ForeColor = Color.White;
            _btnStart.FlatStyle = FlatStyle.Flat;
            _btnStart.FlatAppearance.BorderSize = 0;
            _btnStart.Font = new Font("맑은 고딕", 10f, FontStyle.Bold);
            _btnStart.Cursor = Cursors.Hand;
            _btnStart.Click += OnStartInstallClick;

            actionRow.Controls.Add(_progressBar, 0, 0);
            actionRow.Controls.Add(_btnCancel, 1, 0);
            actionRow.Controls.Add(_btnStart, 2, 0);

            _txtLog = new TextBox();
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BackColor = Color.FromArgb(24, 26, 31);
            _txtLog.ForeColor = Color.FromArgb(220, 226, 236);
            _txtLog.Font = new Font("Consolas", 9.5f, FontStyle.Regular);
            _txtLog.Margin = new Padding(0);

            bottom.Controls.Add(_lblStatus, 0, 0);
            bottom.Controls.Add(actionRow, 0, 1);
            bottom.Controls.Add(_txtLog, 0, 2);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(toolbar, 0, 1);
            root.Controls.Add(centerPanel, 0, 2);
            root.Controls.Add(bottom, 0, 3);
            this.Controls.Add(root);

            this.Shown += delegate
            {
                UpdateColumnWidths();
                AppendLog("BootBox가 프로그램 목록 " + _listView.Items.Count + "개를 불러왔습니다.");
                ScanInstalledStatus();
            };
        }

        private Button CreateToolbarButton(string text)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.UseMnemonic = false;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.Padding = new Padding(ScalePx(8), ScalePx(3), ScalePx(8), ScalePx(3));
            btn.Margin = new Padding(0, ScalePx(2), ScalePx(6), ScalePx(2));
            btn.FlatStyle = FlatStyle.System;
            return btn;
        }

        private static string GetTypeLabel(string t)
        {
            if (t == "winget") return "winget 자동";
            if (t == "msys2-toolchain") return "winget + pacman";
            if (t == "pip") return "Python pip";
            if (t == "vscode-ext") return "VS Code 확장";
            if (t == "local-or-url") return "설치파일 / 링크";
            return t ?? "";
        }

        private void PopulateItems()
        {
            Dictionary<string, ListViewGroup> groups = new Dictionary<string, ListViewGroup>();
            foreach (AppItem item in _appItems)
            {
                string cat = item.Category ?? "기타";
                ListViewGroup grp;
                if (!groups.TryGetValue(cat, out grp))
                {
                    grp = new ListViewGroup(cat);
                    _listView.Groups.Add(grp);
                    groups[cat] = grp;
                }

                ListViewItem lvi = new ListViewItem(item.Name ?? "");
                lvi.Group = grp;
                lvi.Checked = item.DefaultChecked;
                lvi.SubItems.Add("확인 전");
                lvi.SubItems.Add(GetTypeLabel(item.Type));
                lvi.SubItems.Add(item.Description ?? "");
                lvi.Tag = item;
                _listView.Items.Add(lvi);
            }
            UpdateCheckedCounter();
        }

        public void UpdateColumnWidths()
        {
            if (_listView.Columns.Count < 4) return;
            int avail = _listView.ClientSize.Width - ScalePx(6);
            if (avail <= 200) return;

            int cStatus = ScalePx(110);
            int cMethod = ScalePx(130);
            int remain = avail - cStatus - cMethod;
            int cName = Math.Max(ScalePx(240), (int)(remain * 0.42));
            int cDesc = Math.Max(ScalePx(220), remain - cName);

            _listView.Columns[0].Width = cName;
            _listView.Columns[1].Width = cStatus;
            _listView.Columns[2].Width = cMethod;
            _listView.Columns[3].Width = cDesc;
        }

        private void SetAllChecked(bool checkState)
        {
            foreach (ListViewItem lvi in _listView.Items)
            {
                lvi.Checked = checkState;
            }
            UpdateCheckedCounter();
        }

        private void UpdateCheckedCounter()
        {
            if (_lblCount == null || _listView == null) return;
            _lblCount.Text = string.Format("선택됨: {0} / {1}개", _listView.CheckedItems.Count, _listView.Items.Count);
        }

        private void AppendLog(string message)
        {
            string line = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), message);
            try
            {
                File.AppendAllText(_currentLogFile, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }

            if (this.InvokeRequired)
            {
                this.BeginInvoke((MethodInvoker)delegate
                {
                    if (!_txtLog.IsDisposed)
                    {
                        _txtLog.AppendText(line + Environment.NewLine);
                    }
                });
            }
            else
            {
                if (_txtLog != null && !_txtLog.IsDisposed)
                {
                    _txtLog.AppendText(line + Environment.NewLine);
                }
            }
        }

        // =====================================================================
        // 환경변수 & 도구 탐색 헬퍼
        // =====================================================================
        private static void UpdateSessionPath()
        {
            string m = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
            string u = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            Environment.SetEnvironmentVariable("Path", m + ";" + u, EnvironmentVariableTarget.Process);
        }

        private static bool AddUserPathEntry(string rawDir)
        {
            if (string.IsNullOrWhiteSpace(rawDir)) return false;
            string expanded = Environment.ExpandEnvironmentVariables(rawDir).TrimEnd('\\');
            string cur = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            string[] parts = cur.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> list = new List<string>();
            foreach (string p in parts)
            {
                if (p.Trim().TrimEnd('\\').Equals(expanded, StringComparison.OrdinalIgnoreCase))
                {
                    UpdateSessionPath();
                    return false;
                }
                list.Add(p.Trim());
            }
            list.Add(expanded);
            Environment.SetEnvironmentVariable("Path", string.Join(";", list.ToArray()), EnvironmentVariableTarget.User);
            UpdateSessionPath();
            return true;
        }

        private static string FindCommandInPath(string cmdName)
        {
            UpdateSessionPath();
            string pathEnv = Environment.GetEnvironmentVariable("Path") ?? "";
            string[] dirs = pathEnv.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            string[] exts = Path.HasExtension(cmdName)
                ? new string[] { "" }
                : new string[] { ".exe", ".cmd", ".bat", ".ps1" };

            foreach (string dir in dirs)
            {
                string cleanDir = dir.Trim();
                if (cleanDir.Length == 0) continue;
                foreach (string ext in exts)
                {
                    try
                    {
                        string candidate = Path.Combine(cleanDir, cmdName + ext);
                        if (File.Exists(candidate))
                        {
                            if (cmdName.StartsWith("python", StringComparison.OrdinalIgnoreCase) &&
                                candidate.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                continue;
                            }
                            return candidate;
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static string ResolveWingetExe()
        {
            string found = FindCommandInPath("winget.exe");
            if (found != null) return found;
            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft\\WindowsApps\\winget.exe"
            );
            return File.Exists(fallback) ? fallback : null;
        }

        private static string ResolvePythonExe()
        {
            string[] known = new string[]
            {
                "%LOCALAPPDATA%\\Programs\\Python\\Python312\\python.exe",
                "%ProgramFiles%\\Python312\\python.exe",
                "%LOCALAPPDATA%\\Programs\\Python\\Python313\\python.exe",
                "%ProgramFiles%\\Python313\\python.exe"
            };
            foreach (string k in known)
            {
                string exp = Environment.ExpandEnvironmentVariables(k);
                if (File.Exists(exp)) return exp;
            }
            return FindCommandInPath("python.exe");
        }

        private static string ResolveNpmCmd()
        {
            string known = Environment.ExpandEnvironmentVariables("%ProgramFiles%\\nodejs\\npm.cmd");
            if (File.Exists(known)) return known;
            return FindCommandInPath("npm.cmd");
        }

        private static string ResolveCodeCmd()
        {
            string[] known = new string[]
            {
                "%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\bin\\code.cmd",
                "%ProgramFiles%\\Microsoft VS Code\\bin\\code.cmd"
            };
            foreach (string k in known)
            {
                string exp = Environment.ExpandEnvironmentVariables(k);
                if (File.Exists(exp)) return exp;
            }
            return FindCommandInPath("code.cmd");
        }

        private static List<string> GetRegistryDisplayNames()
        {
            List<string> result = new List<string>();
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            string[] subPaths = new string[]
            {
                "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall"
            };

            foreach (RegistryKey root in roots)
            {
                foreach (string sub in subPaths)
                {
                    try
                    {
                        using (RegistryKey baseKey = root.OpenSubKey(sub))
                        {
                            if (baseKey == null) continue;
                            foreach (string subKeyName in baseKey.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey appKey = baseKey.OpenSubKey(subKeyName))
                                    {
                                        if (appKey == null) continue;
                                        object val = appKey.GetValue("DisplayName");
                                        if (val != null)
                                        {
                                            string s = val.ToString();
                                            if (!string.IsNullOrWhiteSpace(s)) result.Add(s);
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return result;
        }

        private static HashSet<string> GetInstalledPipPackages()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string py = ResolvePythonExe();
            if (py == null) return set;

            try
            {
                string sitePackages = Path.Combine(Path.GetDirectoryName(py), "Lib\\site-packages");
                if (Directory.Exists(sitePackages))
                {
                    foreach (string dir in Directory.GetDirectories(sitePackages, "*.dist-info"))
                    {
                        string name = Path.GetFileName(dir);
                        int dash = name.IndexOf('-');
                        if (dash > 0)
                        {
                            string pkg = name.Substring(0, dash).Replace('_', '-');
                            set.Add(pkg);
                            set.Add(name.Substring(0, dash));
                        }
                    }
                }
            }
            catch { }
            return set;
        }

        private static List<string> GetInstalledVscodeExtDirs()
        {
            List<string> list = new List<string>();
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".vscode\\extensions"
                );
                if (Directory.Exists(dir))
                {
                    foreach (string sub in Directory.GetDirectories(dir))
                    {
                        list.Add(Path.GetFileName(sub).ToLowerInvariant());
                    }
                }
            }
            catch { }
            return list;
        }

        private static bool IsItemInstalled(
            AppItem item,
            List<string> regNames,
            HashSet<string> pipNames,
            List<string> vscodeExts)
        {
            if (item.DetectPaths != null)
            {
                foreach (string raw in item.DetectPaths)
                {
                    string exp = Environment.ExpandEnvironmentVariables(raw);
                    if (File.Exists(exp) || Directory.Exists(exp)) return true;
                }
            }

            if (item.DetectCommands != null)
            {
                foreach (string cmd in item.DetectCommands)
                {
                    if (FindCommandInPath(cmd) != null) return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(item.DetectRegistryPattern))
            {
                try
                {
                    Regex rx = new Regex(item.DetectRegistryPattern, RegexOptions.IgnoreCase);
                    foreach (string r in regNames)
                    {
                        if (rx.IsMatch(r)) return true;
                    }
                }
                catch { }
            }

            if (item.DetectPipPackages != null && item.DetectPipPackages.Length > 0)
            {
                if (pipNames.Count == 0) return false;
                foreach (string pkg in item.DetectPipPackages)
                {
                    if (!pipNames.Contains(pkg)) return false;
                }
                return true;
            }

            if (item.DetectVscodeExtensions != null && item.DetectVscodeExtensions.Length > 0)
            {
                if (vscodeExts.Count == 0) return false;
                foreach (string ext in item.DetectVscodeExtensions)
                {
                    string prefix = ext.ToLowerInvariant() + "-";
                    bool matched = false;
                    foreach (string d in vscodeExts)
                    {
                        if (d.StartsWith(prefix)) { matched = true; break; }
                    }
                    if (!matched) return false;
                }
                return true;
            }

            return false;
        }

        public int ScanInstalledStatus()
        {
            _lblStatus.Text = "현재 PC의 프로그램 설치 상태를 스캔하는 중...";
            Application.DoEvents();

            UpdateSessionPath();
            List<string> regNames = GetRegistryDisplayNames();
            HashSet<string> pipNames = GetInstalledPipPackages();
            List<string> vscodeExts = GetInstalledVscodeExtDirs();

            int installedCount = 0;
            foreach (ListViewItem lvi in _listView.Items)
            {
                AppItem item = (AppItem)lvi.Tag;
                bool installed = IsItemInstalled(item, regNames, pipNames, vscodeExts);
                if (installed)
                {
                    lvi.SubItems[1].Text = "설치됨";
                    lvi.ForeColor = Color.FromArgb(22, 128, 62);
                    installedCount++;
                }
                else
                {
                    lvi.SubItems[1].Text = "미설치";
                    lvi.ForeColor = Color.FromArgb(35, 39, 47);
                }
            }

            UpdateCheckedCounter();
            _lblStatus.Text = string.Format("스캔 완료: 전체 {0}개 중 현재 {1}개가 이미 설치되어 있습니다.", _listView.Items.Count, installedCount);
            AppendLog(string.Format("설치 상태 스캔 완료 (설치됨: {0}개 / 미설치: {1}개)", installedCount, _listView.Items.Count - installedCount));
            return installedCount;
        }

        // =====================================================================
        // 백그라운드 설치 실행 엔진
        // =====================================================================
        private int RunExternalProcess(string filePath, string arguments)
        {
            if (_dryRun)
            {
                AppendLog(string.Format("[DryRun] 실행 시뮬레이션: \"{0}\" {1}", filePath, arguments));
                Thread.Sleep(120);
                return 0;
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = filePath;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            using (Process proc = new Process())
            {
                proc.StartInfo = psi;
                DataReceivedEventHandler handler = delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        string trimmed = e.Data.Trim();
                        if (trimmed.Length > 1 && !Regex.IsMatch(trimmed, @"^[-\\|/]+$"))
                        {
                            AppendLog("  " + trimmed);
                        }
                    }
                };
                proc.OutputDataReceived += handler;
                proc.ErrorDataReceived += handler;

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        private StepResult RunWingetPackage(string wingetExe, string packageId, string overrideArgs)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("install --exact --id \"{0}\" --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity", packageId);
            if (!string.IsNullOrWhiteSpace(overrideArgs))
            {
                sb.AppendFormat(" --override \"{0}\"", overrideArgs.Replace("\"", "\\\""));
            }
            else
            {
                sb.Append(" --silent");
            }

            AppendLog("winget 설치 실행: " + packageId);
            int code = RunExternalProcess(wingetExe, sb.ToString());
            if (code == 0)
            {
                return new StepResult(true, "설치 완료");
            }
            if (code == -1978335189 || code == -1978335135)
            {
                AppendLog("  -> 이미 최신 버전이 설치되어 있습니다 (" + packageId + ").");
                return new StepResult(true, "이미 설치됨");
            }
            AppendLog(string.Format("  -> winget 종료 코드: {0} ({1})", code, packageId));
            return new StepResult(false, string.Format("실패({0})", code));
        }

        private StepResult InstallSingleItem(AppItem item, string wingetExe)
        {
            string type = item.Type ?? "";
            UpdateSessionPath();

            if (type == "winget")
            {
                if (wingetExe == null && !_dryRun)
                {
                    AppendLog("오류: winget.exe를 찾을 수 없습니다.");
                    return new StepResult(false, "winget 없음");
                }

                if (!string.IsNullOrWhiteSpace(item.OverrideArgs))
                {
                    AppendLog("안내: 별도 인스톨러 진행 창이 표시될 수 있습니다. 완료될 때까지 기다려 주세요.");
                }

                bool allOk = true;
                string lastStatus = "설치 완료";
                if (item.WingetIds != null)
                {
                    foreach (string pkgId in item.WingetIds)
                    {
                        StepResult res = RunWingetPackage(wingetExe, pkgId, item.OverrideArgs);
                        lastStatus = res.StatusText;
                        if (!res.Success) allOk = false;
                    }
                }

                if (!allOk)
                {
                    if (!string.IsNullOrWhiteSpace(item.FallbackScript))
                    {
                        AppendLog("공식 PowerShell 설치 스크립트로 대체 설치를 시도합니다...");
                        int fb = RunExternalProcess("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + item.FallbackScript + "\"");
                        if (fb == 0) { allOk = true; lastStatus = "설치 완료(스크립트)"; }
                    }
                    else if (!string.IsNullOrWhiteSpace(item.FallbackNpmPackage))
                    {
                        string npm = ResolveNpmCmd();
                        if (npm != null)
                        {
                            AppendLog("npm 글로벌 패키지로 대체 설치를 시도합니다: " + item.FallbackNpmPackage);
                            int nc = RunExternalProcess("cmd.exe", string.Format("/c \"\"{0}\" install -g {1}\"", npm, item.FallbackNpmPackage));
                            if (nc == 0) { allOk = true; lastStatus = "설치 완료(npm)"; }
                        }
                    }
                }

                if (allOk && item.PostPathAdd != null && !_dryRun)
                {
                    foreach (string dir in item.PostPathAdd)
                    {
                        if (AddUserPathEntry(dir))
                        {
                            AppendLog("사용자 PATH 환경변수 등록 완료: " + Environment.ExpandEnvironmentVariables(dir));
                        }
                    }
                }

                UpdateSessionPath();
                return new StepResult(allOk, lastStatus);
            }

            if (type == "msys2-toolchain")
            {
                string msysBash = @"C:\msys64\usr\bin\bash.exe";
                if (!File.Exists(msysBash))
                {
                    if (wingetExe == null && !_dryRun) return new StepResult(false, "winget 없음");
                    StepResult r = RunWingetPackage(wingetExe, "MSYS2.MSYS2", null);
                    if (!r.Success && !File.Exists(msysBash)) return r;
                }
                else
                {
                    AppendLog("MSYS2 기본 환경이 이미 설치되어 있습니다 (C:\\msys64).");
                }

                string pkgs = item.PacmanPackages != null ? string.Join(" ", item.PacmanPackages) : "";
                AppendLog("MSYS2 pacman으로 C/C++ 툴체인 설치 중: " + pkgs);
                int pc = RunExternalProcess(msysBash, "-lc \"pacman -Sy --noconfirm --needed " + pkgs + "\"");
                if (pc != 0) return new StepResult(false, string.Format("pacman 오류({0})", pc));

                if (item.PostPathAdd != null && !_dryRun)
                {
                    foreach (string dir in item.PostPathAdd)
                    {
                        if (AddUserPathEntry(dir))
                        {
                            AppendLog("사용자 PATH 환경변수 등록 완료: " + Environment.ExpandEnvironmentVariables(dir));
                        }
                    }
                }
                return new StepResult(true, "설치 완료");
            }

            if (type == "pip")
            {
                string py = ResolvePythonExe();
                if (py == null && !_dryRun)
                {
                    AppendLog("오류: Python이 설치되어 있지 않습니다. 'Python 3.12' 항목을 함께 체크해 주세요.");
                    return new StepResult(false, "Python 필요");
                }
                string pkgs = item.PipPackages != null ? string.Join(" ", item.PipPackages) : "";
                AppendLog("pip 패키지 설치 중: " + pkgs);
                int code = RunExternalProcess(py ?? "python.exe", "-m pip install --upgrade pip " + pkgs);
                return code == 0 ? new StepResult(true, "설치 완료") : new StepResult(false, string.Format("실패({0})", code));
            }

            if (type == "vscode-ext")
            {
                string codeCmd = ResolveCodeCmd();
                if (codeCmd == null && !_dryRun)
                {
                    AppendLog("오류: VS Code가 설치되어 있지 않습니다. 'Visual Studio Code' 항목을 함께 체크해 주세요.");
                    return new StepResult(false, "VS Code 필요");
                }

                int failed = 0;
                if (item.Extensions != null)
                {
                    foreach (string ext in item.Extensions)
                    {
                        AppendLog("VS Code 확장 설치 중: " + ext);
                        int ec = RunExternalProcess("cmd.exe", string.Format("/c \"\"{0}\" --install-extension {1} --force\"", codeCmd ?? "code.cmd", ext));
                        if (ec != 0) failed++;
                    }
                }
                return failed == 0
                    ? new StepResult(true, "설치 완료")
                    : new StepResult(false, string.Format("일부 실패({0}개)", failed));
            }

            if (type == "local-or-url")
            {
                string pattern = string.IsNullOrWhiteSpace(item.FilePattern) ? "*" : item.FilePattern;
                string[] files = Directory.Exists(_installersDir)
                    ? Directory.GetFiles(_installersDir, pattern)
                    : new string[0];

                if (files.Length > 0)
                {
                    Array.Sort(files);
                    string target = files[files.Length - 1];
                    string ext = Path.GetExtension(target).ToLowerInvariant();
                    AppendLog("installers 폴더에서 로컬 설치 파일을 발견했습니다: " + Path.GetFileName(target));
                    if (!_dryRun)
                    {
                        if (ext == ".exe" || ext == ".msi")
                        {
                            Process.Start(target);
                        }
                        else
                        {
                            Process.Start("explorer.exe", "/select,\"" + target + "\"");
                        }
                    }
                    return new StepResult(true, "설치기 실행됨");
                }
                else
                {
                    string url = item.Url ?? "";
                    AppendLog("installers 폴더에 '" + pattern + "' 파일이 없어 공식 다운로드 페이지를 엽니다: " + url);
                    if (!_dryRun && !string.IsNullOrWhiteSpace(url))
                    {
                        Process.Start(url);
                    }
                    return new StepResult(true, "다운로드 페이지 열림");
                }
            }

            return new StepResult(false, "알 수 없는 유형");
        }

        private void OnStartInstallClick(object sender, EventArgs e)
        {
            if (_isInstalling) return;
            if (_listView.CheckedItems.Count == 0)
            {
                MessageBox.Show("설치할 프로그램을 하나 이상 체크해 주세요.", "선택 항목 없음", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string wingetExe = ResolveWingetExe();
            if (wingetExe == null && !_dryRun)
            {
                DialogResult ans = MessageBox.Show(
                    "이 윈도우에서 winget(앱 설치 관리자)이 아직 감지되지 않았습니다.\nMicrosoft Store의 '앱 설치 관리자' 페이지를 열어 먼저 업데이트하시겠습니까?",
                    "winget 확인 필요",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning
                );
                if (ans == DialogResult.Yes)
                {
                    Process.Start("ms-windows-store://pdp/?productid=9NBLGGH4NNS1");
                    return;
                }
            }

            List<ListViewItem> targets = new List<ListViewItem>();
            foreach (ListViewItem lvi in _listView.CheckedItems)
            {
                targets.Add(lvi);
            }

            _isInstalling = true;
            _cancelRequested = false;
            SetControlsEnabled(false);

            _progressBar.Minimum = 0;
            _progressBar.Maximum = targets.Count;
            _progressBar.Value = 0;

            Thread worker = new Thread(delegate()
            {
                RunInstallWorker(targets, wingetExe);
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void SetControlsEnabled(bool enabled)
        {
            _btnStart.Enabled = enabled;
            _btnSelectAll.Enabled = enabled;
            _btnUnselectAll.Enabled = enabled;
            _btnSelectMissing.Enabled = enabled;
            _btnScanStatus.Enabled = enabled;
            _btnEditJson.Enabled = enabled;
            _btnCancel.Enabled = !enabled;
        }

        private void RunInstallWorker(List<ListViewItem> targets, string wingetExe)
        {
            AppendLog("============================================================");
            AppendLog(string.Format("BootBox 자동 설치 시작 (총 {0}개 항목, 로그: {1})", targets.Count, _currentLogFile));
            AppendLog("============================================================");

            if (wingetExe != null && !_dryRun)
            {
                this.BeginInvoke((MethodInvoker)delegate
                {
                    _lblStatus.Text = "winget 패키지 저장소 목록을 최신 상태로 갱신 중...";
                });
                AppendLog("winget source update 실행 중...");
                RunExternalProcess(wingetExe, "source update --disable-interactivity");
            }

            int successCount = 0;
            int failCount = 0;
            List<string> failedNames = new List<string>();

            for (int i = 0; i < targets.Count; i++)
            {
                if (_cancelRequested)
                {
                    AppendLog("사용자의 요청으로 나머지 설치가 중단되었습니다.");
                    break;
                }

                int stepIdx = i + 1;
                ListViewItem lvi = targets[i];
                AppItem item = null;
                string itemName = "";

                this.Invoke((MethodInvoker)delegate
                {
                    item = (AppItem)lvi.Tag;
                    itemName = item.Name ?? "";
                    lvi.EnsureVisible();
                    lvi.SubItems[1].Text = "설치 중...";
                    lvi.ForeColor = Color.FromArgb(26, 115, 232);
                    _lblStatus.Text = string.Format("[{0} / {1}] 설치 진행 중: {2}", stepIdx, targets.Count, itemName);
                });

                AppendLog("------------------------------------------------------------");
                AppendLog(string.Format("[{0}/{1}] {2} 시작", stepIdx, targets.Count, itemName));

                StepResult result = InstallSingleItem(item, wingetExe);

                if (result.Success)
                {
                    successCount++;
                    AppendLog(string.Format("[{0}/{1}] 완료: {2} ({3})", stepIdx, targets.Count, itemName, result.StatusText));
                }
                else
                {
                    failCount++;
                    failedNames.Add(itemName);
                    AppendLog(string.Format("[{0}/{1}] 실패: {2} ({3})", stepIdx, targets.Count, itemName, result.StatusText));
                }

                this.Invoke((MethodInvoker)delegate
                {
                    lvi.SubItems[1].Text = result.StatusText;
                    lvi.ForeColor = result.Success
                        ? Color.FromArgb(22, 128, 62)
                        : Color.FromArgb(200, 38, 38);
                    _progressBar.Value = stepIdx;
                });
            }

            AppendLog("============================================================");
            AppendLog(string.Format("전체 작업 종료 (성공: {0}개 / 실패: {1}개)", successCount, failCount));
            AppendLog("============================================================");

            this.Invoke((MethodInvoker)delegate
            {
                _isInstalling = false;
                SetControlsEnabled(true);
                _lblStatus.Text = string.Format("작업 종료 — 성공: {0}개 / 실패: {1}개", successCount, failCount);

                StringBuilder msg = new StringBuilder();
                msg.AppendFormat("BootBox 설치 작업이 완료되었습니다!\n\n- 성공 / 완료: {0}개\n- 실패: {1}개", successCount, failCount);
                if (failedNames.Count > 0)
                {
                    msg.Append("\n\n[확인 필요 항목]\n- " + string.Join("\n- ", failedNames.ToArray()));
                }
                msg.Append("\n\n* 새로 설치된 CLI 도구(agy, claude, copilot, gcc, python 등)는 새 터미널 창을 열면 PATH가 적용됩니다.");

                MessageBox.Show(this, msg.ToString(), "BootBox 자동 설치 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public string RunSelfTestSummary()
        {
            UpdateColumnWidths();
            int installed = ScanInstalledStatus();
            return string.Format(
                "SELFTEST_OK: DPI={0:0.##} Items={1} Groups={2} Installed={3} StartBtn={4}x{5}",
                _dpiScale, _listView.Items.Count, _listView.Groups.Count, installed, _btnStart.Width, _btnStart.Height
            );
        }
    }

    public static class Program
    {
        public static bool IsAdministrator()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool noElevate = false;
            bool dryRun = false;
            bool selfTest = false;
            string selfTestOut = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase)) noElevate = true;
                else if (a.Equals("--dry-run", StringComparison.OrdinalIgnoreCase)) dryRun = true;
                else if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                else if (a.Equals("--selftest-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    selfTestOut = args[++i];
                }
            }

            if (!selfTest && !noElevate && !IsAdministrator())
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Application.ExecutablePath;
                    psi.Arguments = "--no-elevate" + (dryRun ? " --dry-run" : "");
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return 0;
                }
                catch
                {
                    // UAC 취소 시 일반 권한으로 실행 유지
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                using (MainForm form = new MainForm(dryRun))
                {
                    if (selfTest)
                    {
                        string summary = form.RunSelfTestSummary();
                        if (!string.IsNullOrWhiteSpace(selfTestOut))
                        {
                            File.WriteAllText(selfTestOut, summary, Encoding.UTF8);
                        }
                        return 0;
                    }
                    Application.Run(form);
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (selfTest && !string.IsNullOrWhiteSpace(selfTestOut))
                {
                    File.WriteAllText(selfTestOut, "SELFTEST_ERR: " + ex.ToString(), Encoding.UTF8);
                    return 1;
                }
                MessageBox.Show("BootBox 실행 오류:\n" + ex.Message, "BootBox 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}

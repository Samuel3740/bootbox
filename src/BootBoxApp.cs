using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("BootBox")]

namespace BootBox
{
    public static class AppLang
    {
        private const string PrefsRegKey = @"Software\BootBox";
        public static bool IsEn { get; private set; }

        private static void ApplyThreadCulture()
        {
            try
            {
                CultureInfo ci = CultureInfo.GetCultureInfo(IsEn ? "en-US" : "ko-KR");
                Thread.CurrentThread.CurrentUICulture = ci;
            }
            catch { }
        }

        public static void Initialize(string cliLang)
        {
            if (!string.IsNullOrWhiteSpace(cliLang))
            {
                IsEn = cliLang.Trim().Equals("en", StringComparison.OrdinalIgnoreCase);
                ApplyThreadCulture();
                SavePreference();
                return;
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PrefsRegKey))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("Language");
                        if (val != null)
                        {
                            string s = val.ToString().Trim();
                            if (s.Equals("en", StringComparison.OrdinalIgnoreCase)) { IsEn = true; ApplyThreadCulture(); return; }
                            if (s.Equals("ko", StringComparison.OrdinalIgnoreCase)) { IsEn = false; ApplyThreadCulture(); return; }
                        }
                    }
                }
            }
            catch { }

            IsEn = true; // 저장된 언어 설정이 없으면 기본값은 영어
            ApplyThreadCulture();
        }

        public static void SetEnglish(bool isEn, bool persist)
        {
            IsEn = isEn;
            ApplyThreadCulture();
            if (persist) SavePreference();
        }

        public static void SavePreference()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(PrefsRegKey))
                {
                    if (key != null)
                    {
                        key.SetValue("Language", IsEn ? "en" : "ko", RegistryValueKind.String);
                    }
                }
            }
            catch { }
        }

        public static string T(string ko, string en)
        {
            return IsEn ? en : ko;
        }

        public static bool IsUacCancelled(Exception ex)
        {
            Win32Exception w = ex as Win32Exception;
            return w != null && w.NativeErrorCode == 1223;
        }

        private static bool ContainsKoreanChars(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
            {
                if ((c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x3131 && c <= 0x318E)) return true;
            }
            return false;
        }

        public static string DescribeError(Exception ex, bool english = false)
        {
            english = english || IsEn;
            Func<string, string, string> t = delegate(string ko, string en) { return english ? en : ko; };
            if (ex == null) return t("알 수 없는 오류가 발생했습니다.", "An unknown error occurred.");

            ExternalException ext = ex as ExternalException;
            if (ext != null && ext.ErrorCode == unchecked((int)0x800401D0) /* CLIPBRD_E_CANT_OPEN */)
            {
                return t("다른 프로그램이 클립보드를 사용 중입니다. 잠시 후 다시 복사해 주세요.", "Another program is using the clipboard. Try copying again in a moment.");
            }
            if (ex is SerializationException && ex.InnerException != null) ex = ex.InnerException; // 바깥 메시지는 형식 이름뿐이다

            Win32Exception w = ex as Win32Exception;
            if (w != null)
            {
                switch (w.NativeErrorCode)
                {
                    case 1223:
                        return t("사용자가 작업을 취소했습니다.", "The operation was canceled by the user.");
                    case 5:
                        return t("액세스가 거부되었습니다 (권한 부족).", "Access is denied (insufficient permissions).");
                    case 2:
                    case 3:
                        return t("지정된 파일 또는 경로를 찾을 수 없습니다.", "The system cannot find the specified file or path.");
                    case 32:
                        return t("다른 프로세스가 파일을 사용 중입니다.", "The file is currently in use by another process.");
                    default:
                        return t("Windows 시스템 오류 (코드 ", "Windows system error (code ") + w.NativeErrorCode + ")";
                }
            }
            if (ex is UnauthorizedAccessException)
            {
                return t(
                    "파일 또는 폴더에 접근할 수 없습니다 (권한 부족 또는 사용 중).",
                    "Access to the file or folder was denied (insufficient permissions or file in use)."
                );
            }
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                return t("대상 파일 또는 폴더를 찾을 수 없습니다.", "The target file or directory could not be found.");
            }
            if (ex is IOException)
            {
                return t(
                    "파일 입출력 오류가 발생했습니다 (파일이 실행 중이거나 잠겨 있을 수 있습니다).",
                    "A file I/O error occurred (a file may be running or locked)."
                );
            }

            string msg = ex.Message ?? "";
            if (english && ContainsKoreanChars(msg))
            {
                return string.Format("Validation or runtime error ({0}, 0x{1:X8}).", ex.GetType().Name, ex.HResult);
            }
            return msg;
        }
    }

    public static class LanguageDropdownHelper
    {
        private static Brush FreezeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static Popup Attach(
            Window ownerWindow,
            Button triggerBtn,
            Func<bool> getIsEnglish,
            Action<bool> onSelectEnglish)
        {
            Brush popupBg = FreezeBrush("#24252A");
            Brush popupBorder = FreezeBrush("#4E515C");
            Brush activeRowBg = FreezeBrush("#363942");
            Brush hoverRowBg = FreezeBrush("#424651");
            Brush activeFg = FreezeBrush("#F5F5F5");
            Brush inactiveFg = FreezeBrush("#B4B8C2");

            Popup popup = new Popup();
            popup.PlacementTarget = triggerBtn;
            popup.Placement = PlacementMode.Bottom;
            popup.VerticalOffset = 4;
            popup.StaysOpen = false;
            popup.AllowsTransparency = true;

            Border outer = new Border();
            outer.Background = popupBg;
            outer.BorderBrush = popupBorder;
            outer.BorderThickness = new Thickness(1);
            outer.CornerRadius = new CornerRadius(8);
            outer.Padding = new Thickness(4);
            outer.MinWidth = 138;

            StackPanel stack = new StackPanel();

            TextBlock txtKo = new TextBlock { Text = "한국어", FontSize = 12.2, VerticalAlignment = VerticalAlignment.Center };
            TextBlock chkKo = new TextBlock { Text = "✓", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = activeFg, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid gridKo = new Grid();
            gridKo.Children.Add(txtKo);
            gridKo.Children.Add(chkKo);
            Border rowKo = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 2), Cursor = Cursors.Hand, Child = gridKo };

            TextBlock txtEn = new TextBlock { Text = "English", FontSize = 12.2, VerticalAlignment = VerticalAlignment.Center };
            TextBlock chkEn = new TextBlock { Text = "✓", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = activeFg, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid gridEn = new Grid();
            gridEn.Children.Add(txtEn);
            gridEn.Children.Add(chkEn);
            Border rowEn = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Cursor = Cursors.Hand, Child = gridEn };

            Action refreshRows = delegate
            {
                bool isEn = getIsEnglish();
                rowKo.Background = !isEn ? activeRowBg : Brushes.Transparent;
                txtKo.Foreground = !isEn ? activeFg : inactiveFg;
                txtKo.FontWeight = !isEn ? FontWeights.SemiBold : FontWeights.Normal;
                chkKo.Visibility = !isEn ? Visibility.Visible : Visibility.Collapsed;

                rowEn.Background = isEn ? activeRowBg : Brushes.Transparent;
                txtEn.Foreground = isEn ? activeFg : inactiveFg;
                txtEn.FontWeight = isEn ? FontWeights.SemiBold : FontWeights.Normal;
                chkEn.Visibility = isEn ? Visibility.Visible : Visibility.Collapsed;
            };

            rowKo.MouseEnter += delegate { rowKo.Background = hoverRowBg; txtKo.Foreground = activeFg; };
            rowKo.MouseLeave += delegate { refreshRows(); };
            rowKo.MouseLeftButtonUp += delegate
            {
                popup.IsOpen = false;
                if (getIsEnglish()) onSelectEnglish(false);
            };

            rowEn.MouseEnter += delegate { rowEn.Background = hoverRowBg; txtEn.Foreground = activeFg; };
            rowEn.MouseLeave += delegate { refreshRows(); };
            rowEn.MouseLeftButtonUp += delegate
            {
                popup.IsOpen = false;
                if (!getIsEnglish()) onSelectEnglish(true);
            };

            stack.Children.Add(rowKo);
            stack.Children.Add(rowEn);
            outer.Child = stack;
            popup.Child = outer;

            DateTime lastClosedUtc = DateTime.MinValue;
            popup.Closed += delegate { lastClosedUtc = DateTime.UtcNow; };

            triggerBtn.Click += delegate
            {
                if ((DateTime.UtcNow - lastClosedUtc).TotalMilliseconds < 180) return;
                refreshRows();
                popup.IsOpen = true;
            };

            if (ownerWindow != null)
            {
                ownerWindow.LocationChanged += delegate { popup.IsOpen = false; };
                ownerWindow.Deactivated += delegate { popup.IsOpen = false; };
            }

            return popup;
        }
    }

    [DataContract]
    public class InstallSessionState
    {
        [DataMember(Name = "startedAt")] public string StartedAt;
        [DataMember(Name = "inProgress")] public bool InProgress;
        [DataMember(Name = "pendingIds")] public string[] PendingIds;
    }

    [DataContract]
    public class AppItem
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "group")] public string Group;
        [DataMember(Name = "groupEn")] public string GroupEn;
        [DataMember(Name = "category")] public string Category;
        [DataMember(Name = "categoryEn")] public string CategoryEn;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "nameEn")] public string NameEn;
        [DataMember(Name = "description")] public string Description;
        [DataMember(Name = "descriptionEn")] public string DescriptionEn;
        [DataMember(Name = "defaultChecked")] public bool DefaultChecked;
        [DataMember(Name = "sizeMB")] public int SizeMB;
        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "wingetIds")] public string[] WingetIds;
        [DataMember(Name = "wingetVersion")] public string WingetVersion;
        [DataMember(Name = "vsWorkload")] public string VsWorkload;
        [DataMember(Name = "overrideArgs")] public string OverrideArgs;
        [DataMember(Name = "fallbackNpmPackage")] public string FallbackNpmPackage;
        [DataMember(Name = "pacmanPackages")] public string[] PacmanPackages;
        [DataMember(Name = "pipPackages")] public string[] PipPackages;
        [DataMember(Name = "extensions")] public string[] Extensions;
        [DataMember(Name = "filePattern")] public string FilePattern;
        [DataMember(Name = "url")] public string Url;
        [DataMember(Name = "postPathAdd")] public string[] PostPathAdd;
        [DataMember(Name = "detectAll")] public bool DetectAll; // 아래 규칙이 모두 맞아야 설치된 것으로 본다
        [DataMember(Name = "detectPaths")] public string[] DetectPaths;
        [DataMember(Name = "detectCommands")] public string[] DetectCommands;
        [DataMember(Name = "detectRegistryPattern")] public string DetectRegistryPattern;
        [DataMember(Name = "detectPipPackages")] public string[] DetectPipPackages;
        [DataMember(Name = "detectVscodeExtensions")] public string[] DetectVscodeExtensions;
    }

    public class AppCardModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public AppItem Item { get; private set; }

        private bool _isChecked;
        private string _statusText;
        private string _statusKo = "확인 전";
        private string _statusEn = "Pending";
        private Brush _statusBg;
        private Brush _statusFg;
        private Brush _statusDot;
        private bool _isInstalled;

        public string Name
        {
            get
            {
                if (AppLang.IsEn && !string.IsNullOrWhiteSpace(Item.NameEn)) return Item.NameEn;
                return Item.Name ?? "";
            }
        }

        public string Description
        {
            get
            {
                if (AppLang.IsEn && !string.IsNullOrWhiteSpace(Item.DescriptionEn)) return Item.DescriptionEn;
                return Item.Description ?? "";
            }
        }

        public static string FormatSize(long mb)
        {
            string value = mb >= 1024
                ? (mb / 1024.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " GB"
                : mb + " MB";
            return (AppLang.IsEn ? "~" : "약 ") + value;
        }

        public string SizeText
        {
            get { return Item.SizeMB > 0 ? FormatSize(Item.SizeMB) : ""; }
        }

        public string Group
        {
            get { return string.IsNullOrWhiteSpace(Item.Group) ? "기타 사용자 항목" : Item.Group; }
        }

        public string DisplayGroup
        {
            get
            {
                if (AppLang.IsEn)
                {
                    if (!string.IsNullOrWhiteSpace(Item.GroupEn)) return Item.GroupEn;
                    return string.IsNullOrWhiteSpace(Item.Group) ? "Custom Items" : Item.Group;
                }
                return Group;
            }
        }

        public string Category { get { return Item.Category ?? "기타"; } }

        public string DisplayCategory
        {
            get
            {
                if (AppLang.IsEn && !string.IsNullOrWhiteSpace(Item.CategoryEn)) return Item.CategoryEn;
                return Category;
            }
        }

        public string TypeBadge { get; private set; }
        public string SupportGroup { get; private set; }
        public string BadgeTooltip { get; private set; }
        public Brush TypeBadgeBg { get; private set; }
        public Brush TypeBadgeBorder { get; private set; }
        public Brush TypeBadgeFg { get; private set; }

        public bool IsInstalled
        {
            get { return _isInstalled; }
            set { _isInstalled = value; OnPropertyChanged("IsInstalled"); }
        }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked != value)
                {
                    _isChecked = value;
                    OnPropertyChanged("IsChecked");
                    if (CheckChanged != null) CheckChanged();
                }
            }
        }

        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged("StatusText"); }
        }

        public Brush StatusBg
        {
            get { return _statusBg; }
            set { _statusBg = value; OnPropertyChanged("StatusBg"); }
        }

        public Brush StatusFg
        {
            get { return _statusFg; }
            set { _statusFg = value; OnPropertyChanged("StatusFg"); }
        }

        public Brush StatusDot
        {
            get { return _statusDot; }
            set { _statusDot = value; OnPropertyChanged("StatusDot"); }
        }

        public Action CheckChanged;

        public AppCardModel(AppItem item)
        {
            Item = item;
            _isChecked = item.DefaultChecked;
            ConfigureSupportClassification(item);
            SetNeutralStatus("확인 전", "Pending");
        }

        public void RefreshLocalization()
        {
            ConfigureSupportClassification(Item);
            StatusText = AppLang.T(_statusKo, _statusEn);
            OnPropertyChanged("Name");
            OnPropertyChanged("Description");
            OnPropertyChanged("DisplayGroup");
            OnPropertyChanged("DisplayCategory");
            OnPropertyChanged("TypeBadge");
            OnPropertyChanged("BadgeTooltip");
        }

        private void ConfigureSupportClassification(AppItem item)
        {
            string t = item.Type ?? "";
            bool hasWinget = (t == "winget" || t == "msys2-toolchain") ||
                             (item.WingetIds != null && item.WingetIds.Length > 0);

            if (hasWinget)
            {
                SupportGroup = "WINGET";
                TypeBadge = (t == "msys2-toolchain")
                    ? "winget · pacman"
                    : AppLang.T("winget 지원", "winget");
                TypeBadgeBg = ThemeBrushes.WingetBadgeBg;
                TypeBadgeBorder = ThemeBrushes.WingetBadgeBorder;
                TypeBadgeFg = ThemeBrushes.WingetBadgeFg;
                string ids = (item.WingetIds != null && item.WingetIds.Length > 0)
                    ? string.Join(", ", item.WingetIds)
                    : "(winget)";
                BadgeTooltip = AppLang.T(
                    "winget 공식 저장소 자동 설치 지원\n패키지 ID: " + ids,
                    "Automated install via official winget repository\nPackage ID: " + ids
                );
            }
            else if (t == "local-or-url")
            {
                SupportGroup = "NON_WINGET";
                TypeBadge = AppLang.T("⚠ 수동 · 웹", "⚠ Manual / Web");
                TypeBadgeBg = ThemeBrushes.ManualBadgeBg;
                TypeBadgeBorder = ThemeBrushes.ManualBadgeBorder;
                TypeBadgeFg = ThemeBrushes.ManualBadgeFg;
                string pat = string.IsNullOrWhiteSpace(item.FilePattern) ? "*" : item.FilePattern;
                BadgeTooltip = AppLang.T(
                    "winget 미지원 항목 (installers 폴더 설치파일 실행 또는 공식 다운로드 웹페이지 열기)\n파일 패턴: " + pat,
                    "Not on winget (runs local installer from installers\\ folder or opens official web page)\nFile pattern: " + pat
                );
            }
            else
            {
                SupportGroup = "PKG_EXT";
                if (t == "pip") TypeBadge = AppLang.T("pip 패키지 (자동)", "pip Bundle");
                else if (t == "vscode-ext") TypeBadge = AppLang.T("VS Code 확장 (자동)", "VS Code Ext");
                else TypeBadge = t;
                TypeBadgeBg = ThemeBrushes.PkgBadgeBg;
                TypeBadgeBorder = ThemeBrushes.PkgBadgeBorder;
                TypeBadgeFg = ThemeBrushes.PkgBadgeFg;
                BadgeTooltip = AppLang.T(
                    "언어/에디터 전용 패키지 매니저(pip / VS Code CLI)로 무인 자동 설치되는 항목입니다.",
                    "Automatically installed via language/editor CLI package manager (pip / VS Code)."
                );
            }
        }

        public void SetInstalledStatus(string ko, string en = null)
        {
            IsInstalled = true;
            _statusKo = ko;
            _statusEn = en ?? ko;
            StatusText = AppLang.T(_statusKo, _statusEn);
            StatusBg = ThemeBrushes.SuccessBg;
            StatusFg = ThemeBrushes.SuccessFg;
            StatusDot = ThemeBrushes.SuccessDot;
        }

        public void SetMissingStatus(string ko, string en = null)
        {
            IsInstalled = false;
            _statusKo = ko;
            _statusEn = en ?? ko;
            StatusText = AppLang.T(_statusKo, _statusEn);
            StatusBg = ThemeBrushes.NeutralBg;
            StatusFg = ThemeBrushes.NeutralFg;
            StatusDot = ThemeBrushes.NeutralDot;
        }

        public void SetWorkingStatus(string ko, string en = null)
        {
            _statusKo = ko;
            _statusEn = en ?? ko;
            StatusText = AppLang.T(_statusKo, _statusEn);
            StatusBg = ThemeBrushes.InfoBg;
            StatusFg = ThemeBrushes.InfoFg;
            StatusDot = ThemeBrushes.InfoDot;
        }

        public void SetErrorStatus(string ko, string en = null)
        {
            _statusKo = ko;
            _statusEn = en ?? ko;
            StatusText = AppLang.T(_statusKo, _statusEn);
            StatusBg = ThemeBrushes.ErrorBg;
            StatusFg = ThemeBrushes.ErrorFg;
            StatusDot = ThemeBrushes.ErrorDot;
        }

        public void SetNeutralStatus(string ko, string en = null)
        {
            _statusKo = ko;
            _statusEn = en ?? ko;
            StatusText = AppLang.T(_statusKo, _statusEn);
            StatusBg = ThemeBrushes.NeutralBg;
            StatusFg = ThemeBrushes.NeutralFg;
            StatusDot = ThemeBrushes.NeutralDot;
        }

        private void OnPropertyChanged(string prop)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(prop));
        }
    }

    public class CategoryNavItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public string Key { get; set; }
        public string GroupKey { get; set; }
        public string ToggleTag { get { return "TOGGLE::" + (GroupKey ?? ""); } }
        public bool IsGroupHeader { get; set; }
        public bool IsSubCategory { get; set; }
        public string LabelKo { get; set; }
        public string LabelEn { get; set; }
        public string Label { get { return (AppLang.IsEn && !string.IsNullOrWhiteSpace(LabelEn)) ? LabelEn : LabelKo; } }
        public int Count { get; set; }

        public void RefreshLabel()
        {
            OnProp("Label");
        }

        private bool _isExpanded = true;
        public bool IsExpanded
        {
            get { return _isExpanded; }
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    OnProp("IsExpanded");
                    OnProp("ChevronText");
                }
            }
        }

        public string ChevronText { get { return _isExpanded ? "▾" : "▸"; } }

        private Visibility _rowVisibility = Visibility.Visible;
        public Visibility RowVisibility
        {
            get { return _rowVisibility; }
            set
            {
                if (_rowVisibility != value)
                {
                    _rowVisibility = value;
                    OnProp("RowVisibility");
                }
            }
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnProp("IsSelected");
                }
            }
        }

        private void OnProp(string name)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }

    public static class ThemeBrushes
    {
        // ORCA Matte Charcoal & High-Contrast Monochrome Palette
        public static readonly Brush SuccessBg = Freeze("#1F3026");
        public static readonly Brush SuccessFg = Freeze("#86EFAC");
        public static readonly Brush SuccessDot = Freeze("#4ADE80");

        public static readonly Brush InfoBg = Freeze("#353842");
        public static readonly Brush InfoFg = Freeze("#F2F2F2");
        public static readonly Brush InfoDot = Freeze("#E5E5E5");

        public static readonly Brush ErrorBg = Freeze("#3A2023");
        public static readonly Brush ErrorFg = Freeze("#FCA5A5");
        public static readonly Brush ErrorDot = Freeze("#F87171");

        public static readonly Brush NeutralBg = Freeze("#2B2D33");
        public static readonly Brush NeutralFg = Freeze("#A8ACB5");
        public static readonly Brush NeutralDot = Freeze("#787C87");

        public static readonly Brush WingetBadgeBg = Freeze("#2B2E36");
        public static readonly Brush WingetBadgeBorder = Freeze("#484D5A");
        public static readonly Brush WingetBadgeFg = Freeze("#E6E8EC");

        public static readonly Brush ManualBadgeBg = Freeze("#382D1E");
        public static readonly Brush ManualBadgeBorder = Freeze("#665030");
        public static readonly Brush ManualBadgeFg = Freeze("#FCD34D");

        public static readonly Brush PkgBadgeBg = Freeze("#2F2B3A");
        public static readonly Brush PkgBadgeBorder = Freeze("#524A69");
        public static readonly Brush PkgBadgeFg = Freeze("#D8B4FE");

        public static readonly Brush ChipInactiveBg = Freeze("#33353D");
        public static readonly Brush ChipInactiveBorder = Freeze("#464954");
        public static readonly Brush ChipInactiveFg = Freeze("#B0B4BE");

        public static readonly Brush ChipActiveBlueBg = Freeze("#E5E5E5");
        public static readonly Brush ChipActiveBlueBorder = Freeze("#F5F5F5");
        public static readonly Brush ChipActiveBlueFg = Freeze("#171717");

        private static Brush Freeze(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    public class StepResult
    {
        public bool Success;
        public string StatusKo;
        public string StatusText; // 영어. 로그에도 쓴다
        // 설치 파일/페이지를 열기만 해서 사용자가 직접 설치를 마쳐야 하는 상태
        public bool NeedsManualSetup;
        public StepResult(bool success, string statusKo, string statusText)
        {
            Success = success;
            StatusKo = statusKo;
            StatusText = statusText;
        }
    }

    public static class SecurityValidator
    {
        private static readonly TimeSpan RegexGuardTimeout = TimeSpan.FromSeconds(1);
        // 패키지/확장 ID: 영문·숫자·@로 시작해야 하며('-' 시작 플래그 인젝션 CWE-88 차단), 셸 메타문자 전면 금지
        private static readonly Regex SafePackageIdRx = new Regex(@"^[A-Za-z0-9@][A-Za-z0-9._@/+-]{0,127}$", RegexOptions.Compiled, RegexGuardTimeout);
        // 설치기 override 인자: 셸 메타문자(& | ; ` $ " ' < > 줄바꿈) 금지
        private static readonly Regex SafeOverrideArgsRx = new Regex(@"^[A-Za-z0-9 ._+=-]{1,256}$", RegexOptions.Compiled, RegexGuardTimeout);
        // winget 지원 여부 검색어: 한글·영문·숫자 및 일반 기호만 허용하고 '-'/'/' 시작 플래그 인젝션 및 따옴표·셸 메타문자 차단
        private static readonly Regex SafeSearchQueryRx = new Regex(@"^[\p{L}\p{N} ._+@#()-]{1,64}$", RegexOptions.Compiled, RegexGuardTimeout);

        public static bool IsSafeSearchQuery(string rawQuery, out string cleanQuery)
        {
            cleanQuery = null;
            if (string.IsNullOrWhiteSpace(rawQuery)) return false;
            string trimmed = rawQuery.Trim();
            if (trimmed.Length == 0 || trimmed.Length > 64) return false;
            if (trimmed[0] == '-' || trimmed[0] == '/') return false;
            if (!SafeSearchQueryRx.IsMatch(trimmed)) return false;
            cleanQuery = trimmed;
            return true;
        }

        public static bool IsSafePackageId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (value.Contains("..")) return false;
            return SafePackageIdRx.IsMatch(value);
        }

        public static bool IsSafeOverrideArgs(string value)
        {
            if (string.IsNullOrEmpty(value)) return true;
            return SafeOverrideArgsRx.IsMatch(value);
        }

        public static bool IsSafeHttpsUrl(string rawUrl, out string normalizedUrl)
        {
            normalizedUrl = null;
            if (string.IsNullOrWhiteSpace(rawUrl)) return false;
            Uri uri;
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrWhiteSpace(uri.Host)) return false;
            normalizedUrl = uri.AbsoluteUri;
            return true;
        }

        public static bool IsSafeFilePattern(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return false;
            if (pattern.Contains("..") || pattern.Contains("\\") || pattern.Contains("/") || pattern.Contains(":"))
            {
                return false;
            }
            return pattern.Length <= 128;
        }

        public static bool IsSafePathEntry(string rawDir, out string expandedFullDir)
        {
            expandedFullDir = null;
            if (string.IsNullOrWhiteSpace(rawDir)) return false;
            if (rawDir.IndexOfAny(new char[] { ';', '"', '\r', '\n', '|', '&', '<', '>' }) >= 0) return false;
            try
            {
                string exp = Environment.ExpandEnvironmentVariables(rawDir).Trim();
                if (!Path.IsPathRooted(exp)) return false;
                expandedFullDir = Path.GetFullPath(exp).TrimEnd('\\');
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) return false;
                FileAttributes attr = File.GetAttributes(path);
                return (attr & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return true;
            }
        }

        public static void EnsureNotReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            FileAttributes attr = File.GetAttributes(path);
            if ((attr & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(AppLang.T("보안 오류: 심볼릭 링크 또는 정션(ReparsePoint) 경로는 허용되지 않습니다: ", "Security error: symbolic link or junction (ReparsePoint) paths are not allowed: ") + path);
            }
        }

        public static bool IsUnderProtectedProgramFiles(string dir)
        {
            return BootBoxShared.ProtectedPaths.IsUnderProgramFiles(dir);
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static void RunSecuritySelfTests()
        {
            // 악성 입력 차단 검증
            string[] badIds = new string[]
            {
                "pkg & calc.exe", "pkg;rm -rf", "--index-url=https://evil.example",
                "-e", "../evil", "pkg\"quote", "pkg|whoami", "pkg`id`"
            };
            foreach (string bad in badIds)
            {
                if (IsSafePackageId(bad))
                {
                    throw new InvalidOperationException("Security self-test failed: unsafe package ID allowed: " + bad);
                }
            }

            string norm;
            string[] badUrls = new string[]
            {
                @"C:\Windows\System32\calc.exe", @"file:///C:/Windows/System32/cmd.exe",
                @"\\attacker\share\payload.exe", "http://insecure.example.com", "javascript:alert(1)"
            };
            foreach (string bu in badUrls)
            {
                if (IsSafeHttpsUrl(bu, out norm))
                {
                    throw new InvalidOperationException("Security self-test failed: unsafe URL allowed: " + bu);
                }
            }

            if (IsSafeFilePattern(@"..\..\Windows\System32\cmd.exe") || IsSafeFilePattern(@"sub\file.exe"))
            {
                throw new InvalidOperationException("Security self-test failed: unsafe filePattern allowed.");
            }

            // Program Files 경계 접두사 우회(C:\Program FilesEvil) 차단 검증
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(pf))
            {
                if (!IsUnderProtectedProgramFiles(Path.Combine(pf, "BootBox")) ||
                    IsUnderProtectedProgramFiles(pf) ||
                    IsUnderProtectedProgramFiles(Path.Combine(pf, "..\\BootBox")) ||
                    IsUnderProtectedProgramFiles(pf.TrimEnd('\\') + "Evil\\BootBox"))
                {
                    throw new InvalidOperationException("Security self-test failed: Program Files boundary check broken.");
                }
            }

            // Authenticode 서명 검사기 동작 검증 (배포본은 서명되므로 자기 자신이 아닌 미서명 임시 파일로 확인)
            string unsignedProbe = Path.GetTempFileName();
            try
            {
                File.WriteAllText(unsignedProbe, "unsigned");
                bool probeSigned;
                string probeSummary;
                AuthenticodeVerifier.InspectFile(unsignedProbe, out probeSigned, out probeSummary, out probeSummary);
                if (probeSigned || string.IsNullOrWhiteSpace(probeSummary))
                {
                    throw new InvalidOperationException("Security self-test failed: unsigned file misclassified.");
                }
            }
            finally
            {
                File.Delete(unsignedProbe);
            }

            // 정상 입력 허용 검증
            if (!IsSafePackageId("Microsoft.VCRedist.2015+.x64") ||
                !IsSafePackageId("@anthropic-ai/claude-code") ||
                !IsSafeHttpsUrl("https://www.easydsp.com", out norm) ||
                !IsSafeFilePattern("*easyDSP*"))
            {
                throw new InvalidOperationException("Security self-test failed: valid inputs rejected.");
            }

            // winget 검색 쿼리 검증기 및 출력 파서 검증
            string sq;
            if (IsSafeSearchQuery("--help", out sq) ||
                IsSafeSearchQuery("/?", out sq) ||
                IsSafeSearchQuery("discord & calc.exe", out sq) ||
                IsSafeSearchQuery("bad\"quote", out sq))
            {
                throw new InvalidOperationException("Security self-test failed: unsafe search query allowed.");
            }
            if (!IsSafeSearchQuery("Discord", out sq) ||
                !IsSafeSearchQuery("카카오톡", out sq) ||
                !IsSafeSearchQuery("Notepad++", out sq))
            {
                throw new InvalidOperationException("Security self-test failed: valid search query rejected.");
            }

            string sampleKo =
                "   -\r   \\\r   |\r이름             장치 ID                       버전     일치\r\n" +
                "----------------------------------------------------------------------------\r\n" +
                "카카오톡         Kakao.KakaoTalk               25.2.1   Tag: kakaotalk\r\n" +
                "Discord          Discord.Discord               1.0.9275 ProductCode: discord\r\n" +
                "DiscordBotClient aiko-chan-ai.DiscordBotClient 3.10.7   Tag: discord\r\n";
            List<WingetSearchItem> parsedKo = WingetSearchParser.ParseSearchOutput(sampleKo);
            if (parsedKo.Count != 3 ||
                parsedKo[0].PackageId != "Kakao.KakaoTalk" ||
                parsedKo[0].Name != "카카오톡" ||
                parsedKo[1].PackageId != "Discord.Discord" ||
                parsedKo[1].Version != "1.0.9275" ||
                parsedKo[2].Name != "DiscordBotClient" ||
                parsedKo[2].PackageId != "aiko-chan-ai.DiscordBotClient" ||
                parsedKo[2].Version != "3.10.7")
            {
                throw new InvalidOperationException("Security self-test failed: Korean winget search parser mismatch.");
            }

            List<WingetSearchItem> parsedEmpty = WingetSearchParser.ParseSearchOutput("입력 조건과 일치하는 패키지를 찾을 수 없습니다.");
            if (parsedEmpty.Count != 0)
            {
                throw new InvalidOperationException("Security self-test failed: empty winget output should return 0 items.");
            }
        }
    }

    public class WingetSearchItem
    {
        public string Name { get; set; }
        public string PackageId { get; set; }
        public string Version { get; set; }
    }

    public static class WingetSearchParser
    {
        private static readonly Regex SeparatorLineRx = new Regex(@"^-{5,}\s*$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        private static readonly Regex MultiSpaceSplitRx = new Regex(@"\s{2,}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        private static int GetCharDisplayWidth(char c)
        {
            if (c < 0x1100) return 1;
            // 한글 자모·음절 및 한중일 광폭 문자 영역 (콘솔 2칸 차지)
            if ((c >= 0x1100 && c <= 0x11FF) ||
                (c >= 0x2E80 && c <= 0xA4CF) ||
                (c >= 0xAC00 && c <= 0xD7A3) ||
                (c >= 0xF900 && c <= 0xFAFF) ||
                (c >= 0xFE10 && c <= 0xFE6F) ||
                (c >= 0xFF01 && c <= 0xFF60) ||
                (c >= 0xFFE0 && c <= 0xFFE6))
            {
                return 2;
            }
            return 1;
        }

        private static List<int> ParseHeaderColumnStarts(string headerLine)
        {
            List<int> starts = new List<int>();
            // 한국어 winget 헤더의 '장치 ID'처럼 컬럼명 내부 단일 공백(1칸)은 분리하지 않고 2칸 이상 공백만 컬럼 경계로 인식
            int spaceRun = 2;
            int col = 0;
            for (int i = 0; i < headerLine.Length; i++)
            {
                char c = headerLine[i];
                bool isWs = char.IsWhiteSpace(c);
                if (!isWs)
                {
                    if (spaceRun >= 2)
                    {
                        starts.Add(col);
                    }
                    spaceRun = 0;
                }
                else
                {
                    spaceRun++;
                }
                col += GetCharDisplayWidth(c);
            }
            return starts;
        }

        private static string SliceByDisplayWidth(string line, int startCol, int endCol)
        {
            if (string.IsNullOrEmpty(line) || startCol < 0) return "";
            StringBuilder sb = new StringBuilder();
            int col = 0;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                int w = GetCharDisplayWidth(c);
                if (endCol >= 0 && col >= endCol) break;
                if (col + w > startCol)
                {
                    sb.Append(c);
                }
                col += w;
            }
            return sb.ToString().Trim();
        }

        public static List<WingetSearchItem> ParseSearchOutput(string rawOutput)
        {
            List<WingetSearchItem> results = new List<WingetSearchItem>();
            if (string.IsNullOrWhiteSpace(rawOutput)) return results;

            string[] rawLines = rawOutput.Split('\n');
            List<string> lines = new List<string>(rawLines.Length);
            foreach (string rl in rawLines)
            {
                string trimmedEnd = rl.TrimEnd('\r');
                if (trimmedEnd.IndexOf('\r') >= 0)
                {
                    // winget 진행 스피너(\r 덮어쓰기) 처리: 마지막 비어있지 않은 세그먼트 선택
                    string[] segs = trimmedEnd.Split('\r');
                    string chosen = "";
                    for (int s = segs.Length - 1; s >= 0; s--)
                    {
                        if (!string.IsNullOrWhiteSpace(segs[s]))
                        {
                            chosen = segs[s];
                            break;
                        }
                    }
                    lines.Add(chosen);
                }
                else
                {
                    lines.Add(trimmedEnd);
                }
            }

            int sepIdx = -1;
            for (int i = 1; i < lines.Count; i++)
            {
                if (SeparatorLineRx.IsMatch(lines[i]))
                {
                    sepIdx = i;
                    break;
                }
            }
            if (sepIdx <= 0) return results;

            List<int> colStarts = ParseHeaderColumnStarts(lines[sepIdx - 1]);
            int idStart = colStarts.Count >= 2 ? colStarts[1] : -1;
            int verStart = colStarts.Count >= 3 ? colStarts[2] : -1;
            int extraStart = colStarts.Count >= 4 ? colStarts[3] : -1;

            for (int i = sepIdx + 1; i < lines.Count; i++)
            {
                string row = lines[i];
                if (string.IsNullOrWhiteSpace(row)) continue;
                string rowTrim = row.Trim();
                if (rowTrim.StartsWith("<") || SeparatorLineRx.IsMatch(rowTrim)) continue;

                string name = "";
                string id = "";
                string ver = "";

                if (idStart > 0)
                {
                    name = SliceByDisplayWidth(row, 0, idStart);
                    id = SliceByDisplayWidth(row, idStart, verStart);
                    ver = verStart > 0 ? SliceByDisplayWidth(row, verStart, extraStart) : "";
                }

                // 컬럼 슬라이싱 결과 ID에 공백이 섞였거나 비어있으면 2칸 이상 공백 분리 폴백
                if (string.IsNullOrWhiteSpace(id) || id.IndexOf(' ') >= 0)
                {
                    string[] parts = MultiSpaceSplitRx.Split(rowTrim);
                    if (parts.Length >= 2)
                    {
                        name = parts[0].Trim();
                        id = parts[1].Trim();
                        ver = parts.Length >= 3 ? parts[2].Trim() : "";
                    }
                }

                id = id.Trim().TrimEnd('\u2026');
                if (string.IsNullOrWhiteSpace(name) || !SecurityValidator.IsSafePackageId(id))
                {
                    continue;
                }

                results.Add(new WingetSearchItem
                {
                    Name = name,
                    PackageId = id,
                    Version = string.IsNullOrWhiteSpace(ver) ? "-" : ver
                });
            }

            return results;
        }
    }

    public static class AuthenticodeVerifier
    {
        private static readonly Guid WinTrustActionGenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        private const uint WTD_UI_NONE = 2;
        private const uint WTD_REVOKE_WHOLECHAIN = 1;
        private const uint WTD_CHOICE_FILE = 1;
        private const uint WTD_STATEACTION_VERIFY = 1;
        private const uint WTD_STATEACTION_CLOSE = 2;
        private const uint WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT = 0x00000080;

        private const uint TRUST_E_BAD_DIGEST = 0x80096010;
        private const uint TRUST_E_EXPLICIT_DISTRUST = 0x800B0111;
        private const uint CERT_E_REVOKED = 0x800B010C;
        private const uint CERT_E_REVOCATION_FAILURE = 0x800B010E;
        private const uint CRYPT_E_NO_REVOCATION_CHECK = 0x80092012;
        private const uint CRYPT_E_REVOCATION_OFFLINE = 0x80092013;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern uint WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

        public static void InspectFile(string filePath, out bool isSignedAndValid, out string summary, out string summaryEn)
        {
            isSignedAndValid = false;
            summaryEn = "Unsigned or unverifiable signature (check the source yourself)";
            summary = AppLang.IsEn ? summaryEn : "미서명 또는 서명 확인 불가 (출처 직접 확인 필요)";
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

            WINTRUST_FILE_INFO fileInfo = new WINTRUST_FILE_INFO();
            fileInfo.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO));
            fileInfo.pcwszFilePath = filePath;
            fileInfo.hFile = IntPtr.Zero;
            fileInfo.pgKnownSubject = IntPtr.Zero;

            IntPtr pFileInfo = IntPtr.Zero;
            WINTRUST_DATA wvtData = new WINTRUST_DATA();
            bool stateOpened = false;

            try
            {
                pFileInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
                Marshal.StructureToPtr(fileInfo, pFileInfo, false);

                wvtData.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
                wvtData.dwUIChoice = WTD_UI_NONE;
                wvtData.fdwRevocationChecks = WTD_REVOKE_WHOLECHAIN;
                wvtData.dwUnionChoice = WTD_CHOICE_FILE;
                wvtData.pFile = pFileInfo;
                wvtData.dwStateAction = WTD_STATEACTION_VERIFY;
                wvtData.dwProvFlags = WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT;

                uint status = WinVerifyTrust(new IntPtr(-1), WinTrustActionGenericVerifyV2, ref wvtData);
                stateOpened = true;

                if (status == 0)
                {
                    isSignedAndValid = true;
                    string publisher = "Trusted publisher";
                    try
                    {
                        X509Certificate rawCert = X509Certificate.CreateFromSignedFile(filePath);
                        X509Certificate2 cert2 = new X509Certificate2(rawCert);
                        string simple = cert2.GetNameInfo(X509NameType.SimpleName, false);
                        if (!string.IsNullOrWhiteSpace(simple)) publisher = simple.Trim();
                    }
                    catch { }
                    summaryEn = "Valid digital signature (" + publisher + ")";
                    summary = AppLang.IsEn ? summaryEn : "유효한 디지털 서명 확인됨 (" + publisher + ")";
                }
                else if (status == CERT_E_REVOKED || status == TRUST_E_EXPLICIT_DISTRUST)
                {
                    summaryEn = "DANGER: signed with a revoked or blocked certificate (do not run)";
                    summary = AppLang.IsEn ? summaryEn : "위험: 폐기되었거나 차단된 인증서로 서명됨 (실행하지 마세요)";
                }
                else if (status == TRUST_E_BAD_DIGEST)
                {
                    summaryEn = "DANGER: the file was changed after signing (do not run)";
                    summary = AppLang.IsEn ? summaryEn : "위험: 서명 후 파일이 변경됨 (실행하지 마세요)";
                }
                else if (status == CERT_E_REVOCATION_FAILURE || status == CRYPT_E_REVOCATION_OFFLINE || status == CRYPT_E_NO_REVOCATION_CHECK)
                {
                    summaryEn = "Signed, but certificate revocation could not be checked (check your internet connection)";
                    summary = AppLang.IsEn ? summaryEn : "서명은 있으나 인증서 폐기 여부를 확인하지 못함 (인터넷 연결 확인 필요)";
                }
            }
            catch
            {
                isSignedAndValid = false;
                summaryEn = "Signature check failed (treated as unsigned)";
                summary = AppLang.IsEn ? summaryEn : "서명 확인 중 오류 (미서명으로 간주)";
            }
            finally
            {
                if (stateOpened)
                {
                    try
                    {
                        wvtData.dwStateAction = WTD_STATEACTION_CLOSE;
                        WinVerifyTrust(new IntPtr(-1), WinTrustActionGenericVerifyV2, ref wvtData);
                    }
                    catch { }
                }
                if (pFileInfo != IntPtr.Zero)
                {
                    Marshal.DestroyStructure(pFileInfo, typeof(WINTRUST_FILE_INFO));
                    Marshal.FreeHGlobal(pFileInfo);
                }
            }
        }
    }

    public static class NativeDwm
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("kernel32.dll", SetLastError = false)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private const int SW_RESTORE = 9;
        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;

        public static void PreventSystemSleep()
        {
            try { SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED); }
            catch { }
        }

        public static void AllowSystemSleep()
        {
            try { SetThreadExecutionState(ES_CONTINUOUS); }
            catch { }
        }

        public static void ApplyDarkTitleBar(Window window, int bgrCaptionColor)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
                int cap = bgrCaptionColor;
                DwmSetWindowAttribute(hwnd, 35, ref cap, sizeof(int));
            }
            catch { }
        }

        public static void ActivateExistingProcessWindow(string processName)
        {
            try
            {
                int selfId = Process.GetCurrentProcess().Id;
                Process[] procs = Process.GetProcessesByName(processName);
                foreach (Process p in procs)
                {
                    try
                    {
                        if (p.Id != selfId && p.MainWindowHandle != IntPtr.Zero)
                        {
                            ShowWindowAsync(p.MainWindowHandle, SW_RESTORE);
                            SetForegroundWindow(p.MainWindowHandle);
                            break;
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }
    }

    public class MainWindowController
    {
        private readonly string _appDir;
        private readonly string _dataDir;
        private readonly string _appsJsonPath;
        private readonly string _installersDir;
        private readonly string _logsDir;
        private readonly string _currentLogFile;
        private readonly string _sessionStatePath;
        private readonly bool _dryRun;

        public Window Window { get; private set; }

        private readonly List<AppCardModel> _allCards = new List<AppCardModel>();
        private readonly ObservableCollection<AppCardModel> _visibleCards = new ObservableCollection<AppCardModel>();
        private readonly ObservableCollection<CategoryNavItem> _categories = new ObservableCollection<CategoryNavItem>();
        private readonly HashSet<string> _collapsedGroups = new HashSet<string>(StringComparer.Ordinal);

        private string _selectedCategoryKey = "__ALL__";
        private string _supportFilter = "ALL";
        private bool _onlyMissingFilter;
        private string _searchQuery = "";
        private volatile bool _isInstalling;
        private volatile bool _cancelRequested;
        private volatile bool _forceKillRequested;
        private volatile bool _closingConfirmed;
        private readonly object _procLock = new object();
        private Process _activeChildProcess;
        private bool _logVisible;
        private bool _sidebarCollapsed;
        private double _sidebarExpandedWidth = 252.0;
        private bool _updatingMasterCheck;
        private List<string> _resumeCandidateIds = new List<string>();
        private string _resumeSavedTimestamp = "";

        private ColumnDefinition _colSidebar;
        private ColumnDefinition _colSplitter;
        private Border _sidebarBorder;
        private GridSplitter _sidebarSplitter;
        private Button _btnCollapseSidebar;
        private Button _btnExpandSidebar;
        private ItemsControl _navList;
        private ItemsControl _cardList;
        private Button _btnLangMain;
        private TextBlock _lblCatHeader;
        private TextBlock _lblFilterCaption;
        private TextBlock _lblProgressCaption;
        private TextBox _txtSearch;
        private TextBlock _lblSearchPlaceholder;
        private Button _btnFilterAll;
        private Button _btnFilterWinget;
        private Button _btnFilterManual;
        private Button _btnFilterPkgExt;
        private Button _btnFilterOnlyMissing;
        private Border _resumeBanner;
        private TextBlock _lblResumePrompt;
        private Button _btnResumeRun;
        private Button _btnResumeSelect;
        private Button _btnResumeDismiss;
        private CheckBox _chkMasterSelect;
        private TextBlock _lblEmptyFilterState;
        private TextBlock _lblStatus;
        private int _lastScanInstalled = -1;
        private TextBlock _lblSelectedCount;
        private TextBlock _lblSelectedSize;
        private TextBlock _lblSidebarSummary;
        private TextBlock _lblSidebarDetail;
        private ProgressBar _sidebarMiniBar;
        private ProgressBar _progressBar;
        private TextBlock _lblProgressPct;
        private Button _btnStart;
        private Button _btnCancel;
        private Button _btnRefresh;
        private Button _btnInstallers;
        private Button _btnEditJson;
        private Button _btnToggleLog;
        private Border _logContainer;
        private TextBox _txtLog;
        private TextBlock _lblLogLive;
        private bool _showingError;
        private Exception _catalogError; // 시작할 때 apps.json을 읽지 못한 이유
        private readonly object _logFileLock = new object(); // 표준 출력과 오류 출력이 동시에 기록한다
        private readonly Queue<string> _recentOutput = new Queue<string>(); // 실패했을 때 보여 줄 마지막 출력

        private const string MainWindowXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='BootBox'
        Width='1180' Height='760' MinWidth='960' MinHeight='580'
        WindowStartupLocation='CenterScreen'
        Background='#292C33'
        Foreground='#F2F2F2'
        FontFamily='Segoe UI Variable Text, Segoe UI, Malgun Gothic'
        TextOptions.TextFormattingMode='Display'
        UseLayoutRounding='True'
        SnapsToDevicePixels='True'>

  <Window.Resources>
    <!-- ORCA Signature Off-White Primary CTA Button -->
    <Style x:Key='PrimaryBtn' TargetType='Button'>
      <Setter Property='Background' Value='#E5E5E5'/>
      <Setter Property='Foreground' Value='#171717'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='FontSize' Value='13'/>
      <Setter Property='Padding' Value='18,9'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#CCCCCC'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Background' Value='#3A3C42'/>
                <Setter Property='Foreground' Value='#787B82'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- ORCA Charcoal Secondary Button -->
    <Style x:Key='SubtleBtn' TargetType='Button'>
      <Setter Property='Background' Value='#34363E'/>
      <Setter Property='Foreground' Value='#E4E4E7'/>
      <Setter Property='BorderBrush' Value='#484B55'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontSize' Value='12'/>
      <Setter Property='FontWeight' Value='Medium'/>
      <Setter Property='Padding' Value='12,6'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}'
                    BorderBrush='{TemplateBinding BorderBrush}'
                    BorderThickness='{TemplateBinding BorderThickness}'
                    CornerRadius='7' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#40434D'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='#5F6370'/>
                <Setter Property='Foreground' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#2C2E35'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Opacity' Value='0.42'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- Sidebar Ghost Action Button -->
    <Style x:Key='SidebarActionBtn' TargetType='Button'>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Foreground' Value='#B8B8B8'/>
      <Setter Property='FontSize' Value='12.5'/>
      <Setter Property='Padding' Value='11,8'/>
      <Setter Property='HorizontalContentAlignment' Value='Left'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#363636'/>
                <Setter Property='Foreground' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Opacity' Value='0.45'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- Support Classification Filter Chip Button -->
    <Style x:Key='FilterChipBtn' TargetType='Button'>
      <Setter Property='Background' Value='#33353D'/>
      <Setter Property='Foreground' Value='#B0B4BE'/>
      <Setter Property='BorderBrush' Value='#464954'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontSize' Value='11.8'/>
      <Setter Property='FontWeight' Value='Medium'/>
      <Setter Property='Padding' Value='12,5'/>
      <Setter Property='Margin' Value='0,0,7,0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}'
                    BorderBrush='{TemplateBinding BorderBrush}'
                    BorderThickness='{TemplateBinding BorderThickness}'
                    CornerRadius='13' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='BorderBrush' Value='#787D8C'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- ORCA Monochrome Thin ProgressBar -->
    <Style x:Key='ModernProgressBar' TargetType='ProgressBar'>
      <Setter Property='Height' Value='8'/>
      <Setter Property='Background' Value='#1D1E22'/>
      <Setter Property='Foreground' Value='#E5E5E5'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ProgressBar'>
            <Grid x:Name='TemplateRoot'>
              <Border x:Name='PART_Track' Background='{TemplateBinding Background}' CornerRadius='4'/>
              <Border x:Name='PART_Indicator' HorizontalAlignment='Left' CornerRadius='4'>
                <Border.Background>
                  <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                    <GradientStop Color='#CFCFCF' Offset='0'/>
                    <GradientStop Color='#FFFFFF' Offset='1'/>
                  </LinearGradientBrush>
                </Border.Background>
              </Border>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- Slim Neutral Dark ScrollBar -->
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='8'/>
      <Setter Property='MinWidth' Value='8'/>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent' Margin='2,2,0,2'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Border x:Name='thumbBd' Background='#454852' CornerRadius='4'/>
                        <ControlTemplate.Triggers>
                          <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='thumbBd' Property='Background' Value='#636775'/>
                          </Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- Mail-System Style Single Tri-State Master Select CheckBox -->
    <Style x:Key='MasterTriCheckBox' TargetType='CheckBox'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='IsThreeState' Value='False'/>
      <Setter Property='VerticalAlignment' Value='Center'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='CheckBox'>
            <Border x:Name='chkBox'
                    Width='20' Height='20'
                    CornerRadius='5'
                    Background='#24262C'
                    BorderBrush='#5A5E6B'
                    BorderThickness='1.5'
                    VerticalAlignment='Center'>
              <Grid>
                <Path x:Name='chkMark'
                      Data='M 3,8.5 L 7,12.5 L 14,4.5'
                      Stroke='#171717'
                      StrokeThickness='2.3'
                      StrokeStartLineCap='Round'
                      StrokeEndLineCap='Round'
                      StrokeLineJoin='Round'
                      Visibility='Collapsed'/>
                <Path x:Name='indetMark'
                      Data='M 3.5,8.5 L 13.5,8.5'
                      Stroke='#171717'
                      StrokeThickness='2.4'
                      StrokeStartLineCap='Round'
                      StrokeEndLineCap='Round'
                      Visibility='Collapsed'/>
              </Grid>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='chkBox' Property='Background' Value='#E5E5E5'/>
                <Setter TargetName='chkBox' Property='BorderBrush' Value='#F5F5F5'/>
                <Setter TargetName='chkMark' Property='Visibility' Value='Visible'/>
                <Setter TargetName='indetMark' Property='Visibility' Value='Collapsed'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='{x:Null}'>
                <Setter TargetName='chkBox' Property='Background' Value='#E5E5E5'/>
                <Setter TargetName='chkBox' Property='BorderBrush' Value='#F5F5F5'/>
                <Setter TargetName='chkMark' Property='Visibility' Value='Collapsed'/>
                <Setter TargetName='indetMark' Property='Visibility' Value='Visible'/>
              </Trigger>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='chkBox' Property='BorderBrush' Value='#B0B4BE'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='chkBox' Property='Opacity' Value='0.42'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- App Card CheckBox (ORCA Surface #34363E / Monochrome Checkmark) -->
    <Style x:Key='AppCardCheckBox' TargetType='CheckBox'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Margin' Value='0,0,0,7'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='CheckBox'>
            <Border x:Name='cardBd'
                    Background='#33363E'
                    BorderBrush='#434752'
                    BorderThickness='1'
                    CornerRadius='10'
                    Padding='14,11'>
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='Auto'/>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='Auto'/>
                </Grid.ColumnDefinitions>

                <!-- Custom Rounded Checkbox Indicator -->
                <Border x:Name='chkBox'
                        Grid.Column='0'
                        Width='20' Height='20'
                        CornerRadius='5'
                        Background='#24262C'
                        BorderBrush='#565A66'
                        BorderThickness='1.5'
                        VerticalAlignment='Center'
                        Margin='0,0,14,0'>
                  <Path x:Name='chkMark'
                        Data='M 3,8.5 L 7,12.5 L 14,4.5'
                        Stroke='#171717'
                        StrokeThickness='2.3'
                        StrokeStartLineCap='Round'
                        StrokeEndLineCap='Round'
                        StrokeLineJoin='Round'
                        Visibility='Collapsed'/>
                </Border>

                <!-- Title & Description -->
                <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,12,0'>
                  <TextBlock Text='{Binding Name}'
                             FontSize='13.5'
                             FontWeight='SemiBold'
                             Foreground='#F3F4F6'
                             TextTrimming='CharacterEllipsis'/>
                  <TextBlock Text='{Binding Description}'
                             FontSize='11.8'
                             Foreground='#A6AAB4'
                             Margin='0,3,0,0'
                             TextTrimming='CharacterEllipsis'/>
                </StackPanel>

                <!-- Right Pill Badges + approximate size -->
                <StackPanel Grid.Column='2' VerticalAlignment='Center'>
                <StackPanel Orientation='Horizontal'>
                  <!-- Method / winget Support Pill -->
                  <Border Background='{Binding TypeBadgeBg}' BorderBrush='{Binding TypeBadgeBorder}' ToolTip='{Binding BadgeTooltip}' ToolTipService.ShowOnDisabled='True' BorderThickness='1' CornerRadius='12' Width='120' Height='24' Margin='0,0,8,0' VerticalAlignment='Center'>
                    <TextBlock Text='{Binding TypeBadge}' FontSize='11' Foreground='{Binding TypeBadgeFg}' FontWeight='SemiBold' HorizontalAlignment='Center' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
                  </Border>
                  <!-- Status Pill -->
                  <Border Background='{Binding StatusBg}' CornerRadius='12' Width='104' Height='24' ToolTip='{Binding StatusText}' ToolTipService.ShowOnDisabled='True' VerticalAlignment='Center'>
                    <StackPanel Orientation='Horizontal' HorizontalAlignment='Left' Margin='9,0,0,0' VerticalAlignment='Center'>
                      <Ellipse Width='6' Height='6' Fill='{Binding StatusDot}' Margin='0,0,6,0' VerticalAlignment='Center'/>
                      <TextBlock Text='{Binding StatusText}' FontSize='11.2' FontWeight='SemiBold' Foreground='{Binding StatusFg}' MaxWidth='80' TextTrimming='CharacterEllipsis' VerticalAlignment='Center'/>
                    </StackPanel>
                  </Border>
                </StackPanel>
                <TextBlock Text='{Binding SizeText}' FontSize='10.5' Foreground='#8E929C' HorizontalAlignment='Right' Margin='0,3,4,-6'/>
                </StackPanel>
              </Grid>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='chkBox' Property='Background' Value='#E5E5E5'/>
                <Setter TargetName='chkBox' Property='BorderBrush' Value='#F5F5F5'/>
                <Setter TargetName='chkMark' Property='Visibility' Value='Visible'/>
                <Setter TargetName='cardBd' Property='BorderBrush' Value='#585C69'/>
                <Setter TargetName='cardBd' Property='Background' Value='#373A43'/>
              </Trigger>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='cardBd' Property='Background' Value='#3D404A'/>
                <Setter TargetName='cardBd' Property='BorderBrush' Value='#787D8C'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='chkBox' Property='Opacity' Value='0.42'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Grid>
    <Grid.ColumnDefinitions>
      <ColumnDefinition x:Name='ColSidebar' Width='252' MinWidth='190' MaxWidth='380'/>
      <ColumnDefinition x:Name='ColSplitter' Width='4'/>
      <ColumnDefinition Width='*'/>
    </Grid.ColumnDefinitions>

    <!-- LEFT SIDEBAR (ORCA #2A2A2A, Collapsible + Resizable) -->
    <Border x:Name='SidebarBorder' Grid.Column='0' Background='#2A2A2A' BorderBrush='#3D3D3D' BorderThickness='0,0,1,0'>
      <Grid Margin='14,18,14,16'>
        <Grid.RowDefinitions>
          <RowDefinition Height='Auto'/>
          <RowDefinition Height='*'/>
          <RowDefinition Height='Auto'/>
          <RowDefinition Height='Auto'/>
        </Grid.RowDefinitions>

        <!-- Brand Logo + Collapse Sidebar Button -->
        <Grid Grid.Row='0' Margin='2,0,0,18'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='48'/>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>
          <Border Grid.Column='0' Width='36' Height='36' CornerRadius='9' HorizontalAlignment='Left' BorderBrush='#525252' BorderThickness='1'>
            <Border.Background>
              <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                <GradientStop Color='#3A3A3C' Offset='0'/>
                <GradientStop Color='#1E1E20' Offset='1'/>
              </LinearGradientBrush>
            </Border.Background>
            <Path Data='M 18,9 L 18,21 M 13,16 L 18,21 L 23,16 M 10,21 L 10,26 L 26,26 L 26,21'
                  Stroke='#F2F2F2' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
          </Border>
          <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,6,0'>
            <TextBlock Text='BootBox' FontSize='16.5' FontWeight='Bold' Foreground='#F5F5F5' TextTrimming='CharacterEllipsis'/>
            <TextBlock Text='Dev Setup' FontSize='11' Foreground='#8E8E8E' Margin='0,1,0,0' TextTrimming='CharacterEllipsis'/>
          </StackPanel>
          <Button x:Name='BtnCollapseSidebar' Grid.Column='2' Style='{StaticResource SubtleBtn}' Content='◧' FontSize='13' Padding='8,4' VerticalAlignment='Center'/>
        </Grid>

        <!-- 2-Level Category Navigation (Parent Group + Subcategory, ORCA #3C3C3C Selected Item) -->
        <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
          <StackPanel>
            <TextBlock x:Name='LblCatHeader' Text='카테고리' FontSize='11' FontWeight='SemiBold' Foreground='#8E8E8E' Margin='8,0,0,8'/>
            <ItemsControl x:Name='NavList'>
              <ItemsControl.ItemTemplate>
                <DataTemplate>
                  <Grid Visibility='{Binding RowVisibility}'>
                    <!-- Standard Row: All Items or Indented Subcategory -->
                    <Button x:Name='StandardNavRow' Tag='{Binding Key}' Click='OnCategoryClick' Cursor='Hand' Margin='0,0,0,2'>
                      <Button.Template>
                        <ControlTemplate TargetType='Button'>
                          <Border x:Name='navBd' Background='Transparent' CornerRadius='7' Padding='10,6'>
                            <Grid>
                              <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='Auto'/>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                              </Grid.ColumnDefinitions>
                              <Border x:Name='subMarker' Grid.Column='0' Width='2.5' Height='13' CornerRadius='1.2' Background='#4B4E58' Margin='2,0,8,0' Visibility='Collapsed' VerticalAlignment='Center'/>
                              <TextBlock x:Name='navTxt' Grid.Column='1' Text='{Binding Label}' FontSize='12.3' Foreground='#B4B7C0' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
                              <Border x:Name='cntBd' Grid.Column='2' Background='#343434' CornerRadius='10' Width='28' Height='20' Margin='8,0,0,0' VerticalAlignment='Center'>
                                <TextBlock x:Name='cntTxt' Text='{Binding Count}' FontSize='10.6' FontWeight='SemiBold' Foreground='#8E8E8E' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                              </Border>
                            </Grid>
                          </Border>
                          <ControlTemplate.Triggers>
                            <DataTrigger Binding='{Binding IsSubCategory}' Value='True'>
                              <Setter TargetName='subMarker' Property='Visibility' Value='Visible'/>
                              <Setter TargetName='navBd' Property='Padding' Value='10,5.5'/>
                            </DataTrigger>
                            <DataTrigger Binding='{Binding IsSelected}' Value='True'>
                              <Setter TargetName='navBd' Property='Background' Value='#3C3C3C'/>
                              <Setter TargetName='navTxt' Property='Foreground' Value='#F5F5F5'/>
                              <Setter TargetName='navTxt' Property='FontWeight' Value='SemiBold'/>
                              <Setter TargetName='subMarker' Property='Background' Value='#E5E5E5'/>
                              <Setter TargetName='cntBd' Property='Background' Value='#E5E5E5'/>
                              <Setter TargetName='cntTxt' Property='Foreground' Value='#171717'/>
                            </DataTrigger>
                            <Trigger Property='IsMouseOver' Value='True'>
                              <Setter TargetName='navBd' Property='Background' Value='#353535'/>
                            </Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Button.Template>
                    </Button>

                    <!-- Collapsible Parent Group Header Row -->
                    <Border x:Name='GroupHeaderRow' Visibility='Collapsed' Background='Transparent' CornerRadius='7' Margin='0,9,0,2' Padding='2,2'>
                      <Grid>
                        <Grid.ColumnDefinitions>
                          <ColumnDefinition Width='Auto'/>
                          <ColumnDefinition Width='*'/>
                        </Grid.ColumnDefinitions>
                        <Button Grid.Column='0' Tag='{Binding ToggleTag}' Click='OnCategoryClick' Cursor='Hand' Width='22' Height='24' VerticalAlignment='Center'>
                          <Button.Template>
                            <ControlTemplate TargetType='Button'>
                              <Border x:Name='chevBd' Background='Transparent' CornerRadius='5'>
                                <TextBlock x:Name='chevTxt' Text='{Binding ChevronText}' FontSize='11' FontWeight='Bold' Foreground='#9296A2' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                              </Border>
                              <ControlTemplate.Triggers>
                                <Trigger Property='IsMouseOver' Value='True'>
                                  <Setter TargetName='chevBd' Property='Background' Value='#383838'/>
                                  <Setter TargetName='chevTxt' Property='Foreground' Value='#F2F2F2'/>
                                </Trigger>
                              </ControlTemplate.Triggers>
                            </ControlTemplate>
                          </Button.Template>
                        </Button>
                        <Button Grid.Column='1' Tag='{Binding Key}' Click='OnCategoryClick' Cursor='Hand'>
                          <Button.Template>
                            <ControlTemplate TargetType='Button'>
                              <Border x:Name='grpBtnBd' Background='Transparent' CornerRadius='6' Padding='4,4,8,4'>
                                <Grid>
                                  <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                  </Grid.ColumnDefinitions>
                                  <TextBlock x:Name='grpTxt' Grid.Column='0' Text='{Binding Label}' FontSize='11.6' FontWeight='Bold' Foreground='#9DA1AE' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
                                  <Border x:Name='grpCntBd' Grid.Column='1' Background='#323232' CornerRadius='10' Width='28' Height='20' Margin='8,0,0,0' VerticalAlignment='Center'>
                                    <TextBlock x:Name='grpCntTxt' Text='{Binding Count}' FontSize='10.3' FontWeight='SemiBold' Foreground='#888C98' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                                  </Border>
                                </Grid>
                              </Border>
                              <ControlTemplate.Triggers>
                                <DataTrigger Binding='{Binding IsSelected}' Value='True'>
                                  <Setter TargetName='grpTxt' Property='Foreground' Value='#F5F5F5'/>
                                  <Setter TargetName='grpCntBd' Property='Background' Value='#E5E5E5'/>
                                  <Setter TargetName='grpCntTxt' Property='Foreground' Value='#171717'/>
                                </DataTrigger>
                                <Trigger Property='IsMouseOver' Value='True'>
                                  <Setter TargetName='grpBtnBd' Property='Background' Value='#353535'/>
                                  <Setter TargetName='grpTxt' Property='Foreground' Value='#EAEAEA'/>
                                </Trigger>
                              </ControlTemplate.Triggers>
                            </ControlTemplate>
                          </Button.Template>
                        </Button>
                      </Grid>
                    </Border>
                  </Grid>
                  <DataTemplate.Triggers>
                    <DataTrigger Binding='{Binding IsGroupHeader}' Value='True'>
                      <Setter TargetName='StandardNavRow' Property='Visibility' Value='Collapsed'/>
                      <Setter TargetName='GroupHeaderRow' Property='Visibility' Value='Visible'/>
                    </DataTrigger>
                    <DataTrigger Binding='{Binding IsSubCategory}' Value='True'>
                      <Setter TargetName='StandardNavRow' Property='Margin' Value='10,0,0,2'/>
                    </DataTrigger>
                    <MultiDataTrigger>
                      <MultiDataTrigger.Conditions>
                        <Condition Binding='{Binding IsGroupHeader}' Value='True'/>
                        <Condition Binding='{Binding IsSelected}' Value='True'/>
                      </MultiDataTrigger.Conditions>
                      <Setter TargetName='GroupHeaderRow' Property='Background' Value='#3C3C3C'/>
                    </MultiDataTrigger>
                  </DataTemplate.Triggers>
                </DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
          </StackPanel>
        </ScrollViewer>

        <!-- Sidebar Utility Actions -->
        <StackPanel Grid.Row='2' Margin='0,12,0,12'>
          <Border Height='1' Background='#3B3B3B' Margin='4,0,4,10'/>
          <Button x:Name='BtnRefresh' Style='{StaticResource SidebarActionBtn}' Content='↻   설치 상태 새로고침'/>
          <Button x:Name='BtnInstallers' Style='{StaticResource SidebarActionBtn}' Content='📁   installers 폴더 열기'/>
          <Button x:Name='BtnEditJson' Style='{StaticResource SidebarActionBtn}' Content='✎   목록 편집 · winget 확인'/>
          <Button x:Name='BtnToggleLog' Style='{StaticResource SidebarActionBtn}' Content='▸   상세 로그 보기'/>
        </StackPanel>

        <!-- Sidebar Mini Summary Card (ORCA #353535) -->
        <Border Grid.Row='3' Background='#353535' BorderBrush='#474747' BorderThickness='1' CornerRadius='10' Padding='12,10'>
          <StackPanel>
            <Grid>
              <TextBlock x:Name='LblSidebarSummary' Text='설치 현황' FontSize='12' FontWeight='SemiBold' Foreground='#EAEAEA'/>
              <TextBlock x:Name='LblSidebarDetail' Text='0 / 0' FontSize='11.5' FontWeight='SemiBold' Foreground='#E5E5E5' HorizontalAlignment='Right'/>
            </Grid>
            <ProgressBar x:Name='SidebarMiniBar' Style='{StaticResource ModernProgressBar}' Height='5' Margin='0,8,0,0' Minimum='0' Maximum='100' Value='0'/>
          </StackPanel>
        </Border>
      </Grid>
    </Border>

    <!-- DRAG RESIZE SPLITTER -->
    <GridSplitter x:Name='SidebarSplitter' Grid.Column='1' Width='4'
                  HorizontalAlignment='Stretch' VerticalAlignment='Stretch'
                  Background='#292C33' Cursor='SizeWE' ShowsPreview='False'/>

    <!-- RIGHT MAIN CONTENT (ORCA #292C33) -->
    <Grid Grid.Column='2' Background='#292C33'>
      <Grid.RowDefinitions>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='*'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
      </Grid.RowDefinitions>

      <!-- Row 0: Expand Sidebar Button (when collapsed) + Search Input + Language Selector -->
      <Border Grid.Row='0' Padding='22,16,22,10' Background='#292C33'>
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>

          <Button x:Name='BtnExpandSidebar' Grid.Column='0' Style='{StaticResource SubtleBtn}' Content='◧' FontSize='13.5' Height='36' Padding='11,0' Margin='0,0,10,0' Visibility='Collapsed'/>

          <!-- Rounded Search Input (ORCA #343434) -->
          <Border Grid.Column='1' Background='#34363E' BorderBrush='#474B56' BorderThickness='1' CornerRadius='8' Padding='11,0' Height='36'>
            <Grid VerticalAlignment='Center'>
              <TextBlock x:Name='LblSearchPlaceholder' Text='🔍  프로그램, CLI, 패키지 검색...' Foreground='#8E929E' FontSize='12.5' VerticalAlignment='Center' IsHitTestVisible='False'/>
              <TextBox x:Name='TxtSearch' Background='Transparent' Foreground='#F2F2F2' CaretBrush='#E5E5E5' BorderThickness='0' FontSize='12.5' VerticalAlignment='Center'/>
            </Grid>
          </Border>

          <Button x:Name='BtnLangMain' Grid.Column='2' Style='{StaticResource SubtleBtn}' Content='🌐 English ▾' Height='36' Padding='12,0' FontSize='12' Margin='10,0,0,0' VerticalAlignment='Center'/>
        </Grid>
      </Border>

      <!-- Row 1: winget Support Classification Filter Chips + Missing-Only View Filter -->
      <Border Grid.Row='1' Padding='22,0,22,10' Background='#292C33'>
        <WrapPanel Orientation='Horizontal' VerticalAlignment='Center'>
          <TextBlock x:Name='LblFilterCaption' Text='지원 분류:' FontSize='11.5' FontWeight='SemiBold' Foreground='#969AA6' VerticalAlignment='Center' Margin='2,0,10,0'/>
          <Button x:Name='BtnFilterAll' Style='{StaticResource FilterChipBtn}' Content='전체 (0)'/>
          <Button x:Name='BtnFilterWinget' Style='{StaticResource FilterChipBtn}' Content='✓ winget 지원 (0)'/>
          <Button x:Name='BtnFilterManual' Style='{StaticResource FilterChipBtn}' Content='⚠ winget 미지원 · 수동/웹 (0)'/>
          <Button x:Name='BtnFilterPkgExt' Style='{StaticResource FilterChipBtn}' Content='패키지 · 확장 자동 (0)'/>
          <Button x:Name='BtnFilterOnlyMissing' Style='{StaticResource FilterChipBtn}' Content='미설치만 보기 (0)' Margin='0'/>
        </WrapPanel>
      </Border>

      <!-- Row 2: Optional User-Choice Interrupted Session Resume Banner (Hidden unless unfinished session exists) -->
      <Border x:Name='ResumeBanner' Grid.Row='2' Visibility='Collapsed' Margin='22,0,22,10' Background='#363126' BorderBrush='#685534' BorderThickness='1' CornerRadius='9' Padding='14,9'>
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>
          <TextBlock x:Name='LblResumePrompt' Grid.Column='0' Text='이전 설치 작업 중 미완료 항목이 있습니다.' FontSize='12' FontWeight='Medium' Foreground='#FDE68A' VerticalAlignment='Center' TextWrapping='Wrap' Margin='0,0,12,0'/>
          <StackPanel Grid.Column='1' Orientation='Horizontal' VerticalAlignment='Center'>
            <Button x:Name='BtnResumeRun' Style='{StaticResource PrimaryBtn}' Content='이어서 설치' FontSize='11.8' Padding='12,5' Margin='0,0,6,0'/>
            <Button x:Name='BtnResumeSelect' Style='{StaticResource SubtleBtn}' Content='항목만 체크' FontSize='11.8' Padding='10,5' Margin='0,0,6,0'/>
            <Button x:Name='BtnResumeDismiss' Style='{StaticResource SubtleBtn}' Content='무시' FontSize='11.8' Padding='10,5'/>
          </StackPanel>
        </Grid>
      </Border>

      <!-- Row 3: Mail-System Style Master Checkbox + Meta Bar right above list box (36px left aligns with card checkboxes) -->
      <Grid Grid.Row='3' Margin='36,0,24,8'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <CheckBox x:Name='ChkMasterSelect' Grid.Column='0' Style='{StaticResource MasterTriCheckBox}' Margin='0,0,14,0'/>
        <TextBlock x:Name='LblStatus' Grid.Column='1' Text='설치할 항목을 확인한 뒤 하단의 [선택 항목 설치 시작]을 클릭하세요.' FontSize='12.2' Foreground='#B0B4BE' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
        <TextBlock x:Name='LblSelectedSize' Grid.Column='2' FontSize='12.5' FontWeight='SemiBold' Foreground='#8FB8FF' VerticalAlignment='Center' Margin='12,0,0,0'/>
        <TextBlock x:Name='LblSelectedCount' Grid.Column='3' Text='선택됨: 0 / 0개' FontSize='12.5' FontWeight='SemiBold' Foreground='#EAEAEA' VerticalAlignment='Center' Margin='12,0,0,0'/>
      </Grid>

      <!-- Row 4: Modern Card List -->
      <Grid Grid.Row='4'>
        <ScrollViewer VerticalScrollBarVisibility='Auto' Padding='22,0,18,8'>
          <ItemsControl x:Name='CardList'>
            <ItemsControl.ItemTemplate>
              <DataTemplate>
                <CheckBox Style='{StaticResource AppCardCheckBox}' IsChecked='{Binding IsChecked, Mode=TwoWay}'/>
              </DataTemplate>
            </ItemsControl.ItemTemplate>
          </ItemsControl>
        </ScrollViewer>
        <TextBlock x:Name='LblEmptyFilterState'
                   Text='선택한 분류 또는 검색 조건에 해당하는 항목이 없습니다.'
                   FontSize='13'
                   Foreground='#8E929E'
                   HorizontalAlignment='Center'
                   VerticalAlignment='Center'
                   Visibility='Collapsed'
                   IsHitTestVisible='False'/>
      </Grid>

      <!-- Row 5: Collapsible Log Drawer (ORCA Right Panel #171717) -->
      <Border x:Name='LogContainer' Grid.Row='5' Visibility='Collapsed' Height='150' Margin='22,4,22,8' Background='#171717' BorderBrush='#3D3D3D' BorderThickness='1' CornerRadius='8' Padding='8'>
        <DockPanel>
          <TextBlock x:Name='LblLogLive' DockPanel.Dock='Bottom' FontFamily='Consolas' FontSize='11.5' Foreground='#8FB8FF' Margin='2,3,0,0' TextTrimming='CharacterEllipsis' Visibility='Collapsed'/>
          <TextBox x:Name='TxtLog' Background='Transparent' Foreground='#D4D4D8' BorderThickness='0' FontFamily='Consolas' FontSize='11.5' IsReadOnly='True' TextWrapping='NoWrap' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Auto'/>
        </DockPanel>
      </Border>

      <!-- Row 6: Sleek Action Footer (ORCA #2A2A2A) -->
      <Border Grid.Row='6' Background='#2A2A2A' BorderBrush='#3D3D3D' BorderThickness='0,1,0,0' Padding='22,13'>
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>

          <StackPanel Grid.Column='0' VerticalAlignment='Center' Margin='0,0,16,0'>
            <Grid Margin='0,0,0,5'>
              <TextBlock x:Name='LblProgressCaption' Text='진행률' FontSize='11.2' Foreground='#9E9E9E'/>
              <TextBlock x:Name='LblProgressPct' Text='대기 중' FontSize='11.2' FontWeight='SemiBold' Foreground='#D4D4D4' HorizontalAlignment='Right'/>
            </Grid>
            <ProgressBar x:Name='MainProgressBar' Style='{StaticResource ModernProgressBar}' Minimum='0' Maximum='100' Value='0'/>
          </StackPanel>

          <Button x:Name='BtnCancel' Grid.Column='1' Style='{StaticResource SubtleBtn}' Content='중단' IsEnabled='False' Padding='14,9' Margin='0,0,8,0' VerticalAlignment='Center'/>
          <Button x:Name='BtnStart' Grid.Column='2' Style='{StaticResource PrimaryBtn}' Content='선택 항목 설치 시작' VerticalAlignment='Center'/>
        </Grid>
      </Border>
    </Grid>
  </Grid>
</Window>
";

        public MainWindowController(bool dryRun)
        {
            _dryRun = dryRun;
            _appDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
            SecurityValidator.EnsureNotReparsePoint(_appDir);

            if (SecurityValidator.IsUnderProtectedProgramFiles(_appDir))
            {
                // Program Files 보호 영역에 설치된 경우:
                // apps.json과 installers\는 항상 보호된 설치 경로(_appDir)만 신뢰하고 사용자 폴더로 우회하지 않음
                _dataDir = _appDir;
                _appsJsonPath = Path.Combine(_appDir, "apps.json");
                _installersDir = Path.Combine(_appDir, "installers");
                if (CanWriteDirectory(_appDir))
                {
                    Directory.CreateDirectory(_installersDir);
                }
                SecurityValidator.EnsureNotReparsePoint(_installersDir);

                string protectedLogsDir = Path.Combine(_appDir, "logs");
                if (CanWriteDirectory(_appDir))
                {
                    Directory.CreateDirectory(protectedLogsDir);
                    SecurityValidator.EnsureNotReparsePoint(protectedLogsDir);
                    _logsDir = protectedLogsDir;
                }
                else
                {
                    // 비관리자(--no-elevate / --selftest) 실행으로 Program Files 쓰기가 불가능할 때만 로그 경로 분리
                    string localBase = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "BootBox"
                    );
                    Directory.CreateDirectory(localBase);
                    SecurityValidator.EnsureNotReparsePoint(localBase);
                    _logsDir = Path.Combine(localBase, "logs");
                    Directory.CreateDirectory(_logsDir);
                    SecurityValidator.EnsureNotReparsePoint(_logsDir);
                }
            }
            else
            {
                _dataDir = ResolveWritableBaseDir(_appDir);
                SecurityValidator.EnsureNotReparsePoint(_dataDir);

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
                        SecurityValidator.EnsureNotReparsePoint(_dataDir);
                        File.Copy(localJson, userJson, true);
                    }
                    _appsJsonPath = File.Exists(userJson) ? userJson : localJson;
                }

                _installersDir = Path.Combine(_dataDir, "installers");
                _logsDir = Path.Combine(_dataDir, "logs");
                Directory.CreateDirectory(_installersDir);
                Directory.CreateDirectory(_logsDir);
                SecurityValidator.EnsureNotReparsePoint(_installersDir);
                SecurityValidator.EnsureNotReparsePoint(_logsDir);
            }

            SecurityValidator.EnsureNotReparsePoint(_appsJsonPath);
            _currentLogFile = Path.Combine(_logsDir, "install_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
            _sessionStatePath = Path.Combine(_logsDir, "last_session.json");

            BuildWindow();
            try
            {
                LoadAppsJson();
            }
            catch (Exception ex)
            {
                _catalogError = ex; // 빈 목록으로 열어 사용자가 BootBox 안에서 고칠 수 있게 한다
            }
            BuildCategories();
            ApplyLanguageUI();
        }

        private static bool CanWriteDirectory(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return false;
                SecurityValidator.EnsureNotReparsePoint(dir);
                string probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveWritableBaseDir(string baseDir)
        {
            if (CanWriteDirectory(baseDir))
            {
                return baseDir;
            }

            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BootBox"
            );
            Directory.CreateDirectory(fallback);
            SecurityValidator.EnsureNotReparsePoint(fallback);
            return fallback;
        }

        private void BuildWindow()
        {
            // Runtime XAML load without code-behind event attribute binding error:
            // Replace Click='OnCategoryClick' cleanly by wiring event in code via Button.Click routed handler
            string safeXaml = MainWindowXaml.Replace(" Click='OnCategoryClick'", "");
            Window = (Window)XamlReader.Parse(safeXaml);

            if (_dryRun)
            {
                Window.Title = "BootBox [DryRun]";
            }

            // Apply embedded icon if available
            try
            {
                string icoPath = Path.Combine(_appDir, "bootbox.ico");
                if (File.Exists(icoPath))
                {
                    Window.Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
                }
            }
            catch { }

            Window.SourceInitialized += delegate
            {
                // ORCA #2A2A2A -> BGR = 0x002A2A2A
                NativeDwm.ApplyDarkTitleBar(Window, 0x002A2A2A);
            };

            _colSidebar = (ColumnDefinition)Window.FindName("ColSidebar");
            _colSplitter = (ColumnDefinition)Window.FindName("ColSplitter");
            _sidebarBorder = (Border)Window.FindName("SidebarBorder");
            _sidebarSplitter = (GridSplitter)Window.FindName("SidebarSplitter");
            _btnCollapseSidebar = (Button)Window.FindName("BtnCollapseSidebar");
            _btnExpandSidebar = (Button)Window.FindName("BtnExpandSidebar");
            _navList = (ItemsControl)Window.FindName("NavList");
            _cardList = (ItemsControl)Window.FindName("CardList");
            _btnLangMain = (Button)Window.FindName("BtnLangMain");
            _lblCatHeader = (TextBlock)Window.FindName("LblCatHeader");
            _lblFilterCaption = (TextBlock)Window.FindName("LblFilterCaption");
            _lblProgressCaption = (TextBlock)Window.FindName("LblProgressCaption");
            _txtSearch = (TextBox)Window.FindName("TxtSearch");
            _lblSearchPlaceholder = (TextBlock)Window.FindName("LblSearchPlaceholder");
            _btnFilterAll = (Button)Window.FindName("BtnFilterAll");
            _btnFilterWinget = (Button)Window.FindName("BtnFilterWinget");
            _btnFilterManual = (Button)Window.FindName("BtnFilterManual");
            _btnFilterPkgExt = (Button)Window.FindName("BtnFilterPkgExt");
            _btnFilterOnlyMissing = (Button)Window.FindName("BtnFilterOnlyMissing");
            _resumeBanner = (Border)Window.FindName("ResumeBanner");
            _lblResumePrompt = (TextBlock)Window.FindName("LblResumePrompt");
            _btnResumeRun = (Button)Window.FindName("BtnResumeRun");
            _btnResumeSelect = (Button)Window.FindName("BtnResumeSelect");
            _btnResumeDismiss = (Button)Window.FindName("BtnResumeDismiss");
            _chkMasterSelect = (CheckBox)Window.FindName("ChkMasterSelect");
            _lblEmptyFilterState = (TextBlock)Window.FindName("LblEmptyFilterState");
            _lblStatus = (TextBlock)Window.FindName("LblStatus");
            _lblSelectedCount = (TextBlock)Window.FindName("LblSelectedCount");
            _lblSelectedSize = (TextBlock)Window.FindName("LblSelectedSize");
            _lblSidebarSummary = (TextBlock)Window.FindName("LblSidebarSummary");
            _lblSidebarDetail = (TextBlock)Window.FindName("LblSidebarDetail");
            _sidebarMiniBar = (ProgressBar)Window.FindName("SidebarMiniBar");
            _progressBar = (ProgressBar)Window.FindName("MainProgressBar");
            _lblProgressPct = (TextBlock)Window.FindName("LblProgressPct");
            _btnStart = (Button)Window.FindName("BtnStart");
            _btnCancel = (Button)Window.FindName("BtnCancel");
            _btnRefresh = (Button)Window.FindName("BtnRefresh");
            _btnInstallers = (Button)Window.FindName("BtnInstallers");
            _btnEditJson = (Button)Window.FindName("BtnEditJson");
            _btnToggleLog = (Button)Window.FindName("BtnToggleLog");
            _logContainer = (Border)Window.FindName("LogContainer");
            _txtLog = (TextBox)Window.FindName("TxtLog");
            _lblLogLive = (TextBlock)Window.FindName("LblLogLive");

            _navList.ItemsSource = _categories;
            _cardList.ItemsSource = _visibleCards;

            // Routed Click handler on sidebar 2-level category container
            _navList.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                Button b = (e.OriginalSource as Button) ?? (e.Source as Button);
                if (b == null) return;
                string key = b.Tag as string;
                if (string.IsNullOrEmpty(key)) return;
                if (key.StartsWith("TOGGLE::", StringComparison.Ordinal))
                {
                    ToggleCategoryGroupExpanded(key.Substring(8));
                    return;
                }
                SelectCategoryKey(key);
            }));

            _txtSearch.TextChanged += delegate
            {
                _searchQuery = (_txtSearch.Text ?? "").Trim();
                _lblSearchPlaceholder.Visibility = string.IsNullOrEmpty(_searchQuery)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                ApplyFilter();
            };

            LanguageDropdownHelper.Attach(
                Window,
                _btnLangMain,
                delegate { return AppLang.IsEn; },
                delegate(bool selectEn) { ToggleLanguage(selectEn, true); }
            );

            _btnCollapseSidebar.Click += delegate { SetSidebarCollapsed(true); };
            _btnExpandSidebar.Click += delegate { SetSidebarCollapsed(false); };

            _btnFilterAll.Click += delegate { SetSupportFilter("ALL"); };
            _btnFilterWinget.Click += delegate { SetSupportFilter("WINGET"); };
            _btnFilterManual.Click += delegate { SetSupportFilter("NON_WINGET"); };
            _btnFilterPkgExt.Click += delegate { SetSupportFilter("PKG_EXT"); };
            _btnFilterOnlyMissing.Click += delegate { SetOnlyMissingFilter(!_onlyMissingFilter); };

            _chkMasterSelect.Click += delegate
            {
                if (_isInstalling || _updatingMasterCheck) return;
                bool shouldCheckAll = !AreAllVisibleCardsChecked();
                foreach (AppCardModel c in _visibleCards)
                {
                    c.IsChecked = shouldCheckAll;
                }
                UpdateSelectedCount();
            };

            _btnResumeRun.Click += delegate
            {
                if (_isInstalling) return;
                ApplyResumeCandidateSelection();
                _resumeBanner.Visibility = Visibility.Collapsed;
                OnStartInstallClick(_btnResumeRun, new RoutedEventArgs());
            };
            _btnResumeSelect.Click += delegate
            {
                if (_isInstalling) return;
                ApplyResumeCandidateSelection();
                _resumeBanner.Visibility = Visibility.Collapsed;
                _lblStatus.Text = AppLang.T(
                    "이전 미완료 항목만 체크되었습니다. 확인 후 [선택 항목 설치 시작]을 클릭하세요.",
                    "Selected unfinished items from previous session. Review and click [Install Selected]."
                );
            };
            _btnResumeDismiss.Click += delegate
            {
                ClearSessionCheckpointFile();
                _resumeCandidateIds.Clear();
                _resumeBanner.Visibility = Visibility.Collapsed;
            };

            _btnRefresh.Click += delegate
            {
                if (!_isInstalling) ScanInstalledStatus();
            };
            _btnInstallers.Click += delegate
            {
                OpenInstallersFolder();
            };
            _btnEditJson.Click += delegate
            {
                if (_isInstalling) return;
                EditCatalogDialogController dlg = new EditCatalogDialogController(this);
                dlg.ShowDialog();
            };
            _btnToggleLog.Click += delegate
            {
                _logVisible = !_logVisible;
                _logContainer.Visibility = _logVisible ? Visibility.Visible : Visibility.Collapsed;
                UpdateToggleLogButtonLabel();
            };
            _btnCancel.Click += OnCancelInstallClick;
            _btnStart.Click += OnStartInstallClick;

            Window.Closing += OnWindowClosing;

            Window.Loaded += delegate
            {
                AppendLog("BootBox loaded " + _allCards.Count + " catalog items.");
                ScanInstalledStatus();
                CheckPendingResumeSession();
                if (_catalogError != null)
                {
                    AppendLog("Could not load apps.json: " + AppLang.DescribeError(_catalogError, true));
                    Window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(ShowCatalogError));
                }
            };
        }

        private void ShowCatalogError()
        {
            string detail = AppLang.DescribeError(_catalogError);
            _lblStatus.Text = AppLang.T("프로그램 목록(apps.json)을 불러오지 못했습니다.", "The program list (apps.json) could not be loaded.");
            MessageBox.Show(
                Window,
                AppLang.IsEn
                    ? "The program list (apps.json) has an error, so it could not be loaded.\n\n" + detail +
                      "\n\nThe edit window opens next. Click [Open apps.json], fix and save it, then click [Reload Saved List].\n\nIf you cannot fix it, run BootBox_Setup.exe again. It restores the default list and backs up this one."
                    : "프로그램 목록(apps.json)에 오류가 있어 불러오지 못했습니다.\n\n" + detail +
                      "\n\n이어서 편집 창이 열립니다. [apps.json 메모장 열기]로 고쳐 저장한 뒤 [저장한 목록 즉시 반영]을 누르세요.\n\n고치기 어려우면 BootBox_Setup.exe를 다시 실행하세요. 기본 목록으로 되돌리고 지금 파일은 백업합니다.",
                AppLang.T("프로그램 목록 오류", "Program List Error"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
            new EditCatalogDialogController(this).ShowDialog();
        }

        public void SetSidebarCollapsed(bool collapsed)
        {
            if (_colSidebar == null || _sidebarBorder == null) return;
            if (collapsed)
            {
                if (!_sidebarCollapsed && _colSidebar.ActualWidth >= 190)
                {
                    _sidebarExpandedWidth = _colSidebar.ActualWidth;
                }
                _sidebarCollapsed = true;
                _colSidebar.MinWidth = 0;
                _colSidebar.MaxWidth = 0;
                _colSidebar.Width = new GridLength(0);
                _colSplitter.Width = new GridLength(0);
                _sidebarBorder.Visibility = Visibility.Collapsed;
                _sidebarSplitter.Visibility = Visibility.Collapsed;
                _btnExpandSidebar.Visibility = Visibility.Visible;
            }
            else
            {
                _sidebarCollapsed = false;
                _sidebarBorder.Visibility = Visibility.Visible;
                _sidebarSplitter.Visibility = Visibility.Visible;
                _colSidebar.MinWidth = 190;
                _colSidebar.MaxWidth = 380;
                _colSidebar.Width = new GridLength(_sidebarExpandedWidth, GridUnitType.Pixel);
                _colSplitter.Width = new GridLength(4);
                _btnExpandSidebar.Visibility = Visibility.Collapsed;
            }
        }

        public void SetOnlyMissingFilter(bool onlyMissing)
        {
            _onlyMissingFilter = onlyMissing;
            ApplyFilter();
        }

        private bool AreAllVisibleCardsChecked()
        {
            if (_visibleCards.Count == 0) return false;
            foreach (AppCardModel c in _visibleCards)
            {
                if (!c.IsChecked) return false;
            }
            return true;
        }

        private void SyncMasterCheckboxState()
        {
            if (_chkMasterSelect == null) return;
            _updatingMasterCheck = true;
            try
            {
                int totalVis = _visibleCards.Count;
                _chkMasterSelect.IsEnabled = !_isInstalling && totalVis > 0;
                if (totalVis == 0)
                {
                    _chkMasterSelect.IsChecked = false;
                    return;
                }

                int checkedVis = 0;
                foreach (AppCardModel c in _visibleCards)
                {
                    if (c.IsChecked) checkedVis++;
                }

                if (checkedVis == 0) _chkMasterSelect.IsChecked = false;
                else if (checkedVis == totalVis) _chkMasterSelect.IsChecked = true;
                else _chkMasterSelect.IsChecked = null; // 부분 선택 (가로줄 표시)
            }
            finally
            {
                _updatingMasterCheck = false;
            }
        }

        private void OnCancelInstallClick(object sender, RoutedEventArgs e)
        {
            if (!_isInstalling) return;

            if (!_cancelRequested)
            {
                _cancelRequested = true;
                _btnCancel.Content = AppLang.T("강제 중단", "Force Stop");
                AppendLog(">>> Safe stop scheduled: stopping after current item finishes and saving progress. (Click [Force Stop] if frozen)");
                _lblStatus.Text = AppLang.T(
                    "현재 항목 완료 후 안전 중단 대기 중... (멈춘 경우 [강제 중단] 클릭)",
                    "Waiting for current item to finish safely... (Click [Force Stop] if frozen)"
                );
                return;
            }

            if (!_forceKillRequested)
            {
                MessageBoxResult ans = MessageBox.Show(
                    Window,
                    AppLang.T(
                        "현재 실행 중인 하위 설치 프로세스를 즉시 강제 종료하시겠습니까?\n\n• 네트워크 먹통 등 응답이 멈춘 경우에만 권장합니다.\n• 미완료된 항목은 자동으로 저장되어 다음에 이어서 설치할 수 있습니다.",
                        "Force-terminate the currently running installer process immediately?\n\n• Recommended only if the installer appears frozen.\n• Remaining items are saved so you can resume later."
                    ),
                    AppLang.T("강제 중단 확인", "Confirm Force Stop"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning
                );
                if (ans == MessageBoxResult.Yes)
                {
                    _forceKillRequested = true;
                    _btnCancel.IsEnabled = false;
                    AppendLog(">>> Force-terminating active child installer process...");
                    _lblStatus.Text = AppLang.T("강제 중단 처리 중...", "Force-stopping active process...");
                    KillActiveChildProcess();
                }
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!_isInstalling) return;

            MessageBoxResult ans = MessageBox.Show(
                Window,
                AppLang.T(
                    "현재 프로그램 자동 설치가 진행 중입니다.\n남은 작업 상태를 자동 저장하고 BootBox를 종료하시겠습니까?",
                    "Installation is currently in progress.\nSave remaining items for later resume and close BootBox?"
                ),
                AppLang.T("설치 진행 중 종료 확인", "Installation In Progress"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning
            );
            if (ans != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            _closingConfirmed = true;
            _cancelRequested = true;
            _forceKillRequested = true;
            KillActiveChildProcess();
        }

        private void KillActiveChildProcess()
        {
            lock (_procLock)
            {
                if (_activeChildProcess != null)
                {
                    try
                    {
                        if (!_activeChildProcess.HasExited)
                        {
                            // winget 등이 띄운 하위 설치 프로그램까지 함께 종료
                            ProcessStartInfo psi = new ProcessStartInfo(
                                Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                                "/PID " + _activeChildProcess.Id + " /T /F"
                            );
                            psi.WorkingDirectory = Environment.SystemDirectory;
                            psi.UseShellExecute = false;
                            psi.CreateNoWindow = true;
                            using (Process killer = Process.Start(psi))
                            {
                                killer.WaitForExit(5000);
                            }
                        }
                    }
                    catch { }
                    try
                    {
                        if (!_activeChildProcess.HasExited) _activeChildProcess.Kill();
                    }
                    catch { }
                }
            }
        }

        internal void SaveSessionCheckpointToPath(string path, string startedAt, bool inProgress, IEnumerable<string> pendingIds)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && SecurityValidator.IsReparsePoint(dir)) return;
                if (File.Exists(path) && SecurityValidator.IsReparsePoint(path)) return;

                List<string> cleanIds = new List<string>();
                if (pendingIds != null)
                {
                    foreach (string id in pendingIds)
                    {
                        if (!string.IsNullOrWhiteSpace(id) && SecurityValidator.IsSafePackageId(id))
                        {
                            cleanIds.Add(id);
                        }
                    }
                }

                InstallSessionState state = new InstallSessionState
                {
                    StartedAt = startedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    InProgress = inProgress,
                    PendingIds = cleanIds.ToArray()
                };

                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(InstallSessionState));
                    ser.WriteObject(ms, state);
                    File.WriteAllBytes(path, ms.ToArray());
                }
            }
            catch { }
        }

        internal static InstallSessionState ReadSessionCheckpointFromPath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
                if (SecurityValidator.IsReparsePoint(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(InstallSessionState));
                    return (InstallSessionState)ser.ReadObject(ms);
                }
            }
            catch
            {
                return null;
            }
        }

        private void ClearSessionCheckpointFile()
        {
            try
            {
                if (File.Exists(_sessionStatePath) && !SecurityValidator.IsReparsePoint(_sessionStatePath))
                {
                    File.Delete(_sessionStatePath);
                }
            }
            catch { }
        }

        private void CheckPendingResumeSession()
        {
            _resumeCandidateIds.Clear();
            _resumeSavedTimestamp = "";
            if (_allCards.Count == 0) return; // 목록을 못 읽었을 때 저장된 이어하기 기록을 지우지 않는다

            InstallSessionState state = ReadSessionCheckpointFromPath(_sessionStatePath);
            if (state == null || state.PendingIds == null || state.PendingIds.Length == 0)
            {
                if (_resumeBanner != null) _resumeBanner.Visibility = Visibility.Collapsed;
                return;
            }

            HashSet<string> pendingSet = new HashSet<string>(state.PendingIds, StringComparer.OrdinalIgnoreCase);
            foreach (AppCardModel card in _allCards)
            {
                if (!string.IsNullOrWhiteSpace(card.Item.Id) &&
                    pendingSet.Contains(card.Item.Id) &&
                    !card.IsInstalled)
                {
                    _resumeCandidateIds.Add(card.Item.Id);
                }
            }

            if (_resumeCandidateIds.Count == 0)
            {
                ClearSessionCheckpointFile();
                if (_resumeBanner != null) _resumeBanner.Visibility = Visibility.Collapsed;
                return;
            }

            _resumeSavedTimestamp = state.StartedAt ?? "";
            UpdateResumeBannerLanguage();
            if (_resumeBanner != null) _resumeBanner.Visibility = Visibility.Visible;
        }

        private void UpdateResumeBannerLanguage()
        {
            if (_resumeBanner == null || _lblResumePrompt == null) return;
            if (_resumeCandidateIds.Count > 0)
            {
                string timePart = string.IsNullOrWhiteSpace(_resumeSavedTimestamp) ? "" : (" · " + _resumeSavedTimestamp);
                _lblResumePrompt.Text = AppLang.IsEn
                    ? string.Format("⟳  Previous session stopped with {0} unfinished item(s){1}. Choose how to proceed:", _resumeCandidateIds.Count, timePart)
                    : string.Format("⟳  이전 설치 작업 중 미완료 항목 {0}개가 남아 있습니다{1}. 원하시는 작업을 선택하세요:", _resumeCandidateIds.Count, timePart);
            }
            if (_btnResumeRun != null) _btnResumeRun.Content = AppLang.T("이어서 설치", "Resume Install");
            if (_btnResumeSelect != null) _btnResumeSelect.Content = AppLang.T("항목만 체크", "Select Only");
            if (_btnResumeDismiss != null) _btnResumeDismiss.Content = AppLang.T("무시", "Dismiss");
        }

        private void ApplyResumeCandidateSelection()
        {
            HashSet<string> set = new HashSet<string>(_resumeCandidateIds, StringComparer.OrdinalIgnoreCase);
            foreach (AppCardModel card in _allCards)
            {
                card.IsChecked = !string.IsNullOrWhiteSpace(card.Item.Id) && set.Contains(card.Item.Id);
            }
            UpdateSelectedCount();
        }

        private void UpdateToggleLogButtonLabel()
        {
            if (_btnToggleLog == null) return;
            if (_logVisible)
            {
                _btnToggleLog.Content = AppLang.T("▾   상세 로그 접기", "▾   Hide Activity Log");
            }
            else
            {
                _btnToggleLog.Content = AppLang.T("▸   상세 로그 보기", "▸   Show Activity Log");
            }
        }

        public void ToggleLanguage(bool toEnglish, bool persist)
        {
            AppLang.SetEnglish(toEnglish, persist);
            ApplyLanguageUI();
        }

        public void ApplyLanguageUI()
        {
            Window.Title = _dryRun ? "BootBox [DryRun]" : "BootBox";
            if (_btnLangMain != null) _btnLangMain.Content = AppLang.IsEn ? "🌐 English ▾" : "🌐 한국어 ▾";
            if (_btnCollapseSidebar != null) _btnCollapseSidebar.ToolTip = AppLang.T("사이드바 접기", "Collapse Sidebar");
            if (_btnExpandSidebar != null) _btnExpandSidebar.ToolTip = AppLang.T("사이드바 펼치기", "Expand Sidebar");
            if (_chkMasterSelect != null) _chkMasterSelect.ToolTip = AppLang.T("현재 목록 전체 선택 / 전체 해제", "Select / Clear all items in current view");
            if (_btnFilterOnlyMissing != null) _btnFilterOnlyMissing.ToolTip = AppLang.T("현재 PC에 아직 설치되지 않은 항목만 모아봅니다.", "Show only items not yet installed on this PC.");
            if (_lblCatHeader != null) _lblCatHeader.Text = AppLang.T("카테고리", "CATEGORIES");
            if (_lblSearchPlaceholder != null) _lblSearchPlaceholder.Text = AppLang.T("🔍  프로그램, CLI, 패키지 검색...", "🔍  Search apps, CLIs, packages...");
            if (_lblFilterCaption != null) _lblFilterCaption.Text = AppLang.T("지원 분류:", "Filter:");
            if (_lblEmptyFilterState != null) _lblEmptyFilterState.Text = AppLang.T(
                "선택한 분류 또는 검색 조건에 해당하는 항목이 없습니다.",
                "No items match the selected filter or search query."
            );
            if (_btnRefresh != null) _btnRefresh.Content = AppLang.T("↻   설치 상태 새로고침", "↻   Refresh Status");
            if (_btnInstallers != null) _btnInstallers.Content = AppLang.T("📁   installers 폴더 열기", "📁   Open installers Folder");
            if (_btnEditJson != null) _btnEditJson.Content = AppLang.T("✎   목록 편집 · winget 확인", "✎   Edit List · Check winget");
            UpdateToggleLogButtonLabel();
            if (_lblSidebarSummary != null) _lblSidebarSummary.Text = AppLang.T("설치 현황", "Installed");
            if (_lblProgressCaption != null) _lblProgressCaption.Text = AppLang.T("진행률", "Progress");
            if (!_isInstalling && _lblProgressPct != null) _lblProgressPct.Text = AppLang.T("대기 중", "Idle");
            if (_btnCancel != null)
            {
                _btnCancel.Content = (_isInstalling && _cancelRequested)
                    ? AppLang.T("강제 중단", "Force Stop")
                    : AppLang.T("중단", "Stop");
            }
            if (_btnStart != null) _btnStart.Content = AppLang.T("선택 항목 설치 시작", "Install Selected");
            UpdateResumeBannerLanguage();

            foreach (CategoryNavItem nav in _categories) nav.RefreshLabel();
            foreach (AppCardModel card in _allCards) card.RefreshLocalization();

            if (!_isInstalling)
            {
                if (_lastScanInstalled >= 0)
                {
                    int total = _allCards.Count;
                    int missing = total - _lastScanInstalled;
                    _lblStatus.Text = AppLang.IsEn
                        ? string.Format("Scan complete · {0} of {1} installed ({2} missing)", _lastScanInstalled, total, missing)
                        : string.Format("스캔 완료 · 전체 {0}개 중 {1}개 설치됨 ({2}개 미설치)", total, _lastScanInstalled, missing);
                }
                else
                {
                    _lblStatus.Text = AppLang.T(
                        "설치할 항목을 확인한 뒤 하단의 [선택 항목 설치 시작]을 클릭하세요.",
                        "Review the items to install, then click [Install Selected] below."
                    );
                }
            }

            ApplyFilter();
        }

        public void OpenInstallersFolder()
        {
            string openDir = Directory.Exists(_installersDir) ? _installersDir : _appDir;
            ProcessStartInfo psi = new ProcessStartInfo(ExplorerExe, "\"" + openDir + "\"");
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.UseShellExecute = false;
            Process.Start(psi);
        }

        public void OpenAppsJsonInNotepad(Window ownerWindow)
        {
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + _appsJsonPath + "\"");
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.UseShellExecute = false;
            Process.Start(psi);

            if (SecurityValidator.IsUnderProtectedProgramFiles(_appDir) && !Program.IsAdministrator())
            {
                MessageBox.Show(
                    ownerWindow ?? Window,
                    AppLang.T(
                        "현재 비관리자(--no-elevate) 모드로 실행 중입니다.\nProgram Files 보호 경로의 apps.json을 저장하려면 BootBox를 일반 실행(관리자 권한)한 상태에서 편집해 주세요.",
                        "BootBox is currently running without elevation (--no-elevate).\nTo save edits to apps.json under Program Files, launch BootBox normally with Administrator privileges."
                    ),
                    AppLang.T("관리자 권한 안내", "Administrator Privileges Needed"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
        }

        public bool TryReloadCatalogAndRescan(out int totalLoaded, out string errorMessage)
        {
            totalLoaded = _allCards.Count;
            errorMessage = null;
            try
            {
                List<AppItem> parsed = ReadAndValidateAppsJsonFile(_appsJsonPath);
                _allCards.Clear();
                foreach (AppItem item in parsed)
                {
                    AppCardModel card = new AppCardModel(item);
                    card.CheckChanged = UpdateSelectedCount;
                    _allCards.Add(card);
                }
                _selectedCategoryKey = "__ALL__";
                BuildCategories();
                ScanInstalledStatus();
                CheckPendingResumeSession();
                totalLoaded = _allCards.Count;
                AppendLog("Reloaded catalog (apps.json): " + totalLoaded + " items");
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = AppLang.DescribeError(ex);
                return false;
            }
        }

        private static List<AppItem> ReadAndValidateAppsJsonFile(string jsonPath)
        {
            if (!File.Exists(jsonPath))
            {
                throw new FileNotFoundException(AppLang.T("apps.json 설정 파일을 찾을 수 없습니다: ", "apps.json configuration file not found: ") + jsonPath);
            }
            SecurityValidator.EnsureNotReparsePoint(jsonPath);
            byte[] bytes = File.ReadAllBytes(jsonPath);
            int offset = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) offset = 3;

            List<AppItem> list;
            using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(List<AppItem>));
                list = (List<AppItem>)ser.ReadObject(ms);
            }
            if (list == null) list = new List<AppItem>();

            foreach (AppItem it in list)
            {
                ValidateSingleAppItemSecurity(it);
            }
            return list;
        }

        private static void ValidateSingleAppItemSecurity(AppItem it)
        {
            if (it == null) throw new InvalidOperationException(AppLang.T("빈 항목(null)이 포함되어 있습니다.", "The list contains an empty (null) item."));
            if (it.WingetIds != null)
            {
                foreach (string id in it.WingetIds)
                {
                    if (!SecurityValidator.IsSafePackageId(id))
                        throw new InvalidOperationException(AppLang.T("허용되지 않는 wingetIds 형식입니다: ", "Invalid wingetIds format: ") + id);
                }
            }
            if (!string.IsNullOrWhiteSpace(it.WingetVersion) && !SecurityValidator.IsSafePackageId(it.WingetVersion))
                throw new InvalidOperationException(AppLang.T("허용되지 않는 wingetVersion 형식입니다: ", "Invalid wingetVersion format: ") + it.WingetVersion);
            if (!SecurityValidator.IsSafeOverrideArgs(it.OverrideArgs))
                throw new InvalidOperationException(AppLang.T("허용되지 않는 overrideArgs 형식입니다: ", "Invalid overrideArgs format: ") + (it.Id ?? it.Name));
            if (!string.IsNullOrEmpty(it.VsWorkload) && !SecurityValidator.IsSafePackageId(it.VsWorkload))
                throw new InvalidOperationException(AppLang.T("허용되지 않는 vsWorkload 형식입니다: ", "Invalid vsWorkload format: ") + it.VsWorkload);
            if (!string.IsNullOrEmpty(it.FallbackNpmPackage) && !SecurityValidator.IsSafePackageId(it.FallbackNpmPackage))
                throw new InvalidOperationException(AppLang.T("허용되지 않는 fallbackNpmPackage 형식입니다: ", "Invalid fallbackNpmPackage format: ") + it.FallbackNpmPackage);
            if (it.PacmanPackages != null)
            {
                foreach (string p in it.PacmanPackages)
                    if (!SecurityValidator.IsSafePackageId(p)) throw new InvalidOperationException(AppLang.T("허용되지 않는 pacman 패키지명입니다: ", "Invalid pacman package name: ") + p);
            }
            if (it.PipPackages != null)
            {
                foreach (string p in it.PipPackages)
                    if (!SecurityValidator.IsSafePackageId(p)) throw new InvalidOperationException(AppLang.T("허용되지 않는 pip 패키지명입니다: ", "Invalid pip package name: ") + p);
            }
            if (it.Extensions != null)
            {
                foreach (string x in it.Extensions)
                    if (!SecurityValidator.IsSafePackageId(x)) throw new InvalidOperationException(AppLang.T("허용되지 않는 VS Code 확장 ID입니다: ", "Invalid VS Code extension ID: ") + x);
            }
            if (!string.IsNullOrEmpty(it.Url))
            {
                string norm;
                if (!SecurityValidator.IsSafeHttpsUrl(it.Url, out norm))
                    throw new InvalidOperationException(AppLang.T("HTTPS 공식 URL만 허용됩니다: ", "Only official HTTPS URLs are allowed: ") + it.Url);
            }
            if (!string.IsNullOrEmpty(it.FilePattern) && !SecurityValidator.IsSafeFilePattern(it.FilePattern))
            {
                throw new InvalidOperationException(AppLang.T("허용되지 않는 filePattern 형식입니다: ", "Invalid filePattern format: ") + it.FilePattern);
            }
            if (!string.IsNullOrWhiteSpace(it.DetectRegistryPattern))
            {
                Regex rx = new Regex(it.DetectRegistryPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                rx.IsMatch("BootBoxRegexSelfTestProbe");
            }
        }

        private void LoadAppsJson()
        {
            List<AppItem> list = ReadAndValidateAppsJsonFile(_appsJsonPath);
            _allCards.Clear();
            foreach (AppItem item in list)
            {
                AppCardModel card = new AppCardModel(item);
                card.CheckChanged = UpdateSelectedCount;
                _allCards.Add(card);
            }
        }

        public void SelectCategoryKey(string key)
        {
            if (string.IsNullOrEmpty(key)) key = "__ALL__";
            _selectedCategoryKey = key;
            foreach (CategoryNavItem nav in _categories)
            {
                nav.IsSelected = (nav.Key == key);
            }
            ApplyFilter();
        }

        public void ToggleCategoryGroupExpanded(string groupKey)
        {
            if (string.IsNullOrEmpty(groupKey)) return;
            bool nowCollapsed;
            if (_collapsedGroups.Contains(groupKey))
            {
                _collapsedGroups.Remove(groupKey);
                nowCollapsed = false;
            }
            else
            {
                _collapsedGroups.Add(groupKey);
                nowCollapsed = true;
            }

            foreach (CategoryNavItem nav in _categories)
            {
                if (nav.GroupKey == groupKey)
                {
                    if (nav.IsGroupHeader)
                    {
                        nav.IsExpanded = !nowCollapsed;
                    }
                    else if (nav.IsSubCategory)
                    {
                        nav.RowVisibility = nowCollapsed ? Visibility.Collapsed : Visibility.Visible;
                    }
                }
            }
        }

        private void BuildCategories()
        {
            _categories.Clear();

            List<string> groupOrder = new List<string>();
            Dictionary<string, int> groupCounts = new Dictionary<string, int>();
            Dictionary<string, string> groupEnLabels = new Dictionary<string, string>();
            Dictionary<string, List<string>> groupSubOrders = new Dictionary<string, List<string>>();
            Dictionary<string, int> subCounts = new Dictionary<string, int>();
            Dictionary<string, string> subEnLabels = new Dictionary<string, string>();

            foreach (AppCardModel card in _allCards)
            {
                string grp = card.Group;
                string cat = card.Category;

                if (!groupCounts.ContainsKey(grp))
                {
                    groupCounts[grp] = 0;
                    groupOrder.Add(grp);
                    string rawGrpEn = !string.IsNullOrWhiteSpace(card.Item.GroupEn)
                        ? card.Item.GroupEn
                        : (string.IsNullOrWhiteSpace(card.Item.Group) ? "Custom Items" : grp);
                    groupEnLabels[grp] = Regex.Replace(rawGrpEn, @"^\d+\.\s*", "");
                    groupSubOrders[grp] = new List<string>();
                }
                groupCounts[grp]++;

                string pairKey = grp + "\u001F" + cat;
                if (!subCounts.ContainsKey(pairKey))
                {
                    subCounts[pairKey] = 0;
                    groupSubOrders[grp].Add(cat);
                    string rawCatEn = !string.IsNullOrWhiteSpace(card.Item.CategoryEn) ? card.Item.CategoryEn : cat;
                    subEnLabels[pairKey] = Regex.Replace(rawCatEn, @"^\d+\.\s*", "");
                }
                subCounts[pairKey]++;
            }

            _categories.Add(new CategoryNavItem
            {
                Key = "__ALL__",
                GroupKey = "",
                IsGroupHeader = false,
                IsSubCategory = false,
                LabelKo = "전체 보기",
                LabelEn = "All Items",
                Count = _allCards.Count,
                IsSelected = (_selectedCategoryKey == "__ALL__")
            });

            bool selectionFound = (_selectedCategoryKey == "__ALL__");

            foreach (string grp in groupOrder)
            {
                string grpNavKey = "GRP::" + grp;
                bool isCollapsed = _collapsedGroups.Contains(grp);
                if (_selectedCategoryKey == grpNavKey) selectionFound = true;

                _categories.Add(new CategoryNavItem
                {
                    Key = grpNavKey,
                    GroupKey = grp,
                    IsGroupHeader = true,
                    IsSubCategory = false,
                    IsExpanded = !isCollapsed,
                    LabelKo = Regex.Replace(grp, @"^\d+\.\s*", ""),
                    LabelEn = groupEnLabels[grp],
                    Count = groupCounts[grp],
                    IsSelected = (_selectedCategoryKey == grpNavKey)
                });

                foreach (string cat in groupSubOrders[grp])
                {
                    string pairKey = grp + "\u001F" + cat;
                    string catNavKey = "CAT::" + cat;
                    if (_selectedCategoryKey == catNavKey) selectionFound = true;

                    _categories.Add(new CategoryNavItem
                    {
                        Key = catNavKey,
                        GroupKey = grp,
                        IsGroupHeader = false,
                        IsSubCategory = true,
                        RowVisibility = isCollapsed ? Visibility.Collapsed : Visibility.Visible,
                        LabelKo = Regex.Replace(cat, @"^\d+\.\s*", ""),
                        LabelEn = subEnLabels[pairKey],
                        Count = subCounts[pairKey],
                        IsSelected = (_selectedCategoryKey == catNavKey)
                    });
                }
            }

            if (!selectionFound && _categories.Count > 0)
            {
                _selectedCategoryKey = "__ALL__";
                _categories[0].IsSelected = true;
            }
        }

        private void SetSupportFilter(string filterKey)
        {
            _supportFilter = filterKey ?? "ALL";
            ApplyFilter();
        }

        private static void ApplyChipVisual(Button btn, bool active, Brush activeBg, Brush activeBorder, Brush activeFg)
        {
            if (btn == null) return;
            btn.Background = active ? activeBg : ThemeBrushes.ChipInactiveBg;
            btn.BorderBrush = active ? activeBorder : ThemeBrushes.ChipInactiveBorder;
            btn.Foreground = active ? activeFg : ThemeBrushes.ChipInactiveFg;
            btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
        }

        private void ApplyFilter()
        {
            _visibleCards.Clear();
            string q = _searchQuery.ToLowerInvariant();

            int missingInScope = 0;
            int countAll = 0;
            int countWinget = 0;
            int countManual = 0;
            int countPkgExt = 0;

            foreach (AppCardModel card in _allCards)
            {
                if (_selectedCategoryKey != "__ALL__")
                {
                    if (_selectedCategoryKey.StartsWith("GRP::", StringComparison.Ordinal))
                    {
                        if (card.Group != _selectedCategoryKey.Substring(5)) continue;
                    }
                    else if (_selectedCategoryKey.StartsWith("CAT::", StringComparison.Ordinal))
                    {
                        if (card.Category != _selectedCategoryKey.Substring(5)) continue;
                    }
                    else if (card.Category != _selectedCategoryKey)
                    {
                        continue;
                    }
                }
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = card.Name.ToLowerInvariant().Contains(q)
                        || card.Description.ToLowerInvariant().Contains(q)
                        || card.TypeBadge.ToLowerInvariant().Contains(q)
                        || card.DisplayGroup.ToLowerInvariant().Contains(q)
                        || card.DisplayCategory.ToLowerInvariant().Contains(q)
                        || (card.Item.Name ?? "").ToLowerInvariant().Contains(q);
                    if (!hit) continue;
                }

                if (!card.IsInstalled)
                {
                    missingInScope++;
                }
                if (_onlyMissingFilter && card.IsInstalled)
                {
                    continue;
                }

                countAll++;
                if (card.SupportGroup == "WINGET") countWinget++;
                else if (card.SupportGroup == "NON_WINGET") countManual++;
                else countPkgExt++;

                if (_supportFilter != "ALL" && card.SupportGroup != _supportFilter)
                {
                    continue;
                }
                _visibleCards.Add(card);
            }

            if (_btnFilterAll != null)
            {
                _btnFilterAll.Content = AppLang.IsEn
                    ? string.Format("All ({0})", countAll)
                    : string.Format("전체 ({0})", countAll);
                _btnFilterWinget.Content = AppLang.IsEn
                    ? string.Format("✓ winget ({0})", countWinget)
                    : string.Format("✓ winget 지원 ({0})", countWinget);
                _btnFilterManual.Content = AppLang.IsEn
                    ? string.Format("⚠ Non-winget · Manual ({0})", countManual)
                    : string.Format("⚠ winget 미지원 · 수동/웹 ({0})", countManual);
                _btnFilterPkgExt.Content = AppLang.IsEn
                    ? string.Format("Packages & Ext ({0})", countPkgExt)
                    : string.Format("패키지 · 확장 자동 ({0})", countPkgExt);

                ApplyChipVisual(_btnFilterAll, _supportFilter == "ALL", ThemeBrushes.ChipActiveBlueBg, ThemeBrushes.ChipActiveBlueBorder, ThemeBrushes.ChipActiveBlueFg);
                ApplyChipVisual(_btnFilterWinget, _supportFilter == "WINGET", ThemeBrushes.ChipActiveBlueBg, ThemeBrushes.ChipActiveBlueBorder, ThemeBrushes.ChipActiveBlueFg);
                ApplyChipVisual(_btnFilterManual, _supportFilter == "NON_WINGET", ThemeBrushes.ManualBadgeBg, ThemeBrushes.ManualBadgeFg, ThemeBrushes.ManualBadgeFg);
                ApplyChipVisual(_btnFilterPkgExt, _supportFilter == "PKG_EXT", ThemeBrushes.PkgBadgeBg, ThemeBrushes.PkgBadgeFg, ThemeBrushes.PkgBadgeFg);
            }

            if (_btnFilterOnlyMissing != null)
            {
                string prefix = _onlyMissingFilter ? "✓ " : "";
                _btnFilterOnlyMissing.Content = prefix + (AppLang.IsEn
                    ? string.Format("Missing Only ({0})", missingInScope)
                    : string.Format("미설치만 보기 ({0})", missingInScope));
                ApplyChipVisual(_btnFilterOnlyMissing, _onlyMissingFilter, ThemeBrushes.ChipActiveBlueBg, ThemeBrushes.ChipActiveBlueBorder, ThemeBrushes.ChipActiveBlueFg);
            }

            if (_lblEmptyFilterState != null)
            {
                if (_visibleCards.Count == 0)
                {
                    if (_onlyMissingFilter && missingInScope == 0)
                    {
                        _lblEmptyFilterState.Text = AppLang.T(
                            "현재 조건에서 미설치 항목이 없습니다 (모두 설치됨).",
                            "No missing items in this view (everything is installed)."
                        );
                    }
                    else
                    {
                        _lblEmptyFilterState.Text = AppLang.T(
                            "선택한 분류 또는 검색 조건에 해당하는 항목이 없습니다.",
                            "No items match the selected filter or search query."
                        );
                    }
                    _lblEmptyFilterState.Visibility = Visibility.Visible;
                }
                else
                {
                    _lblEmptyFilterState.Visibility = Visibility.Collapsed;
                }
            }

            UpdateSelectedCount();
        }

        private void UpdateSelectedCount()
        {
            int checkedCount = 0;
            long checkedMB = 0;
            bool sizeUnknown = false;
            foreach (AppCardModel c in _allCards)
            {
                if (!c.IsChecked) continue;
                checkedCount++;
                if (c.Item.SizeMB > 0) checkedMB += c.Item.SizeMB;
                else sizeUnknown = true;
            }
            if (_lblSelectedSize != null)
            {
                // "+" = a checked custom item has no sizeMB, so the real total is larger.
                _lblSelectedSize.Text = (AppLang.IsEn ? "Est. size: " : "예상 설치 용량: ")
                    + AppCardModel.FormatSize(checkedMB) + (sizeUnknown ? "+" : "");
            }
            if (_lblSelectedCount != null)
            {
                if (_visibleCards.Count != _allCards.Count)
                {
                    int visChecked = 0;
                    foreach (AppCardModel vc in _visibleCards)
                    {
                        if (vc.IsChecked) visChecked++;
                    }
                    _lblSelectedCount.Text = AppLang.IsEn
                        ? string.Format("Selected: {0} / {1} (View: {2} / {3})", checkedCount, _allCards.Count, visChecked, _visibleCards.Count)
                        : string.Format("선택됨: {0} / {1}개 (현재 목록 {2} / {3})", checkedCount, _allCards.Count, visChecked, _visibleCards.Count);
                }
                else
                {
                    _lblSelectedCount.Text = AppLang.IsEn
                        ? string.Format("Selected: {0} / {1}", checkedCount, _allCards.Count)
                        : string.Format("선택됨: {0} / {1}개", checkedCount, _allCards.Count);
                }
            }
            SyncMasterCheckboxState();
        }

        // 버튼 하나의 오류로 설치 중인 BootBox가 꺼지지 않게 한다
        public void OnUnexpectedError(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            AppendLog("Unexpected error: " + e.Exception);
            if (_showingError) return;
            _showingError = true;
            MessageBox.Show(
                AppLang.T("작업을 마치지 못했습니다.\n\n", "That action could not be completed.\n\n") + AppLang.DescribeError(e.Exception),
                AppLang.T("BootBox 오류", "BootBox Error"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
            _showingError = false;
        }

        private static string LogName(AppItem item)
        {
            return string.IsNullOrWhiteSpace(item.NameEn) ? item.Name : item.NameEn;
        }

        // 마지막 줄 하나에만 진행 상황을 보여 주고, 다음 줄이 오면 덮어쓴다. 빈 문자열이면 숨긴다.
        private void ShowLive(string text)
        {
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                _lblLogLive.Text = text;
                _lblLogLive.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }));
        }

        private string WriteLogFile(string message)
        {
            string line = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), message);
            try
            {
                if (!SecurityValidator.IsReparsePoint(_logsDir) && !SecurityValidator.IsReparsePoint(_currentLogFile))
                {
                    lock (_logFileLock) File.AppendAllText(_currentLogFile, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
            return line;
        }

        // 로그는 문제를 알릴 때 함께 쓰도록 언어 설정과 관계없이 영어로 남긴다
        private void AppendLog(string message)
        {
            string line = WriteLogFile(message);
            if (Window != null && Window.Dispatcher != null)
            {
                ShowLive("");
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_txtLog != null)
                    {
                        _txtLog.AppendText(line + Environment.NewLine);
                        _txtLog.ScrollToEnd();
                    }
                }));
            }
        }

        // =====================================================================
        // 환경변수 & 도구 탐색 / 설치 상태 스캔
        // =====================================================================
        private static void UpdateSessionPath()
        {
            string m = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
            string u = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            Environment.SetEnvironmentVariable("Path", m + ";" + u, EnvironmentVariableTarget.Process);
        }

        private static bool AddUserPathEntry(string rawDir)
        {
            string expanded;
            if (!SecurityValidator.IsSafePathEntry(rawDir, out expanded)) return false;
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
                : new string[] { ".exe", ".cmd" };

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
                                (candidate.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 candidate.IndexOf("\\msys64\\", StringComparison.OrdinalIgnoreCase) >= 0)) // gdb용 Python에는 pip이 없다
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

        internal static string ResolveWingetExe()
        {
            return BootBoxShared.WingetAlias.Resolve();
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
            return GetRegistryApps().ConvertAll(delegate(KeyValuePair<string, string> app) { return app.Key; });
        }

        // 설치된 프로그램의 이름과 설치 폴더(없으면 빈 문자열)
        private static List<KeyValuePair<string, string>> GetRegistryApps()
        {
            List<KeyValuePair<string, string>> result = new List<KeyValuePair<string, string>>();
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            string[] subPaths = new string[]
            {
                "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                // 스토어 형식(MSIX) 앱. 예: Unity Hub 4
                "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\Repository\\Packages"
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
                                            if (!string.IsNullOrWhiteSpace(s)) result.Add(new KeyValuePair<string, string>(s, (appKey.GetValue("InstallLocation") ?? appKey.GetValue("PackageRootFolder") ?? "").ToString()));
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

        private static string ResolveVsWhereExe()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (string.IsNullOrWhiteSpace(pf86)) pf86 = Environment.ExpandEnvironmentVariables("%ProgramFiles(x86)%");
            string p = Path.Combine(pf86, "Microsoft Visual Studio\\Installer\\vswhere.exe");
            return File.Exists(p) ? p : null;
        }

        private static string ResolveVsSetupExe()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (string.IsNullOrWhiteSpace(pf86)) pf86 = Environment.ExpandEnvironmentVariables("%ProgramFiles(x86)%");
            string p = Path.Combine(pf86, "Microsoft Visual Studio\\Installer\\setup.exe");
            return File.Exists(p) ? p : null;
        }

        private static string QueryVsWhereInstallationPath(string requiredWorkload)
        {
            string vsWhere = ResolveVsWhereExe();
            if (vsWhere == null) return null;
            if (!string.IsNullOrWhiteSpace(requiredWorkload) && !SecurityValidator.IsSafePackageId(requiredWorkload))
            {
                return null;
            }

            try
            {
                StringBuilder args = new StringBuilder();
                args.Append("-products Microsoft.VisualStudio.Product.Community Microsoft.VisualStudio.Product.Professional Microsoft.VisualStudio.Product.Enterprise ");
                if (!string.IsNullOrWhiteSpace(requiredWorkload))
                {
                    args.Append("-requires ").Append(requiredWorkload).Append(' ');
                }
                args.Append("-latest -property installationPath");

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = vsWhere;
                psi.Arguments = args.ToString();
                psi.WorkingDirectory = Environment.SystemDirectory;
                psi.UseShellExecute = false;
                psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return null;
                    string output = proc.StandardOutput.ReadToEnd();
                    if (!proc.WaitForExit(5000))
                    {
                        try { proc.Kill(); } catch { }
                        return null;
                    }
                    string trimmed = (output ?? "").Trim();
                    if (trimmed.Length == 0) return null;
                    string[] lines = trimmed.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    string candidate = lines[lines.Length - 1].Trim();
                    return Directory.Exists(candidate) ? candidate : null;
                }
            }
            catch
            {
                return null;
            }
        }

        internal static bool PathExistsWithWildcard(string rawPath)
        {
            return FindPathWithWildcard(rawPath) != null;
        }

        private static string FindPathWithWildcard(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return null;
            string exp = Environment.ExpandEnvironmentVariables(rawPath);
            if (exp.IndexOf('*') < 0 && exp.IndexOf('?') < 0)
            {
                return File.Exists(exp) || Directory.Exists(exp) ? exp : null;
            }

            try
            {
                string root = Path.GetPathRoot(exp);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
                string rest = exp.Substring(root.Length).Trim('\\');
                if (rest.Length == 0) return root;
                string[] segments = rest.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                List<string> currentDirs = new List<string> { root };

                for (int i = 0; i < segments.Length; i++)
                {
                    string seg = segments[i];
                    bool isLast = (i == segments.Length - 1);
                    bool hasWild = (seg.IndexOf('*') >= 0 || seg.IndexOf('?') >= 0);
                    List<string> nextDirs = new List<string>();

                    foreach (string dir in currentDirs)
                    {
                        if (!Directory.Exists(dir)) continue;
                        if (isLast)
                        {
                            if (hasWild)
                            {
                                string[] found = Directory.GetFileSystemEntries(dir, seg);
                                if (found.Length > 0) return found[0];
                            }
                            else
                            {
                                string candidate = Path.Combine(dir, seg);
                                if (File.Exists(candidate) || Directory.Exists(candidate))
                                    return candidate;
                            }
                        }
                        else
                        {
                            if (hasWild)
                            {
                                foreach (string matchDir in Directory.GetDirectories(dir, seg))
                                    nextDirs.Add(matchDir);
                            }
                            else
                            {
                                string sub = Path.Combine(dir, seg);
                                if (Directory.Exists(sub)) nextDirs.Add(sub);
                            }
                        }
                    }
                    if (isLast) return null;
                    if (nextDirs.Count == 0) return null;
                    currentDirs = nextDirs;
                }
            }
            catch { }
            return null;
        }

        // 설치가 끝난 항목의 폴더. 알아낼 수 없으면 null
        private static string FindInstallFolder(AppItem item)
        {
            if (!string.IsNullOrWhiteSpace(item.VsWorkload)) return QueryVsWhereInstallationPath(item.VsWorkload);
            if (item.DetectVscodeExtensions != null && item.DetectVscodeExtensions.Length > 0)
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vscode\\extensions");
            }
            if (item.DetectPipPackages != null && item.DetectPipPackages.Length > 0)
            {
                string py = ResolvePythonExe();
                return py == null ? null : Path.Combine(Path.GetDirectoryName(py), "Lib\\site-packages");
            }

            string found = null;
            foreach (string raw in item.DetectPaths ?? new string[0]) found = found ?? FindPathWithWildcard(raw);
            foreach (string cmd in item.DetectCommands ?? new string[0]) found = found ?? FindCommandInPath(cmd);
            if (found != null) return File.Exists(found) ? Path.GetDirectoryName(found) : found;

            if (string.IsNullOrWhiteSpace(item.DetectRegistryPattern)) return null;
            foreach (KeyValuePair<string, string> app in GetRegistryApps())
            {
                if (!string.IsNullOrWhiteSpace(app.Value) &&
                    Regex.IsMatch(app.Key, item.DetectRegistryPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
                {
                    return app.Value.Trim('"', ' ');
                }
            }
            return null;
        }

        private static bool IsItemInstalled(
            AppItem item,
            List<string> regNames,
            HashSet<string> pipNames,
            List<string> vscodeExts,
            Dictionary<string, bool> vsWorkloadCache)
        {
            if (!string.IsNullOrWhiteSpace(item.VsWorkload))
            {
                bool hasWorkload;
                if (!vsWorkloadCache.TryGetValue(item.VsWorkload, out hasWorkload))
                {
                    hasWorkload = !string.IsNullOrWhiteSpace(QueryVsWhereInstallationPath(item.VsWorkload));
                    vsWorkloadCache[item.VsWorkload] = hasWorkload;
                }
                return hasWorkload;
            }

            bool anyFound = false, anyMissing = false;
            foreach (string raw in item.DetectPaths ?? new string[0])
            {
                if (PathExistsWithWildcard(raw)) anyFound = true;
                else anyMissing = true;
            }
            foreach (string cmd in item.DetectCommands ?? new string[0])
            {
                if (FindCommandInPath(cmd) != null) anyFound = true;
                else anyMissing = true;
            }
            if (!string.IsNullOrWhiteSpace(item.DetectRegistryPattern))
            {
                bool matched = false;
                try
                {
                    Regex rx = new Regex(item.DetectRegistryPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                    matched = regNames.Exists(delegate(string r) { return rx.IsMatch(r); });
                }
                catch { }
                if (matched) anyFound = true;
                else anyMissing = true;
            }
            if (anyFound && !(item.DetectAll && anyMissing)) return true;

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
            UpdateSessionPath();
            List<string> regNames = GetRegistryDisplayNames();
            HashSet<string> pipNames = GetInstalledPipPackages();
            List<string> vscodeExts = GetInstalledVscodeExtDirs();
            Dictionary<string, bool> vsWorkloadCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            int installedCount = 0;
            foreach (AppCardModel card in _allCards)
            {
                bool installed = IsItemInstalled(card.Item, regNames, pipNames, vscodeExts, vsWorkloadCache);
                if (installed)
                {
                    card.SetInstalledStatus("설치됨", "Installed");
                    installedCount++;
                }
                else
                {
                    card.SetMissingStatus("미설치", "Not Installed");
                }
            }

            _lastScanInstalled = installedCount;
            int total = _allCards.Count;
            int missing = total - installedCount;
            _lblStatus.Text = AppLang.IsEn
                ? string.Format("Scan complete · {0} of {1} installed ({2} missing)", installedCount, total, missing)
                : string.Format("스캔 완료 · 전체 {0}개 중 {1}개 설치됨 ({2}개 미설치)", total, installedCount, missing);
            _lblSidebarSummary.Text = AppLang.T("설치 현황", "Installed");
            _lblSidebarDetail.Text = string.Format("{0} / {1}", installedCount, total);
            _sidebarMiniBar.Maximum = Math.Max(1, total);
            _sidebarMiniBar.Value = installedCount;
            ApplyFilter();
            AppendLog(string.Format("Status scan complete (Installed: {0} / Missing: {1})", installedCount, missing));
            return installedCount;
        }

        // =====================================================================
        // 백그라운드 설치 실행 엔진
        // =====================================================================
        private static readonly Regex SpinnerLineRx = new Regex(@"^[-\\|/]+$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        private void AppendProcessOutput(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length > 1 && !SpinnerLineRx.IsMatch(trimmed))
            {
                RecordOutput(trimmed);
                ShowLive("  " + trimmed);
            }
        }

        // 도구가 내보낸 원문은 로그 파일에만 남긴다
        private void RecordOutput(string line)
        {
            WriteLogFile("  " + line);
            lock (_recentOutput)
            {
                _recentOutput.Enqueue(line);
                if (_recentOutput.Count > 5) _recentOutput.Dequeue();
            }
        }

        // 창 없는 콘솔에서 실행하며 진행 상황을 한 줄로 보여 준다. 콘솔이 없는 프로그램이면 경과 시간만 표시한다.
        private int RunWithProgress(string filePath, string arguments, string phase, string name)
        {
            if (_dryRun) return RunExternalProcess(filePath, arguments);

            ProcessStartInfo psi = new ProcessStartInfo(filePath, arguments);
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.UseShellExecute = false;
            psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
            psi.CreateNoWindow = true;

            using (Process proc = new Process())
            using (BootBoxShared.HiddenConsole console = new BootBoxShared.HiddenConsole())
            {
                proc.StartInfo = psi;
                lock (_procLock)
                {
                    if (_forceKillRequested) return -1;
                    _activeChildProcess = proc;
                    proc.Start();
                }

                try
                {
                    BootBoxShared.ProgressSummary summary = new BootBoxShared.ProgressSummary();
                    summary.Phase = phase;
                    Stopwatch elapsed = Stopwatch.StartNew();
                    string shown = null;
                    bool exited;
                    do
                    {
                        exited = proc.WaitForExit(250); // 끝난 뒤 한 번 더 읽어 마지막 줄을 놓치지 않는다
                        List<string> finished = new List<string>();
                        string current = console.Read(proc.Id, finished);
                        string before = summary.Phase;
                        foreach (string line in finished)
                        {
                            if (summary.Finish(line) && line.Length > 1 && !SpinnerLineRx.IsMatch(line)) RecordOutput(line);
                        }
                        if (current != null) summary.Update(current);
                        if (summary.Phase != before) elapsed.Restart();

                        string live = string.Format("  {0} {1}{2}  [{3:00}:{4:00}]", summary.Phase, name,
                            summary.Progress.Length > 0 ? ": " + summary.Progress : "...", (int)elapsed.Elapsed.TotalMinutes, elapsed.Elapsed.Seconds);
                        if (live != shown) ShowLive(live);
                        shown = live;
                    } while (!exited);
                    return _forceKillRequested ? -1 : proc.ExitCode;
                }
                finally
                {
                    lock (_procLock) _activeChildProcess = null;
                }
            }
        }

        // 일반 프로그램도 바꿀 수 있는 폴더의 도구(pip, npm, code, MSYS2, git)는 관리자 권한 없이 실행한다
        private int RunAsStandardUser(string filePath, string arguments)
        {
            if (_dryRun || !Program.IsAdministrator())
            {
                return RunExternalProcess(filePath, arguments);
            }

            BootBoxShared.StandardUserProcess proc;
            lock (_procLock)
            {
                if (_forceKillRequested)
                {
                    return -1;
                }
                proc = BootBoxShared.StandardUserProcess.Start(filePath, arguments, AppendProcessOutput);
                _activeChildProcess = proc.Process;
            }
            try
            {
                int code = proc.WaitForExit();
                return _forceKillRequested ? -1 : code;
            }
            finally
            {
                lock (_procLock)
                {
                    _activeChildProcess = null;
                    proc.Dispose();
                }
            }
        }

        // 이름만 쓰면 현재 폴더의 가짜 파일이 관리자 권한으로 실행될 수 있어 전체 경로를 쓴다
        private static string ExplorerExe
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); }
        }

        private static string CmdExe
        {
            get { return Path.Combine(Environment.SystemDirectory, "cmd.exe"); }
        }

        private int RunExternalProcess(string filePath, string arguments)
        {
            if (_dryRun)
            {
                AppendLog(string.Format("[DryRun] Simulated run: \"{0}\" {1}", filePath, arguments));
                Thread.Sleep(120);
                return 0;
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = filePath;
            psi.Arguments = arguments;
            // 관리자 전용 쓰기 경로(System32)를 작업 폴더로 고정하고 현재 폴더 실행 탐색을 비활성화해 바이너리/DLL 하이재킹 차단
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.UseShellExecute = false;
            psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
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
                        AppendProcessOutput(e.Data);
                    }
                };
                proc.OutputDataReceived += handler;
                proc.ErrorDataReceived += handler;

                lock (_procLock)
                {
                    if (_forceKillRequested)
                    {
                        return -1;
                    }
                    _activeChildProcess = proc;
                    proc.Start();
                }

                try
                {
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    proc.WaitForExit();
                    return _forceKillRequested ? -1 : proc.ExitCode;
                }
                finally
                {
                    lock (_procLock)
                    {
                        if (object.ReferenceEquals(_activeChildProcess, proc))
                        {
                            _activeChildProcess = null;
                        }
                    }
                }
            }
        }

        private StepResult RunWingetPackage(string wingetExe, string packageId, string version, string overrideArgs)
        {
            if (!SecurityValidator.IsSafePackageId(packageId) ||
                (!string.IsNullOrWhiteSpace(version) && !SecurityValidator.IsSafePackageId(version)))
            {
                AppendLog("Blocked: invalid winget package ID format: " + packageId);
                return new StepResult(false, "보안 차단", "Blocked");
            }
            if (!SecurityValidator.IsSafeOverrideArgs(overrideArgs))
            {
                AppendLog("Blocked: invalid override argument format.");
                return new StepResult(false, "보안 차단", "Blocked");
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("install --exact --id \"{0}\" --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity", packageId);
            if (!string.IsNullOrWhiteSpace(version))
            {
                sb.AppendFormat(" --version \"{0}\"", version);
            }
            if (!string.IsNullOrWhiteSpace(overrideArgs))
            {
                sb.AppendFormat(" --override \"{0}\"", overrideArgs);
            }
            else
            {
                sb.Append(" --silent");
            }

            wingetExe = ResolveWingetExe() ?? wingetExe; // 설치 도중 앱 설치 관리자가 업데이트되면 경로가 바뀐다
            AppendLog("Running winget install: " + packageId);
            int code = RunWithProgress(wingetExe, sb.ToString(), "Preparing", packageId);
            if (code == unchecked((int)0x8A15007D)) // ADMIN_CONTEXT_ACTION_PROHIBITED
            {
                // 관리자 권한의 winget은 uv, Ninja 같은 단독 실행 파일을 모든 사용자용(Program Files)으로만 설치한다
                AppendLog("  -> winget cannot install this package for one user as administrator; installing for all users instead...");
                code = RunWithProgress(wingetExe, sb.ToString() + " --scope machine", "Preparing", packageId);
            }
            StepResult result = InterpretWingetExit(code);
            if (code != 0) AppendLog(string.Format("  -> {0}: {1} (winget exit code {2})", packageId, result.StatusText, code));
            return result;
        }

        private static StepResult InterpretWingetExit(int code)
        {
            switch (code)
            {
                case 0:
                    return new StepResult(true, "설치 완료", "Installed");
                case 3010:
                case 1641:
                case unchecked((int)0x8A150109): // INSTALL_REBOOT_REQUIRED_TO_FINISH (예전 winget만 오류로 돌려준다)
                case unchecked((int)0x8A15010B): // INSTALL_REBOOT_INITIATED
                    return new StepResult(true, "완료(재부팅 권장)", "Done, reboot");
                case unchecked((int)0x8A15002B): // UPDATE_NOT_APPLICABLE
                case unchecked((int)0x8A150061): // PACKAGE_ALREADY_INSTALLED
                case unchecked((int)0x8A15010D): // INSTALL_ALREADY_INSTALLED
                    return new StepResult(true, "이미 설치됨", "Up to date");
                case unchecked((int)0x8A15010A): // INSTALL_REBOOT_REQUIRED_FOR_INSTALL
                    return new StepResult(false, "재부팅 후 재시도", "Restart first");
                default:
                    return new StepResult(false, string.Format("실패({0})", code), string.Format("Failed({0})", code));
            }
        }

        private StepResult InstallSingleItem(AppItem item, string wingetExe)
        {
            string type = item.Type ?? "";
            UpdateSessionPath();

            if (type == "winget")
            {
                if (!string.IsNullOrWhiteSpace(item.VsWorkload))
                {
                    if (!SecurityValidator.IsSafePackageId(item.VsWorkload))
                    {
                        AppendLog("Blocked: invalid Visual Studio workload ID: " + item.VsWorkload);
                        return new StepResult(false, "보안 차단", "Blocked");
                    }

                    if (!_dryRun)
                    {
                        string withWorkload = QueryVsWhereInstallationPath(item.VsWorkload);
                        if (!string.IsNullOrWhiteSpace(withWorkload))
                        {
                            AppendLog("  -> Visual Studio workload is already installed: " + item.VsWorkload);
                            return new StepResult(true, "이미 설치됨", "Up to date");
                        }

                        string existingVsPath = QueryVsWhereInstallationPath(null);
                        string vsSetup = ResolveVsSetupExe();
                        if (!string.IsNullOrWhiteSpace(existingVsPath) &&
                            existingVsPath.IndexOf('"') < 0 &&
                            !SecurityValidator.IsReparsePoint(existingVsPath) &&
                            vsSetup != null)
                        {
                            AppendLog("Existing Visual Studio detected; modifying installation to add workload: " + item.VsWorkload);
                            AppendLog("Note: Visual Studio Installer progress window may appear.");
                            string modArgs = string.Format(
                                "modify --installPath \"{0}\" --add {1} --includeRecommended --passive --norestart",
                                existingVsPath.TrimEnd('\\'),
                                item.VsWorkload
                            );
                            int modCode = RunWithProgress(vsSetup, modArgs, "Installing", item.VsWorkload);
                            if (_forceKillRequested)
                            {
                                return new StepResult(false, "강제 중단됨", "Force Stopped");
                            }
                            if (modCode == 0)
                            {
                                return new StepResult(true, "설치 완료", "Installed");
                            }
                            if (modCode == 3010 || modCode == 1641)
                            {
                                return new StepResult(true, "완료(재부팅 권장)", "Done, reboot");
                            }
                            AppendLog(string.Format("  -> Visual Studio modify exit code: {0} ({1})", modCode, item.VsWorkload));
                            if (modCode == 8006) // Visual Studio가 켜져 있음
                            {
                                AppendLog("  -> Visual Studio is open. Save your work, close it, then install this item again.");
                                return new StepResult(false, "VS 실행 중", "VS is open");
                            }
                            return new StepResult(false, string.Format("실패({0})", modCode), string.Format("Failed({0})", modCode));
                        }
                    }
                }

                if (wingetExe == null && !_dryRun)
                {
                    AppendLog("Error: winget.exe was not found.");
                    return new StepResult(false, "winget 없음", "No winget");
                }
                if (!string.IsNullOrWhiteSpace(item.OverrideArgs))
                {
                    AppendLog("Note: a separate installer window may appear.");
                }

                bool allOk = true;
                StepResult last = new StepResult(true, "설치 완료", "Installed");
                if (item.WingetIds != null)
                {
                    foreach (string pkgId in item.WingetIds)
                    {
                        if (_forceKillRequested)
                        {
                            return new StepResult(false, "강제 중단됨", "Force Stopped");
                        }
                        StepResult res = RunWingetPackage(wingetExe, pkgId, item.WingetVersion, item.OverrideArgs);
                        if (last.Success) last = res; // 실패가 있으면 첫 번째 실패 이유를 보여 준다
                        if (!res.Success) allOk = false;
                    }
                }

                if (_forceKillRequested)
                {
                    return new StepResult(false, "강제 중단됨", "Force Stopped");
                }

                if (!allOk)
                {
                    if (!string.IsNullOrWhiteSpace(item.FallbackNpmPackage))
                    {
                        if (!SecurityValidator.IsSafePackageId(item.FallbackNpmPackage))
                        {
                            AppendLog("Blocked: invalid npm package name: " + item.FallbackNpmPackage);
                        }
                        else
                        {
                            string npm = ResolveNpmCmd();
                            if (npm != null)
                            {
                                AppendLog("Trying a global npm package instead: " + item.FallbackNpmPackage);
                                int nc = RunAsStandardUser(CmdExe, string.Format("/d /c \"\"{0}\" install -g {1}\"", npm, item.FallbackNpmPackage));
                                if (nc == 0) { allOk = true; last = new StepResult(true, "설치 완료", "Installed"); }
                            }
                        }
                    }
                }

                if (allOk && !_dryRun && string.Equals(item.Id, "python312", StringComparison.OrdinalIgnoreCase))
                {
                    string pyExe = ResolvePythonExe();
                    if (pyExe != null)
                    {
                        string pyDir = Path.GetDirectoryName(pyExe);
                        string scriptsDir = Path.Combine(pyDir, "Scripts");
                        if (AddUserPathEntry(pyDir))
                        {
                            AppendLog("Added Python to PATH: " + pyDir);
                        }
                        if (Directory.Exists(scriptsDir) && AddUserPathEntry(scriptsDir))
                        {
                            AppendLog("Added Python Scripts to PATH: " + scriptsDir);
                        }
                    }
                }

                if (allOk && !_dryRun && string.Equals(item.Id, "git-lfs", StringComparison.OrdinalIgnoreCase))
                {
                    string gitExe = FindCommandInPath("git.exe");
                    if (gitExe != null)
                    {
                        AppendLog("Activating global Git LFS hooks (git lfs install)...");
                        RunAsStandardUser(gitExe, "lfs install");
                    }
                }

                if (allOk && item.PostPathAdd != null && !_dryRun)
                {
                    foreach (string dir in item.PostPathAdd)
                    {
                        if (AddUserPathEntry(dir))
                        {
                            AppendLog("Added to user PATH: " + Environment.ExpandEnvironmentVariables(dir));
                        }
                    }
                }

                UpdateSessionPath();
                return new StepResult(allOk, last.StatusKo, last.StatusText);
            }

            if (type == "msys2-toolchain")
            {
                string msysBash = @"C:\msys64\usr\bin\bash.exe";
                bool freshMsysInstall = !File.Exists(msysBash);
                if (freshMsysInstall)
                {
                    if (wingetExe == null && !_dryRun) return new StepResult(false, "winget 없음", "No winget");
                    StepResult r = RunWingetPackage(wingetExe, "MSYS2.MSYS2", null, null);
                    if (!r.Success && !File.Exists(msysBash)) return r;
                    AppendLog("Running first-time MSYS2 initialization...");
                    RunAsStandardUser(msysBash, "-lc \"exit\"");
                }
                else
                {
                    AppendLog("MSYS2 is already installed (C:\\msys64).");
                }

                List<string> validPacman = new List<string>();
                if (item.PacmanPackages != null)
                {
                    foreach (string p in item.PacmanPackages)
                    {
                        if (!SecurityValidator.IsSafePackageId(p))
                        {
                            AppendLog("Blocked: invalid pacman package name: " + p);
                            return new StepResult(false, "보안 차단", "Blocked");
                        }
                        validPacman.Add(p);
                    }
                }
                if (_forceKillRequested)
                {
                    return new StepResult(false, "강제 중단됨", "Force Stopped");
                }

                string pkgs = string.Join(" ", validPacman.ToArray());
                AppendLog("Installing the C/C++ toolchain with MSYS2 pacman: " + pkgs);
                // 강제 중단된 pacman이 남긴 잠금 파일이 있으면 다시 설치할 수 없다
                string unlock = Process.GetProcessesByName("pacman").Length == 0 ? "rm -f /var/lib/pacman/db.lck; " : "";
                // pacman은 Windows 언어를 따르므로 영어로 고정한다
                int pc = RunAsStandardUser(msysBash, "-lc \"" + unlock + "LC_ALL=C.UTF-8 pacman -Sy --noconfirm --needed " + pkgs + "\"");
                if (pc != 0) return new StepResult(false, string.Format("pacman 오류({0})", pc), string.Format("pacman error({0})", pc));

                if (item.PostPathAdd != null && !_dryRun)
                {
                    foreach (string dir in item.PostPathAdd)
                    {
                        if (AddUserPathEntry(dir))
                        {
                            AppendLog("Added to user PATH: " + Environment.ExpandEnvironmentVariables(dir));
                        }
                    }
                }
                return new StepResult(true, "설치 완료", "Installed");
            }

            if (type == "pip")
            {
                string py = ResolvePythonExe();
                if (py == null && !_dryRun)
                {
                    AppendLog("Error: Python is not installed. Also select 'Python 3.12'.");
                    return new StepResult(false, "Python 필요", "Needs Python");
                }

                List<string> validPip = new List<string>();
                if (item.PipPackages != null)
                {
                    foreach (string p in item.PipPackages)
                    {
                        if (!SecurityValidator.IsSafePackageId(p))
                        {
                            AppendLog("Blocked: invalid pip package name: " + p);
                            return new StepResult(false, "보안 차단", "Blocked");
                        }
                        validPip.Add(p);
                    }
                }
                string pkgs = string.Join(" ", validPip.ToArray());
                AppendLog("Installing pip packages: " + pkgs);
                int code = RunAsStandardUser(py ?? "python.exe", "-m pip install --upgrade pip " + pkgs);
                return code == 0 ? new StepResult(true, "설치 완료", "Installed") : new StepResult(false, string.Format("실패({0})", code), string.Format("Failed({0})", code));
            }

            if (type == "vscode-ext")
            {
                string codeCmd = ResolveCodeCmd();
                if (codeCmd == null && !_dryRun)
                {
                    AppendLog("Error: VS Code is not installed. Also select 'Visual Studio Code'.");
                    return new StepResult(false, "VS Code 필요", "Needs VS Code");
                }

                int failed = 0;
                if (item.Extensions != null)
                {
                    foreach (string ext in item.Extensions)
                    {
                        if (_forceKillRequested)
                        {
                            return new StepResult(false, "강제 중단됨", "Force Stopped");
                        }
                        if (!SecurityValidator.IsSafePackageId(ext))
                        {
                            AppendLog("Blocked: invalid VS Code extension ID: " + ext);
                            failed++;
                            continue;
                        }
                        AppendLog("Installing VS Code extension: " + ext);
                        int ec = RunAsStandardUser(CmdExe, string.Format("/d /c \"\"{0}\" --install-extension {1} --force\"", codeCmd ?? "code.cmd", ext));
                        if (ec != 0) failed++;
                    }
                }
                return failed == 0
                    ? new StepResult(true, "설치 완료", "Installed")
                    : new StepResult(false, string.Format("일부 실패({0})", failed), string.Format("Partly failed({0})", failed));
            }

            if (type == "local-or-url")
            {
                string pattern = string.IsNullOrWhiteSpace(item.FilePattern) ? "*" : item.FilePattern;
                if (!SecurityValidator.IsSafeFilePattern(pattern))
                {
                    AppendLog("Blocked: invalid filePattern format: " + pattern);
                    return new StepResult(false, "보안 차단", "Blocked");
                }

                if (Directory.Exists(_installersDir) && SecurityValidator.IsReparsePoint(_installersDir))
                {
                    AppendLog("Blocked: the installers folder is a symbolic link or junction (ReparsePoint).");
                    return new StepResult(false, "보안 차단", "Blocked");
                }

                string[] files = Directory.Exists(_installersDir)
                    ? Directory.GetFiles(_installersDir, pattern)
                    : new string[0];

                if (files.Length > 0)
                {
                    Array.Sort(files);
                    string target = Path.GetFullPath(files[files.Length - 1]);
                    string installersRoot = Path.GetFullPath(_installersDir).TrimEnd('\\') + "\\";
                    if (!target.StartsWith(installersRoot, StringComparison.OrdinalIgnoreCase) ||
                        SecurityValidator.IsReparsePoint(target))
                    {
                        AppendLog("Blocked: files outside the installers folder and symbolic links cannot be run.");
                        return new StepResult(false, "보안 차단", "Blocked");
                    }

                    string ext = Path.GetExtension(target).ToLowerInvariant();
                    AppendLog("Found local installer: " + Path.GetFileName(target));
                    if (!_dryRun)
                    {
                        if (ext == ".exe" || ext == ".msi")
                        // 서명을 보여 주고 실행할 때까지 다른 프로그램이 파일을 바꾸지 못하게 잡아 둔다
                        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            bool signedOk;
                            string signerInfo, signerInfoEn;
                            AuthenticodeVerifier.InspectFile(target, out signedOk, out signerInfo, out signerInfoEn);
                            string sha256Hex = SecurityValidator.ComputeFileSha256Hex(target);
                            AppendLog("  -> Signature: " + signerInfoEn);
                            AppendLog("  -> SHA-256: " + sha256Hex);

                            MessageBoxResult confirm = MessageBoxResult.No;
                            Window.Dispatcher.Invoke(new Action(delegate
                            {
                                string prompt = AppLang.IsEn
                                    ? string.Format(
                                        "Run local installer from the installers folder?\n\n" +
                                        "• Item: {0}\n" +
                                        "• File: {1}\n" +
                                        "• Path: {2}\n" +
                                        "• Signature: {3}\n" +
                                        "• SHA-256: {4}",
                                        item.NameEn ?? item.Name,
                                        Path.GetFileName(target),
                                        target,
                                        signerInfo,
                                        sha256Hex
                                    )
                                    : string.Format(
                                        "installers 폴더의 로컬 설치 파일을 실행하시겠습니까?\n\n" +
                                        "• 항목: {0}\n" +
                                        "• 파일명: {1}\n" +
                                        "• 경로: {2}\n" +
                                        "• 디지털 서명: {3}\n" +
                                        "• SHA-256: {4}",
                                        item.Name,
                                        Path.GetFileName(target),
                                        target,
                                        signerInfo,
                                        sha256Hex
                                    );
                                confirm = MessageBox.Show(
                                    Window,
                                    prompt,
                                    AppLang.T("로컬 설치 파일 실행 확인", "Confirm Local Installer Execution"),
                                    MessageBoxButton.YesNo,
                                    signedOk ? MessageBoxImage.Question : MessageBoxImage.Warning,
                                    signedOk ? MessageBoxResult.Yes : MessageBoxResult.No
                                );
                            }));

                            if (confirm != MessageBoxResult.Yes)
                            {
                                AppendLog("You canceled running the local installer: " + Path.GetFileName(target));
                                return new StepResult(false, "실행 취소됨", "Canceled");
                            }

                            try
                            {
                                ProcessStartInfo runLocal = new ProcessStartInfo();
                                runLocal.FileName = target;
                                runLocal.WorkingDirectory = Environment.SystemDirectory;
                                runLocal.UseShellExecute = true;
                                if (Program.IsAdministrator())
                                {
                                    // 파일 연결은 일반 프로그램도 바꿀 수 있으므로 관리자 권한일 때는 거치지 않는다
                                    runLocal.UseShellExecute = false;
                                    if (ext == ".msi")
                                    {
                                        runLocal.FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                                        runLocal.Arguments = "/i \"" + target + "\"";
                                    }
                                }
                                Process started = Process.Start(runLocal);
                                if (ext == ".msi" && started != null)
                                {
                                    // msiexec는 시작한 뒤에 파일을 읽으므로 끝날 때까지 잡아 둔다
                                    FileStream held = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read);
                                    started.Exited += delegate { held.Dispose(); };
                                    started.EnableRaisingEvents = true;
                                }
                            }
                            catch (Exception ex)
                            {
                                if (AppLang.IsUacCancelled(ex))
                                {
                                    AppendLog("UAC approval was canceled; the local installer was not run: " + Path.GetFileName(target));
                                    return new StepResult(false, "실행 취소됨", "Canceled");
                                }
                                AppendLog("Failed to run local installer: " + AppLang.DescribeError(ex, true));
                                return new StepResult(false, "실행 오류", "Launch Error");
                            }
                        }
                        else
                        {
                            ProcessStartInfo selPsi = new ProcessStartInfo(ExplorerExe, "/select,\"" + target + "\"");
                            selPsi.WorkingDirectory = Environment.SystemDirectory;
                            selPsi.UseShellExecute = false;
                            Process.Start(selPsi);
                        }
                    }
                    return new StepResult(true, "실행됨", "Launched") { NeedsManualSetup = true };
                }
                else
                {
                    string safeUrl;
                    if (!SecurityValidator.IsSafeHttpsUrl(item.Url, out safeUrl))
                    {
                        AppendLog("Blocked: only official HTTPS addresses can be opened: " + (item.Url ?? ""));
                        return new StepResult(false, "보안 차단", "Blocked");
                    }
                    AppendLog("Opening the official download page (HTTPS): " + safeUrl);
                    if (!_dryRun)
                    {
                        BootBoxShared.StandardUserProcess.OpenUri(safeUrl, Program.IsAdministrator());
                    }
                    return new StepResult(true, "페이지 열림", "Page opened") { NeedsManualSetup = true };
                }
            }

            return new StepResult(false, "알 수 없는 유형", "Unknown type");
        }

        private void OnStartInstallClick(object sender, RoutedEventArgs e)
        {
            if (_isInstalling) return;

            List<AppCardModel> targets = new List<AppCardModel>();
            foreach (AppCardModel card in _allCards)
            {
                if (card.IsChecked) targets.Add(card);
            }

            if (targets.Count == 0)
            {
                MessageBox.Show(
                    Window,
                    AppLang.T("설치할 프로그램을 하나 이상 체크해 주세요.", "Please select at least one item to install."),
                    AppLang.T("선택 항목 없음", "No Items Selected"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            // 수동/웹 설치 항목은 이미 설치돼 있어도 파일·웹페이지가 다시 열리므로 항목별로 확인받는다.
            // 카드 상태는 페이지만 열어도 '완료'가 되므로 실제 설치 여부를 다시 검사한다.
            List<string> regNames = GetRegistryDisplayNames();
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                AppCardModel card = targets[i];
                if (card.Item.Type != "local-or-url" ||
                    !IsItemInstalled(card.Item, regNames, new HashSet<string>(), new List<string>(), new Dictionary<string, bool>()))
                {
                    continue;
                }

                MessageBoxResult again = MessageBox.Show(
                    Window,
                    AppLang.IsEn
                        ? card.Name + " is already installed.\nContinuing will run its installer or open the download page again.\n\nContinue?"
                        : card.Name + " 항목은 이미 설치되어 있습니다.\n계속하면 설치 파일이 다시 실행되거나 다운로드 페이지가 열립니다.\n\n계속하시겠습니까?",
                    AppLang.T("이미 설치된 항목", "Already Installed"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No
                );
                if (again != MessageBoxResult.Yes)
                {
                    AppendLog("Skipped, already installed: " + LogName(card.Item));
                    targets.RemoveAt(i);
                }
            }
            if (targets.Count == 0) return;

            string wingetExe = ResolveWingetExe();
            if (wingetExe == null && !_dryRun)
            {
                MessageBoxResult ans = MessageBox.Show(
                    Window,
                    AppLang.T(
                        "이 윈도우에서 winget(앱 설치 관리자)이 아직 감지되지 않았습니다.\nMicrosoft Store의 '앱 설치 관리자' 페이지를 열어 먼저 업데이트하시겠습니까?",
                        "winget (App Installer) was not detected on this Windows installation.\nOpen Microsoft Store 'App Installer' page to update it first?"
                    ),
                    AppLang.T("winget 확인 필요", "winget Required"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning
                );
                if (ans == MessageBoxResult.Yes)
                {
                    BootBoxShared.StandardUserProcess.OpenUri("ms-windows-store://pdp/?productid=9NBLGGH4NNS1", Program.IsAdministrator());
                    return;
                }
            }

            _isInstalling = true;
            _cancelRequested = false;
            _forceKillRequested = false;
            if (_btnCancel != null) _btnCancel.Content = AppLang.T("중단", "Stop");
            if (_resumeBanner != null) _resumeBanner.Visibility = Visibility.Collapsed;
            SetControlsEnabled(false);

            _progressBar.Minimum = 0;
            _progressBar.Maximum = targets.Count;
            _progressBar.Value = 0;
            _lblProgressPct.Text = string.Format("0 / {0}", targets.Count);

            Thread worker = new Thread(delegate()
            {
                try
                {
                    using (BootBoxShared.InstallSignal.Begin()) RunInstallWorker(targets, wingetExe);
                }
                catch (Exception ex)
                {
                    if (_closingConfirmed) return;
                    AppendLog("Installation error: " + ex);
                    Window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isInstalling = false;
                        SetControlsEnabled(true);
                        UpdateSelectedCount();
                        _lblStatus.Text = AppLang.T("오류로 설치가 중단되었습니다: ", "Installation stopped by an error: ") + AppLang.DescribeError(ex);
                        CheckPendingResumeSession();
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void SetControlsEnabled(bool enabled)
        {
            _btnStart.IsEnabled = enabled;
            _cardList.IsEnabled = enabled; // 설치 목록은 시작할 때 정해져, 도중에 바꿔도 반영되지 않는다
            if (_chkMasterSelect != null) _chkMasterSelect.IsEnabled = enabled && _visibleCards.Count > 0;
            _btnRefresh.IsEnabled = enabled;
            _btnEditJson.IsEnabled = enabled;
            if (_btnResumeRun != null) _btnResumeRun.IsEnabled = enabled;
            if (_btnResumeSelect != null) _btnResumeSelect.IsEnabled = enabled;
            if (_btnResumeDismiss != null) _btnResumeDismiss.IsEnabled = enabled;
            _btnCancel.IsEnabled = !enabled;
            if (enabled && _btnCancel != null)
            {
                _btnCancel.Content = AppLang.T("중단", "Stop");
            }
        }

        private void RunInstallWorker(List<AppCardModel> targets, string wingetExe)
        {
            string sessionStartedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            List<string> remainingIds = new List<string>();
            foreach (AppCardModel t in targets)
            {
                if (!string.IsNullOrWhiteSpace(t.Item.Id))
                {
                    remainingIds.Add(t.Item.Id);
                }
            }
            // 이번에 고르지 않은 이전 미완료 항목도 이어하기 목록에 남긴다
            foreach (string id in _resumeCandidateIds)
            {
                if (!remainingIds.Contains(id)) remainingIds.Add(id);
            }

            if (!_dryRun)
            {
                SaveSessionCheckpointToPath(_sessionStatePath, sessionStartedAt, true, remainingIds);
            }

            NativeDwm.PreventSystemSleep();
            try
            {
                AppendLog("============================================================");
                AppendLog(string.Format("BootBox automated installation started ({0} items)", targets.Count));
                AppendLog("============================================================");

                if (wingetExe != null && !_dryRun && !_cancelRequested && !_forceKillRequested)
                {
                    Window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _lblStatus.Text = AppLang.T(
                            "winget 패키지 저장소 목록을 최신 상태로 갱신 중...",
                            "Updating winget package repository index..."
                        );
                    }));
                    AppendLog("Running winget source update...");
                    try
                    {
                        RunWithProgress(wingetExe, "source update --disable-interactivity", "Updating", "winget sources");
                    }
                    catch (Exception ex)
                    {
                        AppendLog("winget source update failed (continuing): " + AppLang.DescribeError(ex, true));
                    }
                }

                int successCount = 0;
                int failCount = 0;
                bool stoppedEarly = false;
                List<string> failedNames = new List<string>();
                List<string> manualNames = new List<string>();

                for (int i = 0; i < targets.Count; i++)
                {
                    if (_cancelRequested || _forceKillRequested)
                    {
                        stoppedEarly = true;
                        AppendLog("Installation stopped by user request. Unfinished items were auto-saved.");
                        break;
                    }

                    int stepIdx = i + 1;
                    AppCardModel card = targets[i];
                    string itemName = card.Name;
                    string logName = LogName(card.Item);
                    lock (_recentOutput) _recentOutput.Clear();

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        card.SetWorkingStatus("설치 중...", "Installing...");
                        _lblStatus.Text = AppLang.IsEn
                            ? string.Format("[{0} / {1}] Installing: {2}", stepIdx, targets.Count, itemName)
                            : string.Format("[{0} / {1}] 설치 진행 중: {2}", stepIdx, targets.Count, itemName);
                    }));

                    AppendLog("------------------------------------------------------------");
                    AppendLog(string.Format("[{0}/{1}] {2}", stepIdx, targets.Count, logName));

                    StepResult result;
                    try
                    {
                        result = InstallSingleItem(card.Item, wingetExe);
                    }
                    catch (Exception ex)
                    {
                        // 한 항목의 오류로 앱 전체가 종료되지 않도록 실패로 기록하고 다음 항목을 계속한다
                        AppendLog("Install error: " + AppLang.DescribeError(ex, true) + " [" + ex.GetType().Name + "]");
                        result = new StepResult(false, "오류", "Error");
                    }

                    if (_forceKillRequested)
                    {
                        stoppedEarly = true;
                        AppendLog(string.Format("[{0}/{1}] STOPPED: {2}", stepIdx, targets.Count, logName));
                        if (!_dryRun)
                        {
                            SaveSessionCheckpointToPath(_sessionStatePath, sessionStartedAt, true, remainingIds);
                        }
                        if (!_closingConfirmed)
                        {
                            Window.Dispatcher.Invoke(new Action(delegate
                            {
                                card.SetErrorStatus("강제 중단됨", "Force Stopped");
                            }));
                        }
                        break;
                    }

                    // 이미 설치된 항목을 다시 연 경우는 설치됨으로 둔다
                    bool needsManual = result.NeedsManualSetup &&
                        !IsItemInstalled(card.Item, GetRegistryDisplayNames(), new HashSet<string>(), new List<string>(), new Dictionary<string, bool>());

                    if (needsManual)
                    {
                        manualNames.Add(itemName);
                        AppendLog(string.Format("[{0}/{1}] MANUAL: {2} ({3})", stepIdx, targets.Count, logName, result.StatusText));
                    }
                    else if (result.Success)
                    {
                        successCount++;
                        if (!string.IsNullOrWhiteSpace(card.Item.Id))
                        {
                            remainingIds.RemoveAll(delegate(string id)
                            {
                                return string.Equals(id, card.Item.Id, StringComparison.OrdinalIgnoreCase);
                            });
                        }
                        AppendLog(string.Format("[{0}/{1}] OK: {2} ({3})", stepIdx, targets.Count, logName, result.StatusText));
                        string folder = _dryRun ? null : FindInstallFolder(card.Item);
                        if (!_dryRun) AppendLog("  Installed to: " + (folder ?? "(location not reported by the installer)"));
                    }
                    else
                    {
                        failCount++;
                        failedNames.Add(itemName + ": " + AppLang.T(result.StatusKo, result.StatusText));
                        string[] lastOutput;
                        lock (_recentOutput) lastOutput = _recentOutput.ToArray();
                        if (lastOutput.Length > 0) AppendLog("  Last output:");
                        foreach (string outputLine in lastOutput) AppendLog("    " + outputLine);
                        AppendLog(string.Format("[{0}/{1}] FAIL: {2} ({3})", stepIdx, targets.Count, logName, result.StatusText));
                    }

                    if (!_dryRun)
                    {
                        SaveSessionCheckpointToPath(_sessionStatePath, sessionStartedAt, true, remainingIds);
                    }

                    Window.Dispatcher.Invoke(new Action(delegate
                    {
                        if (needsManual) card.SetMissingStatus("설치 필요", "Needs Setup");
                        else if (result.Success) card.SetInstalledStatus(result.StatusKo, result.StatusText);
                        else card.SetErrorStatus(result.StatusKo, result.StatusText);
                        _progressBar.Value = stepIdx;
                        int pct = (int)Math.Round((stepIdx * 100.0) / targets.Count);
                        _lblProgressPct.Text = string.Format("{0}% ({1}/{2})", pct, stepIdx, targets.Count);
                    }));
                }

                if (!_dryRun)
                {
                    if (remainingIds.Count == 0)
                    {
                        ClearSessionCheckpointFile();
                    }
                    else
                    {
                        SaveSessionCheckpointToPath(_sessionStatePath, sessionStartedAt, false, remainingIds);
                    }
                }

                AppendLog("============================================================");
                AppendLog(string.Format(" Summary: OK={0}, FAIL={1}, MANUAL={2}, REMAINING={3}", successCount, failCount, manualNames.Count, remainingIds.Count));
                AppendLog("============================================================");
                NativeDwm.AllowSystemSleep(); // 결과 창을 닫지 않아도 PC가 절전될 수 있게 한다

                if (_closingConfirmed)
                {
                    return;
                }

                Window.Dispatcher.Invoke(new Action(delegate
                {
                    _isInstalling = false;
                    SetControlsEnabled(true);
                    _lblStatus.Text = AppLang.IsEn
                        ? string.Format("Finished · Succeeded: {0} / Failed: {1} / Remaining: {2}", successCount, failCount, remainingIds.Count)
                        : string.Format("작업 종료 · 성공 {0}개 / 실패 {1}개 / 미완료 {2}개", successCount, failCount, remainingIds.Count);

                    int instNow = 0;
                    foreach (AppCardModel c in _allCards) { if (c.IsInstalled) instNow++; }
                    _lastScanInstalled = instNow;
                    _lblSidebarDetail.Text = string.Format("{0} / {1}", instNow, _allCards.Count);
                    _sidebarMiniBar.Value = instNow;
                    ApplyFilter();
                    if (!_dryRun)
                    {
                        CheckPendingResumeSession();
                    }

                    StringBuilder msg = new StringBuilder();
                    if (AppLang.IsEn)
                    {
                        msg.AppendFormat(
                            stoppedEarly
                                ? "BootBox installation stopped safely.\n\n- Succeeded: {0}\n- Failed: {1}\n- Saved for Resume: {2}"
                                : "BootBox installation task completed!\n\n- Succeeded: {0}\n- Failed: {1}",
                            successCount, failCount, remainingIds.Count
                        );
                        if (failedNames.Count > 0)
                        {
                            msg.Append("\n\n[Needs Attention]\n- " + string.Join("\n- ", failedNames.ToArray()));
                        }
                        if (manualNames.Count > 0)
                        {
                            msg.Append("\n\n[Finish Installing Yourself]\n- " + string.Join("\n- ", manualNames.ToArray()));
                        }
                        if (_resumeCandidateIds.Count > 0)
                        {
                            msg.Append("\n\n* Unfinished items were auto-saved. You can resume them anytime using the top recovery banner.");
                        }
                        msg.Append("\n\n* Newly installed CLI tools (agy, claude, copilot, gcc, python, etc.) will be available on PATH when you open a new terminal.");
                    }
                    else
                    {
                        msg.AppendFormat(
                            stoppedEarly
                                ? "BootBox 설치 작업이 중단되었습니다.\n\n- 성공 / 완료: {0}개\n- 실패: {1}개\n- 이어하기 저장됨: {2}개"
                                : "BootBox 설치 작업이 완료되었습니다!\n\n- 성공 / 완료: {0}개\n- 실패: {1}개",
                            successCount, failCount, remainingIds.Count
                        );
                        if (failedNames.Count > 0)
                        {
                            msg.Append("\n\n[확인 필요 항목]\n- " + string.Join("\n- ", failedNames.ToArray()));
                        }
                        if (manualNames.Count > 0)
                        {
                            msg.Append("\n\n[직접 설치를 마쳐야 하는 항목]\n- " + string.Join("\n- ", manualNames.ToArray()));
                        }
                        if (_resumeCandidateIds.Count > 0)
                        {
                            msg.Append("\n\n* 미완료 항목이 자동 저장되었습니다. 상단 복구 배너에서 원하실 때 선택해 이어서 설치할 수 있습니다.");
                        }
                        msg.Append("\n\n* 새로 설치된 CLI 도구(agy, claude, copilot, gcc, python 등)는 새 터미널 창을 열면 PATH가 적용됩니다.");
                    }

                    MessageBox.Show(
                        Window,
                        msg.ToString(),
                        stoppedEarly
                            ? AppLang.T("BootBox 설치 중단됨", "BootBox Installation Stopped")
                            : AppLang.T("BootBox 자동 설치 완료", "BootBox Setup Finished"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information
                    );
                }));
            }
            finally
            {
                NativeDwm.AllowSystemSleep();
                if (!_dryRun)
                {
                    if (remainingIds.Count == 0)
                    {
                        ClearSessionCheckpointFile();
                    }
                    else
                    {
                        SaveSessionCheckpointToPath(_sessionStatePath, sessionStartedAt, false, remainingIds);
                    }
                }
            }
        }

        // 관리자 권한일 때, 도구가 실제로 일반 권한(Medium 무결성)으로 실행되고 출력과 종료 코드가 돌아오는지 검증
        private static string CheckStandardUserLaunch()
        {
            if (BootBoxShared.WingetAlias.ReadTarget(Path.Combine(Environment.SystemDirectory, "cmd.exe")) != null)
            {
                throw new InvalidOperationException("winget alias self-test failed: an ordinary file was accepted.");
            }
            if (!Program.IsAdministrator()) return "NotAdmin";

            StringBuilder output = new StringBuilder();
            Action<string> collect = delegate(string line) { lock (output) { output.AppendLine(line); } };
            int code;
            using (BootBoxShared.StandardUserProcess p = BootBoxShared.StandardUserProcess.Start(
                Path.Combine(Environment.SystemDirectory, "whoami.exe"), "/groups /fo csv /nh", collect))
            {
                code = p.WaitForExit();
            }
            string groups;
            lock (output) { groups = output.ToString(); }
            if (code != 0 || !groups.Contains("S-1-16-8192") || groups.Contains("S-1-16-12288"))
            {
                throw new InvalidOperationException("Standard user launch self-test failed (exit code " + code + "):\n" + groups);
            }
            using (BootBoxShared.StandardUserProcess p = BootBoxShared.StandardUserProcess.Start(CmdExe, "/d /c exit 7", collect))
            {
                if (p.WaitForExit() != 7) throw new InvalidOperationException("Standard user exit code self-test failed.");
            }
            return "OK";
        }

        public string RunSelfTestSummary()
        {
            if (_catalogError != null) throw new InvalidOperationException("apps.json could not be loaded.", _catalogError);
            SecurityValidator.RunSecuritySelfTests();
            if (!InterpretWingetExit(unchecked((int)0x8A150109)).Success || !InterpretWingetExit(3010).Success ||
                !InterpretWingetExit(unchecked((int)0x8A15010D)).Success || InterpretWingetExit(unchecked((int)0x8A15010A)).Success ||
                InterpretWingetExit(1).Success)
            {
                throw new InvalidOperationException("winget exit code self-test failed.");
            }
            using (BootBoxShared.InstallSignal.Begin())
            {
                if (!BootBoxShared.InstallSignal.IsActive()) throw new InvalidOperationException("Install signal self-test failed.");
            }
            string standardUserCheck = CheckStandardUserLaunch();
            // 로드된 전체 apps.json 항목이 보안 화이트리스트 규칙을 만족하는지 전수 검증
            foreach (AppCardModel card in _allCards)
            {
                ValidateSingleAppItemSecurity(card.Item);
            }

            // 지원 분류 필터 동작 검증 (WINGET / NON_WINGET / PKG_EXT / ALL)
            SetSupportFilter("WINGET");
            int wingetSupportedCount = _visibleCards.Count;
            SetSupportFilter("NON_WINGET");
            int manualCount = _visibleCards.Count;
            SetSupportFilter("PKG_EXT");
            int pkgExtCount = _visibleCards.Count;
            if (!_lblSelectedCount.Text.Contains(" / " + pkgExtCount + ")"))
            {
                throw new InvalidOperationException("Selected count does not follow the filter.");
            }
            SetSupportFilter("ALL");
            if (wingetSupportedCount == 0 || manualCount == 0 ||
                (wingetSupportedCount + manualCount + pkgExtCount) != _allCards.Count)
            {
                throw new InvalidOperationException("Support classification self-test failed.");
            }

            // 한/영(KO <-> EN) 실시간 언어 전환 및 Win32(1223 취소) 영문 메시지 검증
            bool origEn = AppLang.IsEn;
            ToggleLanguage(true, false);
            if (_btnStart.Content.ToString() != "Install Selected" || !_categories[0].Label.Equals("All Items"))
            {
                throw new InvalidOperationException("English localization self-test failed.");
            }
            Win32Exception simCancel = new Win32Exception(1223);
            if (!AppLang.IsUacCancelled(simCancel) ||
                AppLang.DescribeError(simCancel) != "The operation was canceled by the user.")
            {
                throw new InvalidOperationException("English Win32 cancel error description self-test failed.");
            }
            ToggleLanguage(false, false);
            if (_btnStart.Content.ToString() != "선택 항목 설치 시작" || !_categories[0].Label.Equals("전체 보기"))
            {
                throw new InvalidOperationException("Korean localization self-test failed.");
            }
            ToggleLanguage(origEn, false);

            // 목록 편집 & winget 지원 확인 팝업 XAML 파싱 및 컨트롤 바인딩 검증
            EditCatalogDialogController dlgProbe = new EditCatalogDialogController(this);
            if (dlgProbe.Dialog == null)
            {
                throw new InvalidOperationException("EditCatalogDialog XAML self-test failed.");
            }

            int installed = ScanInstalledStatus();

            // 1) 사이드바 접기 / 펼치기 검증
            SetSidebarCollapsed(true);
            if (!_sidebarCollapsed || _sidebarBorder.Visibility != Visibility.Collapsed || _btnExpandSidebar.Visibility != Visibility.Visible)
            {
                throw new InvalidOperationException("Sidebar collapse self-test failed.");
            }
            SetSidebarCollapsed(false);
            if (_sidebarCollapsed || _sidebarBorder.Visibility != Visibility.Visible || _btnExpandSidebar.Visibility != Visibility.Collapsed)
            {
                throw new InvalidOperationException("Sidebar expand self-test failed.");
            }

            // 2) 메일 시스템 스타일 단일 3-State 마스터 체크박스 검증
            List<bool> savedChecks = new List<bool>();
            foreach (AppCardModel c in _allCards) savedChecks.Add(c.IsChecked);
            foreach (AppCardModel c in _allCards) c.IsChecked = false;
            UpdateSelectedCount();
            if (_chkMasterSelect.IsChecked != false)
            {
                throw new InvalidOperationException("Master checkbox unchecked state self-test failed.");
            }
            _allCards[0].IsChecked = true;
            UpdateSelectedCount();
            if (_chkMasterSelect.IsChecked != null)
            {
                throw new InvalidOperationException("Master checkbox indeterminate state self-test failed.");
            }
            foreach (AppCardModel c in _allCards) c.IsChecked = true;
            UpdateSelectedCount();
            if (_chkMasterSelect.IsChecked != true)
            {
                throw new InvalidOperationException("Master checkbox all-checked state self-test failed.");
            }
            long allMB = 0;
            foreach (AppCardModel c in _allCards) allMB += Math.Max(0, c.Item.SizeMB);
            if (!_lblSelectedSize.Text.Contains(AppCardModel.FormatSize(allMB))
                || !AppCardModel.FormatSize(1536).EndsWith("1.5 GB") || !AppCardModel.FormatSize(512).EndsWith("512 MB"))
            {
                throw new InvalidOperationException("Selected size total self-test failed.");
            }
            for (int idx = 0; idx < _allCards.Count; idx++) _allCards[idx].IsChecked = savedChecks[idx];
            UpdateSelectedCount();
            SetControlsEnabled(false);
            bool cardsLocked = !_cardList.IsEnabled;
            SetControlsEnabled(true);
            if (!cardsLocked || !_cardList.IsEnabled)
            {
                throw new InvalidOperationException("Card lock during install self-test failed.");
            }

            // 3) 미설치만 보기 상단 필터 버튼 검증
            int expectedMissing = _allCards.Count - installed;
            SetOnlyMissingFilter(true);
            if (_visibleCards.Count != expectedMissing)
            {
                throw new InvalidOperationException("Missing-only filter self-test failed.");
            }
            SetOnlyMissingFilter(false);
            if (_visibleCards.Count != _allCards.Count)
            {
                throw new InvalidOperationException("Missing-only filter reset self-test failed.");
            }

            // 4) 세션 체크포인트 저장 및 복구 파싱 검증
            string tempCheckpoint = Path.Combine(_logsDir, ".selftest_session_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                SaveSessionCheckpointToPath(tempCheckpoint, "2026-12-23 22:00", false, new string[] { "git", "python312" });
                InstallSessionState loadedSession = ReadSessionCheckpointFromPath(tempCheckpoint);
                if (loadedSession == null || loadedSession.PendingIds == null || loadedSession.PendingIds.Length != 2 || loadedSession.PendingIds[0] != "git")
                {
                    throw new InvalidOperationException("Session checkpoint round-trip self-test failed.");
                }
            }
            finally
            {
                if (File.Exists(tempCheckpoint)) File.Delete(tempCheckpoint);
            }

            // 5) 2계층(상위 범주 / 하위 범주) 필터링, 접기/펼치기 및 와일드카드 경로 감지 검증
            SelectCategoryKey("GRP::게임 개발 · 전공 툴");
            int gameGroupItems = _visibleCards.Count;
            SelectCategoryKey("CAT::게임 개발 · Unity");
            int unityCatItems = _visibleCards.Count;
            if (unityCatItems < 4 || gameGroupItems <= unityCatItems)
            {
                throw new InvalidOperationException("2-level category filtering self-test failed.");
            }
            ToggleCategoryGroupExpanded("게임 개발 · 전공 툴");
            bool foundCollapsedChild = false;
            foreach (CategoryNavItem nav in _categories)
            {
                if (nav.IsSubCategory && nav.GroupKey == "게임 개발 · 전공 툴" && nav.RowVisibility == Visibility.Collapsed)
                {
                    foundCollapsedChild = true;
                }
            }
            ToggleCategoryGroupExpanded("게임 개발 · 전공 툴");
            SelectCategoryKey("__ALL__");
            if (!foundCollapsedChild || _visibleCards.Count != _allCards.Count)
            {
                throw new InvalidOperationException("2-level group collapse/expand self-test failed.");
            }

            BootBoxShared.ProgressSummary ps = new BootBoxShared.ProgressSummary();
            ps.Finish("찾음 Unity Hub [Unity.UnityHub] 버전 4.0.4");
            bool phasesOk = ps.Phase == "Preparing";
            ps.Finish("다운로드 중 https://example.com/setup.exe");
            ps.Update("███▎    512 MB /  2.00 GB");
            phasesOk = phasesOk && ps.Phase == "Downloading" && ps.Progress == "512 MB / 2.00 GB (25%)";
            phasesOk = phasesOk && !ps.Finish("██████   2.00 GB / 2.00 GB") && ps.Phase == "Downloading";
            ps.Finish("설치 관리자 해시를 확인했습니다.");
            if (!phasesOk || ps.Phase != "Installing" || ps.Progress != "")
            {
                throw new InvalidOperationException("Progress summary self-test failed.");
            }

            AppItem pair = new AppItem();
            pair.DetectPaths = new string[] { "%SystemRoot%\\System32\\cmd.exe", "%SystemRoot%\\BootBoxNonExistent.exe" };
            bool anyRule = IsItemInstalled(pair, new List<string>(), null, null, null);
            pair.DetectAll = true;
            bool allRule = IsItemInstalled(pair, new List<string>(), null, null, null);
            pair.DetectPaths = new string[] { pair.DetectPaths[0] };
            pair.DetectRegistryPattern = EditCatalogDialogController.NamePattern("Arc");
            if (!anyRule || allRule ||
                IsItemInstalled(pair, new List<string>(new string[] { "Quick Search Service" }), null, null, null) ||
                !IsItemInstalled(pair, new List<string>(new string[] { "Arc (x64)" }), null, null, null))
            {
                throw new InvalidOperationException("Bundle detection self-test failed.");
            }

            if (!PathExistsWithWildcard("%SystemRoot%\\System*\\cmd.exe") ||
                PathExistsWithWildcard("%SystemRoot%\\BootBoxNonExistent_*\\nope.exe"))
            {
                throw new InvalidOperationException("Wildcard path detection self-test failed.");
            }

            int groupCount = 0;
            int subCatCount = 0;
            foreach (CategoryNavItem nav in _categories)
            {
                if (nav.IsGroupHeader) groupCount++;
                else if (nav.IsSubCategory) subCatCount++;
            }

            return string.Format(
                "SELFTEST_OK: UI=WPF-ORCA-Monochrome Lang=KO+EN Security=Hardened Features=2LevelCat+Unity6.3+VsModify+SafeResume Items={0} Groups={1} Categories={2} Winget={3} NonWinget={4} PkgExt={5} Installed={6} Missing={7} LogVisible={8} StandardUser={9} WingetAlias={10}",
                _allCards.Count, groupCount, subCatCount, wingetSupportedCount, manualCount, pkgExtCount, installed, expectedMissing, _logVisible, standardUserCheck, ResolveWingetExe() != null ? "Verified" : "NotFound"
            );
        }
    }

    public class EditCatalogDialogController
    {
        private readonly MainWindowController _ownerCtrl;
        public Window Dialog { get; private set; }

        private TextBlock _lblDlgTitle;
        private TextBlock _lblDlgSub;
        private Button _btnDlgLang;
        private TextBox _txtQuery;
        private TextBlock _lblQueryPlaceholder;
        private Button _btnCheck;
        private Border _bannerBd;
        private System.Windows.Shapes.Ellipse _bannerDot;
        private TextBlock _lblBannerTitle;
        private TextBlock _lblBannerSub;
        private TextBlock _lblColName;
        private TextBlock _lblColId;
        private TextBlock _lblColVer;
        private ListBox _lstResults;
        private Button _btnCopyId;
        private Button _btnCopyWingetJson;
        private Button _btnCopyManualJson;
        private TextBlock _lblCopyFeedback;
        private Button _btnOpenInstallers;
        private Button _btnReloadCatalog;
        private Button _btnOpenNotepad;
        private Button _btnClose;

        private readonly ObservableCollection<WingetSearchItem> _results = new ObservableCollection<WingetSearchItem>();
        private volatile bool _isSearching;

        private const string DialogXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='목록 편집 &amp; winget 지원 확인'
        Width='750' Height='585' MinWidth='670' MinHeight='520'
        WindowStartupLocation='CenterOwner'
        Background='#292C33'
        Foreground='#F2F2F2'
        FontFamily='Segoe UI Variable Text, Segoe UI, Malgun Gothic'
        TextOptions.TextFormattingMode='Display'
        UseLayoutRounding='True'
        SnapsToDevicePixels='True'>

  <Window.Resources>
    <Style x:Key='PrimaryBtn' TargetType='Button'>
      <Setter Property='Background' Value='#E5E5E5'/>
      <Setter Property='Foreground' Value='#171717'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='FontSize' Value='12.5'/>
      <Setter Property='Padding' Value='16,8'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#CCCCCC'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Background' Value='#3A3C42'/>
                <Setter Property='Foreground' Value='#787B82'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='SubtleBtn' TargetType='Button'>
      <Setter Property='Background' Value='#34363E'/>
      <Setter Property='Foreground' Value='#E4E4E7'/>
      <Setter Property='BorderBrush' Value='#484B55'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontSize' Value='12'/>
      <Setter Property='FontWeight' Value='Medium'/>
      <Setter Property='Padding' Value='12,7'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#40434D'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='#5F6370'/>
                <Setter Property='Foreground' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Opacity' Value='0.42'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='ListBoxItem'>
      <Setter Property='Padding' Value='0'/>
      <Setter Property='Margin' Value='0,0,0,4'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ListBoxItem'>
            <Border x:Name='rowBd' Background='#2B2D33' BorderBrush='#3A3D46' BorderThickness='1' CornerRadius='7' Padding='12,8'>
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='rowBd' Property='Background' Value='#353840'/>
                <Setter TargetName='rowBd' Property='BorderBrush' Value='#525663'/>
              </Trigger>
              <Trigger Property='IsSelected' Value='True'>
                <Setter TargetName='rowBd' Property='Background' Value='#3C3F48'/>
                <Setter TargetName='rowBd' Property='BorderBrush' Value='#E5E5E5'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Grid>
    <Grid.RowDefinitions>
      <RowDefinition Height='Auto'/>
      <RowDefinition Height='*'/>
      <RowDefinition Height='Auto'/>
    </Grid.RowDefinitions>

    <!-- Header (ORCA #2A2A2A) -->
    <Border Grid.Row='0' Background='#2A2A2A' BorderBrush='#3D3D3D' BorderThickness='0,0,0,1' Padding='24,18'>
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <StackPanel Grid.Column='0' Margin='0,0,12,0'>
          <TextBlock x:Name='LblDlgTitle' Text='목록(apps.json) 편집 &amp; winget 지원 여부 확인' FontSize='16.5' FontWeight='Bold' Foreground='#F5F5F5'/>
          <TextBlock x:Name='LblDlgSub' Text='새로 추가할 프로그램 이름을 검색해 winget 공식 저장소 지원 여부와 패키지 ID를 확인한 뒤 목록을 편집하세요.' FontSize='12' Foreground='#A6AAB4' Margin='0,4,0,0' TextTrimming='CharacterEllipsis'/>
        </StackPanel>
        <Button x:Name='BtnDlgLang' Grid.Column='1' Style='{StaticResource SubtleBtn}' Content='KO | EN' Padding='10,5' FontSize='11.2' VerticalAlignment='Center'/>
      </Grid>
    </Border>

    <!-- Body -->
    <Grid Grid.Row='1' Margin='24,16,24,12'>
      <Grid.RowDefinitions>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='*'/>
        <RowDefinition Height='Auto'/>
      </Grid.RowDefinitions>

      <!-- Search Input Row -->
      <Grid Grid.Row='0' Margin='0,0,0,12'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Border Grid.Column='0' Background='#34363E' BorderBrush='#484B56' BorderThickness='1' CornerRadius='8' Padding='12,0' Height='38' Margin='0,0,10,0'>
          <Grid VerticalAlignment='Center'>
            <TextBlock x:Name='LblQueryPlaceholder' Text='🔍  추가할 프로그램 이름 입력 (예: Discord, Notion, Obsidian, PuTTY, HWP...)' Foreground='#8E929E' FontSize='12.5' VerticalAlignment='Center' IsHitTestVisible='False'/>
            <TextBox x:Name='TxtQuery' Background='Transparent' Foreground='#F2F2F2' CaretBrush='#E5E5E5' BorderThickness='0' FontSize='12.5' VerticalAlignment='Center'/>
          </Grid>
        </Border>
        <Button x:Name='BtnCheck' Grid.Column='1' Style='{StaticResource PrimaryBtn}' Content='winget 지원 확인' IsDefault='True' Height='38'/>
      </Grid>

      <!-- Verdict Status Banner -->
      <Border x:Name='BannerBd' Grid.Row='1' Background='#33363E' BorderBrush='#464954' BorderThickness='1' CornerRadius='9' Padding='14,10' Margin='0,0,0,10'>
        <StackPanel>
          <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
            <Ellipse x:Name='BannerDot' Width='8' Height='8' Fill='#8E929E' Margin='0,0,8,0' VerticalAlignment='Center'/>
            <TextBlock x:Name='LblBannerTitle' Text='지원 여부 확인 대기 중' FontSize='12.8' FontWeight='SemiBold' Foreground='#EAEAEA' VerticalAlignment='Center'/>
          </StackPanel>
          <TextBlock x:Name='LblBannerSub'
                     Text='winget 지원 시 패키지 ID로 자동 다운로드되며, 미지원 시 installers 폴더에 설치파일(.exe/.msi)을 넣어 등록할 수 있습니다.'
                     FontSize='11.5' Foreground='#A6AAB4' Margin='16,3,0,0' TextWrapping='Wrap'/>
        </StackPanel>
      </Border>

      <!-- Column Header -->
      <Grid Grid.Row='2' Margin='12,2,18,5'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='230'/>
          <ColumnDefinition Width='95'/>
        </Grid.ColumnDefinitions>
        <TextBlock x:Name='LblColName' Grid.Column='0' Text='프로그램 이름' FontSize='11.2' FontWeight='SemiBold' Foreground='#969AA6'/>
        <TextBlock x:Name='LblColId' Grid.Column='1' Text='winget 패키지 ID' FontSize='11.2' FontWeight='SemiBold' Foreground='#969AA6'/>
        <TextBlock x:Name='LblColVer' Grid.Column='2' Text='버전' FontSize='11.2' FontWeight='SemiBold' Foreground='#969AA6' HorizontalAlignment='Right'/>
      </Grid>

      <!-- Results ListBox (ORCA #171717) -->
      <Border Grid.Row='3' Background='#171717' BorderBrush='#3D3D3D' BorderThickness='1' CornerRadius='9' Padding='8'>
        <ListBox x:Name='LstResults' Background='Transparent' BorderThickness='0' ScrollViewer.HorizontalScrollBarVisibility='Disabled'>
          <ListBox.ItemTemplate>
            <DataTemplate>
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='230'/>
                  <ColumnDefinition Width='95'/>
                </Grid.ColumnDefinitions>
                <TextBlock Grid.Column='0' Text='{Binding Name}' FontSize='12.5' FontWeight='SemiBold' Foreground='#F3F4F6' TextTrimming='CharacterEllipsis' Margin='0,0,10,0' VerticalAlignment='Center'/>
                <TextBlock Grid.Column='1' Text='{Binding PackageId}' FontFamily='Consolas' FontSize='12' FontWeight='SemiBold' Foreground='#E5E5E5' TextTrimming='CharacterEllipsis' Margin='0,0,8,0' VerticalAlignment='Center'/>
                <TextBlock Grid.Column='2' Text='{Binding Version}' FontSize='11.5' Foreground='#A3A3A3' HorizontalAlignment='Right' TextTrimming='CharacterEllipsis' VerticalAlignment='Center'/>
              </Grid>
            </DataTemplate>
          </ListBox.ItemTemplate>
        </ListBox>
      </Border>

      <!-- Copy Helper Row -->
      <Grid Grid.Row='4' Margin='0,10,0,0'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
        </Grid.ColumnDefinitions>
        <StackPanel Grid.Column='0' Orientation='Horizontal'>
          <Button x:Name='BtnCopyId' Style='{StaticResource SubtleBtn}' Content='선택 ID 복사' IsEnabled='False' Margin='0,0,6,0'/>
          <Button x:Name='BtnCopyWingetJson' Style='{StaticResource SubtleBtn}' Content='winget용 JSON 복사' IsEnabled='False' Margin='0,0,6,0'/>
          <Button x:Name='BtnCopyManualJson' Style='{StaticResource SubtleBtn}' Content='미지원(installers)용 JSON 복사'/>
        </StackPanel>
        <TextBlock x:Name='LblCopyFeedback' Grid.Column='1' Text='' FontSize='11.5' Foreground='#86EFAC' VerticalAlignment='Center' HorizontalAlignment='Right' TextTrimming='CharacterEllipsis' Margin='10,0,0,0'/>
      </Grid>
    </Grid>

    <!-- Footer (ORCA #2A2A2A) -->
    <Border Grid.Row='2' Background='#2A2A2A' BorderBrush='#3D3D3D' BorderThickness='0,1,0,0' Padding='24,14'>
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>

        <Button x:Name='BtnOpenInstallers' Grid.Column='0' Style='{StaticResource SubtleBtn}' Content='📁  installers 폴더 열기'/>

        <StackPanel Grid.Column='2' Orientation='Horizontal'>
          <Button x:Name='BtnReloadCatalog' Style='{StaticResource SubtleBtn}' Content='↻  저장한 목록 즉시 반영' Margin='0,0,8,0'/>
          <Button x:Name='BtnOpenNotepad' Style='{StaticResource PrimaryBtn}' Content='✎  apps.json 메모장 열기' Margin='0,0,8,0'/>
          <Button x:Name='BtnClose' Style='{StaticResource SubtleBtn}' Content='닫기'/>
        </StackPanel>
      </Grid>
    </Border>
  </Grid>
</Window>
";

        public EditCatalogDialogController(MainWindowController ownerCtrl)
        {
            _ownerCtrl = ownerCtrl;
            Dialog = (Window)XamlReader.Parse(DialogXaml);
            if (ownerCtrl.Window != null && ownerCtrl.Window.IsLoaded)
            {
                Dialog.Owner = ownerCtrl.Window;
            }
            Dialog.Icon = ownerCtrl.Window != null ? ownerCtrl.Window.Icon : null;
            Dialog.SourceInitialized += delegate
            {
                NativeDwm.ApplyDarkTitleBar(Dialog, 0x002A2A2A);
            };

            _lblDlgTitle = (TextBlock)Dialog.FindName("LblDlgTitle");
            _lblDlgSub = (TextBlock)Dialog.FindName("LblDlgSub");
            _btnDlgLang = (Button)Dialog.FindName("BtnDlgLang");
            _txtQuery = (TextBox)Dialog.FindName("TxtQuery");
            _lblQueryPlaceholder = (TextBlock)Dialog.FindName("LblQueryPlaceholder");
            _btnCheck = (Button)Dialog.FindName("BtnCheck");
            _bannerBd = (Border)Dialog.FindName("BannerBd");
            _bannerDot = (System.Windows.Shapes.Ellipse)Dialog.FindName("BannerDot");
            _lblBannerTitle = (TextBlock)Dialog.FindName("LblBannerTitle");
            _lblBannerSub = (TextBlock)Dialog.FindName("LblBannerSub");
            _lblColName = (TextBlock)Dialog.FindName("LblColName");
            _lblColId = (TextBlock)Dialog.FindName("LblColId");
            _lblColVer = (TextBlock)Dialog.FindName("LblColVer");
            _lstResults = (ListBox)Dialog.FindName("LstResults");
            _btnCopyId = (Button)Dialog.FindName("BtnCopyId");
            _btnCopyWingetJson = (Button)Dialog.FindName("BtnCopyWingetJson");
            _btnCopyManualJson = (Button)Dialog.FindName("BtnCopyManualJson");
            _lblCopyFeedback = (TextBlock)Dialog.FindName("LblCopyFeedback");
            _btnOpenInstallers = (Button)Dialog.FindName("BtnOpenInstallers");
            _btnReloadCatalog = (Button)Dialog.FindName("BtnReloadCatalog");
            _btnOpenNotepad = (Button)Dialog.FindName("BtnOpenNotepad");
            _btnClose = (Button)Dialog.FindName("BtnClose");

            _lstResults.ItemsSource = _results;

            LanguageDropdownHelper.Attach(
                Dialog,
                _btnDlgLang,
                delegate { return AppLang.IsEn; },
                delegate(bool selectEn)
                {
                    _ownerCtrl.ToggleLanguage(selectEn, true);
                    ApplyDialogLanguage();
                }
            );

            _txtQuery.TextChanged += delegate
            {
                _lblQueryPlaceholder.Visibility = string.IsNullOrEmpty(_txtQuery.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            };

            _lstResults.SelectionChanged += delegate
            {
                bool hasSel = (_lstResults.SelectedItem as WingetSearchItem) != null;
                _btnCopyId.IsEnabled = hasSel;
                _btnCopyWingetJson.IsEnabled = hasSel;
            };

            _btnCheck.Click += delegate { StartWingetSearch(); };
            _btnCopyId.Click += delegate { CopySelectedId(); };
            _btnCopyWingetJson.Click += delegate { CopySelectedWingetJson(); };
            _btnCopyManualJson.Click += delegate { CopyManualJsonTemplate(); };
            _btnOpenInstallers.Click += delegate { _ownerCtrl.OpenInstallersFolder(); };
            _btnOpenNotepad.Click += delegate
            {
                _ownerCtrl.OpenAppsJsonInNotepad(Dialog);
                _lblCopyFeedback.Foreground = ThemeBrushes.InfoFg;
                _lblCopyFeedback.Text = AppLang.T(
                    "메모장에서 저장 후 [저장한 목록 즉시 반영]을 누르세요.",
                    "Save apps.json in Notepad, then click [Reload Saved List]."
                );
            };
            _btnReloadCatalog.Click += delegate
            {
                int loadedCount;
                string err;
                if (_ownerCtrl.TryReloadCatalogAndRescan(out loadedCount, out err))
                {
                    _lblCopyFeedback.Foreground = ThemeBrushes.SuccessFg;
                    _lblCopyFeedback.Text = AppLang.IsEn
                        ? string.Format("✓ Reloaded catalog ({0} items)", loadedCount)
                        : string.Format("✓ 목록 반영 완료 (총 {0}개 항목)", loadedCount);
                }
                else
                {
                    MessageBox.Show(
                        Dialog,
                        AppLang.T(
                            "apps.json 파일을 읽는 중 형식 또는 보안 검증 오류가 발생했습니다.\n쉼표(,)나 따옴표(\")가 빠지지 않았는지 확인해 주세요.\n\n상세 내용:\n",
                            "A syntax or security validation error occurred while reading apps.json.\nPlease check for missing commas or quotes.\n\nDetails:\n"
                        ) + err,
                        AppLang.T("목록 다시 불러오기 오류", "Catalog Reload Error"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning
                    );
                }
            };
            _btnClose.Click += delegate { Dialog.Close(); };

            ApplyDialogLanguage();
            Dialog.Loaded += delegate { _txtQuery.Focus(); };
        }

        private void ApplyDialogLanguage()
        {
            Dialog.Title = AppLang.T("목록(apps.json) 편집 & winget 지원 여부 확인", "Edit Catalog (apps.json) & Check winget Support");
            _btnDlgLang.Content = AppLang.IsEn ? "🌐 English ▾" : "🌐 한국어 ▾";
            _lblDlgTitle.Text = AppLang.T("목록(apps.json) 편집 & winget 지원 여부 확인", "Edit Catalog (apps.json) & Check winget Support");
            _lblDlgSub.Text = AppLang.T(
                "새로 추가할 프로그램 이름을 검색해 winget 공식 저장소 지원 여부와 패키지 ID를 확인한 뒤 목록을 편집하세요.",
                "Search any app name to verify official winget availability & package ID before adding it to your list."
            );
            _lblQueryPlaceholder.Text = AppLang.T(
                "🔍  추가할 프로그램 이름 입력 (예: Discord, Notion, Obsidian, PuTTY, HWP...)",
                "🔍  Enter app name to check (e.g. Discord, Notion, Obsidian, PuTTY...)"
            );
            if (!_isSearching)
            {
                _btnCheck.Content = AppLang.T("winget 지원 확인", "Check winget");
            }
            if (_results.Count == 0 && !_isSearching)
            {
                SetBanner(
                    ThemeBrushes.ChipInactiveBg, ThemeBrushes.ChipInactiveBorder, ThemeBrushes.NeutralDot, ThemeBrushes.InfoFg,
                    AppLang.T("지원 여부 확인 대기 중", "Ready to check winget availability"),
                    AppLang.T(
                        "winget 지원 시 패키지 ID로 자동 다운로드되며, 미지원 시 installers 폴더에 설치파일(.exe/.msi)을 넣어 등록할 수 있습니다.",
                        "Supported apps download automatically via package ID; unsupported apps can run from the installers\\ folder."
                    )
                );
            }
            _lblColName.Text = AppLang.T("프로그램 이름", "Program Name");
            _lblColId.Text = AppLang.T("winget 패키지 ID", "winget Package ID");
            _lblColVer.Text = AppLang.T("버전", "Version");
            _btnCopyId.Content = AppLang.T("선택 ID 복사", "Copy ID");
            _btnCopyWingetJson.Content = AppLang.T("winget용 JSON 복사", "Copy winget JSON");
            _btnCopyManualJson.Content = AppLang.T("미지원(installers)용 JSON 복사", "Copy Manual JSON");
            _btnOpenInstallers.Content = AppLang.T("📁  installers 폴더 열기", "📁  Open installers");
            _btnReloadCatalog.Content = AppLang.T("↻  저장한 목록 즉시 반영", "↻  Reload Saved List");
            _btnOpenNotepad.Content = AppLang.T("✎  apps.json 메모장 열기", "✎  Open apps.json");
            _btnClose.Content = AppLang.T("닫기", "Close");
        }

        public void ShowDialog()
        {
            Dialog.ShowDialog();
        }

        private void SetBanner(Brush bg, Brush border, Brush dot, Brush titleFg, string title, string sub)
        {
            _bannerBd.Background = bg;
            _bannerBd.BorderBrush = border;
            _bannerDot.Fill = dot;
            _lblBannerTitle.Foreground = titleFg;
            _lblBannerTitle.Text = title;
            _lblBannerSub.Text = sub;
        }

        private void StartWingetSearch()
        {
            if (_isSearching) return;

            string cleanQuery;
            if (!SecurityValidator.IsSafeSearchQuery(_txtQuery.Text, out cleanQuery))
            {
                SetBanner(
                    ThemeBrushes.ErrorBg, ThemeBrushes.ErrorDot, ThemeBrushes.ErrorDot, ThemeBrushes.ErrorFg,
                    AppLang.T("검색어를 확인해 주세요", "Invalid search query"),
                    AppLang.T(
                        "검색어는 한글·영문·숫자 위주로 1~64자 이내로 입력해 주세요 ('-'로 시작하거나 특수 셸 문자는 사용할 수 없습니다).",
                        "Enter 1-64 letters/digits (cannot start with '-' or contain shell special characters)."
                    )
                );
                return;
            }

            string wingetExe = MainWindowController.ResolveWingetExe();
            if (wingetExe == null)
            {
                SetBanner(
                    ThemeBrushes.ManualBadgeBg, ThemeBrushes.ManualBadgeBorder, ThemeBrushes.ManualBadgeFg, ThemeBrushes.ManualBadgeFg,
                    AppLang.T("이 PC에서 winget.exe를 찾을 수 없습니다", "winget.exe was not found on this PC"),
                    AppLang.T(
                        "Microsoft Store에서 '앱 설치 관리자(App Installer)'를 업데이트한 뒤 다시 검색해 주세요.",
                        "Please update 'App Installer' from Microsoft Store and try again."
                    )
                );
                return;
            }

            _isSearching = true;
            _btnCheck.IsEnabled = false;
            _btnCheck.Content = AppLang.T("확인 중...", "Checking...");
            _results.Clear();
            _lblCopyFeedback.Text = "";

            SetBanner(
                ThemeBrushes.InfoBg, ThemeBrushes.ChipInactiveBorder, ThemeBrushes.InfoDot, ThemeBrushes.InfoFg,
                AppLang.T("winget 공식 저장소를 조회하는 중...", "Querying official winget repository..."),
                AppLang.IsEn
                    ? "Searching official winget packages for '" + cleanQuery + "'..."
                    : "'" + cleanQuery + "' 검색어로 자동 설치 지원 패키지를 찾고 있습니다."
            );

            Thread worker = new Thread(delegate()
            {
                string stdout = "";
                string errMsg = null;
                bool timedOut = false;
                int exitCode = 0;

                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = wingetExe;
                    psi.Arguments = string.Format("search --query \"{0}\" --source winget --accept-source-agreements --disable-interactivity -n 30", cleanQuery);
                    psi.WorkingDirectory = Environment.SystemDirectory;
                    psi.UseShellExecute = false;
                    psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    psi.CreateNoWindow = true;
                    psi.StandardOutputEncoding = Encoding.UTF8;
                    psi.StandardErrorEncoding = Encoding.UTF8;

                    StringBuilder outSb = new StringBuilder();
                    using (Process proc = new Process())
                    {
                        proc.StartInfo = psi;
                        proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                        {
                            if (e.Data != null)
                            {
                                lock (outSb) { outSb.AppendLine(e.Data); }
                            }
                        };
                        proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { };
                        proc.Start();
                        proc.BeginOutputReadLine();
                        proc.BeginErrorReadLine();
                        if (!proc.WaitForExit(20000))
                        {
                            timedOut = true;
                            try { proc.Kill(); } catch { }
                        }
                        else
                        {
                            proc.WaitForExit();
                            exitCode = proc.ExitCode;
                        }
                    }
                    lock (outSb) { stdout = outSb.ToString(); }
                }
                catch (Exception ex)
                {
                    errMsg = AppLang.DescribeError(ex);
                }

                List<WingetSearchItem> parsed = (errMsg == null && !timedOut)
                    ? WingetSearchParser.ParseSearchOutput(stdout)
                    : new List<WingetSearchItem>();
                if (parsed.Count == 0 && errMsg == null && exitCode != 0 && exitCode != unchecked((int)0x8A150014) /* 검색 결과 없음 */)
                {
                    errMsg = AppLang.T("인터넷 연결을 확인한 뒤 다시 시도해 주세요. winget 오류 코드: ", "Check your internet connection and try again. winget error code: ") + exitCode;
                }

                try
                {
                    Dialog.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isSearching = false;
                        if (!Dialog.IsVisible) return;
                        _btnCheck.IsEnabled = true;
                        _btnCheck.Content = AppLang.T("winget 지원 확인", "Check winget");

                        if (errMsg != null)
                        {
                            SetBanner(
                                ThemeBrushes.ErrorBg, ThemeBrushes.ErrorDot, ThemeBrushes.ErrorDot, ThemeBrushes.ErrorFg,
                                AppLang.T("winget 조회 중 오류가 발생했습니다", "winget query failed"),
                                errMsg
                            );
                            return;
                        }
                        if (timedOut)
                        {
                            SetBanner(
                                ThemeBrushes.ManualBadgeBg, ThemeBrushes.ManualBadgeBorder, ThemeBrushes.ManualBadgeFg, ThemeBrushes.ManualBadgeFg,
                                AppLang.T("winget 응답 시간이 초과되었습니다 (20초)", "winget search timed out (20s)"),
                                AppLang.T("인터넷 연결 상태를 확인한 뒤 다시 시도해 주세요.", "Please check your internet connection and try again.")
                            );
                            return;
                        }

                        _results.Clear();
                        foreach (WingetSearchItem it in parsed) _results.Add(it);

                        if (_results.Count > 0)
                        {
                            _lstResults.SelectedIndex = 0;
                            SetBanner(
                                ThemeBrushes.SuccessBg, ThemeBrushes.SuccessDot, ThemeBrushes.SuccessDot, ThemeBrushes.SuccessFg,
                                AppLang.IsEn
                                    ? string.Format("✓ Supported on winget ({0} matches found)", _results.Count)
                                    : string.Format("✓ winget 자동 설치 지원 확인됨 ({0}개 검색됨)", _results.Count),
                                AppLang.T(
                                    "원하는 패키지를 선택하고 [winget용 JSON 복사]를 누른 뒤, [apps.json 메모장 열기]로 붙여넣으세요.",
                                    "Select a package, click [Copy winget JSON], and paste it into apps.json."
                                )
                            );
                        }
                        else
                        {
                            SetBanner(
                                ThemeBrushes.ManualBadgeBg, ThemeBrushes.ManualBadgeBorder, ThemeBrushes.ManualBadgeFg, ThemeBrushes.ManualBadgeFg,
                                AppLang.IsEn
                                    ? "⚠ Not found on winget (no matches for '" + cleanQuery + "')"
                                    : "⚠ winget 미지원 (공식 저장소에서 '" + cleanQuery + "' 검색 결과 없음)",
                                AppLang.T(
                                    "이 프로그램은 설치 파일(.exe/.msi)을 [installers 폴더 열기]에 넣어두고 [미지원(installers)용 JSON 복사]로 등록하세요.",
                                    "Place its .exe/.msi installer into [Open installers] and register it with [Copy Manual JSON]."
                                )
                            );
                        }
                    }));
                }
                catch { }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // 이름이 다른 단어의 일부로 들어 있는 프로그램을 같은 것으로 보지 않게 한다 (Arc와 Search)
        internal static string NamePattern(string name)
        {
            return "(^|[ (])" + Regex.Escape(name) + "($|[ (])";
        }

        private static string MakeSlugId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "custom-app";
            StringBuilder sb = new StringBuilder();
            foreach (char c in raw.ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            string res = sb.ToString().Trim('-');
            return res.Length > 0 ? res : "custom-app";
        }

        private void CopySelectedId()
        {
            WingetSearchItem sel = _lstResults.SelectedItem as WingetSearchItem;
            if (sel == null) return;
            Clipboard.SetText(sel.PackageId);
            _lblCopyFeedback.Foreground = ThemeBrushes.SuccessFg;
            _lblCopyFeedback.Text = AppLang.T("✓ 패키지 ID 복사됨: ", "✓ Copied Package ID: ") + sel.PackageId;
        }

        private void CopySelectedWingetJson()
        {
            WingetSearchItem sel = _lstResults.SelectedItem as WingetSearchItem;
            if (sel == null) return;

            string safeId = MakeSlugId(sel.PackageId);
            string safeRegPattern = NamePattern(sel.Name);
            string snippet =
                "  {\r\n" +
                "    \"id\": \"" + EscapeJsonString(safeId) + "\",\r\n" +
                "    \"group\": \"시스템 · 인프라\",\r\n" +
                "    \"groupEn\": \"System & Infra\",\r\n" +
                "    \"category\": \"필수 런타임 · 유틸리티\",\r\n" +
                "    \"categoryEn\": \"Core Runtimes & Utilities\",\r\n" +
                "    \"name\": \"" + EscapeJsonString(sel.Name) + "\",\r\n" +
                "    \"nameEn\": \"" + EscapeJsonString(sel.Name) + "\",\r\n" +
                "    \"description\": \"winget 자동 설치 항목 (" + EscapeJsonString(sel.PackageId) + ")\",\r\n" +
                "    \"descriptionEn\": \"Automated winget install (" + EscapeJsonString(sel.PackageId) + ")\",\r\n" +
                "    \"defaultChecked\": false,\r\n" +
                "    \"type\": \"winget\",\r\n" +
                "    \"wingetIds\": [\r\n" +
                "      \"" + EscapeJsonString(sel.PackageId) + "\"\r\n" +
                "    ],\r\n" +
                "    \"detectRegistryPattern\": \"" + EscapeJsonString(safeRegPattern) + "\"\r\n" +
                "  }";

            Clipboard.SetText(snippet);
            _lblCopyFeedback.Foreground = ThemeBrushes.SuccessFg;
            _lblCopyFeedback.Text = AppLang.T(
                "✓ winget JSON 복사됨 — apps.json 마지막 } 뒤에 쉼표(,) 추가 후 붙여넣으세요.",
                "✓ Copied winget JSON — add a comma after the last } in apps.json and paste."
            );
        }

        private void CopyManualJsonTemplate()
        {
            string rawName = (_txtQuery.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(rawName)) rawName = "MyCustomApp";

            StringBuilder patCore = new StringBuilder();
            foreach (char c in rawName)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') patCore.Append(c);
            }
            string fileToken = patCore.Length > 0 ? patCore.ToString() : "SetupFile";
            string safeId = MakeSlugId(fileToken);
            string safeRegPattern = NamePattern(rawName);

            string snippet =
                "  {\r\n" +
                "    \"id\": \"" + EscapeJsonString(safeId) + "\",\r\n" +
                "    \"group\": \"게임 개발 · 전공 툴\",\r\n" +
                "    \"groupEn\": \"Game Dev & Specialized\",\r\n" +
                "    \"category\": \"임베디드 · 하드웨어\",\r\n" +
                "    \"categoryEn\": \"Embedded & Hardware\",\r\n" +
                "    \"name\": \"" + EscapeJsonString(rawName) + "\",\r\n" +
                "    \"nameEn\": \"" + EscapeJsonString(rawName) + "\",\r\n" +
                "    \"description\": \"installers 폴더 내 설치파일 자동 실행 (없을 시 공식 다운로드 페이지 오픈)\",\r\n" +
                "    \"descriptionEn\": \"Runs local installer from installers folder (or opens official page)\",\r\n" +
                "    \"defaultChecked\": false,\r\n" +
                "    \"type\": \"local-or-url\",\r\n" +
                "    \"filePattern\": \"*" + EscapeJsonString(fileToken) + "*\",\r\n" +
                "    \"url\": \"https://example.com\",\r\n" +
                "    \"detectRegistryPattern\": \"" + EscapeJsonString(safeRegPattern) + "\"\r\n" +
                "  }";

            Clipboard.SetText(snippet);
            _lblCopyFeedback.Foreground = ThemeBrushes.ManualBadgeFg;
            _lblCopyFeedback.Text = AppLang.T(
                "✓ 미지원(installers)용 JSON 복사됨 — url 수정 후 apps.json에 붙여넣으세요.",
                "✓ Copied Manual JSON — update url and paste into apps.json."
            );
        }
    }

    public static class Program
    {
        private static Mutex _appSingleInstanceMutex;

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
            string cliLang = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase)) noElevate = true;
                else if (a.Equals("--dry-run", StringComparison.OrdinalIgnoreCase)) dryRun = true;
                else if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                else if (a.Equals("--selftest-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    selfTestOut = Path.GetFullPath(args[++i]);
                }
                else if (a.Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cliLang = args[++i];
                }
            }

            Directory.SetCurrentDirectory(Environment.SystemDirectory); // 바로가기의 "시작 위치"에 놓인 파일을 불러오지 않게 한다
            AppLang.Initialize(cliLang);

            if (!selfTest && !noElevate && !IsAdministrator())
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                    psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                    psi.Arguments = "--no-elevate --lang " + (AppLang.IsEn ? "en" : "ko") + (dryRun ? " --dry-run" : "");
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return 0;
                }
                catch
                {
                    MessageBox.Show(
                        AppLang.T(
                            "관리자 권한 없이 BootBox를 엽니다.\n설치할 때 Windows가 프로그램마다 권한을 다시 물을 수 있습니다.\n\n한 번만 승인하려면 BootBox를 닫고 다시 실행한 뒤 '예'를 누르세요.",
                            "BootBox is opening without administrator rights.\nWindows may ask for approval again for each program you install.\n\nTo approve only once, close BootBox, open it again, and choose 'Yes'."
                        ),
                        "BootBox",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information
                    );
                }
            }

            if (!selfTest)
            {
                bool alreadyOpen = false;
                try
                {
                    bool createdNew;
                    _appSingleInstanceMutex = new Mutex(true, @"Local\BootBox_MainApp_SingleInstance_v1", out createdNew);
                    if (!createdNew) alreadyOpen = true;
                }
                catch (UnauthorizedAccessException)
                {
                    alreadyOpen = true;
                }

                if (alreadyOpen)
                {
                    NativeDwm.ActivateExistingProcessWindow(Process.GetCurrentProcess().ProcessName);
                    return 0;
                }
            }

            try
            {
                Application app = new Application();
                MainWindowController ctrl = new MainWindowController(dryRun);
                app.DispatcherUnhandledException += ctrl.OnUnexpectedError;
                if (selfTest)
                {
                    string summary = ctrl.RunSelfTestSummary();
                    if (!string.IsNullOrWhiteSpace(selfTestOut))
                    {
                        File.WriteAllText(selfTestOut, summary, Encoding.UTF8);
                    }
                    return 0;
                }
                app.Run(ctrl.Window);
                return 0;
            }
            catch (Exception ex)
            {
                if (selfTest && !string.IsNullOrWhiteSpace(selfTestOut))
                {
                    File.WriteAllText(selfTestOut, "SELFTEST_ERR: " + ex.ToString(), Encoding.UTF8);
                    return 1;
                }
                MessageBox.Show(
                    AppLang.T("BootBox 실행 오류:\n", "BootBox Startup Error:\n") + AppLang.DescribeError(ex),
                    AppLang.T("BootBox 오류", "BootBox Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
                return 1;
            }
        }
    }
}

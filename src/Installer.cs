using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("BootBox Setup")]

namespace BootBoxSetup
{
    public static class NativeDwm
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        public const int SW_RESTORE = 9;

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

    public static class SetupLang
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

        public static void SetEnglish(bool isEn)
        {
            IsEn = isEn;
            ApplyThreadCulture();
            SavePreference();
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

        public static string DescribeError(Exception ex)
        {
            if (ex == null) return T("알 수 없는 오류가 발생했습니다.", "An unknown error occurred.");

            Win32Exception w = ex as Win32Exception;
            if (w != null)
            {
                switch (w.NativeErrorCode)
                {
                    case 1223:
                        return T("사용자가 작업을 취소했습니다.", "The operation was canceled by the user.");
                    case 5:
                        return T("액세스가 거부되었습니다 (권한 부족).", "Access is denied (insufficient permissions).");
                    case 2:
                    case 3:
                        return T("지정된 파일 또는 경로를 찾을 수 없습니다.", "The system cannot find the specified file or path.");
                    case 32:
                        return T("다른 프로세스가 파일을 사용 중입니다.", "The file is currently in use by another process.");
                    default:
                        return T("Windows 시스템 오류 (코드 ", "Windows system error (code ") + w.NativeErrorCode + ")";
                }
            }
            if (ex is UnauthorizedAccessException)
            {
                return T(
                    "파일 또는 폴더에 접근할 수 없습니다 (권한 부족 또는 사용 중).",
                    "Access to the file or folder was denied (insufficient permissions or file in use)."
                );
            }
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                return T("대상 파일 또는 폴더를 찾을 수 없습니다.", "The target file or directory could not be found.");
            }
            if (ex is IOException)
            {
                return T(
                    "파일 입출력 오류가 발생했습니다 (파일이 실행 중이거나 잠겨 있을 수 있습니다).",
                    "A file I/O error occurred (a file may be running or locked)."
                );
            }

            string msg = ex.Message ?? "";
            if (IsEn && ContainsKoreanChars(msg))
            {
                return string.Format("Unexpected error ({0}, 0x{1:X8}).", ex.GetType().Name, ex.HResult);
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
            Func<bool> canOpen,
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
                if (canOpen != null && !canOpen()) return;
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

    public class SetupWindowController
    {
        public Window Window { get; private set; }

        private TextBlock _lblSubtitle;
        private Button _btnLangToggle;
        private Border _badgeBg;
        private System.Windows.Shapes.Ellipse _badgeDot;
        private TextBlock _badgeText;
        private TextBlock _lblLocHeader;
        private TextBox _txtInstallDir;
        private Button _btnBrowse;
        private TextBlock _lblOptHeader;
        private TextBlock _lblOptStartNote;
        private TextBlock _lblOptDesktopTitle;
        private TextBlock _lblOptDesktopDesc;
        private CheckBox _chkDesktop;
        private TextBlock _lblOptLaunchTitle;
        private TextBlock _lblOptLaunchDesc;
        private CheckBox _chkLaunch;
        private TextBlock _lblStatus;
        private ProgressBar _progressBar;
        private Button _btnUninstall;
        private Button _btnCancel;
        private Button _btnInstall;
        private bool _isBusy;

        private const string SetupWindowXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='BootBox Setup'
        Width='600' SizeToContent='Height'
        ResizeMode='CanMinimize'
        WindowStartupLocation='CenterScreen'
        Background='#292C33'
        Foreground='#F2F2F2'
        FontFamily='Segoe UI Variable Text, Segoe UI, Malgun Gothic'
        TextOptions.TextFormattingMode='Display'
        UseLayoutRounding='True'
        SnapsToDevicePixels='True'>

  <Window.Resources>
    <!-- ORCA Monochrome ToggleSwitch Style -->
    <Style x:Key='FluentToggle' TargetType='CheckBox'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='CheckBox'>
            <Grid>
              <Border x:Name='track' Width='42' Height='22' CornerRadius='11' Background='#262626' BorderBrush='#484848' BorderThickness='1'/>
              <Ellipse x:Name='knob' Width='16' Height='16' Fill='#9E9E9E' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='3,0,0,0'/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='track' Property='Background' Value='#E5E5E5'/>
                <Setter TargetName='track' Property='BorderBrush' Value='#F5F5F5'/>
                <Setter TargetName='knob' Property='Fill' Value='#171717'/>
                <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
                <Setter TargetName='knob' Property='Margin' Value='0,0,3,0'/>
              </Trigger>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='track' Property='Opacity' Value='0.92'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter Property='Opacity' Value='0.45'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <!-- ORCA Signature Off-White Primary CTA Button -->
    <Style x:Key='PrimaryBtn' TargetType='Button'>
      <Setter Property='Background' Value='#E5E5E5'/>
      <Setter Property='Foreground' Value='#171717'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='FontSize' Value='13'/>
      <Setter Property='Padding' Value='20,9'/>
      <Setter Property='Cursor' Value='Hand'/>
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
                <Setter TargetName='bd' Property='Background' Value='#383838'/>
                <Setter Property='Foreground' Value='#737373'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='DangerSubtleBtn' TargetType='Button'>
      <Setter Property='Background' Value='#362224'/>
      <Setter Property='Foreground' Value='#FCA5A5'/>
      <Setter Property='BorderBrush' Value='#5C3438'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='FontSize' Value='12.5'/>
      <Setter Property='Padding' Value='15,8'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#DC2626'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='#EF4444'/>
                <Setter Property='Foreground' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter TargetName='bd' Property='Background' Value='#2E2E2E'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='#3D3D3D'/>
                <Setter Property='Foreground' Value='#6B6B6B'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='SubtleBtn' TargetType='Button'>
      <Setter Property='Background' Value='#343434'/>
      <Setter Property='Foreground' Value='#E0E0E0'/>
      <Setter Property='BorderBrush' Value='#484848'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='FontSize' Value='12.5'/>
      <Setter Property='FontWeight' Value='Medium'/>
      <Setter Property='Padding' Value='14,8'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#404040'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='#5C5C5C'/>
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

    <Style x:Key='ModernProgressBar' TargetType='ProgressBar'>
      <Setter Property='Height' Value='6'/>
      <Setter Property='Background' Value='#1E1E1E'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ProgressBar'>
            <Grid>
              <Border x:Name='PART_Track' Background='{TemplateBinding Background}' CornerRadius='3'/>
              <Border x:Name='PART_Indicator' HorizontalAlignment='Left' CornerRadius='3'>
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
  </Window.Resources>

  <Grid>
    <Grid.RowDefinitions>
      <RowDefinition Height='Auto'/>
      <RowDefinition Height='Auto'/>
      <RowDefinition Height='Auto'/>
    </Grid.RowDefinitions>

    <!-- Header (ORCA #2A2A2A) -->
    <Border Grid.Row='0' Padding='26,20,26,18' BorderBrush='#3D3D3D' BorderThickness='0,0,0,1' Background='#2A2A2A'>
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>

        <Border Grid.Column='0' Width='44' Height='44' CornerRadius='11' Margin='0,0,14,0' BorderBrush='#525252' BorderThickness='1'>
          <Border.Background>
            <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
              <GradientStop Color='#3A3A3C' Offset='0'/>
              <GradientStop Color='#1E1E20' Offset='1'/>
            </LinearGradientBrush>
          </Border.Background>
          <Path Data='M 22,11 L 22,26 M 16,20 L 22,26 L 28,20 M 12,26 L 12,32 L 32,32 L 32,26'
                Stroke='#F2F2F2' StrokeThickness='2.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
        </Border>

        <StackPanel Grid.Column='1' VerticalAlignment='Center' Margin='0,0,10,0'>
          <TextBlock Text='BootBox' FontSize='19' FontWeight='Bold' Foreground='#F5F5F5'/>
          <TextBlock x:Name='LblSubtitle' Text='포맷 후 필수 프로그램 &amp; 개발 환경 자동 설치기' FontSize='12' Foreground='#A3A3A3' Margin='0,2,0,0' TextTrimming='CharacterEllipsis'/>
        </StackPanel>

        <!-- Language Toggle + Install Status Pill Badge -->
        <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
          <Button x:Name='BtnLangToggle' Style='{StaticResource SubtleBtn}' Content='KO | EN' Padding='10,4' FontSize='11.2' Margin='0,0,8,0' VerticalAlignment='Center'/>
          <Border x:Name='BadgeBg' Background='#343434' BorderBrush='#484848' BorderThickness='1' CornerRadius='12' Padding='11,4' VerticalAlignment='Center'>
            <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
              <Ellipse x:Name='BadgeDot' Width='7' Height='7' Fill='#8E8E8E' Margin='0,0,6,0' VerticalAlignment='Center'/>
              <TextBlock x:Name='BadgeText' Text='확인 중' FontSize='11.5' FontWeight='SemiBold' Foreground='#BDBDBD' VerticalAlignment='Center'/>
            </StackPanel>
          </Border>
        </StackPanel>
      </Grid>
    </Border>

    <!-- Body (ORCA #292C33 canvas + #343434 cards) -->
    <StackPanel Grid.Row='1' Margin='26,20,26,16'>
      <!-- Install Location -->
      <TextBlock x:Name='LblLocHeader' Text='설치 위치' FontSize='12.5' FontWeight='SemiBold' Foreground='#DFDFDF' Margin='2,0,0,8'/>
      <Grid Margin='0,0,0,20'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Border Grid.Column='0' Background='#343434' BorderBrush='#484848' BorderThickness='1' CornerRadius='8' Padding='11,0' Height='38' Margin='0,0,8,0'>
          <TextBox x:Name='TxtInstallDir' Background='Transparent' Foreground='#F2F2F2' CaretBrush='#E5E5E5' BorderThickness='0' FontSize='12.5' VerticalAlignment='Center'/>
        </Border>
        <Button x:Name='BtnBrowse' Grid.Column='1' Style='{StaticResource SubtleBtn}' Content='폴더 변경' Height='38'/>
      </Grid>

      <!-- Options Card -->
      <Grid Margin='2,0,2,8'>
        <TextBlock x:Name='LblOptHeader' Text='설치 옵션' FontSize='12.5' FontWeight='SemiBold' Foreground='#DFDFDF' VerticalAlignment='Center'/>
        <TextBlock x:Name='LblOptStartNote' Text='시작 메뉴 · Windows 검색은 기본 등록됨' FontSize='11.2' Foreground='#90949E' HorizontalAlignment='Right' VerticalAlignment='Center'/>
      </Grid>
      <Border Background='#343434' BorderBrush='#464646' BorderThickness='1' CornerRadius='11' Padding='16,6'>
        <StackPanel>
          <!-- Row 1 -->
          <Grid Margin='0,10'>
            <StackPanel VerticalAlignment='Center' Margin='0,0,54,0'>
              <TextBlock x:Name='LblOptDesktopTitle' Text='바탕화면에 바로가기 만들기' FontSize='13' FontWeight='Medium' Foreground='#F2F2F2'/>
              <TextBlock x:Name='LblOptDesktopDesc' Text='바탕화면에서 BootBox를 바로 실행할 수 있습니다' FontSize='11.2' Foreground='#A3A3A3' Margin='0,2,0,0'/>
            </StackPanel>
            <CheckBox x:Name='ChkDesktop' Style='{StaticResource FluentToggle}' IsChecked='True' HorizontalAlignment='Right' VerticalAlignment='Center'/>
          </Grid>

          <Border Height='1' Background='#444444'/>

          <!-- Row 2 -->
          <Grid Margin='0,10'>
            <StackPanel VerticalAlignment='Center' Margin='0,0,54,0'>
              <TextBlock x:Name='LblOptLaunchTitle' Text='설치 완료 후 BootBox 바로 실행' FontSize='13' FontWeight='Medium' Foreground='#F2F2F2'/>
              <TextBlock x:Name='LblOptLaunchDesc' Text='설치가 끝나면 자동으로 프로그램을 엽니다' FontSize='11.2' Foreground='#A3A3A3' Margin='0,2,0,0'/>
            </StackPanel>
            <CheckBox x:Name='ChkLaunch' Style='{StaticResource FluentToggle}' IsChecked='True' HorizontalAlignment='Right' VerticalAlignment='Center'/>
          </Grid>
        </StackPanel>
      </Border>
    </StackPanel>

    <!-- Footer (ORCA #2A2A2A) -->
    <Border Grid.Row='2' Background='#2A2A2A' BorderBrush='#3D3D3D' BorderThickness='0,1,0,0' Padding='26,14,26,18'>
      <StackPanel>
        <TextBlock x:Name='LblStatus' Text='원하는 작업(설치 또는 제거)을 선택해 주세요.' FontSize='12' Foreground='#B0B0B0' Margin='0,0,0,8'/>
        <ProgressBar x:Name='MainProgressBar' Style='{StaticResource ModernProgressBar}' Minimum='0' Maximum='100' Value='0' Margin='0,0,0,14'/>
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>

          <Button x:Name='BtnUninstall' Grid.Column='0' Style='{StaticResource DangerSubtleBtn}' Content='제거 (Uninstall)'/>
          <Button x:Name='BtnCancel' Grid.Column='2' Style='{StaticResource SubtleBtn}' Content='닫기' Margin='0,0,8,0'/>
          <Button x:Name='BtnInstall' Grid.Column='3' Style='{StaticResource PrimaryBtn}' Content='설치 (Install)'/>
        </Grid>
      </StackPanel>
    </Border>
  </Grid>
</Window>
";

        public SetupWindowController()
        {
            Window = (Window)XamlReader.Parse(SetupWindowXaml);
            Window.SourceInitialized += delegate
            {
                // #2A2A2A -> BGR 0x002A2A2A
                NativeDwm.ApplyDarkTitleBar(Window, 0x002A2A2A);
            };

            _lblSubtitle = (TextBlock)Window.FindName("LblSubtitle");
            _btnLangToggle = (Button)Window.FindName("BtnLangToggle");
            _badgeBg = (Border)Window.FindName("BadgeBg");
            _badgeDot = (System.Windows.Shapes.Ellipse)Window.FindName("BadgeDot");
            _badgeText = (TextBlock)Window.FindName("BadgeText");
            _lblLocHeader = (TextBlock)Window.FindName("LblLocHeader");
            _txtInstallDir = (TextBox)Window.FindName("TxtInstallDir");
            _btnBrowse = (Button)Window.FindName("BtnBrowse");
            _lblOptHeader = (TextBlock)Window.FindName("LblOptHeader");
            _lblOptStartNote = (TextBlock)Window.FindName("LblOptStartNote");
            _lblOptDesktopTitle = (TextBlock)Window.FindName("LblOptDesktopTitle");
            _lblOptDesktopDesc = (TextBlock)Window.FindName("LblOptDesktopDesc");
            _chkDesktop = (CheckBox)Window.FindName("ChkDesktop");
            _lblOptLaunchTitle = (TextBlock)Window.FindName("LblOptLaunchTitle");
            _lblOptLaunchDesc = (TextBlock)Window.FindName("LblOptLaunchDesc");
            _chkLaunch = (CheckBox)Window.FindName("ChkLaunch");
            _lblStatus = (TextBlock)Window.FindName("LblStatus");
            _progressBar = (ProgressBar)Window.FindName("MainProgressBar");
            _btnUninstall = (Button)Window.FindName("BtnUninstall");
            _btnCancel = (Button)Window.FindName("BtnCancel");
            _btnInstall = (Button)Window.FindName("BtnInstall");

            string defaultDir = InstallerEngine.GetDefaultInstallDirectory();
            string detected = InstallerEngine.DetectInstalledDirectory();
            string legacyDir = InstallerEngine.GetLegacyPerUserInstallDirectory();
            if (!string.IsNullOrWhiteSpace(detected) &&
                !detected.Equals(legacyDir, StringComparison.OrdinalIgnoreCase) &&
                BootBoxShared.ProtectedPaths.IsUnderProgramFiles(detected))
            {
                _txtInstallDir.Text = detected;
            }
            else
            {
                _txtInstallDir.Text = defaultDir;
            }

            LanguageDropdownHelper.Attach(
                Window,
                _btnLangToggle,
                delegate { return !_isBusy; },
                delegate { return SetupLang.IsEn; },
                delegate(bool selectEn)
                {
                    SetupLang.SetEnglish(selectEn);
                    ApplyLanguageUI();
                }
            );

            _txtInstallDir.TextChanged += delegate { RefreshInstallStateUI(); };
            _btnBrowse.Click += OnBrowseClick;
            _btnCancel.Click += delegate { Window.Close(); };
            _btnInstall.Click += OnInstallClick;
            _btnUninstall.Click += OnUninstallClick;

            ApplyLanguageUI();
        }

        private static Brush MakeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private void ApplyLanguageUI()
        {
            Window.Title = SetupLang.T("BootBox 설치 마법사", "BootBox Setup");
            _btnLangToggle.Content = SetupLang.IsEn ? "🌐 English ▾" : "🌐 한국어 ▾";
            _lblSubtitle.Text = SetupLang.T(
                "포맷 후 필수 프로그램 & 개발 환경 자동 설치기",
                "Post-Format Essential Apps & Dev Environment Bootstrapper"
            );
            _lblLocHeader.Text = SetupLang.T("설치 위치", "Install Location");
            _btnBrowse.Content = SetupLang.T("폴더 변경", "Browse");
            _lblOptHeader.Text = SetupLang.T("설치 옵션", "Install Options");
            _lblOptStartNote.Text = SetupLang.T(
                "시작 메뉴 · Windows 검색은 기본 등록됨",
                "Start Menu & Search registered automatically"
            );
            _lblOptDesktopTitle.Text = SetupLang.T("바탕화면에 바로가기 만들기", "Create Desktop shortcut");
            _lblOptDesktopDesc.Text = SetupLang.T(
                "바탕화면에서 BootBox를 바로 실행할 수 있습니다",
                "Launch BootBox directly from your Desktop"
            );
            _lblOptLaunchTitle.Text = SetupLang.T("설치 완료 후 BootBox 바로 실행", "Launch BootBox when setup finishes");
            _lblOptLaunchDesc.Text = SetupLang.T(
                "설치가 끝나면 자동으로 프로그램을 엽니다",
                "Open BootBox automatically right after installation"
            );
            _btnUninstall.Content = SetupLang.T("제거 (Uninstall)", "Uninstall");
            _btnCancel.Content = SetupLang.T("닫기", "Close");

            RefreshInstallStateUI();
        }

        private void RefreshInstallStateUI()
        {
            string currentPath = (_txtInstallDir.Text ?? "").Trim();
            bool existsAtPath = InstallerEngine.IsBootBoxInstalledAt(currentPath);
            string detected = InstallerEngine.DetectInstalledDirectory();
            bool installedAnywhere = existsAtPath || !string.IsNullOrWhiteSpace(detected);

            if (existsAtPath)
            {
                _badgeBg.Background = MakeBrush("#1F3026");
                _badgeBg.BorderBrush = MakeBrush("#2E4B39");
                _badgeDot.Fill = MakeBrush("#4ADE80");
                _badgeText.Foreground = MakeBrush("#86EFAC");
                _badgeText.Text = SetupLang.T("설치됨", "Installed");
                _btnInstall.Content = SetupLang.T("재설치 / 업데이트", "Reinstall / Update");
                _lblStatus.Text = SetupLang.T(
                    "이미 설치되어 있습니다. 최신 버전으로 업데이트하거나 제거할 수 있습니다.",
                    "BootBox is already installed. You can update to the latest build or uninstall it."
                );
            }
            else if (!string.IsNullOrWhiteSpace(detected))
            {
                _badgeBg.Background = MakeBrush("#362C1E");
                _badgeBg.BorderBrush = MakeBrush("#614D30");
                _badgeDot.Fill = MakeBrush("#FBBF24");
                _badgeText.Foreground = MakeBrush("#FCD34D");
                _badgeText.Text = SetupLang.T("다른 경로 설치됨", "Installed Elsewhere");
                _btnInstall.Content = SetupLang.T("설치 (Install)", "Install");
                _lblStatus.Text = SetupLang.T("기존 설치 경로: ", "Existing install path: ") + detected;
            }
            else
            {
                _badgeBg.Background = MakeBrush("#343434");
                _badgeBg.BorderBrush = MakeBrush("#484848");
                _badgeDot.Fill = MakeBrush("#8E8E8E");
                _badgeText.Foreground = MakeBrush("#BDBDBD");
                _badgeText.Text = SetupLang.T("미설치", "Not Installed");
                _btnInstall.Content = SetupLang.T("설치 (Install)", "Install");
                _lblStatus.Text = SetupLang.T(
                    "설치 위치와 옵션을 확인한 뒤 [설치]를 클릭하세요.",
                    "Verify the install path and options, then click [Install]."
                );
            }

            if (!_isBusy)
            {
                _btnUninstall.IsEnabled = installedAnywhere;
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _btnInstall.IsEnabled = !busy;
            _btnBrowse.IsEnabled = !busy;
            _btnLangToggle.IsEnabled = !busy;
            _txtInstallDir.IsReadOnly = busy;
            _chkDesktop.IsEnabled = !busy;
            _chkLaunch.IsEnabled = !busy;
            if (busy) _btnUninstall.IsEnabled = false;
            else RefreshInstallStateUI();
        }

        private void DoWpfEvents()
        {
            Window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(delegate { }));
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = SetupLang.T(
                    "BootBox를 설치할 상위 폴더를 선택하세요.",
                    "Select the parent folder where BootBox will be installed."
                );
                dlg.SelectedPath = _txtInstallDir.Text;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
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

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            string targetDir;
            if (!InstallerEngine.TryNormalizeInstallPath(_txtInstallDir.Text, out targetDir))
            {
                MessageBox.Show(
                    Window,
                    SetupLang.T("유효한 로컬 설치 폴더 경로를 입력해 주세요.", "Please enter a valid local installation directory path."),
                    SetupLang.T("경로 확인", "Invalid Path"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            if (!BootBoxShared.ProtectedPaths.IsUnderProgramFiles(targetDir))
            {
                MessageBox.Show(
                    Window,
                    InstallerEngine.UnprotectedPathMessage(),
                    SetupLang.T("설치 위치 제한", "Install Location Not Allowed"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                _txtInstallDir.Text = InstallerEngine.GetDefaultInstallDirectory();
                return;
            }

            // Program Files 밖의 예전 설치본이 남으면 바로가기 없이 방치되므로 먼저 제거하게 한다 (구버전 기본 경로는 설치 때 자동 정리)
            string existing = InstallerEngine.DetectInstalledDirectory();
            if (!string.IsNullOrWhiteSpace(existing) &&
                !BootBoxShared.ProtectedPaths.IsUnderProgramFiles(existing) &&
                !existing.Equals(InstallerEngine.GetLegacyPerUserInstallDirectory(), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    Window,
                    SetupLang.T(
                        "보호되지 않는 위치에 예전 BootBox가 있습니다. [제거]를 먼저 누른 뒤 다시 설치해 주세요.\n\n",
                        "An older BootBox is installed in an unprotected location. Click [Uninstall] first, then install again.\n\n"
                    ) + existing,
                    SetupLang.T("기존 설치 제거 필요", "Remove the Existing Install"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            if (!ConfirmStopInstalling()) return;

            bool mkDesktop = _chkDesktop.IsChecked == true;
            bool launchAfter = _chkLaunch.IsChecked == true;
            SetupLang.SavePreference();

            SetBusy(true);
            _progressBar.Value = 0;

            try
            {
                if (!InstallerEngine.CanWriteToTarget(targetDir))
                {
                    _lblStatus.Text = SetupLang.T(
                        "관리자 권한이 필요한 경로입니다. 권한 승인을 요청합니다...",
                        "Administrator privileges required. Requesting UAC elevation..."
                    );
                    DoWpfEvents();

                    string args = string.Format(
                        "--elevated-install --dir \"{0}\" --desktop {1} --launch {2} --lang {3}",
                        targetDir,
                        mkDesktop ? "1" : "0",
                        launchAfter ? "1" : "0",
                        SetupLang.IsEn ? "en" : "ko"
                    );
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                    psi.Arguments = args;
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    Window.Close();
                    return;
                }

                InstallerEngine.PerformInstall(
                    targetDir, mkDesktop, true, true,
                    delegate(int percent, string msg)
                    {
                        _progressBar.Value = Math.Max(0, Math.Min(100, percent));
                        _lblStatus.Text = msg;
                        DoWpfEvents();
                    }
                );

                RefreshInstallStateUI();
                MessageBox.Show(
                    Window,
                    SetupLang.T("BootBox 설치가 완료되었습니다!\n\n설치 경로:\n", "BootBox installation completed!\n\nInstalled at:\n") + targetDir,
                    SetupLang.T("BootBox 설치 완료", "BootBox Setup Complete"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );

                if (launchAfter)
                {
                    InstallerEngine.LaunchInstalledBootBox(targetDir);
                }
                Window.Close();
            }
            catch (Exception ex)
            {
                SetBusy(false);
                if (SetupLang.IsUacCancelled(ex))
                {
                    _lblStatus.Text = SetupLang.T("관리자 권한 승인이 취소되어 설치를 중단했습니다.", "Installation canceled: administrator permission was not granted.");
                    return;
                }
                _lblStatus.Text = SetupLang.T("설치 중 오류가 발생했습니다.", "An error occurred during installation.");
                MessageBox.Show(
                    Window,
                    SetupLang.T("설치 중 오류가 발생했습니다:\n", "Installation failed:\n") + SetupLang.DescribeError(ex),
                    SetupLang.T("설치 오류", "Setup Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }

        // 계속하면 실행 중인 BootBox가 종료되므로, 프로그램을 설치하는 중이면 먼저 묻는다
        private bool ConfirmStopInstalling()
        {
            return !BootBoxShared.InstallSignal.IsActive() || MessageBox.Show(
                Window,
                SetupLang.T(
                    "BootBox가 지금 프로그램을 설치하고 있습니다.\n계속하면 BootBox가 종료되고 설치가 중단됩니다.\n\n그래도 계속하시겠습니까?",
                    "BootBox is installing programs right now.\nContinuing closes BootBox and stops the installation.\n\nContinue anyway?"
                ),
                SetupLang.T("설치 진행 중", "Installation In Progress"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No
            ) == MessageBoxResult.Yes;
        }

        private void OnUninstallClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            string rawTarget = (_txtInstallDir.Text ?? "").Trim();
            string targetDir;
            if (!InstallerEngine.TryNormalizeInstallPath(rawTarget, out targetDir) || !InstallerEngine.IsBootBoxInstalledAt(targetDir))
            {
                string detected = InstallerEngine.DetectInstalledDirectory();
                if (!string.IsNullOrWhiteSpace(detected)) targetDir = detected;
            }

            if (string.IsNullOrWhiteSpace(targetDir) || !InstallerEngine.IsBootBoxInstalledAt(targetDir))
            {
                MessageBox.Show(
                    Window,
                    SetupLang.T("제거할 BootBox 설치 경로를 찾을 수 없습니다.", "Could not find an installed BootBox directory to remove."),
                    SetupLang.T("제거 안내", "Uninstall"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
                RefreshInstallStateUI();
                return;
            }

            MessageBoxResult ans = MessageBox.Show(
                Window,
                SetupLang.T(
                    "BootBox를 컴퓨터에서 완전히 제거하시겠습니까?\n\n대상 경로:\n" + targetDir + "\n\n(바탕화면·시작 메뉴 바로가기 및 설치된 앱 등록 정보도 함께 삭제됩니다.)",
                    "Are you sure you want to completely remove BootBox?\n\nTarget directory:\n" + targetDir + "\n\n(Desktop/Start Menu shortcuts and Installed Apps registry entry will also be removed.)"
                ),
                SetupLang.T("BootBox 제거 확인", "Confirm Uninstall"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning
            );
            if (ans != MessageBoxResult.Yes) return;
            if (!ConfirmStopInstalling()) return;

            bool deleteUserData = BootBoxShared.UserData.HasUserFiles(targetDir) && MessageBox.Show(
                Window,
                SetupLang.T(
                    "직접 넣은 설치 파일, 로그, 편집한 목록도 모두 삭제하시겠습니까?\n\n'아니요'를 누르면 남겨 둡니다.",
                    "Also delete your installer files, logs and edited list?\n\nChoose 'No' to keep them."
                ),
                SetupLang.T("사용자 파일 삭제", "Delete Your Files"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No
            ) == MessageBoxResult.Yes;

            SetBusy(true);
            _progressBar.Value = 0;

            try
            {
                if (!InstallerEngine.CanWriteToTarget(targetDir))
                {
                    _lblStatus.Text = SetupLang.T(
                        "관리자 권한이 필요한 경로입니다. 권한 승인을 요청합니다...",
                        "Administrator privileges required. Requesting UAC elevation..."
                    );
                    DoWpfEvents();

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                    psi.Arguments = (deleteUserData ? "--delete-all " : "") + string.Format(
                        "--elevated-uninstall --dir \"{0}\" --lang {1}",
                        targetDir,
                        SetupLang.IsEn ? "en" : "ko"
                    );
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    Window.Close();
                    return;
                }

                InstallerEngine.PerformUninstall(
                    targetDir, true, deleteUserData,
                    delegate(int percent, string msg)
                    {
                        _progressBar.Value = Math.Max(0, Math.Min(100, percent));
                        _lblStatus.Text = msg;
                        DoWpfEvents();
                    }
                );

                SetBusy(false);
                _lblStatus.Text = SetupLang.T("BootBox가 깔끔하게 제거되었습니다.", "BootBox has been cleanly uninstalled.");
                MessageBox.Show(
                    Window,
                    SetupLang.T("BootBox 제거가 완료되었습니다!", "BootBox has been uninstalled!"),
                    SetupLang.T("BootBox 제거 완료", "Uninstall Complete"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (Exception ex)
            {
                SetBusy(false);
                if (SetupLang.IsUacCancelled(ex))
                {
                    _lblStatus.Text = SetupLang.T("관리자 권한 승인이 취소되어 제거를 중단했습니다.", "Uninstall canceled: administrator permission was not granted.");
                    return;
                }
                _lblStatus.Text = SetupLang.T("제거 중 오류가 발생했습니다.", "An error occurred during uninstallation.");
                MessageBox.Show(
                    Window,
                    SetupLang.T("제거 중 오류가 발생했습니다:\n", "Uninstallation failed:\n") + SetupLang.DescribeError(ex),
                    SetupLang.T("제거 오류", "Uninstall Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }
    }

    public static class InstallerEngine
    {
        private const string ResourceName = "BootBox.Payload.zip";
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BootBox";

        public static bool IsAdministrator()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static void LaunchInstalledBootBox(string targetDir)
        {
            string exePath = Path.Combine(targetDir, "BootBox.exe");
            if (!File.Exists(exePath)) return;

            string langArg = "--lang " + (SetupLang.IsEn ? "en" : "ko");
            ProcessStartInfo runPsi = new ProcessStartInfo();
            runPsi.FileName = exePath;
            runPsi.WorkingDirectory = targetDir;

            if (IsAdministrator())
            {
                // 이미 관리자 토큰을 보유한 상태이므로 재승격(runas) 없이 단일 프로세스로 직접 실행 (중복 창 원천 방지)
                runPsi.Arguments = "--no-elevate " + langArg;
                runPsi.UseShellExecute = false;
            }
            else
            {
                runPsi.Arguments = langArg;
                runPsi.UseShellExecute = true;
            }
            Process.Start(runPsi);
        }

        public static string GetDefaultInstallDirectory()
        {
            string pf = Environment.GetEnvironmentVariable("ProgramW6432");
            if (string.IsNullOrWhiteSpace(pf))
            {
                pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            }
            return Path.Combine(pf, "BootBox");
        }

        public static string GetLegacyPerUserInstallDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\BootBox"
            );
        }

        public static bool IsBootBoxInstalledAt(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                return Directory.Exists(dir) && File.Exists(Path.Combine(dir, "BootBox.exe"));
            }
            catch { return false; }
        }

        public static string DetectInstalledDirectory()
        {
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            foreach (RegistryKey root in roots)
            {
                try
                {
                    using (RegistryKey key = root.OpenSubKey(UninstallRegKey))
                    {
                        if (key != null)
                        {
                            object loc = key.GetValue("InstallLocation");
                            if (loc != null)
                            {
                                string s = loc.ToString().Trim();
                                if (IsBootBoxInstalledAt(s)) return s;
                            }
                        }
                    }
                }
                catch { }
            }

            string defDir = GetDefaultInstallDirectory();
            if (IsBootBoxInstalledAt(defDir)) return defDir;

            string legacyDir = GetLegacyPerUserInstallDirectory();
            if (IsBootBoxInstalledAt(legacyDir)) return legacyDir;

            return null;
        }

        public static string UnprotectedPathMessage()
        {
            return SetupLang.T(
                "BootBox는 관리자 권한으로 실행되므로 Program Files 안에만 설치할 수 있습니다.\n다른 위치에서는 다른 프로그램이 BootBox 파일을 바꿔치기할 수 있습니다.",
                "BootBox runs as administrator, so it can only be installed inside Program Files.\nElsewhere, other programs could replace its files."
            );
        }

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
            catch { return false; }
        }

        public static bool TryNormalizeInstallPath(string rawPath, out string normalizedDir)
        {
            normalizedDir = null;
            if (string.IsNullOrWhiteSpace(rawPath)) return false;
            if (rawPath.IndexOfAny(new char[] { '"', '|', '<', '>', '\r', '\n', '\0' }) >= 0) return false;
            try
            {
                string full = Path.GetFullPath(rawPath.Trim()).TrimEnd('\\');
                if (!Path.IsPathRooted(full) || full.StartsWith(@"\\", StringComparison.Ordinal)) return false;
                string root = Path.GetPathRoot(full).TrimEnd('\\');
                if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;
                normalizedDir = full;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureNotReparsePoint(string dirPath)
        {
            if (!Directory.Exists(dirPath)) return;
            FileAttributes attr = File.GetAttributes(dirPath);
            if ((attr & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(
                    SetupLang.T(
                        "보안 오류: 심볼릭 링크 또는 정션(ReparsePoint) 경로에는 설치/제거할 수 없습니다.",
                        "Security error: Cannot install or uninstall on a symbolic link or junction (ReparsePoint)."
                    )
                );
            }
        }

        private static void StopRunningBootBoxProcesses(string expectedInstallDir)
        {
            string expectedExe = null;
            if (!string.IsNullOrWhiteSpace(expectedInstallDir))
            {
                try { expectedExe = Path.GetFullPath(Path.Combine(expectedInstallDir, "BootBox.exe")); }
                catch { }
            }

            try
            {
                Process[] procs = Process.GetProcessesByName("BootBox");
                foreach (Process p in procs)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            bool shouldStop = true;
                            if (expectedExe != null)
                            {
                                try
                                {
                                    string procPath = Path.GetFullPath(p.MainModule.FileName);
                                    shouldStop = string.Equals(procPath, expectedExe, StringComparison.OrdinalIgnoreCase);
                                }
                                catch
                                {
                                    shouldStop = false;
                                }
                            }
                            if (shouldStop)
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

        public static void PerformInstall(
            string targetDir,
            bool createDesktopShortcut,
            bool createStartMenuShortcut,
            bool registerUninstaller,
            Action<int, string> onProgress)
        {
            string safeTargetDir;
            if (!TryNormalizeInstallPath(targetDir, out safeTargetDir))
            {
                throw new InvalidOperationException(
                    SetupLang.T("유효하지 않거나 허용되지 않는 설치 경로입니다: ", "Invalid or disallowed install path: ") + targetDir
                );
            }
            // 실제 설치(앱 등록)에만 적용. --test-install 은 앱을 등록하지 않으므로 빌드 폴더에 풀 수 있다.
            if (registerUninstaller && !BootBoxShared.ProtectedPaths.IsUnderProgramFiles(safeTargetDir))
            {
                throw new InvalidOperationException(UnprotectedPathMessage());
            }
            EnsureNotReparsePoint(safeTargetDir);

            if (onProgress != null) onProgress(5, SetupLang.T("실행 중인 BootBox 확인 중...", "Checking running BootBox processes..."));
            StopRunningBootBoxProcesses(safeTargetDir);

            if (onProgress != null) onProgress(12, SetupLang.T("설치 폴더를 준비하는 중...", "Preparing installation directory..."));
            Directory.CreateDirectory(safeTargetDir);
            EnsureNotReparsePoint(safeTargetDir);
            Directory.CreateDirectory(Path.Combine(safeTargetDir, "installers"));
            Directory.CreateDirectory(Path.Combine(safeTargetDir, "logs"));

            string fullTargetRoot = safeTargetDir + "\\";

            BootBoxShared.UserData.BackupEditedCatalog(safeTargetDir);

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream(ResourceName))
            {
                if (resStream == null)
                {
                    throw new InvalidOperationException("Missing embedded payload resource (" + ResourceName + ").");
                }

                using (ZipArchive archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    int total = archive.Entries.Count;
                    int idx = 0;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        idx++;
                        string relPath = entry.FullName.Replace('/', '\\');
                        string destPath = Path.GetFullPath(Path.Combine(safeTargetDir, relPath));

                        if (!destPath.StartsWith(fullTargetRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException("Security error: Zip Slip path blocked (" + entry.FullName + ").");
                        }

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
                        if (onProgress != null) onProgress(pct, SetupLang.T("파일 복사 중: ", "Extracting: ") + entry.Name);
                    }
                }
            }

            BootBoxShared.UserData.RecordCatalog(safeTargetDir);

            string mainExe = Path.Combine(safeTargetDir, "BootBox.exe");
            string uninstExe = Path.Combine(safeTargetDir, "Uninstall.exe");
            string shortcutDesc = SetupLang.T(
                "BootBox — 포맷 후 필수 프로그램 & 개발 환경 자동 설치기",
                "BootBox — Post-Format Essential Apps & Dev Environment Bootstrapper"
            );

            string desktopLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "BootBox.lnk"
            );
            if (createDesktopShortcut)
            {
                if (onProgress != null) onProgress(82, SetupLang.T("바탕화면 바로가기를 생성하는 중...", "Creating Desktop shortcut..."));
                CreateShortcut(desktopLink, mainExe, safeTargetDir, shortcutDesc);
            }

            if (createStartMenuShortcut)
            {
                if (onProgress != null) onProgress(90, SetupLang.T("시작 메뉴 바로가기를 등록하는 중...", "Registering Start Menu shortcut..."));
                string userStartLink = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "BootBox.lnk"
                );
                if (IsAdministrator())
                {
                    string commonStartLink = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                        "BootBox.lnk"
                    );
                    CreateShortcut(commonStartLink, mainExe, safeTargetDir, shortcutDesc);
                    try { if (File.Exists(userStartLink)) File.Delete(userStartLink); }
                    catch { }
                }
                else
                {
                    CreateShortcut(userStartLink, mainExe, safeTargetDir, shortcutDesc);
                }
            }

            if (registerUninstaller)
            {
                if (onProgress != null) onProgress(96, SetupLang.T("Windows 설치된 앱 목록에 등록하는 중...", "Registering in Windows Installed Apps..."));
                RegisterInControlPanel(safeTargetDir, mainExe, uninstExe);

                string legacyDir = GetLegacyPerUserInstallDirectory();
                if (!safeTargetDir.Equals(legacyDir, StringComparison.OrdinalIgnoreCase) &&
                    IsBootBoxInstalledAt(legacyDir))
                {
                    try
                    {
                        EnsureNotReparsePoint(legacyDir);
                        StopRunningBootBoxProcesses(legacyDir);
                        BootBoxShared.UserData.RemoveProgramFiles(legacyDir, false);
                    }
                    catch { }
                }
            }

            if (onProgress != null) onProgress(100, SetupLang.T("BootBox 설치가 완료되었습니다.", "BootBox installation completed."));
        }

        public static void PerformUninstall(
            string targetDir,
            bool removeSystemEntries,
            bool deleteUserData,
            Action<int, string> onProgress)
        {
            string safeTargetDir;
            if (!TryNormalizeInstallPath(targetDir, out safeTargetDir))
            {
                throw new InvalidOperationException(SetupLang.T("유효하지 않은 제거 대상 경로입니다: ", "Invalid uninstall path: ") + targetDir);
            }
            EnsureNotReparsePoint(safeTargetDir);

            if (onProgress != null) onProgress(15, SetupLang.T("실행 중인 BootBox를 종료하는 중...", "Closing running BootBox instances..."));
            StopRunningBootBoxProcesses(safeTargetDir);

            if (removeSystemEntries)
            {
                if (onProgress != null) onProgress(35, SetupLang.T("바탕화면 및 시작 메뉴 바로가기를 제거하는 중...", "Removing Desktop and Start Menu shortcuts..."));
                try
                {
                    string desktopLink = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "BootBox.lnk"
                    );
                    if (File.Exists(desktopLink)) File.Delete(desktopLink);
                }
                catch { }

                try
                {
                    string startMenuLink = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        "BootBox.lnk"
                    );
                    if (File.Exists(startMenuLink)) File.Delete(startMenuLink);
                }
                catch { }

                if (IsAdministrator())
                {
                    try
                    {
                        string commonStartLink = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                            "BootBox.lnk"
                        );
                        if (File.Exists(commonStartLink)) File.Delete(commonStartLink);
                    }
                    catch { }
                }

                if (onProgress != null) onProgress(55, SetupLang.T("Windows 설치된 앱 등록 정보를 제거하는 중...", "Removing Windows Installed Apps entry..."));
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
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
            }

            if (onProgress != null) onProgress(75, SetupLang.T("설치 폴더 및 프로그램 파일을 삭제하는 중...", "Deleting program files..."));
            if (BootBoxShared.UserData.IsInstallFolder(safeTargetDir))
            {
                if (deleteUserData) BootBoxShared.UserData.DeleteUserFiles(safeTargetDir);
                BootBoxShared.UserData.RemoveProgramFiles(safeTargetDir, false);
            }

            if (onProgress != null) onProgress(100, SetupLang.T("BootBox 제거가 완료되었습니다.", "BootBox uninstallation completed."));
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
            RegistryKey root = IsAdministrator() ? Registry.LocalMachine : Registry.CurrentUser;
            if (IsAdministrator())
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false); }
                catch { }
            }

            using (RegistryKey key = root.CreateSubKey(UninstallRegKey))
            {
                if (key == null) return;
                key.SetValue("DisplayName", "BootBox", RegistryValueKind.String);
                key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3), RegistryValueKind.String);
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
        private static Mutex _setupSingleInstanceMutex;

        [STAThread]
        public static int Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--test-install", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    SetupLang.Initialize("ko");
                    InstallerEngine.PerformInstall(args[i + 1], false, false, false, null);
                    return 0;
                }
                if (args[i].Equals("--test-uninstall", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    SetupLang.Initialize("ko");
                    InstallerEngine.PerformUninstall(args[i + 1], false, Array.IndexOf(args, "--delete-all") >= 0, null);
                    return 0;
                }
            }

            bool elevatedInstall = false;
            bool elevatedUninstall = false;
            string targetDir = null;
            bool mkDesktop = true;
            bool launchAfter = true;
            string cliLang = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--elevated-install", StringComparison.OrdinalIgnoreCase)) elevatedInstall = true;
                else if (a.Equals("--elevated-uninstall", StringComparison.OrdinalIgnoreCase)) elevatedUninstall = true;
                else if (a.Equals("--dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) targetDir = args[++i];
                else if (a.Equals("--desktop", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) mkDesktop = (args[++i] == "1");
                else if (a.Equals("--startmenu", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) { ++i; }
                else if (a.Equals("--launch", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) launchAfter = (args[++i] == "1");
                else if (a.Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) cliLang = args[++i];
            }

            SetupLang.Initialize(cliLang);

            if (elevatedInstall && !string.IsNullOrWhiteSpace(targetDir))
            {
                try
                {
                    InstallerEngine.PerformInstall(targetDir, mkDesktop, true, true, null);
                    MessageBox.Show(
                        SetupLang.T("BootBox 설치가 완료되었습니다!\n\n설치 경로:\n", "BootBox installation completed!\n\nInstalled at:\n") + targetDir,
                        SetupLang.T("BootBox 설치 완료", "BootBox Setup Complete"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information
                    );
                    if (launchAfter)
                    {
                        InstallerEngine.LaunchInstalledBootBox(targetDir);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        SetupLang.T("설치 오류:\n", "Setup Error:\n") + SetupLang.DescribeError(ex),
                        SetupLang.T("BootBox 설치 오류", "BootBox Setup Error"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Error
                    );
                    return 1;
                }
            }

            if (elevatedUninstall && !string.IsNullOrWhiteSpace(targetDir))
            {
                try
                {
                    InstallerEngine.PerformUninstall(targetDir, true, Array.IndexOf(args, "--delete-all") >= 0, null);
                    MessageBox.Show(
                        SetupLang.T("BootBox 제거가 완료되었습니다!", "BootBox has been uninstalled!"),
                        SetupLang.T("BootBox 제거 완료", "Uninstall Complete"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information
                    );
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        SetupLang.T("제거 오류:\n", "Uninstall Error:\n") + SetupLang.DescribeError(ex),
                        SetupLang.T("BootBox 제거 오류", "BootBox Uninstall Error"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Error
                    );
                    return 1;
                }
            }

            // 대화형 Setup 창 중복 실행 원천 차단 (이미 열려 있으면 기존 창을 전면으로 활성화)
            bool alreadyOpen = false;
            try
            {
                bool createdNew;
                _setupSingleInstanceMutex = new Mutex(true, @"Local\BootBox_SetupWizard_SingleInstance_v1", out createdNew);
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

            Application app = new Application();
            SetupWindowController ctrl = new SetupWindowController();
            app.Run(ctrl.Window);
            return 0;
        }
    }
}

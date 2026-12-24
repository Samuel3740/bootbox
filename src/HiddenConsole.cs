// winget은 출력을 파이프로 받으면 진행률을 내보내지 않는다.
// 그래서 창 없는 콘솔에서 실행하고, 그 콘솔 화면을 읽어 진행 상황을 알아낸다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace BootBoxShared
{
    // 한 프로세스는 콘솔 하나에만 붙을 수 있으므로 동시에 하나만 쓴다.
    internal sealed class HiddenConsole : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct CONSOLE_SCREEN_BUFFER_INFO
        {
            public short Width, Height, CursorX, CursorY;
            public ushort Attributes;
            public short Left, Top, Right, Bottom, MaxWidth, MaxHeight;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr sec, int disposition, int flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleScreenBufferInfo(SafeFileHandle h, out CONSOLE_SCREEN_BUFFER_INFO info);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleScreenBufferSize(SafeFileHandle h, int size);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool ReadConsoleOutputCharacter(SafeFileHandle h, StringBuilder text, int length, int coord, out int read);

        // shortcut: 3000줄을 넘으면 이후 줄은 읽지 못한다. 한 번에 그만큼 출력하는 도구를 추가하면 늘린다.
        private const int Columns = 400, Rows = 3000;

        private SafeFileHandle _screen;
        private int _nextRow;

        // 새로 끝난 줄을 finished에 넣고, 커서가 있는 줄(진행률)을 돌려준다. 콘솔에 붙지 못하면 null.
        public string Read(int pid, List<string> finished)
        {
            if (_screen == null)
            {
                if (!AttachConsole(pid)) return null;
                _screen = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3 /* open existing */, 0, IntPtr.Zero);
                SetConsoleScreenBufferSize(_screen, (Rows << 16) | Columns); // 긴 주소가 여러 줄로 나뉘지 않게 한다
            }

            CONSOLE_SCREEN_BUFFER_INFO info;
            if (_screen.IsInvalid || !GetConsoleScreenBufferInfo(_screen, out info)) return null;
            for (; _nextRow < info.CursorY; _nextRow++) finished.Add(ReadRow(_nextRow, info.Width));
            return ReadRow(info.CursorY, info.Width);
        }

        private string ReadRow(int row, int width)
        {
            StringBuilder sb = new StringBuilder(width + 1);
            int read;
            if (!ReadConsoleOutputCharacter(_screen, sb, width, row << 16, out read)) return "";
            return sb.ToString(0, Math.Min(read, sb.Length)).Trim();
        }

        public void Dispose()
        {
            if (_screen == null) return;
            _screen.Dispose();
            _screen = null;
            FreeConsole();
        }
    }

    // winget 화면을 영어 한 줄로 요약한다. winget 문구는 Windows 언어를 따르므로 주소와 숫자만 보고 판단한다.
    internal sealed class ProgressSummary
    {
        private static readonly Regex BytesRx = new Regex(@"(\d+(?:[.,]\d+)?) ?([KMGT]?B) / +(\d+(?:[.,]\d+)?) ?([KMGT]?B)$", RegexOptions.None, TimeSpan.FromSeconds(1));
        private static readonly Regex PercentRx = new Regex(@"(?:^|\s)(\d{1,3}) ?%$", RegexOptions.None, TimeSpan.FromSeconds(1));

        public string Phase = "Preparing";
        public string Progress = "";

        // 끝난 줄을 받아 단계를 정한다. 진행률 막대였으면 false(기록할 필요 없음).
        public bool Finish(string line)
        {
            if (ReadProgress(line) != null) return false;
            if (line.Length == 0) return true;
            Phase = line.IndexOf("://", StringComparison.Ordinal) >= 0 ? "Downloading"
                : Phase == "Downloading" ? "Installing" : Phase;
            Progress = "";
            return true;
        }

        public void Update(string currentLine)
        {
            Progress = ReadProgress(currentLine) ?? Progress;
        }

        private static string ReadProgress(string line)
        {
            Match m = BytesRx.Match(line);
            if (m.Success)
            {
                double total = Bytes(m.Groups[3].Value, m.Groups[4].Value);
                string pct = total > 0 ? " (" + (int)(Bytes(m.Groups[1].Value, m.Groups[2].Value) * 100 / total) + "%)" : "";
                return m.Value.Replace("/  ", "/ ") + pct; // winget은 자릿수를 맞추려고 공백을 더 넣는다
            }
            m = PercentRx.Match(line);
            return m.Success ? m.Groups[1].Value + "%" : null;
        }

        private static double Bytes(string number, string unit)
        {
            double value = double.Parse(number.Replace(',', '.'), CultureInfo.InvariantCulture);
            return value * Math.Pow(1024, "BKMGT".IndexOf(unit[0]));
        }
    }
}

// 관리자 권한인 BootBox가 일반 권한이면 충분한 도구(pip, npm, VS Code, MSYS2, 브라우저)를 낮은 권한으로 실행하고,
// 관리자 권한이 필요한 winget은 진짜인지 확인한 뒤에만 쓰게 한다.
// 이 도구들은 일반 프로그램도 바꿀 수 있는 폴더에 있으므로 그대로 실행하면 관리자 권한을 빼앗길 수 있다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BootBoxShared
{
    internal sealed class StandardUserProcess : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_MANDATORY_LABEL
        {
            public IntPtr Sid;
            public int Attributes;
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SaferCreateLevel(int scopeId, int levelId, int flags, out IntPtr level, IntPtr reserved);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SaferComputeTokenFromLevel(IntPtr level, IntPtr inToken, out IntPtr outToken, int flags, IntPtr reserved);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SaferCloseLevel(IntPtr level);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool ConvertStringSidToSid(string text, out IntPtr sid);
        [DllImport("advapi32.dll")]
        private static extern int GetLengthSid(IntPtr sid);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SetTokenInformation(IntPtr token, int infoClass, ref TOKEN_MANDATORY_LABEL info, int length);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessAsUser(IntPtr token, string app, StringBuilder commandLine, IntPtr procAttr, IntPtr threadAttr,
            bool inheritHandles, int flags, IntPtr environment, string workingDir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr mem);

        private const int TokenIntegrityLevel = 25;
        private const int CREATE_UNICODE_ENVIRONMENT = 0x400;
        private const int CREATE_NO_WINDOW = 0x08000000;
        private const int STARTF_USESTDHANDLES = 0x100;

        private IntPtr _handle;
        private readonly List<Thread> _readers = new List<Thread>();

        public Process Process { get; private set; }

        // 같은 사용자의 권한에서 관리자 권한만 뺀 토큰. 만들지 못하면 예외를 던지며, 관리자 권한으로 대신 실행하지 않는다.
        private static IntPtr CreateStandardToken()
        {
            IntPtr level, token;
            if (!SaferCreateLevel(2 /* user scope */, 0x20000 /* normal user */, 1, out level, IntPtr.Zero)) throw new Win32Exception();
            try
            {
                if (!SaferComputeTokenFromLevel(level, IntPtr.Zero, out token, 0, IntPtr.Zero)) throw new Win32Exception();
            }
            finally { SaferCloseLevel(level); }

            IntPtr sid = IntPtr.Zero;
            try
            {
                if (!ConvertStringSidToSid("S-1-16-8192" /* medium integrity */, out sid)) throw new Win32Exception();
                TOKEN_MANDATORY_LABEL label = new TOKEN_MANDATORY_LABEL();
                label.Sid = sid;
                label.Attributes = 0x20;
                if (!SetTokenInformation(token, TokenIntegrityLevel, ref label, Marshal.SizeOf(label) + GetLengthSid(sid))) throw new Win32Exception();
                return token;
            }
            catch
            {
                CloseHandle(token);
                throw;
            }
            finally
            {
                if (sid != IntPtr.Zero) LocalFree(sid);
            }
        }

        private static IntPtr BuildEnvironment()
        {
            SortedDictionary<string, string> vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry e in Environment.GetEnvironmentVariables()) vars[(string)e.Key] = (string)e.Value;
            vars["NoDefaultCurrentDirectoryInExePath"] = "1";
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> v in vars) sb.Append(v.Key).Append('=').Append(v.Value).Append('\0');
            return Marshal.StringToHGlobalUni(sb.Append('\0').ToString());
        }

        // onLine 이 null 이면 출력을 받지 않는다.
        public static StandardUserProcess Start(string filePath, string arguments, Action<string> onLine)
        {
            StandardUserProcess result = new StandardUserProcess();
            AnonymousPipeServerStream stdout = null, stderr = null;
            IntPtr token = IntPtr.Zero, env = IntPtr.Zero;
            try
            {
                token = CreateStandardToken();
                env = BuildEnvironment();
                STARTUPINFO si = new STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                if (onLine != null)
                {
                    stdout = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                    stderr = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                    si.dwFlags = STARTF_USESTDHANDLES;
                    si.hStdOutput = stdout.ClientSafePipeHandle.DangerousGetHandle();
                    si.hStdError = stderr.ClientSafePipeHandle.DangerousGetHandle();
                }

                PROCESS_INFORMATION pi;
                StringBuilder cmd = new StringBuilder("\"" + filePath + "\" " + arguments);
                if (!CreateProcessAsUser(token, filePath, cmd, IntPtr.Zero, IntPtr.Zero, onLine != null,
                    CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW, env, Environment.SystemDirectory, ref si, out pi))
                {
                    throw new Win32Exception();
                }
                CloseHandle(pi.hThread);
                result._handle = pi.hProcess;
                try { result.Process = Process.GetProcessById(pi.dwProcessId); }
                catch (ArgumentException) { } // 이미 끝난 프로세스

                if (onLine != null)
                {
                    stdout.DisposeLocalCopyOfClientHandle();
                    stderr.DisposeLocalCopyOfClientHandle();
                    result.ReadLines(stdout, onLine);
                    result.ReadLines(stderr, onLine);
                }
                return result;
            }
            catch
            {
                if (stdout != null) stdout.Dispose();
                if (stderr != null) stderr.Dispose();
                result.Dispose();
                throw;
            }
            finally
            {
                if (env != IntPtr.Zero) Marshal.FreeHGlobal(env);
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }

        private void ReadLines(Stream stream, Action<string> onLine)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (StreamReader r = new StreamReader(stream, Encoding.UTF8))
                    {
                        string line;
                        while ((line = r.ReadLine()) != null) onLine(line);
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            });
            t.IsBackground = true;
            t.Start();
            _readers.Add(t);
        }

        public int WaitForExit()
        {
            WaitForSingleObject(_handle, 0xFFFFFFFF);
            // 백그라운드에 남은 하위 프로세스(gpg-agent 등)가 출력을 붙잡고 있어도 멈추지 않는다
            foreach (Thread t in _readers) t.Join(3000);
            int code;
            if (!GetExitCodeProcess(_handle, out code)) throw new Win32Exception();
            return code;
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero) CloseHandle(_handle);
            _handle = IntPtr.Zero;
            if (Process != null) Process.Dispose();
        }

        // 웹 페이지나 스토어를 일반 권한으로 연다
        public static void OpenUri(string uri, bool isAdministrator)
        {
            if (!isAdministrator)
            {
                ProcessStartInfo psi = new ProcessStartInfo(uri);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return;
            }
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using (Start(explorer, "\"" + uri + "\"", null)) { }
        }
    }

    internal static class WingetAlias
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, int access, int share, IntPtr sec, int disposition, int flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);

        private const string Family = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";
        private const uint IO_REPARSE_TAG_APPEXECLINK = 0x8000001B;

        // PATH는 일반 프로그램도 바꿀 수 있으므로 찾지 않는다. 실행 링크도 나중에 바뀔 수 있어, 링크가 가리키는 보호된 파일을 돌려준다.
        public static string Resolve()
        {
            string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps");
            foreach (string path in new string[] { Path.Combine(apps, "winget.exe"), Path.Combine(apps, Family, "winget.exe") })
            {
                string target = ReadTarget(path);
                if (target != null && File.Exists(target)) return target;
            }
            return null;
        }

        // Program Files\WindowsApps(관리자도 함부로 못 바꾸는 폴더) 안의 Microsoft 앱 설치 관리자를 가리키는 링크일 때만 그 경로를 돌려준다
        public static string ReadTarget(string path)
        {
            byte[] buf = new byte[16384];
            int size;
            using (SafeFileHandle h = CreateFile(path, 0, 7, IntPtr.Zero, 3 /* open existing */, 0x02200000 /* reparse point itself */, IntPtr.Zero))
            {
                if (h.IsInvalid || !DeviceIoControl(h, 0x900A8 /* FSCTL_GET_REPARSE_POINT */, IntPtr.Zero, 0, buf, buf.Length, out size, IntPtr.Zero)) return null;
            }
            if (size < 12 || BitConverter.ToUInt32(buf, 0) != IO_REPARSE_TAG_APPEXECLINK) return null;

            // 8바이트 헤더, 4바이트 버전, 이어서 패키지 이름 / 앱 ID / 실행 파일 경로
            string[] parts = Encoding.Unicode.GetString(buf, 12, size - 12).Split('\0');
            if (parts.Length < 3 || !parts[0].Equals(Family, StringComparison.OrdinalIgnoreCase)) return null;
            string prefix = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsApps\Microsoft.DesktopAppInstaller_");
            bool genuine = parts[2].IndexOf("..", StringComparison.Ordinal) < 0
                && parts[2].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && parts[2].EndsWith(@"__8wekyb3d8bbwe\winget.exe", StringComparison.OrdinalIgnoreCase);
            return genuine ? parts[2] : null;
        }
    }
}

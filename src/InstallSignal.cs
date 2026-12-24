// BootBox가 프로그램을 설치하는 동안 켜 두는 표시. 설치 마법사와 제거 프로그램이 확인해 도중에 끄지 않도록 묻는다.
using System;
using System.Threading;

namespace BootBoxShared
{
    internal static class InstallSignal
    {
        private const string Name = @"Local\BootBox_Installing_v1";

        // 돌려받은 값을 Dispose하면 꺼진다. BootBox가 강제로 꺼져도 Windows가 정리한다.
        public static IDisposable Begin()
        {
            return new Mutex(false, Name);
        }

        public static bool IsActive()
        {
            try
            {
                Mutex m;
                if (!Mutex.TryOpenExisting(Name, out m)) return false;
                m.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // 관리자 권한인 BootBox가 켜 둔 표시
            }
        }
    }
}

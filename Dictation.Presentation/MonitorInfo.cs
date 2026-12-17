using System.Runtime.InteropServices;

namespace Dictation.Presentation
{
    /// <summary>对应 Win32 MONITORINFO，坐标均为虚拟桌面像素。</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        internal int Size;
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
        internal int WorkLeft;
        internal int WorkTop;
        internal int WorkRight;
        internal int WorkBottom;
        internal int Flags;
    }
}

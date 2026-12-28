using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct BitmapInfo
        {
            internal int Size, Width, Height;
            internal short Planes, Bits;
            internal int Compression, ImageSize, X, Y, Colors, Important;
        }
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        internal struct Blend { internal byte Op, Flags, Alpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct RawDevice { internal ushort Page, Usage; internal int Flags; internal IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct CursorInfo { internal int Size, Flags; internal IntPtr Cursor; internal Point Position; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct IconInfo { internal int Icon, X, Y; internal IntPtr Mask, Color; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr w,out Rect bounds);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr w,System.Text.StringBuilder text,int length);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] internal static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr w,int id,int modifiers,int key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr w,int id);
        [DllImport("user32.dll")] internal static extern bool RegisterRawInputDevices(ref RawDevice devices, uint count, int size);
        [DllImport("user32.dll")] internal static extern uint GetRawInputData(IntPtr data,uint cmd,IntPtr buffer,ref uint size,uint header);
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(Point pt, int flags);
        [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint dx,out uint dy);
        [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(IntPtr w,uint value);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr w, int command);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr w,IntPtr order,int x,int y,int cx,int cy,int flags);
        [DllImport("user32.dll", SetLastError=true)]
        internal static extern bool UpdateLayeredWindow(IntPtr w,IntPtr dest,ref Point pos,ref Size size,
                  IntPtr src,ref Point srcPos,int key,ref Blend blend,int flags);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr hdc,IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr pixels,IntPtr section,uint offset);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateBitmap(int w,int h,uint planes,uint bits,byte[] data);
        [DllImport("user32.dll")] internal static extern IntPtr LoadCursor(IntPtr inst, IntPtr id);
        [DllImport("user32.dll")] internal static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("user32.dll")] internal static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll")] internal static extern bool SetSystemCursor(IntPtr cursor, uint id);
        [DllImport("user32.dll")] internal static extern bool SystemParametersInfo(uint action, uint p, IntPtr data, uint flags);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string name,string caption);
    }
}
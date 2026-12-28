using System;
using System.Threading;
using System.Runtime.InteropServices;

namespace KittyCursor
{
    // Audio is optional. One background writer, with cancellation between
    // chunks, keeps the UI free even if the sound server is slow to start.
    internal sealed class LinuxAudio
    {
        [DllImport("libpulse-simple.so.0")] static extern IntPtr pa_simple_new(string server, string app,
            int direction, string device, string stream, int[] spec, IntPtr map, IntPtr attr, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_write(IntPtr s, IntPtr data, UIntPtr len, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_drain(IntPtr s, out int error);
        [DllImport("libpulse-simple.so.0")] static extern void pa_simple_free(IntPtr s);
        [DllImport("libmochi-volume.so")] static extern int mochi_volume_changed();
        int version;
        bool unavailable;
        internal bool Changed()
        {
            if (unavailable) return false;
            try { return mochi_volume_changed()!=0; }
            catch (DllNotFoundException) { unavailable=true; return false; }
        }

        internal void Stop() { Interlocked.Increment(ref version); }
        internal void Play(byte[] wave)
        {
            int id=Interlocked.Increment(ref version);
            ThreadPool.QueueUserWorkItem(delegate {
                IntPtr stream=IntPtr.Zero;
                GCHandle pin=default(GCHandle);
                try
                {
                    int error;
                    // PA_SAMPLE_S16LE, 22050Hz, mono.
                    stream=pa_simple_new(null,"Mochi Cursor",1,null,"Mochi",new int[] {3,22050,1},
                                         IntPtr.Zero,IntPtr.Zero,out error);
                    if (stream==IntPtr.Zero) return;
                    pin=GCHandle.Alloc(wave,GCHandleType.Pinned);
                    for(int offset=44;offset<wave.Length;offset+=2048)
                    {
                        if (id!=Volatile.Read(ref version)) return;
                        int length=Math.Min(2048,wave.Length-offset);
                        if (pa_simple_write(stream,IntPtr.Add(pin.AddrOfPinnedObject(),offset),(UIntPtr)length,out error)<0) return;
                    }
                    if (id==Volatile.Read(ref version)) pa_simple_drain(stream,out error);
                }
                catch (DllNotFoundException) { }
                finally
                {
                    if(pin.IsAllocated) pin.Free();
                    if(stream!=IntPtr.Zero) pa_simple_free(stream);
                }
            });
        }
    }
}

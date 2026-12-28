#if LINUX
namespace KittyCursor
{
    internal static class LinuxTests
    {
        static void Main()
        {
            BehaviorTests.Run();
            PreferenceTests.Run();
            ChaseTests.Run();
            InstinctTests.Run();
        }
    }
}
#endif

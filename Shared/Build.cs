namespace Satellite
{
    // The mod's version, for the SPT it's built for (Directory.Build.props has the same; build.ps1 checks).
    internal static class Build
    {
#if SPT5
        internal const string Version = "2.0.1";
        internal const string Spt = "~5.0.0-0";
#else
        internal const string Version = "2.0.1";
        internal const string Spt = "~4.1.0";
#endif
    }
}

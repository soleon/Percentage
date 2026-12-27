namespace Percentage.App.Services;

/// <summary>What the portable version does about new versions. The Store updates its own version.</summary>
/// <remarks>The names are stored in the user's settings, so do not rename them.</remarks>
internal enum UpdateMode
{
    Off,
    Notify,

    /// <summary>Downloads a new version, which starts when the user restarts the app.</summary>
    Download,

    /// <summary>Downloads a new version and restarts the app without a question.</summary>
    Automatic
}

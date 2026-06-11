namespace WitnessBuild.UI;

/// <summary>
/// Configuration for auto-discovery script generation.
/// The script walks the push folder after a successful build
/// and creates SHA1 hashes for all discovered artifacts.
/// </summary>
internal sealed class ScriptDefinition
{
    /// <summary>
    /// Root folder where the build places service artifacts.
    /// e.g. "$HOME/make-acerest-installer/ACEREST3.0"
    /// </summary>
    public string PushFolder { get; set; } = "";

    /// <summary>Hash command to use for checksums. Default: sha1sum.</summary>
    public string HashCommand { get; set; } = "sha1sum";
}
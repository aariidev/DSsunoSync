using System;
namespace SunoSync.Setup;

internal sealed class SetupArguments
{
    public bool Silent { get; set; }
    public bool AfterUpdate { get; set; }
    public bool Uninstall { get; set; }
    public bool RemoveUserData { get; set; }
    public bool NoLaunch { get; set; }
    public bool TrustCertificate { get; set; }
    public bool UntrustCertificate { get; set; }
    public bool CreateDesktopShortcut { get; set; }
    public string InstallDirectory { get; set; }

    public static SetupArguments Parse(string[] args)
    {
        var options = new SetupArguments();
        foreach (var rawArgument in args)
        {
            var argument = (rawArgument ?? "").Trim().Trim('"');
            if (argument.Equals("/SILENT", StringComparison.OrdinalIgnoreCase)
                || argument.Equals("/VERYSILENT", StringComparison.OrdinalIgnoreCase)
                || argument.Equals("--silent", StringComparison.OrdinalIgnoreCase))
            {
                options.Silent = true;
            }
            else if (argument.Equals("/UNINSTALL", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
            {
                options.Uninstall = true;
            }
            else if (argument.Equals("/REMOVEUSERDATA=1", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("--remove-user-data", StringComparison.OrdinalIgnoreCase))
            {
                options.RemoveUserData = true;
            }
            else if (argument.Equals("/NOAPPSTART", StringComparison.OrdinalIgnoreCase))
            {
                options.NoLaunch = true;
            }
            else if (argument.Equals("/TRUSTCERT", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("--trust-certificate", StringComparison.OrdinalIgnoreCase))
            {
                options.TrustCertificate = true;
            }
            else if (argument.Equals("/UNTRUSTCERT", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("--untrust-certificate", StringComparison.OrdinalIgnoreCase))
            {
                options.UntrustCertificate = true;
            }
            else if (argument.Equals("/AFTERUPDATE=1", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("--afterupdate", StringComparison.OrdinalIgnoreCase))
            {
                options.AfterUpdate = true;
            }
            else if (argument.StartsWith("/DIR=", StringComparison.OrdinalIgnoreCase)
                     || argument.StartsWith("--install-dir=", StringComparison.OrdinalIgnoreCase))
            {
                var separator = argument.IndexOf('=');
                var value = argument[(separator + 1)..].Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(value)) options.InstallDirectory = value;
            }
        }

        return options;
    }
}
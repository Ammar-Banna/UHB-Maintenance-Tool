namespace UhbTool.Core;

public enum ExitMeaning
{
    Success,
    RestartNeeded,
    AlreadyInstalled,
    /// <summary>Windows can run only one installation at a time.</summary>
    Busy,
    /// <summary>The installer said clearly why it did not install.</summary>
    Refused,
    /// <summary>A code of the installer's own. The program may still have been installed.</summary>
    Unclear,
}

/// <summary>The codes shared by Windows Installer and Windows Update.</summary>
public static class ExitCode
{
    public static ExitMeaning Meaning(int code) => code switch
    {
        0 => ExitMeaning.Success,
        1641 or 3010 => ExitMeaning.RestartNeeded,
        2359302 => ExitMeaning.AlreadyInstalled,
        1618 => ExitMeaning.Busy,
        _ => Reason(code) is null ? ExitMeaning.Unclear : ExitMeaning.Refused,
    };

    /// <summary>The reason to show, for a code that has one.</summary>
    public static Msg? Reason(int code) => code switch
    {
        1602 => new("result.userCancelled"),
        1618 => new("result.installerBusy"),
        1638 => new("result.otherVersion"),
        -2145124329 => new("result.notApplicable"),
        _ => null,
    };
}

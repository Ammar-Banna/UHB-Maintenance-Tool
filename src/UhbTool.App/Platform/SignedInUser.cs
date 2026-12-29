using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UhbTool.App;

public static partial class SignedInUser
{
    // WTS_INFO_CLASS
    private const int UserName = 5, DomainName = 7;

    /// <summary>The account signed in to this session, when the tool was started with another one; otherwise null.</summary>
    public static string? IfOther()
    {
        using var me = Process.GetCurrentProcess();
        var (user, domain) = (Query(me.SessionId, UserName), Query(me.SessionId, DomainName));
        var isSame = user.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase)
            && domain.Equals(Environment.UserDomainName, StringComparison.OrdinalIgnoreCase);
        return user == "" || isSame ? null : user;
    }

    private static string Query(int session, int what)
    {
        if (!WTSQuerySessionInformationW(0, session, what, out var text, out _)) return "";
        try { return Marshal.PtrToStringUni(text) ?? ""; }
        finally { WTSFreeMemory(text); }
    }

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(nint server, int session, int what, out nint text, out int bytes);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(nint memory);
}

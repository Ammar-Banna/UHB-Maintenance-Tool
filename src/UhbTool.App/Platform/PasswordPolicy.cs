using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace UhbTool.App;

/// <summary>Asks Windows whether it would accept a password, before anything depends on it.</summary>
public static unsafe partial class PasswordPolicy
{
    private const int PasswordReset = 3;

    /// <summary>When the policy cannot be read, Windows decides later, when the account is made.</summary>
    public static bool Accepts(string account, string password)
    {
        fixed (char* name = account, text = password)
        {
            var input = new ResetInput { Password = text, Account = name };
            if (NetValidatePasswordPolicy(null, 0, PasswordReset, &input, out var output) != 0 || output is null) return true;
            var status = output->Status;
            NetValidatePasswordPolicyFree(&output);
            return status == 0;
        }
    }

    // Laid out as in lmaccess.h.
    [StructLayout(LayoutKind.Sequential)]
    private struct PersistedFields
    {
        public uint Present;
        public FILETIME PasswordLastSet, BadPasswordTime, LockoutTime;
        public uint BadPasswordCount, HistoryLength;
        public void* History;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ResetInput
    {
        public PersistedFields Fields;
        public char* Password;
        public char* Account;
        public uint HashLength;
        public byte* Hash;
        public byte MustChange, ClearLockout;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ValidationOutput
    {
        public PersistedFields Changed;
        public uint Status;
    }

    [LibraryImport("netapi32.dll")]
    private static partial uint NetValidatePasswordPolicy(char* server, nint qualifier, int type, void* input, out ValidationOutput* output);

    [LibraryImport("netapi32.dll")]
    private static partial uint NetValidatePasswordPolicyFree(ValidationOutput** output);
}

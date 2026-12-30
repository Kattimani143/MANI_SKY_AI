using System.Runtime.InteropServices;
using System.Text;

namespace ManiSkyAI.Services;

/// <summary>
/// Securely stores and retrieves the Gemini API key using native Windows Credential Manager (advapi32.dll).
/// </summary>
public sealed class CredentialManagerService
{
    private const string TargetName = "MANI_SKY_AI_GEMINI_API_KEY";
    private const uint CRED_TYPE_GENERIC = 1;
    private const uint CRED_PERSIST_LOCAL_MACHINE = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite([In] ref CREDENTIAL userCredential, [In] uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, int reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree([In] IntPtr buffer);

    public bool SaveApiKey(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return DeleteApiKey();

        var bytes = Encoding.Unicode.GetBytes(apiKey.Trim());
        var blobPtr = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blobPtr, bytes.Length);
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = TargetName,
                Comment = "Gemini API Key for MANI SKY AI",
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blobPtr,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
                UserName = Environment.UserName
            };
            return CredWrite(ref cred, 0);
        }
        finally
        {
            Marshal.FreeCoTaskMem(blobPtr);
        }
    }

    public string LoadApiKey()
    {
        if (CredRead(TargetName, CRED_TYPE_GENERIC, 0, out var credPtr))
        {
            try
            {
                var cred = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
                if (cred.CredentialBlob != IntPtr.Zero && cred.CredentialBlobSize > 0)
                {
                    var bytes = new byte[cred.CredentialBlobSize];
                    Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
                    return Encoding.Unicode.GetString(bytes).Trim();
                }
            }
            finally
            {
                CredFree(credPtr);
            }
        }

        // Optional environment variable fallback
        return Environment.GetEnvironmentVariable("GEMINI_API_KEY")
               ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY")
               ?? string.Empty;
    }

    public bool DeleteApiKey() => CredDelete(TargetName, CRED_TYPE_GENERIC, 0);
}

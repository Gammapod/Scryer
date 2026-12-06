using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Scryer;

// Uses the default user keychain; secret bytes never appear in a process command line.
public sealed class OpenRouterMacKeyStore : IOpenRouterKeyStore
{
    private static readonly byte[] Service = Encoding.UTF8.GetBytes("Scryer.OpenRouter");
    private static readonly byte[] Account = Encoding.UTF8.GetBytes("default");
    private const int NotFound = -25300;
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, out uint passwordLength, out IntPtr passwordData, out IntPtr item);
    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, uint passwordLength, byte[] password, out IntPtr item);
    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);
    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(IntPtr item);
    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr value);

    private static void EnsureMac()
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
    }

    private static int Find(out uint length, out IntPtr data, out IntPtr item) =>
        SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service,
            (uint)Account.Length, Account, out length, out data, out item);

    private static void Release(IntPtr data, IntPtr item)
    {
        if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data);
        if (item != IntPtr.Zero) CFRelease(item);
    }

    public bool HasKey
    {
        get
        {
            EnsureMac();
            var status = Find(out _, out var data, out var item);
            try
            {
                if (status == NotFound) return false;
                if (status != 0) throw new InvalidOperationException("Could not access the macOS Keychain.");
                return true;
            }
            finally { Release(data, item); }
        }
    }

    public string Load()
    {
        EnsureMac();
        var status = Find(out var length, out var data, out var item);
        try
        {
            if (status != 0 || length == 0 || length > 65536 || data == IntPtr.Zero)
                throw new InvalidOperationException("Could not read the OpenRouter key from Keychain.");
            var bytes = new byte[(int)length];
            try
            {
                Marshal.Copy(data, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { Release(data, item); }
    }

    public void SaveNew(string key)
    {
        EnsureMac();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var bytes = Encoding.UTF8.GetBytes(key);
        try
        {
            var status = SecKeychainAddGenericPassword(IntPtr.Zero, (uint)Service.Length, Service,
                (uint)Account.Length, Account, (uint)bytes.Length, bytes, out var item);
            if (item != IntPtr.Zero) CFRelease(item);
            if (status != 0) throw new InvalidOperationException("Could not save the OpenRouter key in Keychain.");
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public bool Delete()
    {
        EnsureMac();
        var status = Find(out _, out var data, out var item);
        try
        {
            if (status == NotFound) return false;
            if (status != 0 || item == IntPtr.Zero || SecKeychainItemDelete(item) != 0)
                throw new InvalidOperationException("Could not remove the OpenRouter key from Keychain.");
            return true;
        }
        finally { Release(data, item); }
    }
}

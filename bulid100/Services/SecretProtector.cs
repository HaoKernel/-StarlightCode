using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace StarlightCode.Services;

public static class SecretProtector
{
    private const int CryptProtectUiForbidden = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("StarlightCode.ProfileKey.v1");

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        byte[] input = Encoding.UTF8.GetBytes(plainText);
        byte[] entropy = (byte[])Entropy.Clone();
        DataBlob inBlob = CreateBlob(input);
        DataBlob entropyBlob = CreateBlob(entropy);
        DataBlob outBlob = default;

        try
        {
            if (!CryptProtectData(ref inBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
            {
                throw new InvalidOperationException($"DPAPI 加密失败，错误码 {Marshal.GetLastWin32Error()}。");
            }

            byte[] output = ReadBlob(outBlob);
            return Convert.ToBase64String(output);
        }
        finally
        {
            FreeManagedBlob(inBlob);
            FreeManagedBlob(entropyBlob);
            FreeNativeBlob(outBlob);
            CryptographicOperations.ZeroMemory(input);
        }
    }

    public static string Unprotect(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText))
        {
            return string.Empty;
        }

        byte[] input;
        try
        {
            input = Convert.FromBase64String(cipherText);
        }
        catch (FormatException)
        {
            return string.Empty;
        }

        byte[] entropy = (byte[])Entropy.Clone();
        DataBlob inBlob = CreateBlob(input);
        DataBlob entropyBlob = CreateBlob(entropy);
        DataBlob outBlob = default;

        try
        {
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
            {
                return string.Empty;
            }

            byte[] output = ReadBlob(outBlob);
            return Encoding.UTF8.GetString(output);
        }
        finally
        {
            FreeManagedBlob(inBlob);
            FreeManagedBlob(entropyBlob);
            FreeNativeBlob(outBlob);
            CryptographicOperations.ZeroMemory(input);
        }
    }

    private static DataBlob CreateBlob(byte[] data)
    {
        IntPtr ptr = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, ptr, data.Length);
        return new DataBlob { cbData = data.Length, pbData = ptr };
    }

    private static byte[] ReadBlob(DataBlob blob)
    {
        byte[] result = new byte[blob.cbData];
        if (blob.cbData > 0 && blob.pbData != IntPtr.Zero)
        {
            Marshal.Copy(blob.pbData, result, 0, blob.cbData);
        }
        return result;
    }

    private static void FreeManagedBlob(DataBlob blob)
    {
        if (blob.pbData != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(blob.pbData);
        }
    }

    private static void FreeNativeBlob(DataBlob blob)
    {
        if (blob.pbData != IntPtr.Zero)
        {
            LocalFree(blob.pbData);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}

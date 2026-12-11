using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace FM24Assistant.Services.Memory;

/// <summary>
/// Read-only Win32 native memory reader for Football Manager 2024 (fm.exe).
/// Uses PROCESS_VM_READ | PROCESS_QUERY_INFORMATION only (zero write risk).
/// Supports multi-level pointer chain resolution and AOB (Array of Bytes) signature scanning.
/// </summary>
public sealed class FmMemoryEngine : IDisposable
{
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessQueryInformation = 0x0400;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(
        IntPtr hProcess,
        IntPtr lpBaseAddress,
        [Out] byte[] lpBuffer,
        int dwSize,
        out IntPtr lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private IntPtr _processHandle = IntPtr.Zero;
    private Process? _targetProcess;

    public bool IsAttached => _processHandle != IntPtr.Zero && _targetProcess is { HasExited: false };
    public IntPtr MainModuleBase { get; private set; } = IntPtr.Zero;
    public int MainModuleSize { get; private set; }
    public string DetectedVersion { get; private set; } = string.Empty;
    public string ProcessPath { get; private set; } = string.Empty;

    public bool TryAttach(string processName = "fm")
    {
        if (IsAttached) return true;
        Detach();

        var proc = Process.GetProcessesByName(processName).FirstOrDefault();
        if (proc is null) return false;

        var handle = OpenProcess(ProcessVmRead | ProcessQueryInformation, false, proc.Id);
        if (handle == IntPtr.Zero) return false;

        try
        {
            var mainMod = proc.MainModule;
            if (mainMod is null)
            {
                CloseHandle(handle);
                return false;
            }

            _targetProcess = proc;
            _processHandle = handle;
            MainModuleBase = mainMod.BaseAddress;
            MainModuleSize = mainMod.ModuleMemorySize;
            ProcessPath = mainMod.FileName ?? string.Empty;
            DetectedVersion = mainMod.FileVersionInfo.FileVersion ?? "24.4.0";
            return true;
        }
        catch
        {
            CloseHandle(handle);
            Detach();
            return false;
        }
    }

    public void Detach()
    {
        if (_processHandle != IntPtr.Zero)
        {
            CloseHandle(_processHandle);
            _processHandle = IntPtr.Zero;
        }
        _targetProcess?.Dispose();
        _targetProcess = null;
        MainModuleBase = IntPtr.Zero;
        MainModuleSize = 0;
    }

    public byte[]? ReadBytes(IntPtr address, int size)
    {
        if (!IsAttached || address == IntPtr.Zero || size <= 0) return null;
        var buffer = new byte[size];
        bool ok = ReadProcessMemory(_processHandle, address, buffer, size, out var read);
        return ok && read.ToInt64() == size ? buffer : null;
    }

    public int? ReadInt32(IntPtr address)
    {
        var bytes = ReadBytes(address, 4);
        return bytes is null ? null : BitConverter.ToInt32(bytes, 0);
    }

    public float? ReadFloat(IntPtr address)
    {
        var bytes = ReadBytes(address, 4);
        return bytes is null ? null : BitConverter.ToSingle(bytes, 0);
    }

    public long? ReadInt64(IntPtr address)
    {
        var bytes = ReadBytes(address, 8);
        return bytes is null ? null : BitConverter.ToInt64(bytes, 0);
    }

    public byte? ReadByte(IntPtr address)
    {
        var bytes = ReadBytes(address, 1);
        return bytes is null ? null : bytes[0];
    }

    /// <summary>
    /// Resolves a multi-level pointer chain: [MainModuleBase + baseOffset] -> +off[0] -> ... -> +off[n].
    /// </summary>
    public IntPtr ResolvePointerChain(long baseOffset, IReadOnlyList<long> offsets)
    {
        if (!IsAttached) return IntPtr.Zero;

        IntPtr current = IntPtr.Add(MainModuleBase, (int)baseOffset);
        if (offsets.Count == 0) return current;

        for (int i = 0; i < offsets.Count; i++)
        {
            var ptr = ReadInt64(current);
            if (!ptr.HasValue || ptr.Value <= 0x10000) return IntPtr.Zero;
            current = new IntPtr(ptr.Value + offsets[i]);
        }

        return current;
    }

    /// <summary>
    /// Scans the main module memory in chunks for an AOB signature (e.g. "48 8B 05 ?? ?? ?? ?? 48 85 C0").
    /// </summary>
    public IntPtr FindAobPattern(string patternText)
    {
        if (!IsAttached || MainModuleSize <= 0) return IntPtr.Zero;

        var pattern = ParseAobPattern(patternText);
        if (pattern.Length == 0) return IntPtr.Zero;

        const int chunkSize = 1024 * 1024; // 1MB chunks
        int overlap = pattern.Length - 1;

        for (int offset = 0; offset < MainModuleSize; offset += chunkSize - overlap)
        {
            int toRead = Math.Min(chunkSize, MainModuleSize - offset);
            if (toRead < pattern.Length) break;

            var chunk = ReadBytes(IntPtr.Add(MainModuleBase, offset), toRead);
            if (chunk is null) continue;

            int matchIdx = IndexOfPattern(chunk, pattern);
            if (matchIdx >= 0)
            {
                return IntPtr.Add(MainModuleBase, offset + matchIdx);
            }
        }

        return IntPtr.Zero;
    }

    public static byte?[] ParseAobPattern(string patternText)
    {
        var tokens = (patternText ?? string.Empty)
            .Split([' ', '\t', ',', '-'], StringSplitOptions.RemoveEmptyEntries);
        var result = new byte?[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            var t = tokens[i].Trim();
            if (t is "?" or "??" or "*")
                result[i] = null;
            else if (byte.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
                result[i] = b;
            else
                return [];
        }
        return result;
    }

    public static int IndexOfPattern(ReadOnlySpan<byte> haystack, byte?[] pattern)
    {
        if (pattern.Length == 0 || haystack.Length < pattern.Length) return -1;
        int limit = haystack.Length - pattern.Length;
        for (int i = 0; i <= limit; i++)
        {
            bool matched = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (pattern[j].HasValue && haystack[i + j] != pattern[j]!.Value)
                {
                    matched = false;
                    break;
                }
            }
            if (matched) return i;
        }
        return -1;
    }

    public void Dispose() => Detach();
}

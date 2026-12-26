using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>The Win32 functions and structures of the sandbox (decision 166). All structures are the 64-bit layouts Windows expects.</summary>
internal static partial class SandboxNative
{
    private const string Kernel32 = "kernel32";
    private const string UserEnv = "userenv";
    private const string AdvApi32 = "advapi32";
    private const string User32 = "user32";

    public const int ErrorFileNotFound = 2;
    public const int AlreadyExists = unchecked((int)0x800700B7);

    // CreateProcess
    public const uint CreateUnicodeEnvironment = 0x400;
    public const uint DetachedProcess = 0x8;
    public const uint ExtendedStartupInfoPresent = 0x80000;
    public const int StartForceOffFeedback = 0x80;
    public const int StartUseStdHandles = 0x100;

    // PROC_THREAD_ATTRIBUTE_*
    public const nint AttributeHandleList = 0x20002;
    public const nint AttributeMitigationPolicy = 0x20007;
    public const nint AttributeSecurityCapabilities = 0x20009;
    public const nint AttributeJobList = 0x2000D;
    public const nint AttributeChildProcessPolicy = 0x2000E;
    public const nint AttributeAllApplicationPackagesPolicy = 0x2000F;

    // Job objects
    public const int JobBasicUiRestrictions = 4;
    public const int JobExtendedLimitInformation = 9;
    public const uint JobLimitActiveProcess = 0x8;
    public const uint JobLimitProcessMemory = 0x100;
    public const uint JobLimitDieOnUnhandledException = 0x400;
    public const uint JobLimitKillOnClose = 0x2000;

    /// <summary>Foreign user handles, clipboard both ways, system parameters, display settings, global atoms, desktops, exit Windows.</summary>
    public const uint JobUiLimitAll = 0xFF;

    // Sections
    public const uint PageReadWrite = 0x4;
    public const uint FileMapWrite = 0x2;
    public const uint FileMapRead = 0x4;
    public const uint DuplicateSameAccess = 0x2;

    public const uint WaitObject0 = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SecurityCapabilities
    {
        public IntPtr AppContainerSid;
        public IntPtr Capabilities;
        public uint CapabilityCount;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInfoEx
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public IntPtr Reserved2;
        public IntPtr StdInput;
        public IntPtr StdOutput;
        public IntPtr StdError;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ExtendedLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport(UserEnv, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int CreateAppContainerProfile(string name, string displayName, string description, IntPtr capabilities, uint capabilityCount, out IntPtr sid);

    [LibraryImport(UserEnv, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int DeleteAppContainerProfile(string name);

    [LibraryImport(UserEnv, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);

    [LibraryImport(AdvApi32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial IntPtr FreeSid(IntPtr sid);

    [LibraryImport(AdvApi32, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string text, uint revision, out IntPtr descriptor, IntPtr size);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nint size);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool UpdateProcThreadAttribute(IntPtr list, uint flags, nint attribute, void* value, nint size, IntPtr previousValue, IntPtr returnSize);

    [LibraryImport(Kernel32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial void DeleteProcThreadAttributeList(IntPtr list);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool CreateProcessW(
        char* applicationName, char* commandLine, SecurityAttributes* processAttributes, SecurityAttributes* threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags, char* environment, char* currentDirectory, StartupInfoEx* startupInfo, ProcessInformation* processInformation);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool SetInformationJobObject(SafeFileHandle job, int infoClass, void* info, int length);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool QueryInformationJobObject(SafeFileHandle job, int infoClass, void* info, int length, IntPtr returnLength);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TerminateProcess(IntPtr process, uint exitCode);

    [LibraryImport(Kernel32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint SetErrorMode(uint mode);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(IntPtr handle);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static unsafe partial SafeFileHandle CreateFileMappingW(IntPtr file, SecurityAttributes* attributes, uint protection, uint sizeHigh, uint sizeLow, IntPtr name);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial IntPtr MapViewOfFile(IntPtr section, uint access, uint offsetHigh, uint offsetLow, nuint size);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnmapViewOfFile(IntPtr address);

    [LibraryImport(Kernel32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DuplicateHandle(IntPtr sourceProcess, SafeFileHandle source, SafeProcessHandle targetProcess, out IntPtr target, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

    [LibraryImport(Kernel32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial IntPtr GetCurrentProcess();

    [LibraryImport(Kernel32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial IntPtr GetCurrentThread();

    [LibraryImport(Kernel32, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial IntPtr GetModuleHandleW(string name);

    /// <summary>The thread has the rights of nobody until <see cref="RevertToSelf"/>.</summary>
    [LibraryImport(AdvApi32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ImpersonateAnonymousToken(IntPtr thread);

    [LibraryImport(AdvApi32)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RevertToSelf();

    [LibraryImport(User32, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static unsafe partial IntPtr CreateDesktopW(char* name, IntPtr device, IntPtr mode, uint flags, uint access, SecurityAttributes* attributes);
}

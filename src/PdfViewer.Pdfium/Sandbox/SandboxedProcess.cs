using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>How a <see cref="SandboxedProcess"/> is started.</summary>
/// <param name="ExePath">The program; readable for the app container.</param>
/// <param name="Arguments">Its command line, without secrets: every process of the user can read it.</param>
/// <param name="MemoryLimit">Most private memory in bytes (job object).</param>
internal sealed record SandboxStartInfo(string ExePath, string Arguments, long MemoryLimit)
{
    /// <summary>Without the group "all application packages" (LPAC); off only where Windows cannot start the program that way.</summary>
    public bool LessPrivileged { get; init; } = true;

    /// <summary>Appends the two pipe handles to the command line (the worker; the tests also start programs that know nothing of them).</summary>
    public bool PassPipes { get; init; } = true;

    /// <summary>Further environment variables. The process gets none of the app's own.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// A process with minimal rights (decision 166), everything set before its first instruction runs:
/// <list type="bullet">
/// <item>app container without capabilities: no network, no files or registry keys of the user, no access to other processes;</item>
/// <item>job object: memory limit, one process, no clipboard and no foreign windows, ends when this process ends (also when it is
/// killed: Windows closes the last job handle);</item>
/// <item>child processes forbidden a second time by the process itself;</item>
/// <item>a desktop of its own that is never shown: nothing it draws appears on the screen;</item>
/// <item>only the two pipe ends are inherited, no other handle; a small environment;</item>
/// <item>its own access list: other workers (same container) cannot open it;</item>
/// <item>mitigations: DEP, ASLR, heap termination, strict handle checks, no extension points, no DLLs from the network or with a low
/// label, System32 first.</item>
/// </list>
/// </summary>
internal sealed class SandboxedProcess : IDisposable
{
    private const string DesktopName = "PdfViewer.Worker";

    // PROCESS_CREATION_MITIGATION_POLICY_*: DEP, SEHOP, force relocate, heap terminate, bottom-up ASLR, high entropy, strict handle checks,
    // extension points off, no remote images, no low-label images, prefer System32.
    private const ulong Mitigations = 0x1 | 0x4 | (1UL << 8) | (1UL << 12) | (1UL << 16) | (1UL << 20) | (1UL << 24) | (1UL << 32) | (1UL << 52) | (1UL << 56) | (1UL << 60);

    /// <summary>DESKTOP_READOBJECTS, CREATEWINDOW, WRITEOBJECTS, READ_CONTROL: what loading user32.dll needs; no hooks, no switching.</summary>
    private const string DesktopRightsOfWorker = "0x20083";

    private static readonly object DesktopGate = new();
    private static IntPtr _desktop;
    private static int _liveCount;

    private readonly SafeFileHandle _job;
    private readonly long _memoryLimit;
    private int _disposed;

    private SandboxedProcess(SafeProcessHandle handle, SafeFileHandle job, int id, AnonymousPipeServerStream input, AnonymousPipeServerStream output, long memoryLimit)
    {
        Handle = handle;
        _job = job;
        Id = id;
        Input = input;
        Output = output;
        _memoryLimit = memoryLimit;
        Interlocked.Increment(ref _liveCount);
    }

    /// <summary>Started processes not yet disposed.</summary>
    public static int LiveCount => Volatile.Read(ref _liveCount);

    public SafeProcessHandle Handle { get; }

    public int Id { get; }

    /// <summary>What this process writes to the other one.</summary>
    public AnonymousPipeServerStream Input { get; }

    /// <summary>What the other process writes.</summary>
    public AnonymousPipeServerStream Output { get; }

    // The members below may run while another thread closes the document and disposes the process: then they do nothing. An
    // exception there would hit a thread of its own (reader, timer) and end the app.

    /// <summary>Most private memory it used so far, in bytes; 0 if that is no longer known.</summary>
    public long PeakMemory => WhileOpen(ReadPeakMemory, 0);

    private unsafe long ReadPeakMemory()
    {
        SandboxNative.ExtendedLimitInformation info;
        return SandboxNative.QueryInformationJobObject(_job, SandboxNative.JobExtendedLimitInformation, &info, sizeof(SandboxNative.ExtendedLimitInformation), IntPtr.Zero)
            ? (long)info.PeakProcessMemoryUsed
            : 0;
    }

    public long MemoryLimit => _memoryLimit;

    /// <summary>The exit code, or null while it runs after waiting up to <paramref name="wait"/>.</summary>
    public int? ExitCode(TimeSpan wait) => WhileOpen<int?>(
        () => SandboxNative.WaitForSingleObject(Handle, (uint)wait.TotalMilliseconds) == SandboxNative.WaitObject0 && SandboxNative.GetExitCodeProcess(Handle, out var code) ? (int)code : null, null);

    private static T WhileOpen<T>(Func<T> read, T closed)
    {
        try
        {
            return read();
        }
        catch (ObjectDisposedException)
        {
            return closed;
        }
    }

    /// <exception cref="SandboxStartException">The process could not be started with all restrictions.</exception>
    public static SandboxedProcess Start(SandboxStartInfo info)
    {
        try
        {
            return StartCore(info, AppContainer.Sid);
        }
        catch (SandboxStartException ex) when (ex.Code == SandboxNative.ErrorFileNotFound && ex.Step == "create process")
        {
            AppContainer.EnsureProfile(); // first start of this user: Windows finds no profile for the container
            return StartCore(info, AppContainer.Sid);
        }
    }

    private static unsafe SandboxedProcess StartCore(SandboxStartInfo info, SecurityIdentifier container)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User?.Value ?? throw new SandboxStartException("current user", 0);
        AnonymousPipeServerStream? input = null, output = null;
        SafeFileHandle? job = null;
        IntPtr attributes = IntPtr.Zero, processAccess = IntPtr.Zero;
        var attributesReady = false;
        var containerBytes = new byte[container.BinaryLength];
        container.GetBinaryForm(containerBytes, 0);
        try
        {
            EnsureDesktop(user, container);
            input = new AnonymousPipeServerStream(PipeDirection.Out, System.IO.HandleInheritability.Inheritable, 1 << 16);
            output = new AnonymousPipeServerStream(PipeDirection.In, System.IO.HandleInheritability.Inheritable, 1 << 18); // a page of text in one go
            job = CreateJob(info.MemoryLimit);
            processAccess = Descriptor($"D:P(A;;GA;;;{user})(A;;GA;;;SY)");

            nint size = 0;
            SandboxNative.InitializeProcThreadAttributeList(IntPtr.Zero, 6, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            attributesReady = SandboxNative.InitializeProcThreadAttributeList(attributes, 6, 0, ref size);
            Check(attributesReady, "attribute list");

            fixed (byte* sid = containerBytes)
            {
                var capabilities = new SandboxNative.SecurityCapabilities { AppContainerSid = (IntPtr)sid };
                var handles = stackalloc IntPtr[2];
                handles[0] = input.ClientSafePipeHandle.DangerousGetHandle();
                handles[1] = output.ClientSafePipeHandle.DangerousGetHandle();
                var jobHandle = job.DangerousGetHandle();
                var mitigations = Mitigations;
                uint one = 1; // PROCESS_CREATION_CHILD_PROCESS_RESTRICTED, PROCESS_CREATION_ALL_APPLICATION_PACKAGES_OPT_OUT

                void Add(nint attribute, void* value, int length) =>
                    Check(SandboxNative.UpdateProcThreadAttribute(attributes, 0, attribute, value, length, IntPtr.Zero, IntPtr.Zero), $"attribute 0x{attribute:X}");
                Add(SandboxNative.AttributeSecurityCapabilities, &capabilities, sizeof(SandboxNative.SecurityCapabilities));
                Add(SandboxNative.AttributeHandleList, handles, 2 * sizeof(IntPtr));
                Add(SandboxNative.AttributeJobList, &jobHandle, sizeof(IntPtr));
                Add(SandboxNative.AttributeMitigationPolicy, &mitigations, sizeof(ulong));
                Add(SandboxNative.AttributeChildProcessPolicy, &one, sizeof(uint));
                if (info.LessPrivileged)
                {
                    Add(SandboxNative.AttributeAllApplicationPackagesPolicy, &one, sizeof(uint));
                }

                var command = ($"\"{info.ExePath}\" {info.Arguments}" + (info.PassPipes ? $" {handles[0]} {handles[1]}\0" : "\0")).ToCharArray();
                var environment = EnvironmentBlock(info.Environment);
                fixed (char* exe = info.ExePath, line = command, env = environment, desktop = DesktopName, folder = Environment.SystemDirectory)
                {
                    var access = new SandboxNative.SecurityAttributes { Length = sizeof(SandboxNative.SecurityAttributes), SecurityDescriptor = processAccess };
                    var startup = new SandboxNative.StartupInfoEx
                    {
                        Size = sizeof(SandboxNative.StartupInfoEx),
                        Desktop = (IntPtr)desktop,
                        Flags = SandboxNative.StartForceOffFeedback | SandboxNative.StartUseStdHandles,

                        // What the runtime writes when it crashes arrives in the pipe of the answers: the first sign of a crash,
                        // long before the process has ended (decision 168).
                        StdError = handles[1],
                        AttributeList = attributes,
                    };
                    SandboxNative.ProcessInformation created;
                    Check(
                        SandboxNative.CreateProcessW(exe, line, &access, &access, true, SandboxNative.ExtendedStartupInfoPresent | SandboxNative.CreateUnicodeEnvironment | SandboxNative.DetachedProcess, env, folder, &startup, &created),
                        "create process");
                    SandboxNative.CloseHandle(created.Thread);

                    // Only the worker holds its pipe ends now: when it ends, reading and writing here end as well.
                    input.DisposeLocalCopyOfClientHandle();
                    output.DisposeLocalCopyOfClientHandle();
                    var process = new SandboxedProcess(new SafeProcessHandle(created.Process, ownsHandle: true), job, created.ProcessId, input, output, info.MemoryLimit);
                    (input, output, job) = (null, null, null);
                    return process;
                }
            }
        }
        finally
        {
            if (attributesReady)
            {
                SandboxNative.DeleteProcThreadAttributeList(attributes);
            }

            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(processAccess); // LocalAlloc memory, as FreeHGlobal expects
            input?.Dispose();
            output?.Dispose();
            job?.Dispose();
        }
    }

    /// <summary>
    /// Only what Windows and .NET need to start: the folder of Windows, and the app data folder, which Windows replaces by the
    /// container's own (without it CreateProcess fails).
    /// </summary>
    private static char[] EnvironmentBlock(IReadOnlyDictionary<string, string> extra)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            ["LOCALAPPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        };
        foreach (var (name, value) in extra)
        {
            variables[name] = value;
        }

        return (string.Join('\0', variables.Select(v => $"{v.Key}={v.Value}")) + "\0\0").ToCharArray();
    }

    private static unsafe SafeFileHandle CreateJob(long memoryLimit)
    {
        var job = SandboxNative.CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);
        try
        {
            Check(!job.IsInvalid, "job object");
            var limits = new SandboxNative.ExtendedLimitInformation
            {
                LimitFlags = SandboxNative.JobLimitKillOnClose | SandboxNative.JobLimitActiveProcess | SandboxNative.JobLimitProcessMemory | SandboxNative.JobLimitDieOnUnhandledException,
                ActiveProcessLimit = 1,
                ProcessMemoryLimit = (nuint)memoryLimit,
            };
            Check(SandboxNative.SetInformationJobObject(job, SandboxNative.JobExtendedLimitInformation, &limits, sizeof(SandboxNative.ExtendedLimitInformation)), "job limits");
            var ui = SandboxNative.JobUiLimitAll;
            Check(SandboxNative.SetInformationJobObject(job, SandboxNative.JobBasicUiRestrictions, &ui, sizeof(uint)), "job user interface limits");
            return job;
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    /// <summary>One invisible desktop for all workers, as long as this process runs.</summary>
    private static unsafe void EnsureDesktop(string user, SecurityIdentifier container)
    {
        lock (DesktopGate)
        {
            if (_desktop != IntPtr.Zero)
            {
                return;
            }

            var descriptor = Descriptor($"D:P(A;;GA;;;{user})(A;;GA;;;SY)(A;;{DesktopRightsOfWorker};;;{container.Value})S:(ML;;NW;;;LW)");
            try
            {
                var access = new SandboxNative.SecurityAttributes { Length = sizeof(SandboxNative.SecurityAttributes), SecurityDescriptor = descriptor };
                fixed (char* name = DesktopName)
                {
                    _desktop = SandboxNative.CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000 /* GENERIC_ALL */, &access);
                }

                Check(_desktop != IntPtr.Zero, "desktop");
            }
            finally
            {
                Marshal.FreeHGlobal(descriptor);
            }
        }
    }

    private static IntPtr Descriptor(string text)
    {
        Check(SandboxNative.ConvertStringSecurityDescriptorToSecurityDescriptorW(text, 1, out var descriptor, IntPtr.Zero), "access list");
        return descriptor;
    }

    private static void Check(bool ok, string step)
    {
        if (!ok)
        {
            var error = Marshal.GetLastPInvokeError();
            throw new SandboxStartException(step, error, new Win32Exception(error));
        }
    }

    /// <summary>Ends the process at once. It holds nothing worth saving.</summary>
    public void Kill() => WhileOpen(() => SandboxNative.TerminateJobObject(_job, WorkerExit.Killed), false);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Kill();
        _job.Dispose();
        Handle.Dispose();
        Input.Dispose();
        Output.Dispose();
        Interlocked.Decrement(ref _liveCount);
    }
}

/// <summary>Exit codes of the worker (decision 168).</summary>
internal static class WorkerExit
{
    public const int Normal = 0;

    /// <summary>The app sent a message the worker cannot read, or a wrong command line.</summary>
    public const int BadRequest = 20;

    /// <summary>PDFium could not be loaded.</summary>
    public const int NoPdfium = 21;

    public const int OutOfMemory = 22;

    /// <summary>Ended by the app.</summary>
    public const uint Killed = 23;
}

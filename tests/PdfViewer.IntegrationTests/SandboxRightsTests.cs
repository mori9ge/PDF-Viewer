using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// What a PDF worker is not allowed to do (decision 166). Programs of Windows (cmd, curl, reg) run in exactly the sandbox the
/// worker gets, so the shipped worker needs no test code. Every ban is tested next to something that works, so a program that
/// does not start at all never looks like a success.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class SandboxRightsTests
{
    private const int Ok = 0;
    private static readonly string System32 = Environment.SystemDirectory;

    /// <summary>Runs a command line of cmd.exe in the sandbox and returns its exit code.</summary>
    private static int Cmd(string command, bool lessPrivileged = true) => Run("cmd.exe", $"/d /c {command}", lessPrivileged);

    private static int Run(string program, string arguments, bool lessPrivileged = true)
    {
        using var process = SandboxedProcess.Start(new SandboxStartInfo(Path.Combine(System32, program), arguments, 1L << 30) { LessPrivileged = lessPrivileged, PassPipes = false });
        return process.ExitCode(TimeSpan.FromSeconds(30)) ?? throw new TimeoutException(program + " did not end");
    }

    private static string TemporaryFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), "PdfViewer-sandbox-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, content);
        return path;
    }

    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData(true)]
    [InlineData(false)]
    public void Files_of_the_user_cannot_be_read(bool lessPrivileged)
    {
        var path = TemporaryFile("geheim");
        try
        {
            Assert.NotEqual(Ok, Cmd($"set /p x=<\"{path}\"", lessPrivileged));

            // The same command on the same file once its access list names the container: so it was the access that failed.
            var file = new FileInfo(path);
            var access = file.GetAccessControl();
            access.AddAccessRule(new FileSystemAccessRule(AppContainer.Sid, FileSystemRights.Read, AccessControlType.Allow));
            file.SetAccessControl(access);
            Assert.Equal(Ok, Cmd($"set /p x=<\"{path}\"", lessPrivileged));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Nothing_can_be_written_outside_the_container()
    {
        foreach (var folder in new[] { Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), AppContext.BaseDirectory })
        {
            var target = Path.Combine(folder, "PdfViewer-sandbox-" + Guid.NewGuid().ToString("N") + ".txt");
            Cmd($"echo x> \"{target}\"");
            Assert.False(File.Exists(target), folder);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void The_registry_of_the_user_cannot_be_read()
    {
        const string Query = "query HKCU\\Software";
        Assert.NotEqual(Ok, Run("reg.exe", Query));
        Assert.Equal(Ok, Run("reg.exe", Query, lessPrivileged: false)); // the ordinary app container may: why LPAC is the first choice
    }

    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_network_cannot_be_reached(bool lessPrivileged)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var arguments = $"--max-time 3 --silent --output NUL {address}";
        Assert.NotEqual(Ok, await Task.Run(() => Run("curl.exe", arguments, lessPrivileged)));
        Assert.False(listener.Pending(), "a connection arrived from the sandbox");

        // The same request without the sandbox does arrive.
        using var outside = Process.Start(new ProcessStartInfo(Path.Combine(System32, "curl.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(client.Connected);
        client.Close();
        await outside.WaitForExitAsync();
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void No_child_process_can_be_started()
    {
        Assert.Equal(Ok, Cmd("exit 0"));
        Assert.NotEqual(Ok, Cmd("where.exe cmd.exe"));
        Assert.NotEqual(Ok, Cmd("cmd.exe /c exit 0"));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void The_process_has_the_restrictions_it_was_started_with()
    {
        using var process = StartWaiting();
        Assert.True(OpenProcessToken(process.Handle, 0x8 /* TOKEN_QUERY */, out var token));
        using (token)
        {
            Assert.Equal(1, TokenNumber(token, 29)); // TokenIsAppContainer
            Assert.Equal(0, TokenNumber(token, 30)); // TokenCapabilities: a count of zero
        }

        Assert.Equal(1u, Mitigation(process.Handle, 13) & 1); // ProcessChildProcessPolicy: NoChildProcessCreation
        Assert.Equal(1u, Mitigation(process.Handle, 6) & 1); // ProcessExtensionPointDisablePolicy
        Assert.Equal(1u, Mitigation(process.Handle, 3) & 1); // ProcessStrictHandleCheckPolicy
        Assert.Equal(7u, Mitigation(process.Handle, 10) & 7); // ProcessImageLoadPolicy: no remote, no low label, System32 first
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Another_worker_has_no_access_to_the_process()
    {
        using var process = StartWaiting();
        var length = 0u;
        GetKernelObjectSecurity(process.Handle, 4 /* DACL */, null, 0, out length);
        var bytes = new byte[length];
        Assert.True(GetKernelObjectSecurity(process.Handle, 4, bytes, length, out _), new Win32Exception().Message);
        var names = new RawSecurityDescriptor(bytes, 0).DiscretionaryAcl!.Cast<KnownAce>().Select(a => a.SecurityIdentifier).ToList();
        Assert.Equal(new[] { WindowsIdentity.GetCurrent().User!.Value, "S-1-5-18" }.Order(), names.Select(n => n.Value).Order());
    }

    [Fact]
    public void The_file_stays_read_only_even_if_a_worker_asks_for_more()
    {
        using var file = SharedMemory.Create(4096);
        using var self = Process.GetCurrentProcess();
        var handle = checked((IntPtr)file.GrantTo(self.SafeHandle, writable: false)); // what a worker gets
        using var received = new SafeFileHandle(handle, ownsHandle: true);
        var read = SandboxNative.MapViewOfFile(handle, SandboxNative.FileMapRead, 0, 0, 4096);
        Assert.NotEqual(IntPtr.Zero, read);
        SandboxNative.UnmapViewOfFile(read);
        Assert.Equal(IntPtr.Zero, SandboxNative.MapViewOfFile(handle, SandboxNative.FileMapWrite, 0, 0, 4096));
        Assert.False(SandboxNative.DuplicateHandle(SandboxNative.GetCurrentProcess(), received, self.SafeHandle, out _, SandboxNative.FileMapWrite, false, 0), "the handle could be upgraded");
        Assert.Equal(5, Marshal.GetLastPInvokeError()); // ERROR_ACCESS_DENIED
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Only_the_files_of_the_worker_are_opened_for_it()
    {
        // As if the ZIP had been unpacked into "Downloads": the user's other files there stay out of reach.
        var folder = Directory.CreateTempSubdirectory("PdfViewer-downloads-");
        try
        {
            foreach (var name in WorkerFiles.Names)
            {
                File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(folder.FullName, name));
            }

            File.Copy(WorkerFiles.NativeLibrary(AppContext.BaseDirectory)!, Path.Combine(folder.FullName, "pdfium.dll"));
            var other = Path.Combine(folder.FullName, "Steuer.txt");
            File.WriteAllText(other, "geheim");
            Assert.Equal(folder.FullName, WorkerFiles.PrepareCore(folder.FullName, AppContainer.Sid, folder.FullName + "-copy"));
            Assert.All(WorkerFiles.Names, n => Assert.True(WorkerFiles.IsReadable(Path.Combine(folder.FullName, n), AppContainer.Sid), n));
            Assert.False(WorkerFiles.IsReadable(other, AppContainer.Sid));
            Assert.NotEqual(Ok, Cmd($"set /p x=<\"{other}\""));

            using var process = SandboxedProcess.Start(new SandboxStartInfo(Path.Combine(folder.FullName, WorkerFiles.ExeName), "wrong", 1L << 30) { Environment = new Dictionary<string, string> { ["DOTNET_ROOT"] = WorkerFiles.RuntimeRoot } });
            Assert.Equal(WorkerExit.BadRequest, process.ExitCode(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            TryIgnore(() => folder.Delete(recursive: true));
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void The_memory_limit_ends_what_needs_too_much()
    {
        // PDFium needs about 2,5 KB per page (decision 107): 200.000 pages do not fit into 48 MB.
        var path = Path.Combine(Path.GetTempPath(), "PdfViewer-sandbox-" + Guid.NewGuid().ToString("N") + ".pdf");
        OversizedFiles.WritePdfWithPages(path, 200_000);
        var normal = WorkerLauncher.AdjustForTests;
        try
        {
            WorkerLauncher.AdjustForTests = info => info with { MemoryLimit = 48L << 20 };
            var opened = SandboxedDocument.TryOpen(path);
            Assert.Null(opened.Document);
            Assert.Equal(Pdfium.PdfOpenError.WorkerFailed, opened.Error!.Error);
            Assert.Contains("Arbeitsspeicher", opened.Error.Message, StringComparison.Ordinal);
        }
        finally
        {
            WorkerLauncher.AdjustForTests = normal;
            File.Delete(path);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void A_worker_that_cannot_start_is_an_error_and_never_a_way_around()
    {
        var folder = Directory.CreateTempSubdirectory("PdfViewer-noworker-").FullName;
        var normal = WorkerLauncher.ProgramFolder;
        var file = TemporaryFile("%PDF-1.4");
        try
        {
            WorkerLauncher.ProgramFolder = folder; // no worker there
            var native = Pdfium.PdfiumDocument.NativeDocumentCount;
            var opened = SandboxedDocument.TryOpen(file);
            Assert.Null(opened.Document);
            Assert.Equal(Pdfium.PdfOpenError.SandboxUnavailable, opened.Error!.Error);
            Assert.Contains("PdfViewer.Worker.exe", opened.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(folder, opened.Error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(native, Pdfium.PdfiumDocument.NativeDocumentCount);
        }
        finally
        {
            WorkerLauncher.ProgramFolder = normal;
            Directory.Delete(folder);
            File.Delete(file);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void A_program_folder_that_cannot_be_opened_for_the_worker_is_copied()
    {
        var program = Directory.CreateTempSubdirectory("PdfViewer-readonly-");
        var copies = Directory.CreateTempSubdirectory("PdfViewer-copies-");
        try
        {
            foreach (var name in WorkerFiles.Names)
            {
                File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(program.FullName, name));
            }

            File.Copy(WorkerFiles.NativeLibrary(AppContext.BaseDirectory)!, Path.Combine(program.FullName, "pdfium.dll"));

            const InheritanceFlags Below = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

            // Like a folder an administrator set up: readable, but its access list cannot be changed by this user.
            var user = WindowsIdentity.GetCurrent().User!;
            var access = program.GetAccessControl();
            access.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.ChangePermissions, Below, PropagationFlags.None, AccessControlType.Deny));
            access.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-3-4"), FileSystemRights.ReadAndExecute, Below, PropagationFlags.None, AccessControlType.Allow)); // owner rights
            program.SetAccessControl(access);

            var folder = WorkerFiles.PrepareCore(program.FullName, AppContainer.Sid, copies.FullName);
            Assert.StartsWith(copies.FullName, folder, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(WorkerFiles.Names.Length + 1, Directory.GetFiles(folder).Length);
            Assert.All(Directory.GetFiles(folder), f => Assert.True(WorkerFiles.IsReadable(f, AppContainer.Sid)));
            Assert.Equal(folder, WorkerFiles.PrepareCore(program.FullName, AppContainer.Sid, copies.FullName)); // once

            // And the worker runs from there: without its two pipes it ends with its own code.
            using var process = SandboxedProcess.Start(new SandboxStartInfo(Path.Combine(folder, WorkerFiles.ExeName), "wrong", 1L << 30) { Environment = new Dictionary<string, string> { ["DOTNET_ROOT"] = WorkerFiles.RuntimeRoot } });
            Assert.Equal(WorkerExit.BadRequest, process.ExitCode(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            var access = program.GetAccessControl();
            access.RemoveAccessRuleAll(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ChangePermissions, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny));
            TryIgnore(() => program.SetAccessControl(access));
            TryIgnore(() => program.Delete(recursive: true));
            TryIgnore(() => copies.Delete(recursive: true));
        }
    }

    private static void TryIgnore(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // left in the temp folder
        }
    }

    /// <summary>A sandboxed program that waits for input which never comes (its pipe stays open).</summary>
    private static SandboxedProcess StartWaiting()
    {
        var process = WorkerLauncher.Start(lessPrivileged: true);
        Assert.Null(process.ExitCode(TimeSpan.Zero));
        return process;
    }

    private static int TokenNumber(SafeAccessTokenHandle token, int infoClass)
    {
        var buffer = new byte[256];
        Assert.True(GetTokenInformation(token, infoClass, buffer, buffer.Length, out _), new Win32Exception().Message);
        return BitConverter.ToInt32(buffer);
    }

    private static uint Mitigation(SafeProcessHandle process, int policy)
    {
        var buffer = new byte[4];
        Assert.True(GetProcessMitigationPolicy(process, policy, buffer, 4), new Win32Exception().Message);
        return BitConverter.ToUInt32(buffer);
    }

    [LibraryImport("advapi32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int infoClass, byte[] buffer, int length, out int returned);

    [LibraryImport("advapi32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKernelObjectSecurity(SafeProcessHandle handle, uint information, byte[]? descriptor, uint length, out uint needed);

    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessMitigationPolicy(SafeProcessHandle process, int policy, byte[] buffer, nint length);
}

using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// Memory shared with one worker: a section backed by the page file, without a name, so only a handle this process hands out
/// gives access (decision 165). Holds a file (one copy for app and worker, decision 110) or a bitmap. Counted: every
/// <see cref="AddReference"/> needs its <see cref="Dispose"/>; the last one unmaps and closes it.
/// </summary>
internal sealed class SharedMemory : IDisposable
{
    private readonly SafeFileHandle _section;
    private int _references = 1;

    private SharedMemory(SafeFileHandle section, IntPtr address, long length)
    {
        _section = section;
        Address = address;
        Length = length;
        Interlocked.Increment(ref _liveCount);
    }

    /// <summary>
    /// An empty access list. Without one, Windows checks nothing when a process asks for more rights on a handle it already has: a
    /// worker could turn its read-only handle into a writable one. The handle of this process keeps its rights from creating.
    /// </summary>
    private const string NobodyMayOpen = "D:P";

    private static int _liveCount;

    /// <summary>Sections not yet closed (tests: none stay behind).</summary>
    public static int LiveCount => Volatile.Read(ref _liveCount);

    /// <summary>Where the memory is mapped in this process (readable and writable).</summary>
    public IntPtr Address { get; }

    public long Length { get; }

    /// <exception cref="OutOfMemoryException">Windows cannot provide that much memory.</exception>
    public static unsafe SharedMemory Create(long length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        SafeFileHandle section;
        SandboxNative.ConvertStringSecurityDescriptorToSecurityDescriptorW(NobodyMayOpen, 1, out var descriptor, IntPtr.Zero);
        try
        {
            var access = new SandboxNative.SecurityAttributes { Length = sizeof(SandboxNative.SecurityAttributes), SecurityDescriptor = descriptor };
            section = SandboxNative.CreateFileMappingW(-1, &access, SandboxNative.PageReadWrite, (uint)(length >> 32), (uint)length, IntPtr.Zero);
        }
        finally
        {
            Marshal.FreeHGlobal(descriptor);
        }

        if (section.IsInvalid)
        {
            section.Dispose();
            throw new InsufficientMemoryException("shared memory: " + Marshal.GetLastPInvokeErrorMessage());
        }

        var address = SandboxNative.MapViewOfFile(section.DangerousGetHandle(), SandboxNative.FileMapWrite, 0, 0, (nuint)length);
        if (address == IntPtr.Zero)
        {
            section.Dispose();
            throw new InsufficientMemoryException("shared memory: " + Marshal.GetLastPInvokeErrorMessage());
        }

        return new SharedMemory(section, address, length);
    }

    /// <summary>The memory as <see cref="Memory{T}"/>, for a buffer that is read here (<see cref="Core.Rendering.PixelBuffer"/>).</summary>
    public Memory<byte> Slice(int length)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length);
        return new View(Address, length).Memory;
    }

    /// <summary>
    /// A handle for the section in <paramref name="process"/>: only for reading (the file: a worker never changes what the app
    /// saves later), or for writing (bitmaps). Not inheritable.
    /// </summary>
    public long GrantTo(SafeProcessHandle process, bool writable)
    {
        if (!SandboxNative.DuplicateHandle(SandboxNative.GetCurrentProcess(), _section, process, out var handle, writable ? SandboxNative.FileMapWrite : SandboxNative.FileMapRead, false, 0))
        {
            throw new Win32Exception();
        }

        return handle;
    }

    /// <summary>One more owner, e.g. a document in this process that reads the file while the source may be closed.</summary>
    public SharedMemory AddReference()
    {
        ObjectDisposedException.ThrowIf(Interlocked.Increment(ref _references) <= 1, this);
        return this;
    }

    /// <summary>Lets <see cref="Memory{T}"/> point to the section; whoever holds it keeps the section open itself.</summary>
    private sealed unsafe class View(IntPtr address, int length) : MemoryManager<byte>
    {
        public override Span<byte> GetSpan() => new((void*)address, length);

        public override MemoryHandle Pin(int elementIndex = 0) => new((byte*)address + elementIndex);

        public override void Unpin()
        {
        }

        protected override void Dispose(bool disposing)
        {
        }
    }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref _references) == 0)
        {
            SandboxNative.UnmapViewOfFile(Address);
            _section.Dispose();
            Interlocked.Decrement(ref _liveCount);
        }
    }
}

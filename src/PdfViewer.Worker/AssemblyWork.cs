using System.Diagnostics;
using System.Security.Cryptography;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.Worker;

/// <summary>
/// The other job of a worker (decision 171): it shows no document but puts pages of several files together into a new one. The files
/// are mapped read-only, the result goes back through the pipe; this process could not write a file anywhere.
/// </summary>
internal sealed class AssemblyWork(Action<WireWriter> send)
{
    private readonly Dictionary<int, IAssemblySource> _sources = new();
    private readonly List<IReadOnlyList<AnnotationEdit>> _annotations = new();

    /// <summary>Putting the pages together is this part of writing a PDF/A.</summary>
    private const double ArchiveStart = 0.3;

    private static readonly TimeSpan SignOfLife = TimeSpan.FromSeconds(5);

    public void Add(AddSourceRequest request)
    {
        var data = SandboxNative.MapViewOfFile(checked((IntPtr)request.DocumentHandle), SandboxNative.FileMapRead, 0, 0, (nuint)request.Length);
        if (data == IntPtr.Zero)
        {
            throw new InsufficientMemoryException();
        }

        SandboxNative.CloseHandle(checked((IntPtr)request.DocumentHandle));
        var id = _sources.Count;
        var values = FormFieldValueStore.Empty;
        foreach (var (name, value) in request.Values)
        {
            values = values.Set(id, name, value);
        }

        _sources.Add(id, new MappedSource(data, request.Length, request.Passwords, request.Widgets is null ? null : FormModelBuilder.Build(id, request.FormKind, request.Widgets), values));
    }

    public void Add(AddAnnotationsRequest request) => _annotations.Add(request.Items);

    /// <summary>Writes the file and sends it in parts.</summary>
    public void Run(AssembleRequest request, int requestId, CancellationToken cancellationToken)
    {
        using var output = new OutputPipe(requestId, send);
        Run(request, requestId, output, cancellationToken);
        output.Flush();
    }

    /// <summary>Writes the file into <paramref name="output"/>. Afterwards the sources are closed, their passwords overwritten.</summary>
    public void Run(AssembleRequest request, int requestId, Stream output, CancellationToken cancellationToken, bool forArchive = false)
    {
        try
        {
            var pages = request.Pages.Select(p => new PageRef(p.Source, p.Page, p.Rotation)).ToArray();
            var annotations = request.Pages.Select(p => p.Annotations < 0 ? null : _annotations[p.Annotations]).ToArray();
            PageAssembly.Run(_sources, pages, annotations, request.BaseSource < 0 ? null : request.BaseSource, request.FlattenForms, output, new ProgressPipe(requestId, send, to: forArchive ? ArchiveStart : 1), cancellationToken, completeAppearances: forArchive);
        }
        finally
        {
            foreach (var source in _sources.Values.Cast<MappedSource>())
            {
                source.Close();
            }

            _sources.Clear();
        }
    }

    /// <summary>Writes the file as PDF/A-2b (decision 190) and sends it in parts, unless it cannot be done faithfully. Says what was done.</summary>
    public IReadOnlyList<ArchiveFinding> Archive(ArchiveRequest request, int requestId, CancellationToken cancellationToken)
    {
        using var assembled = new MemoryStream();
        Run(request.Pages, requestId, assembled, cancellationToken, forArchive: true);
        if (assembled.Length > ArchiveConverter.MaxInput)
        {
            return new[] { new ArchiveFinding(ArchiveIssue.TooLarge, 1) };
        }

        using var output = new OutputPipe(requestId, send);
        var progress = new ProgressPipe(requestId, send, from: ArchiveStart);
        IReadOnlyList<ArchiveFinding> findings = Array.Empty<ArchiveFinding>();
        if (request.AsPictures)
        {
            PdfiumPagePictures.Write(assembled.ToArray(), output, progress, cancellationToken);
        }
        else
        {
            findings = ArchiveConverter.Convert(assembled.ToArray(), output, new PdfiumArchiveHelper(), DateTimeOffset.UtcNow, RandomNumberGenerator.GetBytes(16), progress, cancellationToken);
        }

        output.Flush();
        return findings;
    }

    /// <summary>The violations of PDF/A-2b in the only source (decision 192). PDFium has no part in it.</summary>
    public IReadOnlyList<ArchiveFinding> CheckArchive(int requestId, CancellationToken cancellationToken)
    {
        var source = (MappedSource)_sources.Values.Single();
        return source.Length > Array.MaxLength
            ? new[] { new ArchiveFinding(ArchiveIssue.TooLarge, 1) }
            : ArchiveChecker.CheckFile(source.ToArray(), new ProgressPipe(requestId, send), cancellationToken);
    }

    /// <summary>A file of the user, opened when it is needed.</summary>
    private sealed class MappedSource(IntPtr data, long length, IReadOnlyList<byte[]> passwords, FormModel? model, FormFieldValueStore values) : IAssemblySource
    {
        public long Length => length;

        public unsafe byte[] ToArray() => new ReadOnlySpan<byte>((void*)data, checked((int)length)).ToArray();

        public void Close()
        {
            PdfiumPasswords.Clear(passwords);
            SandboxNative.UnmapViewOfFile(data);
        }

        public FormModel? Model => model;

        public FormFieldValueStore Values => values;

        public ImportSource OpenForImport()
        {
            var document = (PdfiumDocument.Opening.Load(data, length, passwords, out _)
                ?? throw new PdfAssemblyException(WorkerError.SourceUnreadable, "source not opened")).Finish();
            if (model is not null)
            {
                document.UseFormModel(model);
            }

            return new ImportSource(document, isOwner: true);
        }

        public WorkingCopy OpenWorkingCopy()
        {
            lock (PdfiumLibrary.Sync)
            {
                return WorkingCopy.Of(PdfiumPasswords.LoadMemDocument(data, length, passwords));
            }
        }
    }

    /// <summary>A hundred messages, however many steps there are; more only when they take long, as a sign that the worker is alive.</summary>
    private sealed class ProgressPipe(int requestId, Action<WireWriter> send, double from = 0, double to = 1) : IProgress<double>
    {
        private readonly Stopwatch _quiet = Stopwatch.StartNew();
        private double _last = -1;

        public void Report(double value)
        {
            value = from + ((to - from) * value);
            if (value - _last < 0.01 && _quiet.Elapsed < SignOfLife)
            {
                return;
            }

            _last = value;
            _quiet.Restart();
            using var writer = new WireWriter(WorkerMessage.Progress, requestId);
            WorkerResponse.WriteProgress(writer, value);
            send(writer);
        }
    }

    /// <summary>Sends <paramref name="data"/> in parts, before the answer.</summary>
    public static void SendOutput(ReadOnlySpan<byte> data, int requestId, Action<WireWriter> send)
    {
        while (!data.IsEmpty)
        {
            var part = data[..Math.Min(data.Length, WireLimits.MaxOutputChunk)];
            using var writer = new WireWriter(WorkerMessage.Output, requestId, capacity: part.Length);
            part.CopyTo(writer.Grow(part.Length));
            send(writer);
            data = data[part.Length..];
        }
    }

    /// <summary>Collects what PDFium writes, often a few bytes at a time, into messages of <see cref="WireLimits.MaxOutputChunk"/>.</summary>
    private sealed class OutputPipe(int requestId, Action<WireWriter> send) : Stream
    {
        private readonly byte[] _buffer = new byte[WireLimits.MaxOutputChunk];
        private int _filled;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                var count = Math.Min(buffer.Length, _buffer.Length - _filled);
                buffer[..count].CopyTo(_buffer.AsSpan(_filled));
                _filled += count;
                buffer = buffer[count..];
                if (_filled == _buffer.Length)
                {
                    Flush();
                }
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Flush()
        {
            if (_filled > 0)
            {
                SendOutput(_buffer.AsSpan(0, _filled), requestId, send);
                _filled = 0;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

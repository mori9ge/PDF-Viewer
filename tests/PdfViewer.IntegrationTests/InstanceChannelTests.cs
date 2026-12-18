using System.IO;
using PdfViewer.App;

namespace PdfViewer.IntegrationTests;

/// <summary>Phase I5.5: a second start hands its files to the running instance over a named pipe.</summary>
[Collection(TimingTestGroup.Name)]
public sealed class InstanceChannelTests : IDisposable
{
    public InstanceChannelTests() => InstanceChannel.PipeNameForTest = "PdfViewer.Test." + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        InstanceChannel.StopServer();
        InstanceChannel.PipeNameForTest = null;
    }

    [Fact]
    public void Without_a_running_instance_the_second_start_opens_itself()
    {
        Assert.False(InstanceChannel.TrySend(new[] { "a.pdf" }));
    }

    [Fact]
    public async Task The_running_instance_receives_absolute_paths()
    {
        var received = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        InstanceChannel.StartServer(files => received.TrySetResult(files));
        await Task.Delay(100); // the server starts listening on a worker

        var sent = InstanceChannel.TrySend(new[] { "relativ.pdf", @"C:\Ordner mit Leerzeichen\Ä ö ü.pdf" });

        Assert.True(sent);
        var files = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { Path.GetFullPath("relativ.pdf"), @"C:\Ordner mit Leerzeichen\Ä ö ü.pdf" }, files);
    }

    [Fact]
    public async Task A_start_without_files_is_handed_over_too_and_later_starts_keep_working()
    {
        var calls = new List<int>();
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        InstanceChannel.StartServer(files =>
        {
            lock (calls)
            {
                calls.Add(files.Count);
                if (calls.Count == 2)
                {
                    second.TrySetResult();
                }
            }
        });
        await Task.Delay(100);

        Assert.True(InstanceChannel.TrySend(Array.Empty<string>()));
        Assert.True(InstanceChannel.TrySend(new[] { "x.pdf" }));
        await second.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { 0, 1 }, calls);
    }
}
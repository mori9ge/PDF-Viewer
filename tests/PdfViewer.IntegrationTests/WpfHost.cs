using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Runs WPF code with windows in an xUnit test: an STA thread with a dispatcher loop and the app's resources (design
/// tokens, control styles). One <see cref="Application"/> per process, created on the first run.
/// </summary>
internal static class WpfHost
{
    private static readonly object Gate = new();

    public static T Run<T>(Func<Task<T>> body)
    {
        lock (Gate)
        {
            T result = default!;
            ExceptionDispatchInfo? error = null;
            var thread = new Thread(() =>
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                if (Application.Current is null)
                {
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                }

                App.Theme.ThemeResources.EnsureInstalled();
                dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        result = await body();
                    }
#pragma warning disable CA1031 // rethrown on the test thread
                    catch (Exception ex)
#pragma warning restore CA1031
                    {
                        error = ExceptionDispatchInfo.Capture(ex);
                    }
                    finally
                    {
                        dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                    }
                });
                Dispatcher.Run();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(TimeSpan.FromMinutes(2)))
            {
                throw new TimeoutException("WPF test did not finish");
            }

            error?.Throw();
            return result;
        }
    }

    /// <summary>Waits until layout and rendering of the current frame are done.</summary>
    public static Task RenderAsync() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle).Task;
}

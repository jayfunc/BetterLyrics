using BetterLyrics.Core.Constants;
using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Sends playback commands to the running app through the widget command pipe.
/// </summary>
internal static class WidgetCommandClient
{
    public static void Send(string command)
    {
        _ = SendAsync(command);
    }

    private static async Task SendAsync(string command)
    {
        try
        {
            await using var client = new NamedPipeClientStream(
                ".", WidgetConstants.CommandPipeName, PipeDirection.Out, PipeOptions.Asynchronous);

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
            await client.ConnectAsync(cts.Token);

            await using var writer = new StreamWriter(client);
            await writer.WriteLineAsync(command);
            await writer.FlushAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.Debug(ex, "Failed to send widget command {Command}.", command);
        }
    }
}

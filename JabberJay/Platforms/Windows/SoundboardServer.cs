using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace JabberJay.Platforms.Windows;

public class SoundboardServer : IDisposable
{
    private readonly object _syncLock = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cancellationTokenSource;
    public Action<string>? PlaySoundAction;
    public Action? StopSoundAction;
    private readonly Func<List<string>> _getSoundFilesAction;

    public SoundboardServer(Func<List<string>> getSoundFilesAction)
    {
        _getSoundFilesAction = getSoundFilesAction;
    }

    public async Task StartAsync(int port = 5000)
    {
        CancellationTokenSource cts;
        TcpListener listener;
        lock (_syncLock)
        {
            if (_cancellationTokenSource != null)
            {
                try
                {
                    _cancellationTokenSource.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
                _cancellationTokenSource.Dispose();
            }

            cts = new CancellationTokenSource();
            _cancellationTokenSource = cts;
            listener = new TcpListener(IPAddress.Any, port);
            _listener = listener;
        }

        CancellationToken token = cts.Token;

        try
        {
            listener.Start();
            Console.WriteLine($"Server started. Listening on port {port}...");

            while (!token.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(token);
                Console.WriteLine("Client connected.");

                // Process client connection without blocking new connections
                _ = HandleClientAsync(client, token);
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Server stopping due to cancellation request.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Server error: {ex.Message}");
        }
        finally
        {
            listener.Stop();
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        try
        {
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

            while (client.Connected && !token.IsCancellationRequested)
            {
                string? receivedCommand = await reader.ReadLineAsync(token);
                if (receivedCommand == null)
                {
                    Console.WriteLine("Client disconnected.");
                    break;
                }

                receivedCommand = receivedCommand.Trim();
                Console.WriteLine($"Received command: {receivedCommand}");

                if (receivedCommand == "GET_SOUND_LIST")
                {
                    var soundFiles = _getSoundFilesAction.Invoke();
                    var fileListString = string.Join("|", soundFiles);

                    // Send entire list as a single line terminated by a newline
                    await writer.WriteLineAsync(fileListString);
                    Console.WriteLine($"Sent {soundFiles.Count} sound files to client.");
                }
                else if (receivedCommand == "STOP")
                {
                    StopSoundAction?.Invoke();
                }
                else
                {
                    if (File.Exists(receivedCommand))
                        PlaySoundAction?.Invoke(receivedCommand);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Client handling error: {ex.Message}");
        }
        finally
        {
            client.Close();
        }
    }

    public void Stop()
    {
        lock (_syncLock)
        {
            if (_cancellationTokenSource != null)
            {
                try
                {
                    _cancellationTokenSource.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            _listener?.Stop();
        }
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_cancellationTokenSource != null)
            {
                try
                {
                    _cancellationTokenSource.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
                _cancellationTokenSource.Dispose();
                _cancellationTokenSource = null;
            }

            _listener?.Stop();
            _listener = null;
        }

        GC.SuppressFinalize(this);
    }

    public static string GetLocalIpAddress()
    {
        var host = Dns.GetHostEntry(Dns.GetHostName());
        foreach (var ip in host.AddressList)
        {
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                return ip.ToString();
            }
        }
        return "127.0.0.1";
    }
}

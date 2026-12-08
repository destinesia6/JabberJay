using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using JabberJay.Models;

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
            Debug.WriteLine($"Server started. Listening on port {port}...");

            while (!token.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(token);
                client.NoDelay = true;
                Debug.WriteLine("Client connected.");

                // Process client connection without blocking new connections
                _ = HandleClientAsync(client, token);
            }
        }
        catch (OperationCanceledException)
        {
            Debug.WriteLine("Server stopping due to cancellation request.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Server error: {ex.Message}");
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
                    Debug.WriteLine("Client disconnected.");
                    break;
                }

                receivedCommand = receivedCommand.Trim();
                Debug.WriteLine($"Received command: {receivedCommand}");

                if (receivedCommand == "GET_SOUND_LIST")
                {
                    var soundFiles = _getSoundFilesAction.Invoke();
                    var fileListJson = JsonSerializer.Serialize(soundFiles, AudioJsonContext.Default.ListString);

                    // Send entire list as a single-line JSON array terminated by a newline
                    await writer.WriteLineAsync(fileListJson);
                    Debug.WriteLine($"Sent {soundFiles.Count} sound files to client.");
                }
                else if (receivedCommand == "STOP")
                {
                    StopSoundAction?.Invoke();
                }
                else
                {
                    string? allowedPath = ResolveAllowedSoundPath(receivedCommand);
                    if (allowedPath != null && File.Exists(allowedPath))
                    {
                        PlaySoundAction?.Invoke(allowedPath);
                    }
                    else
                    {
                        Debug.WriteLine($"Ignored unauthorized or missing sound command: {receivedCommand}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Client handling error: {ex.Message}");
        }
        finally
        {
            client.Close();
        }
    }

    private string? ResolveAllowedSoundPath(string requestedCommand)
    {
        if (string.IsNullOrWhiteSpace(requestedCommand))
        {
            return null;
        }

        List<string> allowedFiles = _getSoundFilesAction.Invoke();
        string? requestedFullPath = TryGetFullPath(requestedCommand);
        bool hasDirectorySeparator = requestedCommand.Contains('\\') || requestedCommand.Contains('/');

        foreach (string allowedFile in allowedFiles)
        {
            if (string.Equals(allowedFile, requestedCommand, StringComparison.OrdinalIgnoreCase))
            {
                return allowedFile;
            }

            if (requestedFullPath != null)
            {
                string? allowedFullPath = TryGetFullPath(allowedFile);
                if (allowedFullPath != null && string.Equals(allowedFullPath, requestedFullPath, StringComparison.OrdinalIgnoreCase))
                {
                    return allowedFile;
                }
            }

            if (!hasDirectorySeparator && string.Equals(Path.GetFileName(allowedFile), requestedCommand, StringComparison.OrdinalIgnoreCase))
            {
                return allowedFile;
            }
        }

        return null;
    }

    private static string? TryGetFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return null;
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
}

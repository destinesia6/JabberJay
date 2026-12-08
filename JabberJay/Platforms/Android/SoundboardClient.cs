using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using JabberJay.Models;

namespace JabberJay.Platforms.Android;

public class SoundboardClient : IDisposable
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    private TcpClient? _client;
    private NetworkStream? _stream;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private List<string>? _prefetchedSounds;

    public async Task<bool> ConnectAsync(string serverIpAddress, int port = 5000)
    {
        try
        {
            if (_client?.Connected == true)
            {
                _prefetchedSounds = await FetchSoundListAsync();
                return true;
            }

            Disconnect(); // Reset any existing dead connection state

            _client = new TcpClient { NoDelay = true };
            using CancellationTokenSource cts = new(ConnectTimeout);
            await _client.ConnectAsync(serverIpAddress, port, cts.Token);

            if (_client.Connected)
            {
                _stream = _client.GetStream();
                _reader = new StreamReader(_stream, Encoding.UTF8);
                _writer = new StreamWriter(_stream, Encoding.UTF8) { AutoFlush = true };

                Debug.WriteLine("Connected to server.");

                _prefetchedSounds = await FetchSoundListAsync();
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Connection error: {ex.Message}");
            Disconnect();
            return false;
        }
    }

    public Task<List<string>?> UpdateSoundListAsync()
    {
        if (_prefetchedSounds != null)
        {
            List<string> cached = _prefetchedSounds;
            _prefetchedSounds = null;
            return Task.FromResult<List<string>?>(cached);
        }

        return FetchSoundListAsync();
    }

    private async Task<List<string>?> FetchSoundListAsync()
    {
        if (_writer == null || _reader == null)
        {
            Debug.WriteLine("Not connected to server to update list.");
            return null;
        }

        try
        {
            // Send request command as a single line
            await _writer.WriteLineAsync("GET_SOUND_LIST");

            // ReadLineAsync automatically waits until the entire line (\n) arrives across all TCP packets
            string? response = await _reader.ReadLineAsync();
            if (response != null)
            {
                string trimmed = response.Trim();
                if (trimmed.Length == 0)
                {
                    return [];
                }

                List<string> sounds = trimmed.StartsWith('[')
                    ? JsonSerializer.Deserialize(trimmed, AudioJsonContext.Default.ListString) ?? []
                    : [.. trimmed.Split('|', StringSplitOptions.RemoveEmptyEntries)];

                Debug.WriteLine($"Received {sounds.Count} sounds from server.");
                return sounds;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error updating sound list: {ex.Message}");
            Disconnect();
        }
        return null;
    }

    public async Task<bool> SendCommandAsync(string command)
    {
        if (_writer == null)
        {
            Debug.WriteLine("Not connected to server.");
            return false;
        }

        try
        {
            await _writer.WriteLineAsync(command);
            Debug.WriteLine($"Sent command: {command}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error sending command: {ex.Message}");
            Disconnect();
            return false;
        }
    }

    public void Disconnect()
    {
        _prefetchedSounds = null;
        _reader?.Dispose();
        _reader = null;
        _writer?.Dispose();
        _writer = null;
        _stream?.Dispose();
        _stream = null;
        _client?.Close();
        _client = null;
        Debug.WriteLine("Disconnected from server.");
    }

    public void Dispose()
    {
        Disconnect();
        GC.SuppressFinalize(this);
    }
}
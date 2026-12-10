using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JabberJay.Models;

namespace JabberJay.Services;

public class ApiService : IDisposable
{
	private const string CloudRunBaseUrl = "https://jabberjay.aurorahub.uk";
	private const int DownloadBufferSize = 81920;

	private readonly Lazy<HttpClient> _httpClient = new(() =>
	{
		SocketsHttpHandler handler = new()
		{
			PooledConnectionLifetime = TimeSpan.FromMinutes(2),
			AutomaticDecompression = DecompressionMethods.All
		};
		HttpClient client = new(handler)
		{
			BaseAddress = new Uri(CloudRunBaseUrl)
		};
		client.DefaultRequestHeaders.Add("X-API-Key", Config.ApiKey);
		return client;
	});

	private HttpClient HttpClient => _httpClient.Value;

	/// <summary>
	/// Requests a signed download URL from the Cloud Run API.
	/// </summary>
	public async Task<AudioResponse?> RequestAudioDownloadUrl(
		string videoUrl,
		CancellationToken cancellationToken = default)
	{
		AudioRequest requestData = new() { VideoUrl = videoUrl };
		using JsonContent jsonContent = JsonContent.Create(requestData, AudioJsonContext.Default.AudioRequest);

		try
		{
			using HttpResponseMessage response = await HttpClient.PostAsync("/download-audio", jsonContent, cancellationToken);
			response.EnsureSuccessStatusCode();

			await using Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
			return await JsonSerializer.DeserializeAsync(responseStream, AudioJsonContext.Default.AudioResponse, cancellationToken);
		}
		catch (HttpRequestException ex)
		{
			Console.WriteLine($"API Request Error: {ex.Message}");
			return new AudioResponse { Message = $"API Request Failed: {ex.Message}" };
		}
		catch (JsonException ex)
		{
			Console.WriteLine($"JSON Deserialization Error: {ex.Message}");
			return new AudioResponse { Message = $"API Response Parse Error: {ex.Message}" };
		}
		catch (Exception ex)
		{
			Console.WriteLine($"An unexpected error occurred during API request: {ex.Message}");
			return new AudioResponse { Message = $"An unexpected error occurred: {ex.Message}" };
		}
	}

	/// <summary>
	/// Downloads a file from a given URL and saves it to a specified folder.
	/// </summary>
	/// <param name="fileUrl">The URL to download from (e.g., signed GCS URL).</param>
	/// <param name="outputDirectory">The local directory to save the file (e.g., FileSystem.AppDataDirectory).</param>
	/// <param name="progress">Optional progress reporter for download.</param>
	/// <param name="cancellationToken">Optional cancellation token.</param>
	/// <returns>The full path to the downloaded file, or null if failed.</returns>
	public async Task<string?> DownloadFile(
		string fileUrl,
		string outputDirectory,
		IProgress<DownloadProgress>? progress = null,
		CancellationToken cancellationToken = default)
	{
		byte[]? buffer = null;
		try
		{
			if (!Directory.Exists(outputDirectory))
			{
				Directory.CreateDirectory(outputDirectory);
			}

			string originalFileName = WebUtility.UrlDecode(Path.GetFileName(fileUrl));
			int queryIndex = originalFileName.LastIndexOf('?');
			if (queryIndex > 0)
			{
				originalFileName = originalFileName[..queryIndex];
			}
			string nameWithoutExtension = Path.GetFileNameWithoutExtension(originalFileName);
			int fileNameLength = nameWithoutExtension.LastIndexOf('_');
			const int fileNameMaxLength = 35;
			if (fileNameLength > fileNameMaxLength) fileNameLength = fileNameMaxLength;

			string targetFileName = fileNameLength > 0 ? nameWithoutExtension[..fileNameLength] + Path.GetExtension(originalFileName)
				: originalFileName;

			string filePath = Path.Combine(outputDirectory, targetFileName);

			if (File.Exists(filePath))
			{
				string baseName = Path.GetFileNameWithoutExtension(targetFileName);
				string extension = Path.GetExtension(targetFileName);
				int suffix = 2;
				do
				{
					filePath = Path.Combine(outputDirectory, $"{baseName} ({suffix++}){extension}");
				}
				while (File.Exists(filePath));
			}

			using HttpResponseMessage response = await HttpClient.GetAsync(fileUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
			response.EnsureSuccessStatusCode();

			long? totalBytes = response.Content.Headers.ContentLength;
			long totalBytesRead = 0;
			buffer = ArrayPool<byte>.Shared.Rent(DownloadBufferSize);

			long lastReportTimestamp = 0;
			TimeSpan minReportInterval = TimeSpan.FromMilliseconds(75);

			await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
			await using FileStream fileStream = new(
				filePath,
				FileMode.Create,
				FileAccess.Write,
				FileShare.None,
				DownloadBufferSize,
				FileOptions.Asynchronous | FileOptions.SequentialScan);

			int bytesRead;
			while ((bytesRead = await stream.ReadAsync(buffer.AsMemory(0, DownloadBufferSize), cancellationToken)) > 0)
			{
				await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
				totalBytesRead += bytesRead;

				if (progress == null || !totalBytes.HasValue || totalBytes.Value <= 0) continue;

				long now = Stopwatch.GetTimestamp();
				if (totalBytesRead >= totalBytes.Value || lastReportTimestamp == 0 || Stopwatch.GetElapsedTime(lastReportTimestamp, now) >= minReportInterval)
				{
					lastReportTimestamp = now;
					double currentProgress = (double)totalBytesRead / totalBytes.Value;
					progress.Report(new DownloadProgress(currentProgress, totalBytesRead, totalBytes.Value));
				}
			}

			Console.WriteLine($"File downloaded to: {filePath}");
			return filePath;
		}
		catch (Exception ex)
		{
			Console.WriteLine($"Error downloading file: {ex.Message}");
			return null;
		}
		finally
		{
			if (buffer != null)
			{
				ArrayPool<byte>.Shared.Return(buffer);
			}
		}
	}

	public void Dispose()
	{
		if (_httpClient.IsValueCreated)
		{
			_httpClient.Value.Dispose();
		}
		GC.SuppressFinalize(this);
	}
}

// Model for download progress updates
public class DownloadProgress(double percentage, long bytesReceived, long totalBytes)
{
	public double Percentage { get; } = percentage;
	public long BytesReceived { get; } = bytesReceived;
	public long TotalBytes { get; } = totalBytes;
}
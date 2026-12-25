using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>Finds the logo of a channel as a file that can be drawn, whatever its settings say.</summary>
public sealed class LogoFiles(IApplicationPaths paths, IHttpClientFactory http, ILogger<LogoFiles> logger)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(30);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, DateTime> _failures = [];

    /// <returns>Null if there is none, or it cannot be reached now.</returns>
    internal async Task<string?> GetAsync(ChannelConfiguration channel, CancellationToken cancellationToken)
    {
        if (ChannelLogo.IsEmbedded(channel.Logo))
        {
            return ChannelLogo.ToFile(channel.Logo, Path.Combine(paths.DataPath, "nostalgiatv", "logos"));
        }

        if (!ChannelLogo.IsWebAddress(channel.Logo))
        {
            return File.Exists(channel.Logo) ? channel.Logo : null;
        }

        var folder = Path.Combine(paths.CachePath, "nostalgiatv");
        var file = Path.Combine(folder, $"logo-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(channel.Logo)))[..32]}");
        if (File.Exists(file))
        {
            return file;
        }

        lock (_lock)
        {
            if (_failures.TryGetValue(channel.Logo, out var failed) && DateTime.UtcNow - failed < RetryAfter)
            {
                return null;
            }
        }

        try
        {
            // The channel is waiting for it.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Timeout);
            using var client = http.CreateClient(NamedClient.Default);
            client.MaxResponseContentBufferSize = ChannelLogo.MaximumBytes;
            var bytes = await client.GetByteArrayAsync(new Uri(channel.Logo), limit.Token).ConfigureAwait(false);
            Directory.CreateDirectory(folder);
            var draft = $"{file}.{Guid.NewGuid():N}";
            await File.WriteAllBytesAsync(draft, bytes, limit.Token).ConfigureAwait(false);
            File.Move(draft, file, true);
            return file;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException
            || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(error, "Could not download the logo of channel {Channel}", channel.Name);
            lock (_lock)
            {
                _failures[channel.Logo] = DateTime.UtcNow;
            }

            return null;
        }
    }
}

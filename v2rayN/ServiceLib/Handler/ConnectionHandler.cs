namespace ServiceLib.Handler;

public static class ConnectionHandler
{
    private static readonly string _tag = "ConnectionHandler";

    /// <summary>
    /// Runs ping and IP checks.
    /// </summary>
    public static async Task<AvailabilityCheckResult> RunAvailabilityCheck()
    {
        var time = await GetRealPingTimeInfo();
        var ip = time > 0 ? await GetIPInfo() : Global.None;

        return new AvailabilityCheckResult(time, ip);
    }

    /// <summary>
    /// Gets IP information using the default local proxy.
    /// </summary>
    private static async Task<string?> GetIPInfo()
    {
        using var downloadHandle = new DownloadService
        {
            Handler = HttpClientHelper.CreateSocketsHttpHandler(true, new()),
            DisposeHandler = true,
        };
        var ipInfo = await GetIPInfo(downloadHandle);
        return ipInfo?.ToString() ?? Global.None;
    }

    /// <summary>
    /// Measures real ping time using configured test URL.
    /// </summary>
    private static async Task<int> GetRealPingTimeInfo()
    {
        var responseTime = -1;
        try
        {
            for (var i = 0; i < 2; i++)
            {
                responseTime = await GetRealPingTime(true);
                if (responseTime > 0)
                {
                    break;
                }
                await Task.Delay(500);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            return -1;
        }
        return responseTime;
    }

    /// <summary>
    /// Measures response time by sending HTTP requests through proxy.
    /// </summary>
    public static async Task<int> GetRealPingTime(bool useProxy, CancellationToken cancellationToken = default)
    {
        var responseTime = -1;
        try
        {
            using var client = HttpClientHelper.Instance.GetHttpClient(useProxy);
            responseTime = await GetRealPingTime(client, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore
        }
        return responseTime;
    }

    /// <summary>
    /// Measures response time by sending HTTP requests through the given client, which
    /// already carries the tunnel's proxy. Takes <see cref="RealPingSamples" /> attempts so
    /// jitter and loss can be derived, and reports the median rather than the fastest sample:
    /// the minimum flatters a link whose other attempts time out.
    /// </summary>
    public static async Task<int> GetRealPingTime(HttpClient client, CancellationToken cancellationToken = default)
        => (await GetRealPingQuality(client, RealPingSamples, cancellationToken)).Median;

    /// <summary>Attempts per real-ping run; enough to see jitter without stalling a bulk scan.</summary>
    public const int RealPingSamples = 5;

    /// <summary>
    /// Runs the in-tunnel samples on <paramref name="client" /> and reduces them to latency,
    /// jitter and loss.
    /// </summary>
    /// <param name="timeout">
    /// How long the whole run may take. A liveness check passes a longer one than
    /// a latency measurement: on a saturated link a small request is slow, not dead.
    /// </param>
    public static async Task<PingQuality> GetRealPingQuality(HttpClient client, int samples, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
    {
        var url = ConfigTextHandler.Config.SpeedTestItem.SpeedPingTestUrl;
        var timings = new List<int>(Math.Max(samples, 1));
        var budget = timeout ?? Global.LocalFetch;
        try
        {
            using var timeoutCts = new CancellationTokenSource();
            timeoutCts.CancelAfter(budget);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            var linkedToken = linkedCts.Token;

            var attempts = Math.Max(samples, 1);
            for (var i = 0; i < attempts; i++)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    await client.GetAsync(url, linkedToken).ConfigureAwait(false);
                    timer.Stop();
                    timings.Add((int)timer.Elapsed.TotalMilliseconds);
                }
                catch
                {
                    // A failed attempt is data, not an error: it is what the loss
                    // percentage is counting. Only an outright cancellation stops
                    // the run.
                    if (linkedToken.IsCancellationRequested && cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    timings.Add(-1);
                }
                await Task.Delay(100, linkedToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // The budget ran out: the samples taken so far are still a measurement.
        }
        return PingQuality.FromSamples(timings);
    }
    /// <summary>
    /// PattN: the real ping of a profile that runs on an Aether core, within <paramref name="timeout" />, what is left of
    /// its test's budget (design 2.12.2, PattNG AetherDelayTester.requestDelay): the best of up to two requests for
    /// <paramref name="url" /> through <paramref name="webProxy" />, the second on the connection of the first, each given
    /// what is left, none started with less than a second left (<see cref="AetherDelayTester.BestOfAttemptsAsync" />).
    /// Only an answer of 200 or 204 counts. -1 when none was answered in time; a cancellation of
    /// <paramref name="cancellationToken" /> throws <see cref="OperationCanceledException" />.
    /// </summary>
    public static async Task<int> GetRealPingTime(IWebProxy? webProxy, string? url, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return -1;
        }
        var budget = Stopwatch.StartNew();
        using var client = new HttpClient(new SocketsHttpHandler
        {
            Proxy = webProxy,
            UseProxy = webProxy != null,
            // The SOCKS handshake is part of the connect; the time left bounds it as it bounds the request.
            ConnectTimeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromMilliseconds(1),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        return await AetherDelayTester.BestOfAttemptsAsync(
            () => timeout - budget.Elapsed,
            async (left, ct) =>
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(left);
                var timer = Stopwatch.StartNew();
                try
                {
                    using var response = await client.GetAsync(uri, attempt.Token).ConfigureAwait(false);
                    // At least 1 ms: 0 is what a test left untested stores.
                    return response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent
                        ? Math.Max(1, (int)timer.ElapsedMilliseconds)
                        : -1;
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Not answered within what was left.
                    return -1;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException)
                {
                    return -1;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets IP and country information through the given download handle, which already
    /// carries the tunnel's proxy.
    /// Tries the configured URL first, then the built-in fallbacks: a single
    /// blocked endpoint used to leave the whole column "none" and the exit-country
    /// flag blank even though the delay test had succeeded.
    /// </summary>
    public static async Task<IpInfoResult?> GetIPInfo(DownloadService downloadHandle, CancellationToken cancellationToken = default)
    {
        var configured = ConfigTextHandler.Config.SpeedTestItem.IPAPIUrl;
        var candidates = new List<string>();
        if (!configured.IsNullOrEmpty()) candidates.Add(configured);
        foreach (var fallback in Global.IPAPIUrls)
            if (!fallback.IsNullOrEmpty() && !candidates.Contains(fallback)) candidates.Add(fallback);

        foreach (var url in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await TryGetIpInfo(url, downloadHandle, cancellationToken);
            if (result != null) return result;
        }
        return null;
    }

    private static async Task<IpInfoResult?> TryGetIpInfo(string url, DownloadService downloadHandle, CancellationToken cancellationToken)
    {
        try
        {
            var result = await downloadHandle.TryDownloadString(url, cancellationToken);
            if (result == null)
            {
                return null;
            }

            var ipInfo = JsonUtils.Deserialize<IPAPIInfo>(result);
            if (ipInfo == null)
            {
                return null;
            }

            var ip = ipInfo.ip ?? ipInfo.clientIp ?? ipInfo.ip_addr ?? ipInfo.query;
            var country = ipInfo.country_code ?? ipInfo.country ?? ipInfo.countryCode ?? ipInfo.location?.country_code ?? ipInfo.location?.country;

            // A 200 with no country is still a failure for our purpose: the exit
            // flag would stay blank, so try the next endpoint instead.
            if (country.IsNullOrEmpty() || country == "unknown") return null;
            if (ip.IsNullOrEmpty()) ip = country;

            return new IpInfoResult(country, ip);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }
}

namespace DSharp.Runtime.Http;

// Internal ownership seam: the caller must dispose the returned request. This
// does not establish a public resource, content or response contract.
internal static class RequestHeaderBuilder
{
    internal static HttpRequestMessage Create(HttpMethod method, Uri uri, IReadOnlyList<KeyValuePair<string, string>> headers)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(headers);
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Invalid HTTP request URI.", nameof(uri));

        var request = new HttpRequestMessage(method, uri);
        var complete = false;
        try
        {
            foreach (var (name, value) in headers)
            {
                if (string.IsNullOrWhiteSpace(name) || value is null || value.Contains('\r') || value.Contains('\n'))
                    throw new ArgumentException();
                request.Headers.Add(name, value);
            }
            complete = true;
            return request;
        }
        catch (Exception error) when (error is FormatException or ArgumentException or InvalidOperationException)
        {
            throw new ArgumentException("Invalid HTTP request headers.");
        }
        finally
        {
            if (!complete) request.Dispose();
        }
    }
}

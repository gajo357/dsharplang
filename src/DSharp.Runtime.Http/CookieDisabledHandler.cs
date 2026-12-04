namespace DSharp.Runtime.Http;

// Internal policy seam; host registration and any cookie-using API remain separate.
internal static class CookieDisabledHandler
{
    internal static SocketsHttpHandler Create() => new() { UseCookies = false };
}

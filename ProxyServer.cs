using System;
using System.Net;
using System.Text;
using BSOverlayProxy.Core.Proxy;
using WebSocketSharp.Server;

namespace BSOverlayProxy
{
    internal sealed class ProxyServer : IDisposable
    {
        internal const string Host = "127.0.0.1";
        internal const int DefaultPort = 29470;
        internal const string ProxyPath = "/BSOverlayProxy/v1/proxy";
        internal const string ImagePath = "/BSOverlayProxy/v1/image";

        private readonly HttpServer _server;
        private readonly SystemHttpDataClient _httpClient = new();
        private readonly ProxyUrlPolicy _urlPolicy = new();
        private readonly ProxyCacheService _proxy;
        private readonly ImageProxy _images = new();

        internal int Port { get; }

        internal ProxyServer(int port)
        {
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            Port = port;
            _server = new HttpServer(IPAddress.Loopback, port);
            _proxy = new ProxyCacheService(_urlPolicy, _httpClient);
            _server.OnGet += HandleGet;
            _server.OnOptions += HandleOptions;
            try
            {
                _server.Start();
            }
            catch
            {
                _server.OnGet -= HandleGet;
                _server.OnOptions -= HandleOptions;
                _proxy.Dispose();
                _httpClient.Dispose();
                _images.Dispose();
                throw;
            }
        }

        private void HandleGet(object sender, HttpRequestEventArgs args)
        {
            try
            {
                string? rawUrl = args.Request.QueryString["url"];
                if (!IsLocalHost(args))
                {
                    WriteResponse(args, 403, "application/json", "{\"error\":\"invalid_host\"}");
                    return;
                }

                if (IsImagePath(args))
                {
                    HandleImage(args, rawUrl);
                    return;
                }

                if (!IsProxyPath(args) || args.Request.QueryString.Count != 1 ||
                    !_urlPolicy.TryResolve(rawUrl, out _))
                {
                    WriteResponse(args, 404, "application/json", "{\"error\":\"not_found\"}");
                    return;
                }

                ProxyResult result = _proxy.GetAsync(rawUrl!).GetAwaiter().GetResult();
                args.Response.Headers["X-BSOverlayProxy-Stale"] = result.Stale ? "true" : "false";
                args.Response.Headers["X-BSOverlayProxy-Updated-At"] = result.UpdatedAt.ToUnixTimeMilliseconds().ToString();
                args.Response.Headers["X-BSOverlayProxy-Expires-At"] = result.ExpiresAt.ToUnixTimeMilliseconds().ToString();
                WriteResponse(args, result.StatusCode, result.ContentType, result.Content);
            }
            catch (ArgumentException)
            {
                WriteResponse(args, 400, "application/json", "{\"error\":\"invalid_request\"}");
            }
            catch (Exception exception)
            {
                Plugin.Logger.Warn($"Proxy request failed: {exception.GetType().Name}");
                WriteResponse(args, 502, "application/json", "{\"error\":\"upstream_unavailable\"}");
            }
        }

        private void HandleImage(HttpRequestEventArgs args, string? rawUrl)
        {
            if (args.Request.QueryString.Count != 1 || !ImageProxy.TryResolve(rawUrl, out Uri upstream))
            {
                WriteResponse(args, 404, "application/json", "{\"error\":\"not_found\"}");
                return;
            }

            ImageProxy.ImageResponse? image = _images.GetAsync(upstream).GetAwaiter().GetResult();
            if (image == null)
            {
                args.Response.Headers["Retry-After"] = "5";
                WriteResponse(args, 429, "application/json", "{\"error\":\"image_limit\"}");
                return;
            }

            args.Response.Headers["Cache-Control"] = "private, max-age=900";
            args.Response.Headers["X-Content-Type-Options"] = "nosniff";
            WriteBytes(args, 200, image.ContentType, image.Body);
        }

        private void HandleOptions(object sender, HttpRequestEventArgs args)
        {
            if (!IsLocalHost(args) || (!IsProxyPath(args) && !IsImagePath(args)))
            {
                WriteResponse(args, 404, "application/json", "{\"error\":\"not_found\"}");
                return;
            }

            args.Response.Headers["Access-Control-Allow-Methods"] = "GET, OPTIONS";
            args.Response.Headers["Access-Control-Allow-Headers"] = "Accept, Content-Type";
            args.Response.Headers["Access-Control-Max-Age"] = "600";
            WriteResponse(args, 204, "text/plain", string.Empty);
        }

        private static bool IsProxyPath(HttpRequestEventArgs args) =>
            string.Equals(args.Request.Url?.AbsolutePath, ProxyPath, StringComparison.OrdinalIgnoreCase);

        private static bool IsImagePath(HttpRequestEventArgs args) =>
            string.Equals(args.Request.Url?.AbsolutePath, ImagePath, StringComparison.OrdinalIgnoreCase);

        private bool IsLocalHost(HttpRequestEventArgs args)
        {
            string? host = args.Request.Headers["Host"];
            return string.Equals(host, $"127.0.0.1:{Port}", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(host, $"localhost:{Port}", StringComparison.OrdinalIgnoreCase) ||
                (Port == 80 && (string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)));
        }

        private static void WriteResponse(HttpRequestEventArgs args, int statusCode, string contentType, string content)
        {
            args.Response.ContentEncoding = Encoding.UTF8;
            WriteBytes(args, statusCode, contentType, Encoding.UTF8.GetBytes(content));
        }

        private static void WriteBytes(HttpRequestEventArgs args, int statusCode, string contentType, byte[] body)
        {
            args.Response.StatusCode = statusCode;
            args.Response.ContentType = contentType;
            args.Response.ContentLength64 = body.LongLength;
            args.Response.Headers["Access-Control-Allow-Origin"] = "*";
            args.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
            if (body.Length > 0) args.Response.OutputStream.Write(body, 0, body.Length);
        }

        public void Dispose()
        {
            _server.OnGet -= HandleGet;
            _server.OnOptions -= HandleOptions;
            _server.Stop();
            _proxy.Dispose();
            _httpClient.Dispose();
            _images.Dispose();
        }
    }
}

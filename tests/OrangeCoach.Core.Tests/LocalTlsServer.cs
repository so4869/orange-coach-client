using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OrangeCoach.Core.Tests;

/// <summary>자체 서명 인증서로 응답 하나만 돌려주는 loopback HTTPS server</summary>
internal sealed class LocalTlsServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 _certificate;
    private readonly CancellationTokenSource _stop = new();
    private readonly string _response;

    public Uri BaseUri { get; }

    public LocalTlsServer(string jsonBody)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=orange-coach-test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var selfSigned = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        _certificate = X509CertificateLoader.LoadPkcs12(selfSigned.Export(X509ContentType.Pfx), null);

        var body = Encoding.UTF8.GetBytes(jsonBody);
        _response = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\n" +
                    $"Content-Length: {body.Length}\r\n\r\n{jsonBody}";

        _listener.Start();
        BaseUri = new Uri($"https://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}");
        _ = AcceptLoopAsync();
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = ServeAsync(client);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            await using (var ssl = new SslStream(client.GetStream()))
            {
                await ssl.AuthenticateAsServerAsync(_certificate, false, SslProtocols.None, false);
                // header와 본문(Content-Length만큼)을 다 읽은 뒤 응답한다.
                var received = new MemoryStream();
                var buffer = new byte[8192];
                while (true)
                {
                    var read = await ssl.ReadAsync(buffer, _stop.Token);
                    if (read == 0)
                    {
                        return;
                    }
                    received.Write(buffer, 0, read);
                    var text = Encoding.Latin1.GetString(received.GetBuffer(), 0, (int)received.Length);
                    var headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (headerEnd < 0)
                    {
                        continue;
                    }
                    var lengthLine = text[..headerEnd].Split("\r\n")
                        .FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                    var length = lengthLine is null ? 0 : int.Parse(lengthLine.Split(':')[1].Trim());
                    if (received.Length >= headerEnd + 4 + length)
                    {
                        break;
                    }
                }
                await ssl.WriteAsync(Encoding.UTF8.GetBytes(_response), _stop.Token);
                await ssl.FlushAsync(_stop.Token);
            }
        }
        catch (Exception e) when (e is IOException or AuthenticationException or OperationCanceledException or SocketException)
        {
            // 인증서를 거부한 client는 handshake 도중 끊는다.
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _certificate.Dispose();
        _stop.Dispose();
    }
}

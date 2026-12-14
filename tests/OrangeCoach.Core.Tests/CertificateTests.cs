using System.Net;
using System.Net.Sockets;
using OrangeCoach.Core.Api;
using OrangeCoach.Core.Live;

namespace OrangeCoach.Core.Tests;

/// <summary>실제 handler로 인증서 처리와 연결 실패 분류를 확인한다. loopback만 쓴다.</summary>
public class CertificateTests
{
    private const string LoginJson =
        """{"success":true,"message":null,"data":{"token":"t","tokenType":"Bearer","user":{"username":"hyun","riotGameName":null,"riotTagLine":null,"region":"KR","model":"claude-fable-5-2","profileUpdatedAt":null}}}""";

    [Fact]
    public async Task Server_client_rejects_untrusted_certificate_by_default()
    {
        using var server = new LocalTlsServer(LoginJson);
        using var client = new CoachApiClient(server.BaseUri, ServerHttp.Create(ignoreCertificateErrors: false));

        var e = await Assert.ThrowsAsync<ApiException>(() => client.LoginAsync("hyun", "pw"));

        Assert.Equal(ApiErrorKind.Network, e.Kind);
        Assert.Equal("SSL 인증서를 확인하지 못했습니다.", e.Message);
        Assert.False(client.IsLoggedIn);
    }

    [Fact]
    public async Task Server_client_accepts_it_only_when_the_option_is_on()
    {
        using var server = new LocalTlsServer(LoginJson);
        using var client = new CoachApiClient(server.BaseUri, ServerHttp.Create(ignoreCertificateErrors: true));

        var user = await client.LoginAsync("hyun", "pw");

        Assert.Equal("hyun", user.Username);
        Assert.True(client.IsLoggedIn);
    }

    [Fact]
    public async Task Live_data_client_accepts_the_self_signed_certificate()
    {
        using var server = new LocalTlsServer("""{"gameData":{"gameTime":1.5}}""");
        var uri = new Uri(server.BaseUri, "/liveclientdata/allgamedata");
        using var client = new LiveDataClient(LiveDataClient.CreateLoopbackHandler(), uri);

        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.Ok, result.Status);
        Assert.Equal(1.5, result.Data!["gameData"]!["gameTime"]!.GetValue<double>());
    }

    [Fact]
    public async Task Live_data_client_sees_a_closed_port_as_no_game()
    {
        // 잠깐 열었다 닫은 port는 비어 있다.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var client = new LiveDataClient(
            LiveDataClient.CreateLoopbackHandler(), new Uri($"https://127.0.0.1:{port}/liveclientdata/allgamedata"));

        var result = await client.FetchAsync();

        Assert.Equal(LiveDataStatus.NotRunning, result.Status);
    }

    [Fact]
    public void Live_data_client_refuses_non_loopback_addresses()
    {
        Assert.Throws<ArgumentException>(() => new LiveDataClient(
            LiveDataClient.CreateLoopbackHandler(), new Uri("https://example.invalid/liveclientdata/allgamedata")));
    }
}

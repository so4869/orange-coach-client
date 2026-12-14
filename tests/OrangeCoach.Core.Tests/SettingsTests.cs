using OrangeCoach.Core.Settings;

namespace OrangeCoach.Core.Tests;

public class ServerUrlTests
{
    [Theory]
    [InlineData("https://coach.example.invalid", "https://coach.example.invalid")]
    [InlineData("  https://coach.example.invalid/  ", "https://coach.example.invalid")]
    [InlineData("HTTPS://Coach.Example.invalid:8443", "https://coach.example.invalid:8443")]
    [InlineData("https://coach.example.invalid/prefix/", "https://coach.example.invalid/prefix")]
    public void Accepts_https(string input, string expected)
    {
        Assert.True(ServerUrl.TryNormalize(input, out var uri, out var error));
        Assert.Equal("", error);
        Assert.Equal(expected, ServerUrl.ToText(uri!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://coach.example.invalid")]
    [InlineData("coach.example.invalid")]
    [InlineData("ftp://coach.example.invalid")]
    [InlineData("/etc/passwd")]
    [InlineData("https://")]
    [InlineData("https://user:pw@coach.example.invalid")]
    [InlineData("https://coach.example.invalid/?a=1")]
    [InlineData("https://coach.example.invalid/#x")]
    public void Rejects_everything_else(string? input)
    {
        Assert.False(ServerUrl.TryNormalize(input, out var uri, out var error));
        Assert.Null(uri);
        Assert.NotEqual("", error);
        Assert.Equal("", ServerUrl.NormalizeOrEmpty(input));
    }
}

public class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "orange-coach-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "nested", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var settings = new SettingsStore(FilePath).Load();
        Assert.Equal("", settings.ServerUrl);
        Assert.False(settings.IgnoreCertificateErrors);
        Assert.Equal("", settings.Username);
        Assert.Null(settings.MonitorIndex);
    }

    [Fact]
    public void Round_trips_and_creates_directory()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings
        {
            ServerUrl = "https://coach.example.invalid/",
            IgnoreCertificateErrors = true,
            Username = " hyun ",
            MonitorIndex = 1,
        });

        var loaded = store.Load();
        Assert.Equal("https://coach.example.invalid", loaded.ServerUrl);
        Assert.True(loaded.IgnoreCertificateErrors);
        Assert.Equal("hyun", loaded.Username);
        Assert.Equal(1, loaded.MonitorIndex);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Saved_file_has_only_non_secret_fields()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings { ServerUrl = "https://coach.example.invalid", Username = "hyun", MonitorIndex = 0 });

        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(FilePath));
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();
        Assert.Equal(new[] { "ignoreCertificateErrors", "monitorIndex", "serverUrl", "username" }, names);
    }

    [Fact]
    public void Invalid_values_are_dropped_on_load()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"serverUrl":"http://plain.example.invalid","username":null,"monitorIndex":-3}""");

        var loaded = new SettingsStore(FilePath).Load();
        Assert.Equal("", loaded.ServerUrl);
        Assert.Equal("", loaded.Username);
        Assert.Null(loaded.MonitorIndex);
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ not json");

        var loaded = new SettingsStore(FilePath).Load();
        Assert.Equal("", loaded.ServerUrl);
    }

    [Fact]
    public void Default_path_ends_with_app_folder()
    {
        var path = SettingsStore.DefaultPath();
        Assert.EndsWith(Path.Combine("orange-coach", "settings.json"), path);
    }
}

public class BuildInfoTests
{
    [Fact]
    public void Reads_value_injected_at_build_time()
    {
        // 테스트 프로젝트의 csproj가 AssemblyMetadata로 넣은 값
        Assert.Equal("https://test.invalid", BuildInfo.DefaultServerUrl(typeof(BuildInfoTests).Assembly));
    }

    [Fact]
    public void Empty_when_not_provided()
    {
        Assert.Equal("", BuildInfo.DefaultServerUrl(typeof(BuildInfo).Assembly));
    }
}

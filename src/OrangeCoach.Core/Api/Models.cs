using System.Text.Json.Nodes;

namespace OrangeCoach.Core.Api;

/// <summary>server의 공통 응답 틀: {"success","message","data"}</summary>
public sealed class ApiEnvelope<T>
{
    public bool Success { get; set; }
    public string? Message { get; set; }
    public T? Data { get; set; }
}

public sealed class User
{
    public string Username { get; set; } = "";
    public string? RiotGameName { get; set; }
    public string? RiotTagLine { get; set; }
    public string? Region { get; set; }
    public string? Model { get; set; }
    public string? ProfileUpdatedAt { get; set; }
}

public sealed class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public sealed class LoginResult
{
    public string Token { get; set; } = "";
    public string? TokenType { get; set; }
    public User? User { get; set; }
}

public sealed class UserSettingsRequest
{
    public string? RiotGameName { get; set; }
    public string? RiotTagLine { get; set; }
    public string? Region { get; set; }
    public string? Model { get; set; }
}

public sealed class ProfileRefreshResult
{
    public string? UpdatedAt { get; set; }
    public string? Summary { get; set; }
}

public sealed class Usage
{
    public string? Date { get; set; }
    public int Used { get; set; }
    public int Limit { get; set; }
}

public sealed class GameCreated
{
    public long Id { get; set; }
}

public sealed class InGameRequest
{
    public JsonNode? LiveData { get; set; }
    public string? Note { get; set; }
}

/// <summary>선택할 수 있는 분석 모델</summary>
public sealed record ModelOption(string Id, string Label)
{
    public static readonly IReadOnlyList<ModelOption> All =
    [
        new("claude-fable-5-2", "Fable 5.2"),
        new("claude-opus-5-5", "Opus 5.5"),
    ];

    public override string ToString() => Label;
}

using System.Text.Json.Nodes;

namespace OrangeCoach.Core.Live;

/// <summary>Live Client Data에서 플레이어 이름을 지운다. 다른 플레이어의 이름은 PC 밖으로 내보내지 않는다.</summary>
public static class LiveDataSanitizer
{
    private static readonly string[] PlayerNameFields = ["riotId", "riotIdGameName", "riotIdTagLine", "summonerName"];

    private static readonly string[] EventNameFields = ["KillerName", "VictimName", "Assisters", "Recipient", "Acer"];

    /// <summary>원본은 바꾸지 않고 이름을 지운 사본을 돌려준다.</summary>
    public static JsonObject Sanitize(JsonObject liveData)
    {
        ArgumentNullException.ThrowIfNull(liveData);
        var root = (JsonObject)liveData.DeepClone();
        var active = root["activePlayer"] as JsonObject;

        if (root["allPlayers"] is JsonArray players)
        {
            // 이름을 지우기 전에 본인 항목을 먼저 찾는다.
            var me = FindMe(players, active);
            foreach (var node in players)
            {
                if (node is not JsonObject player)
                {
                    continue;
                }
                player["isMe"] = ReferenceEquals(player, me);
                RemoveFields(player, PlayerNameFields);
            }
        }

        if (active is not null)
        {
            RemoveFields(active, PlayerNameFields);
        }

        if (root["events"] is JsonObject events && events["Events"] is JsonArray list)
        {
            foreach (var node in list)
            {
                if (node is JsonObject gameEvent)
                {
                    RemoveFields(gameEvent, EventNameFields);
                }
            }
        }

        return root;
    }

    private static JsonObject? FindMe(JsonArray players, JsonObject? active)
    {
        if (active is null)
        {
            return null;
        }
        // riotId가 있으면 riotId로, 없으면 summonerName으로 비교한다.
        var activeKey = Text(active, "riotId") ?? Text(active, "summonerName");
        if (activeKey is not null)
        {
            foreach (var node in players)
            {
                if (node is JsonObject player && (Text(player, "riotId") ?? Text(player, "summonerName")) == activeKey)
                {
                    return player;
                }
            }
        }
        // 한쪽에만 riotId가 있는 경우를 위한 보조 비교
        var activeName = Text(active, "summonerName");
        if (activeName is not null)
        {
            foreach (var node in players)
            {
                if (node is JsonObject player && Text(player, "summonerName") == activeName)
                {
                    return player;
                }
            }
        }
        return null;
    }

    private static string? Text(JsonObject obj, string property)
    {
        if (obj[property] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0)
        {
            return text;
        }
        return null;
    }

    private static void RemoveFields(JsonObject obj, string[] fields)
    {
        foreach (var field in fields)
        {
            obj.Remove(field);
        }
    }
}

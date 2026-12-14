namespace OrangeCoach.Core.Chat;

/// <summary>server가 받는 질문 조건. 보내기 전에 같은 기준으로 확인한다.</summary>
public static class ChatRules
{
    public const int MaxQuestionLength = 2000;

    /// <summary>앞뒤 공백을 없애고 줄바꿈을 "\n"으로 맞춘다. 비어 있거나 너무 길면 false를 돌려준다.</summary>
    public static bool TryNormalizeQuestion(string? input, out string question, out string error)
    {
        question = NormalizeText(input);
        error = "";
        if (question.Length == 0)
        {
            error = "질문을 입력해 주세요.";
            return false;
        }
        if (question.Length > MaxQuestionLength)
        {
            error = $"질문은 {MaxQuestionLength}자까지 보낼 수 있습니다. 지금은 {question.Length}자입니다.";
            return false;
        }
        return true;
    }

    /// <summary>Windows TextBox의 "\r\n"을 "\n"으로 바꾸고 앞뒤 공백을 없앤다.</summary>
    public static string NormalizeText(string? input) =>
        (input ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
}

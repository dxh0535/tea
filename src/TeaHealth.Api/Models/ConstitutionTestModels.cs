namespace TeaHealth.Api.Models;

public sealed class ConstitutionTypeText
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string OneSentence { get; set; } = "";
    public List<string> Keywords { get; set; } = [];
    public List<string> PossibleReasons { get; set; } = [];
    public string AdjustDirection { get; set; } = "";
    public string DietAdvice { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed class ConstitutionQuestionOption
{
    public string OptionKey { get; set; } = "";
    public string OptionText { get; set; } = "";
    public Dictionary<string, int> ScoreMap { get; set; } = [];
}

public sealed class ConstitutionBaseQuestion
{
    public string Id { get; set; } = "";
    public string StepCode { get; set; } = "";
    public string StepName { get; set; } = "";
    public string QuestionText { get; set; } = "";
    public int SortOrder { get; set; }
    public List<ConstitutionQuestionOption> Options { get; set; } = [];
}

public sealed class ConstitutionConfirmQuestion
{
    public string Id { get; set; } = "";
    public string QuestionText { get; set; } = "";
    public Dictionary<string, int> YesScoreMap { get; set; } = [];
    public Dictionary<string, int> NoScoreMap { get; set; } = [];
}

public sealed class ConstitutionConfirmGroup
{
    public string ConstitutionCode { get; set; } = "";
    public string ConstitutionName { get; set; } = "";
    public List<ConstitutionConfirmQuestion> Questions { get; set; } = [];
}

public sealed class ConstitutionStepInfo
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int StepNumber { get; set; }
    public int QuestionCount { get; set; }
}

public sealed class ConstitutionTestAnswerRequest
{
    public string QuestionId { get; set; } = "";
    public string OptionKey { get; set; } = "";
    public bool? AnswerYes { get; set; }
}

public sealed class ConstitutionBaseSubmitRequest
{
    public string? MemberId { get; set; }
    public List<ConstitutionTestAnswerRequest> Answers { get; set; } = [];
}

public sealed class ConstitutionFinalSubmitRequest
{
    public string? MemberId { get; set; }
    public List<ConstitutionTestAnswerRequest> BaseAnswers { get; set; } = [];
    public List<ConstitutionTestAnswerRequest> ConfirmAnswers { get; set; } = [];
}

public sealed class ConstitutionStoredAnswer
{
    public string QuestionId { get; set; } = "";
    public string QuestionType { get; set; } = "";
    public string OptionKey { get; set; } = "";
    public Dictionary<string, int> ScoreMap { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}

public sealed class ConstitutionTestRecord
{
    public string Id { get; set; } = "";
    public string MemberId { get; set; } = "";
    public Dictionary<string, int> TotalScoreMap { get; set; } = [];
    public Dictionary<string, int> BaseScoreMap { get; set; } = [];
    public Dictionary<string, int> ConfirmScoreMap { get; set; } = [];
    public string MainConstitutionCode { get; set; } = "";
    public string MainConstitutionName { get; set; } = "";
    public List<string> MixedConstitutionCodes { get; set; } = [];
    public List<string> TendencyConstitutionCodes { get; set; } = [];
    public string ConfidenceLevel { get; set; } = "";
    public string ConfidenceText { get; set; } = "";
    public bool RepeatedWithin30Days { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<ConstitutionStoredAnswer> Answers { get; set; } = [];
}

public sealed record ConstitutionResultItem(string Code, string Name, int Score, ConstitutionTypeText? ResultText);

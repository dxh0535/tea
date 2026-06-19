using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using TeaHealth.Api.Models;

namespace TeaHealth.Api.Services;

public sealed class ConstitutionTestService
{
    private static readonly string[] ConstitutionCodes = ["PH", "QX", "YX", "YIN", "TS", "SR", "XY", "QY", "TB"];
    private static readonly string[] BiasedCodes = ["QX", "YX", "YIN", "TS", "SR", "XY", "QY", "TB"];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;

    public ConstitutionTestService(IConfiguration configuration)
    {
        _connectionString =
            configuration["Database:SqlServer:ConnectionString"]
            ?? configuration.GetConnectionString("TeaHealth")
            ?? throw new InvalidOperationException("Database:SqlServer:ConnectionString 未配置。");
    }

    public object GetConfig()
        => new
        {
            Steps = GetSteps(),
            IntroNotices = new[]
            {
                "请根据你近一年大多数时间的真实状态作答，不要只看最近几天。",
                "如果你近期感冒、熬夜、饮酒、服药、经期、孕期、产后、手术恢复期，可能会影响测试结果。",
                "本测试用于健康管理参考，不作为疾病诊断。"
            },
            EstimateMinutes = 2,
            MaxQuestionCount = 22,
            ConstitutionTypes = Types,
            BaseQuestions = BaseQuestions
        };

    public object SubmitBase(ConstitutionBaseSubmitRequest request)
    {
        var baseResult = ScoreBaseAnswers(request.Answers, requireComplete: true);
        var confirmCodes = DetermineConfirmCodes(baseResult.ScoreMap);
        return new
        {
            BaseScoreMap = baseResult.ScoreMap,
            NeedConfirm = confirmCodes.Count > 0,
            ConfirmConstitutionCodes = confirmCodes,
            ConfirmQuestions = GetConfirmQuestions(confirmCodes)
        };
    }

    public async Task<object> SubmitFinalAsync(string memberId, ConstitutionFinalSubmitRequest request)
    {
        var baseResult = ScoreBaseAnswers(request.BaseAnswers, requireComplete: true);
        var confirmCodes = DetermineConfirmCodes(baseResult.ScoreMap);
        var confirmResult = ScoreConfirmAnswers(confirmCodes, request.ConfirmAnswers, requireComplete: true);
        var totalScore = NewScoreMap();
        AddScores(totalScore, baseResult.ScoreMap);
        AddScores(totalScore, confirmResult.ScoreMap);

        var judgement = BuildJudgement(totalScore);
        var now = DateTime.UtcNow;
        var repeated = await HasRecentRecordAsync(memberId, now.AddDays(-30));

        var record = new ConstitutionTestRecord
        {
            Id = $"constitution-test-{now:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..54],
            MemberId = memberId,
            TotalScoreMap = totalScore,
            BaseScoreMap = baseResult.ScoreMap,
            ConfirmScoreMap = confirmResult.ScoreMap,
            MainConstitutionCode = judgement.Main.Code,
            MainConstitutionName = judgement.Main.Name,
            MixedConstitutionCodes = judgement.Mixed.Select(item => item.Code).ToList(),
            TendencyConstitutionCodes = judgement.Tendency.Select(item => item.Code).ToList(),
            ConfidenceLevel = judgement.ConfidenceLevel,
            ConfidenceText = judgement.ConfidenceText,
            RepeatedWithin30Days = repeated,
            CreatedAt = now,
            Answers = [.. baseResult.Answers, .. confirmResult.Answers]
        };

        await InsertRecordAsync(record);

        return BuildFinalResponse(record, judgement);
    }

    public async Task<object> GetRecordsAsync(string memberId)
    {
        var records = await QueryRecordsAsync(memberId);
        var items = records.Select(MapRecordSummary).ToList();

        return new { Items = items, TotalCount = items.Count };
    }

    public async Task<object> GetCurrentAsync(string memberId)
    {
        var records = await QueryRecordsAsync(memberId);
        var latest = records.FirstOrDefault();
        return new
        {
            Current = latest is null ? null : MapRecordSummary(latest),
            TotalCount = records.Count
        };
    }

    public async Task<object> GetRecordDetailAsync(string memberId, string recordId)
    {
        var record = await QueryRecordAsync(memberId, recordId);

        if (record is null)
        {
            throw new KeyNotFoundException("未找到该体质测试记录。");
        }

        var judgement = BuildJudgement(record.TotalScoreMap);
        return BuildFinalResponse(record, judgement);
    }

    private static object BuildFinalResponse(ConstitutionTestRecord record, ConstitutionJudgement judgement)
        => new
        {
            RecordId = record.Id,
            TotalScoreMap = record.TotalScoreMap,
            BaseScoreMap = record.BaseScoreMap,
            ConfirmScoreMap = record.ConfirmScoreMap,
            MainConstitution = judgement.Main,
            MixedConstitutions = judgement.Mixed,
            TendencyConstitutions = judgement.Tendency,
            LightTendencyConstitutions = judgement.LightTendency,
            ConfidenceLevel = judgement.ConfidenceLevel,
            ConfidenceText = judgement.ConfidenceText,
            ResultTexts = Types.ToDictionary(item => item.Code, item => item),
            RepeatedWithin30Days = record.RepeatedWithin30Days,
            CreatedAt = record.CreatedAt,
            Disclaimer = Disclaimer
        };

    private static object MapRecordSummary(ConstitutionTestRecord record)
    {
        var mainText = GetTypeText(record.MainConstitutionCode);
        return new
        {
            record.Id,
            record.MainConstitutionCode,
            MainConstitutionName = record.MainConstitutionName,
            MainOneSentence = mainText?.OneSentence ?? "",
            record.MixedConstitutionCodes,
            MixedConstitutions = CodesToResultItems(record.MixedConstitutionCodes, record.TotalScoreMap),
            record.TendencyConstitutionCodes,
            TendencyConstitutions = CodesToResultItems(record.TendencyConstitutionCodes, record.TotalScoreMap),
            record.ConfidenceLevel,
            record.ConfidenceText,
            record.RepeatedWithin30Days,
            record.CreatedAt
        };
    }

    private static List<ConstitutionResultItem> CodesToResultItems(List<string> codes, Dictionary<string, int> scoreMap)
        => codes
            .Select(code => new ConstitutionResultItem(code, GetTypeText(code)?.Name ?? code, scoreMap.GetValueOrDefault(code), GetTypeText(code)))
            .ToList();

    private static ConstitutionBaseScoreResult ScoreBaseAnswers(List<ConstitutionTestAnswerRequest> answers, bool requireComplete)
    {
        var lookup = answers
            .Where(item => !string.IsNullOrWhiteSpace(item.QuestionId))
            .GroupBy(item => item.QuestionId.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

        if (requireComplete && lookup.Count < BaseQuestions.Count)
        {
            throw new InvalidOperationException("请完成全部基础题后再提交。");
        }

        var scoreMap = NewScoreMap();
        var storedAnswers = new List<ConstitutionStoredAnswer>();
        var now = DateTime.UtcNow;
        foreach (var question in BaseQuestions)
        {
            if (!lookup.TryGetValue(question.Id, out var answer))
            {
                if (requireComplete) throw new InvalidOperationException("请完成全部基础题后再提交。");
                continue;
            }

            var option = question.Options.FirstOrDefault(item => string.Equals(item.OptionKey, answer.OptionKey, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"题目 {question.Id} 的选项无效。");

            AddScores(scoreMap, option.ScoreMap);
            storedAnswers.Add(new ConstitutionStoredAnswer
            {
                QuestionId = question.Id,
                QuestionType = "BASE",
                OptionKey = option.OptionKey,
                ScoreMap = new(option.ScoreMap),
                CreatedAt = now
            });
        }

        return new(scoreMap, storedAnswers);
    }

    private static ConstitutionBaseScoreResult ScoreConfirmAnswers(List<string> confirmCodes, List<ConstitutionTestAnswerRequest> answers, bool requireComplete)
    {
        var requiredQuestions = GetConfirmQuestions(confirmCodes).SelectMany(item => item.Questions).ToList();
        var lookup = answers
            .Where(item => !string.IsNullOrWhiteSpace(item.QuestionId))
            .GroupBy(item => item.QuestionId.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

        if (requireComplete && lookup.Count < requiredQuestions.Count)
        {
            throw new InvalidOperationException("请完成精准确认题后再生成结果。");
        }

        var scoreMap = NewScoreMap();
        var storedAnswers = new List<ConstitutionStoredAnswer>();
        var now = DateTime.UtcNow;
        foreach (var question in requiredQuestions)
        {
            if (!lookup.TryGetValue(question.Id, out var answer))
            {
                if (requireComplete) throw new InvalidOperationException("请完成精准确认题后再生成结果。");
                continue;
            }

            var isYes = answer.AnswerYes ?? string.Equals(answer.OptionKey, "YES", StringComparison.OrdinalIgnoreCase) || answer.OptionKey == "是";
            var applied = isYes ? question.YesScoreMap : question.NoScoreMap;
            AddScores(scoreMap, applied);
            storedAnswers.Add(new ConstitutionStoredAnswer
            {
                QuestionId = question.Id,
                QuestionType = "CONFIRM",
                OptionKey = isYes ? "YES" : "NO",
                ScoreMap = new(applied),
                CreatedAt = now
            });
        }

        return new(scoreMap, storedAnswers);
    }

    private static List<string> DetermineConfirmCodes(Dictionary<string, int> baseScore)
    {
        var biased = BiasedCodes
            .Select(code => new ConstitutionRank(code, baseScore.GetValueOrDefault(code), GetSortOrder(code)))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.SortOrder)
            .ToList();

        var eligible = biased.Where(item => item.Score >= 5).Take(2).Select(item => item.Code).ToList();
        var phScore = baseScore.GetValueOrDefault("PH");
        var highestBiased = biased.FirstOrDefault()?.Score ?? 0;
        if (eligible.Count == 0)
        {
            return ["PH"];
        }

        if (phScore >= highestBiased && biased.All(item => item.Score < 8))
        {
            return ["PH"];
        }

        return eligible;
    }

    private static ConstitutionJudgement BuildJudgement(Dictionary<string, int> totalScore)
    {
        var biased = BiasedCodes
            .Select(code => new ConstitutionResultItem(code, GetTypeText(code)?.Name ?? code, totalScore.GetValueOrDefault(code), GetTypeText(code)))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => GetSortOrder(item.Code))
            .ToList();
        var phScore = totalScore.GetValueOrDefault("PH");
        var top = biased.First();
        var second = biased.Skip(1).FirstOrDefault();
        var diff = top.Score - (second?.Score ?? 0);
        var confidence = BuildConfidence(diff);
        var biasEightToEleven = biased.Where(item => item.Score is >= 8 and <= 11).Take(2).ToList();
        var light = biased.Where(item => item.Score is >= 5 and <= 7).Take(2).ToList();

        if (phScore >= 8 && biased.All(item => item.Score < 8) && top.Score < 12)
        {
            var ph = GetTypeText("PH")!;
            return new(
                new ConstitutionResultItem("PH", ph.Name, phScore, ph),
                [],
                [],
                light,
                confidence.Level,
                confidence.Text);
        }

        if (phScore >= 8 && top.Score < 12 && biasEightToEleven.Count > 0)
        {
            return new(
                new ConstitutionResultItem("BASIC_PH", "基本平和", phScore, GetTypeText("PH")),
                [],
                biasEightToEleven,
                light,
                confidence.Level,
                confidence.Text);
        }

        if (top.Score >= 12)
        {
            var mixed = biased.Where(item => item.Code != top.Code && item.Score >= 8).Take(2).ToList();
            return new(top, mixed, light, light, confidence.Level, confidence.Text);
        }

        if (biasEightToEleven.Count > 0)
        {
            return new(
                new ConstitutionResultItem("UNSET", "暂未形成明显单一体质", top.Score, null),
                [],
                biasEightToEleven,
                light,
                confidence.Level,
                confidence.Text);
        }

        var phText = GetTypeText("PH")!;
        return new(
            new ConstitutionResultItem("PH", phText.Name, phScore, phText),
            [],
            [],
            light,
            confidence.Level,
            confidence.Text);
    }

    private async Task<bool> HasRecentRecordAsync(string memberId, DateTime sinceUtc)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (1) 1
            FROM dbo.ConstitutionTestRecords
            WHERE MemberId = @MemberId AND CreatedAt >= @SinceUtc
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        command.Parameters.Add(Parameter("@SinceUtc", sinceUtc, SqlDbType.DateTime2));

        var value = await command.ExecuteScalarAsync();
        return value is not null && value != DBNull.Value;
    }

    private async Task InsertRecordAsync(ConstitutionTestRecord record)
    {
        await using var connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.ConstitutionTestRecords (
                    Id,
                    MemberId,
                    TotalScoreJson,
                    BaseScoreJson,
                    ConfirmScoreJson,
                    MainConstitutionCode,
                    MainConstitutionName,
                    MixedConstitutionCodesJson,
                    TendencyConstitutionCodesJson,
                    ConfidenceLevel,
                    ConfidenceText,
                    RepeatedWithin30Days,
                    CreatedAt
                )
                VALUES (
                    @Id,
                    @MemberId,
                    @TotalScoreJson,
                    @BaseScoreJson,
                    @ConfirmScoreJson,
                    @MainConstitutionCode,
                    @MainConstitutionName,
                    @MixedConstitutionCodesJson,
                    @TendencyConstitutionCodesJson,
                    @ConfidenceLevel,
                    @ConfidenceText,
                    @RepeatedWithin30Days,
                    @CreatedAt
                )
                """,
                [
                    Parameter("@Id", record.Id),
                    Parameter("@MemberId", record.MemberId),
                    Parameter("@TotalScoreJson", ToJson(record.TotalScoreMap)),
                    Parameter("@BaseScoreJson", ToJson(record.BaseScoreMap)),
                    Parameter("@ConfirmScoreJson", ToJson(record.ConfirmScoreMap)),
                    Parameter("@MainConstitutionCode", record.MainConstitutionCode),
                    Parameter("@MainConstitutionName", record.MainConstitutionName),
                    Parameter("@MixedConstitutionCodesJson", ToJson(record.MixedConstitutionCodes)),
                    Parameter("@TendencyConstitutionCodesJson", ToJson(record.TendencyConstitutionCodes)),
                    Parameter("@ConfidenceLevel", record.ConfidenceLevel),
                    Parameter("@ConfidenceText", record.ConfidenceText),
                    Parameter("@RepeatedWithin30Days", record.RepeatedWithin30Days, SqlDbType.Bit),
                    Parameter("@CreatedAt", record.CreatedAt, SqlDbType.DateTime2)
                ]);

            foreach (var answer in record.Answers)
            {
                await ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.ConstitutionTestAnswers (
                        Id,
                        TestRecordId,
                        QuestionId,
                        QuestionType,
                        OptionKey,
                        ScoreMapJson,
                        CreatedAt
                    )
                    VALUES (
                        @Id,
                        @TestRecordId,
                        @QuestionId,
                        @QuestionType,
                        @OptionKey,
                        @ScoreMapJson,
                        @CreatedAt
                    )
                    """,
                    [
                        Parameter("@Id", $"constitution-answer-{Guid.NewGuid():N}"),
                        Parameter("@TestRecordId", record.Id),
                        Parameter("@QuestionId", answer.QuestionId),
                        Parameter("@QuestionType", answer.QuestionType),
                        Parameter("@OptionKey", answer.OptionKey),
                        Parameter("@ScoreMapJson", ToJson(answer.ScoreMap)),
                        Parameter("@CreatedAt", answer.CreatedAt, SqlDbType.DateTime2)
                    ]);
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task<List<ConstitutionTestRecord>> QueryRecordsAsync(string memberId)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id,
                   MemberId,
                   TotalScoreJson,
                   BaseScoreJson,
                   ConfirmScoreJson,
                   MainConstitutionCode,
                   MainConstitutionName,
                   MixedConstitutionCodesJson,
                   TendencyConstitutionCodesJson,
                   ConfidenceLevel,
                   ConfidenceText,
                   RepeatedWithin30Days,
                   CreatedAt
            FROM dbo.ConstitutionTestRecords
            WHERE MemberId = @MemberId
            ORDER BY CreatedAt DESC, Id DESC
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));

        var records = new List<ConstitutionTestRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            records.Add(MapRecord(reader));
        }

        return records;
    }

    private async Task<ConstitutionTestRecord?> QueryRecordAsync(string memberId, string recordId)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id,
                   MemberId,
                   TotalScoreJson,
                   BaseScoreJson,
                   ConfirmScoreJson,
                   MainConstitutionCode,
                   MainConstitutionName,
                   MixedConstitutionCodesJson,
                   TendencyConstitutionCodesJson,
                   ConfidenceLevel,
                   ConfidenceText,
                   RepeatedWithin30Days,
                   CreatedAt
            FROM dbo.ConstitutionTestRecords
            WHERE MemberId = @MemberId AND Id = @Id
            """;
        command.Parameters.Add(Parameter("@MemberId", memberId));
        command.Parameters.Add(Parameter("@Id", recordId));

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapRecord(reader) : null;
    }

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        var builder = new SqlConnectionStringBuilder(_connectionString)
        {
            TrustServerCertificate = true
        };
        var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql, IReadOnlyCollection<SqlParameter> parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static ConstitutionTestRecord MapRecord(SqlDataReader reader)
        => new()
        {
            Id = ReadString(reader, "Id"),
            MemberId = ReadString(reader, "MemberId"),
            TotalScoreMap = FromJson<Dictionary<string, int>>(ReadString(reader, "TotalScoreJson")) ?? NewScoreMap(),
            BaseScoreMap = FromJson<Dictionary<string, int>>(ReadString(reader, "BaseScoreJson")) ?? NewScoreMap(),
            ConfirmScoreMap = FromJson<Dictionary<string, int>>(ReadString(reader, "ConfirmScoreJson")) ?? NewScoreMap(),
            MainConstitutionCode = ReadString(reader, "MainConstitutionCode"),
            MainConstitutionName = ReadString(reader, "MainConstitutionName"),
            MixedConstitutionCodes = FromJson<List<string>>(ReadString(reader, "MixedConstitutionCodesJson")) ?? [],
            TendencyConstitutionCodes = FromJson<List<string>>(ReadString(reader, "TendencyConstitutionCodesJson")) ?? [],
            ConfidenceLevel = ReadString(reader, "ConfidenceLevel"),
            ConfidenceText = ReadString(reader, "ConfidenceText"),
            RepeatedWithin30Days = ReadBool(reader, "RepeatedWithin30Days"),
            CreatedAt = ReadDateTime(reader, "CreatedAt")
        };

    private static string ToJson<T>(T value)
        => JsonSerializer.Serialize(value, JsonOptions);

    private static T? FromJson<T>(string json)
        => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, JsonOptions);

    private static string ReadString(SqlDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);
    }

    private static bool ReadBool(SqlDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        return !reader.IsDBNull(ordinal) && reader.GetBoolean(ordinal);
    }

    private static DateTime ReadDateTime(SqlDataReader reader, string name)
    {
        var ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? DateTime.UtcNow : reader.GetDateTime(ordinal);
    }

    private static SqlParameter Parameter(string name, object? value, SqlDbType? type = null)
    {
        var parameter = new SqlParameter(name, value ?? DBNull.Value);
        if (type.HasValue) parameter.SqlDbType = type.Value;
        return parameter;
    }

    private static Dictionary<string, int> NewScoreMap()
        => ConstitutionCodes.ToDictionary(code => code, _ => 0);

    private static void AddScores(Dictionary<string, int> target, IReadOnlyDictionary<string, int> source)
    {
        foreach (var (code, score) in source)
        {
            if (!target.ContainsKey(code)) target[code] = 0;
            target[code] += score;
        }
    }

    private static List<ConstitutionStepInfo> GetSteps()
        => BaseQuestions
            .GroupBy(item => new { item.StepCode, item.StepName })
            .Select((group, index) => new ConstitutionStepInfo
            {
                Code = group.Key.StepCode,
                Name = group.Key.StepName,
                StepNumber = index + 1,
                QuestionCount = group.Count()
            })
            .ToList();

    private static List<ConstitutionConfirmGroup> GetConfirmQuestions(List<string> codes)
        => codes
            .Select(code => ConfirmGroups.FirstOrDefault(item => string.Equals(item.ConstitutionCode, code, StringComparison.OrdinalIgnoreCase)))
            .Where(item => item is not null)
            .Select(item => item!)
            .ToList();

    private static ConstitutionTypeText? GetTypeText(string code)
        => Types.FirstOrDefault(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));

    private static int GetSortOrder(string code)
        => GetTypeText(code)?.SortOrder ?? 99;

    private static (string Level, string Text) BuildConfidence(int diff)
        => diff >= 5
            ? ("高", "你的主体质特征比较明显。")
            : diff >= 3
                ? ("中", "你的主体质较明显，但存在兼夹体质，需要一起参考。")
                : ("兼夹明显", "你的体质不是单一类型，多个体质特征接近，建议结合舌象、面色、睡眠、大便进一步确认。");

    private const string Disclaimer = "本测试结果仅用于健康管理、食养方案推荐和生活方式参考，不作为疾病诊断、治疗或用药依据。如有明显不适、慢性病、孕期、儿童、老人或正在服药，请咨询专业医生或中医师。";

    private static readonly List<ConstitutionTypeText> Types =
    [
        new() { Code = "PH", Name = "平和质", OneSentence = "身体整体比较均衡，精力、睡眠、胃口和适应力较好。", Keywords = ["精力稳定", "睡眠较好", "胃口正常", "情绪稳定", "恢复力好"], PossibleReasons = ["作息相对规律", "饮食较均衡", "运动和情绪管理较好", "身体调节能力较稳定"], AdjustDirection = "继续保持规律作息、均衡饮食、适度运动，避免长期熬夜和过度消耗。", DietAdvice = "饮食保持多样化，少油少糖，不过度进补。可选择日常养生茶饮或四季养生方案。", SortOrder = 1 },
        new() { Code = "QX", Name = "气虚质", OneSentence = "身体能量不足，容易累、气短、出虚汗、恢复慢。", Keywords = ["容易疲劳", "气短", "虚汗", "声音低", "容易感冒"], PossibleReasons = ["长期劳累", "久病体虚", "脾胃吸收弱", "运动不足", "作息不规律"], AdjustDirection = "以补气健脾、提高体力、改善恢复力为主。", DietAdvice = "可关注山药、黄芪、党参、红枣、茯苓、莲子等健脾益气类食养方向。少吃生冷寒凉。", SortOrder = 2 },
        new() { Code = "YX", Name = "阳虚质", OneSentence = "身体热量不足，容易怕冷、手脚凉、喜欢热饮热食。", Keywords = ["怕冷", "手脚凉", "喜欢热饮", "腹部发凉", "吃凉腹泻"], PossibleReasons = ["久居寒凉环境", "长期吃冷饮", "过度熬夜", "体力消耗大", "脾肾阳气不足"], AdjustDirection = "以温阳散寒、护脾胃、减少寒凉刺激为主。", DietAdvice = "少吃冷饮、生冷瓜果、冰品。可关注生姜、桂圆、红枣、山药、羊肉汤类温养方向。", SortOrder = 3 },
        new() { Code = "YIN", Name = "阴虚质", OneSentence = "身体滋润不足，容易口干、手脚心热、烦躁、睡眠浅。", Keywords = ["口干咽干", "五心烦热", "盗汗", "便秘", "睡眠浅"], PossibleReasons = ["长期熬夜", "压力大", "辛辣烧烤过多", "过度消耗", "饮水和休息不足"], AdjustDirection = "以滋阴润燥、降虚热、改善睡眠为主。", DietAdvice = "少吃辛辣烧烤、酒、熬夜火锅。可关注百合、麦冬、玉竹、银耳、梨、桑葚等滋润方向。", SortOrder = 4 },
        new() { Code = "TS", Name = "痰湿质", OneSentence = "身体代谢偏慢，容易胖、困、沉重、痰多、饭后犯困。", Keywords = ["腹部肥胖", "身体沉重", "痰多", "饭后犯困", "口黏"], PossibleReasons = ["甜食油腻多", "运动少", "脾胃运化弱", "久坐", "饮食不规律"], AdjustDirection = "以健脾化湿、减轻身体沉重感、改善代谢为主。", DietAdvice = "少吃甜食、奶茶、油炸、肥肉、夜宵。可关注薏米、赤小豆、茯苓、陈皮、山药等化湿健脾方向。", SortOrder = 5 },
        new() { Code = "SR", Name = "湿热质", OneSentence = "身体湿和热偏重，容易油、痘、口苦、口臭、大便黏。", Keywords = ["脸油", "长痘", "口苦口臭", "尿黄", "大便黏腻"], PossibleReasons = ["辛辣油炸多", "饮酒", "熬夜", "压力大", "甜腻饮食多"], AdjustDirection = "以清湿热、减油腻、改善口气和皮肤状态为主。", DietAdvice = "少吃烧烤、火锅、油炸、酒、甜饮。可关注绿豆、薏米、赤小豆、荷叶、菊花、蒲公英等清利方向。", SortOrder = 6 },
        new() { Code = "XY", Name = "血瘀质", OneSentence = "气血运行不畅，容易暗沉、长斑、固定疼痛、循环差。", Keywords = ["面色暗", "唇色暗", "黑眼圈", "固定刺痛", "容易青紫"], PossibleReasons = ["久坐少动", "长期压力", "寒冷刺激", "睡眠不足", "气机不畅"], AdjustDirection = "以活血通络、改善循环、减少久坐和寒凉为主。", DietAdvice = "少久坐，注意保暖。可关注山楂、玫瑰、当归、桃仁、黑豆、红花类活血食养方向。特殊人群需谨慎。", SortOrder = 7 },
        new() { Code = "QY", Name = "气郁质", OneSentence = "情绪气机不畅，容易焦虑、压抑、胸闷、叹气、睡不好。", Keywords = ["焦虑", "压抑", "胸闷", "叹气", "睡眠受情绪影响"], PossibleReasons = ["长期压力", "情绪压抑", "缺少运动", "睡眠不足", "思虑过多"], AdjustDirection = "以疏肝理气、放松情绪、改善睡眠和压力管理为主。", DietAdvice = "少熬夜、少咖啡酒精刺激。可关注玫瑰、佛手、陈皮、合欢花、酸枣仁等舒缓方向。", SortOrder = 8 },
        new() { Code = "TB", Name = "特禀质", OneSentence = "身体比较敏感，容易过敏、鼻炎、咳喘、皮肤反应。", Keywords = ["鼻炎", "喷嚏", "皮肤过敏", "荨麻疹", "换季敏感"], PossibleReasons = ["先天禀赋敏感", "过敏源刺激", "免疫反应偏敏感", "环境变化", "饮食刺激"], AdjustDirection = "以减少过敏源接触、增强稳定性、调护肺脾为主。", DietAdvice = "记录过敏食物和环境，少吃明确诱发过敏的食物。可关注玉屏风、山药、百合、黄芪、防风等调护方向，具体需结合个体情况。", SortOrder = 9 }
    ];

    private static readonly List<ConstitutionConfirmGroup> ConfirmGroups =
    [
        Confirm("PH", "平和质", ("C_PH_01", "你大多数时间精力、睡眠、胃口、大小便都比较正常吗？", "PH"), ("C_PH_02", "你很少长期出现怕冷、上火、痰多、过敏、焦虑等问题吗？", "PH")),
        Confirm("QX", "气虚质", ("C_QX_01", "你是否经常容易累，说话没劲，懒得动？", "QX"), ("C_QX_02", "你是否稍微活动就出汗，容易感冒或恢复慢？", "QX")),
        Confirm("YX", "阳虚质", ("C_YX_01", "你是否长期怕冷、手脚凉、喜欢热饮热食？", "YX"), ("C_YX_02", "你是否吃凉后容易腹泻、腹部发凉？", "YX")),
        Confirm("YIN", "阴虚质", ("C_YIN_01", "你是否经常口干咽干、手心脚心发热？", "YIN"), ("C_YIN_02", "你是否容易盗汗、便秘、心烦、睡眠浅？", "YIN")),
        Confirm("TS", "痰湿质", ("C_TS_01", "你是否腹部容易胖、身体沉重、饭后犯困？", "TS"), ("C_TS_02", "你是否痰多、口黏、头脸出油、懒动？", "TS")),
        Confirm("SR", "湿热质", ("C_SR_01", "你是否脸油、长痘、口苦、口臭明显？", "SR"), ("C_SR_02", "你是否大便黏腻、小便黄、身体有黏热感？", "SR")),
        Confirm("XY", "血瘀质", ("C_XY_01", "你是否面色暗、唇色暗、黑眼圈或色斑明显？", "XY"), ("C_XY_02", "你是否有固定刺痛、容易青紫、循环差？", "XY")),
        Confirm("QY", "气郁质", ("C_QY_01", "你是否经常焦虑、压抑、想太多？", "QY"), ("C_QY_02", "你是否经常胸闷、叹气，睡眠受情绪影响？", "QY")),
        Confirm("TB", "特禀质", ("C_TB_01", "你是否有鼻炎、哮喘、荨麻疹、皮肤过敏等情况？", "TB"), ("C_TB_02", "你是否对花粉、尘螨、食物、药物或换季特别敏感？", "TB"))
    ];

    private static ConstitutionConfirmGroup Confirm(string code, string name, params (string Id, string Text, string ScoreCode)[] questions)
        => new()
        {
            ConstitutionCode = code,
            ConstitutionName = name,
            Questions = questions.Select(item => new ConstitutionConfirmQuestion
            {
                Id = item.Id,
                QuestionText = item.Text,
                YesScoreMap = new() { [item.ScoreCode] = 2 },
                NoScoreMap = []
            }).ToList()
        };

    private static readonly List<ConstitutionBaseQuestion> BaseQuestions =
    [
        Base("B001", "BODY_METABOLISM", "体型与代谢", "你的体型更接近哪一种？", 1, [Opt("A", "体型匀称，不胖不瘦，精神状态也比较稳定", ("PH", 2)), Opt("B", "偏瘦，容易口干、皮肤干，或容易上火", ("YIN", 3)), Opt("C", "偏胖，尤其肚子容易胖，身体容易沉重", ("TS", 3)), Opt("D", "不一定胖，但脸油、爱长痘、口气重", ("SR", 3)), Opt("E", "看起来不胖，但容易累、没力气、懒得动", ("QX", 3))]),
        Base("B002", "BODY_METABOLISM", "体型与代谢", "你饭后的状态更像哪一种？", 2, [Opt("A", "饭后基本正常，不胀、不困、不反酸", ("PH", 2)), Opt("B", "饭后容易困，身体沉重，想躺着", ("TS", 3)), Opt("C", "吃一点就胀，消化慢，胃口不稳定", ("QX", 3)), Opt("D", "吃辣、油腻、烧烤后容易上火、长痘、口臭", ("SR", 3)), Opt("E", "饭后容易口干、胃里发热，或想喝水", ("YIN", 2))]),
        Base("B003", "BODY_METABOLISM", "体型与代谢", "你平时身体沉重感明显吗？", 3, [Opt("A", "很少，身体比较轻松", ("PH", 2)), Opt("B", "经常困重、懒动、头脑昏沉", ("TS", 3)), Opt("C", "一累就沉重，休息后能缓解", ("QX", 2)), Opt("D", "又沉又热，身体黏腻不清爽", ("SR", 3)), Opt("E", "没有明显沉重感，但容易烦热、口干", ("YIN", 2))]),
        Base("B004", "COLD_HEAT", "冷热感受", "你更怕冷还是怕热？", 4, [Opt("A", "冷热适应都还可以", ("PH", 2)), Opt("B", "明显怕冷，手脚凉，穿得比别人多", ("YX", 3)), Opt("C", "明显怕热，容易烦躁、口干", ("YIN", 3)), Opt("D", "怕热，同时身体黏腻、脸油、口苦", ("SR", 3)), Opt("E", "情绪紧张或压力大时，忽冷忽热", ("QY", 2))]),
        Base("B005", "COLD_HEAT", "冷热感受", "你平时喝水偏好更像哪一种？", 5, [Opt("A", "冷热都可以，没有特别偏好", ("PH", 2)), Opt("B", "喜欢热水，喝冷的容易不舒服", ("YX", 3)), Opt("C", "经常口干、咽干，想喝水", ("YIN", 3)), Opt("D", "口苦、口黏，喝水也不清爽", ("SR", 3)), Opt("E", "不太口渴，但口里黏、痰多", ("TS", 2))]),
        Base("B006", "COLD_HEAT", "冷热感受", "你的手脚状态更像哪种？", 6, [Opt("A", "手脚温度基本正常", ("PH", 2)), Opt("B", "手脚经常冰凉，尤其冬天明显", ("YX", 3)), Opt("C", "手心脚心容易发热", ("YIN", 3)), Opt("D", "手脚容易麻、循环差，或颜色偏暗", ("XY", 3)), Opt("E", "紧张时手脚发凉或出汗", ("QY", 2))]),
        Base("B007", "ENERGY_SWEAT", "精力与出汗", "你的精力状态更像哪种？", 7, [Opt("A", "精力比较稳定，白天不容易疲劳", ("PH", 2)), Opt("B", "容易累，稍微活动就累", ("QX", 3)), Opt("C", "早上起床也没精神，同时怕冷", ("YX", 3)), Opt("D", "白天困重，饭后更困", ("TS", 3)), Opt("E", "精神紧绷，容易焦虑、内耗", ("QY", 3))]),
        Base("B008", "ENERGY_SWEAT", "精力与出汗", "你的出汗情况更像哪种？", 8, [Opt("A", "出汗正常，没有明显异常", ("PH", 2)), Opt("B", "稍微一动就出汗，或容易虚汗", ("QX", 3)), Opt("C", "睡觉容易出汗、盗汗", ("YIN", 3)), Opt("D", "出汗黏腻，味道较重", ("SR", 3)), Opt("E", "不太出汗，身体偏冷", ("YX", 2))]),
        Base("B009", "ENERGY_SWEAT", "精力与出汗", "你是否容易感冒或恢复慢？", 9, [Opt("A", "很少感冒，恢复也快", ("PH", 2)), Opt("B", "容易感冒，感冒后恢复慢", ("QX", 3)), Opt("C", "一受凉就不舒服，怕风怕冷", ("YX", 3)), Opt("D", "换季容易鼻炎、喷嚏、过敏", ("TB", 3)), Opt("E", "不是感冒多，主要是长期疲惫", ("QX", 2))]),
        Base("B010", "SLEEP_EMOTION", "睡眠与情绪", "你的情绪更像哪种？", 10, [Opt("A", "情绪比较稳定，不容易长期烦躁或低落", ("PH", 2)), Opt("B", "容易焦虑、想太多、放松不下来", ("QY", 3)), Opt("C", "容易烦躁，心里发热，睡眠浅", ("YIN", 3)), Opt("D", "容易压抑、胸闷、叹气", ("QY", 3)), Opt("E", "情绪不明显，但整个人很累、没劲", ("QX", 2))]),
        Base("B011", "SLEEP_EMOTION", "睡眠与情绪", "你的睡眠更像哪种？", 11, [Opt("A", "睡眠基本正常，醒后精神还可以", ("PH", 2)), Opt("B", "多梦、容易醒、睡眠浅", ("YIN", 3)), Opt("C", "入睡困难，脑子停不下来", ("QY", 3)), Opt("D", "睡很多仍然困，白天昏沉", ("TS", 3)), Opt("E", "睡醒后仍然乏力，恢复感差", ("QX", 2))]),
        Base("B012", "SLEEP_EMOTION", "睡眠与情绪", "你是否经常胸闷、叹气？", 12, [Opt("A", "很少，胸口比较舒畅", ("PH", 2)), Opt("B", "经常胸闷、叹气、憋屈", ("QY", 3)), Opt("C", "胸闷伴随心烦、睡不好", ("YIN", 2), ("QY", 1)), Opt("D", "胸闷伴随痰多、身体沉重", ("TS", 3)), Opt("E", "胸闷或疼痛位置固定，像刺痛", ("XY", 3))]),
        Base("B013", "STOOL_URINE_SKIN", "排便、皮肤与面色", "你的大便更像哪种？", 13, [Opt("A", "基本正常，成形，排便顺畅", ("PH", 2)), Opt("B", "偏稀，吃凉容易腹泻", ("YX", 3)), Opt("C", "偏干，容易便秘", ("YIN", 3)), Opt("D", "黏马桶、排不净、味道重", ("SR", 3)), Opt("E", "不成形，伴饭后腹胀、犯困", ("TS", 3))]),
        Base("B014", "STOOL_URINE_SKIN", "排便、皮肤与面色", "你的小便更像哪种？", 14, [Opt("A", "颜色和次数基本正常", ("PH", 2)), Opt("B", "颜色清、次数多，同时怕冷", ("YX", 3)), Opt("C", "颜色偏黄，味道重", ("SR", 3)), Opt("D", "量少、色黄，伴口干", ("YIN", 2), ("SR", 1)), Opt("E", "没有明显异常", ("PH", 1))]),
        Base("B015", "STOOL_URINE_SKIN", "排便、皮肤与面色", "你的皮肤和面色更像哪种？", 15, [Opt("A", "气色正常，皮肤状态比较稳定", ("PH", 2)), Opt("B", "面色偏白、没血色、容易疲惫", ("QX", 3)), Opt("C", "面色暗、唇色暗、黑眼圈或色斑明显", ("XY", 3)), Opt("D", "皮肤油、长痘、毛孔粗、容易红肿", ("SR", 3)), Opt("E", "皮肤干、容易起皮、口唇干", ("YIN", 3))]),
        Base("B016", "STOOL_URINE_SKIN", "排便、皮肤与面色", "你身体疼痛或淤青情况更像哪种？", 16, [Opt("A", "很少有固定疼痛或明显淤青", ("PH", 2)), Opt("B", "某些部位经常固定刺痛或胀痛", ("XY", 3)), Opt("C", "磕碰后容易青紫，恢复慢", ("XY", 3)), Opt("D", "疼痛遇冷加重，热敷舒服", ("YX", 2), ("XY", 1)), Opt("E", "疼痛或胸闷和情绪压力关系明显", ("QY", 2), ("XY", 1))]),
        Base("B017", "ALLERGY_SENSITIVE", "过敏与敏感", "你是否容易过敏？", 17, [Opt("A", "基本不过敏", ("PH", 2)), Opt("B", "鼻炎、喷嚏、流清鼻涕明显", ("TB", 3)), Opt("C", "皮肤容易过敏、荨麻疹、瘙痒", ("TB", 3)), Opt("D", "对食物、药物、花粉、尘螨等敏感", ("TB", 3)), Opt("E", "换季或换环境时身体反应特别明显", ("TB", 3))]),
        Base("B018", "ALLERGY_SENSITIVE", "过敏与敏感", "你的咳嗽、鼻炎、皮肤敏感情况更像哪种？", 18, [Opt("A", "基本没有这些情况", ("PH", 2)), Opt("B", "换季鼻炎明显，容易打喷嚏", ("TB", 3)), Opt("C", "反复皮肤瘙痒、红疹、风团", ("TB", 3)), Opt("D", "容易咳嗽、喘，或接触冷空气不舒服", ("TB", 3)), Opt("E", "接触灰尘、花粉、异味就不舒服", ("TB", 3))])
    ];

    private static ConstitutionBaseQuestion Base(string id, string stepCode, string stepName, string questionText, int sortOrder, List<ConstitutionQuestionOption> options)
        => new() { Id = id, StepCode = stepCode, StepName = stepName, QuestionText = questionText, SortOrder = sortOrder, Options = options };

    private static ConstitutionQuestionOption Opt(string key, string text, params (string Code, int Score)[] scores)
        => new()
        {
            OptionKey = key,
            OptionText = text,
            ScoreMap = scores.ToDictionary(item => item.Code, item => item.Score)
        };

    private sealed record ConstitutionRank(string Code, int Score, int SortOrder);
    private sealed record ConstitutionBaseScoreResult(Dictionary<string, int> ScoreMap, List<ConstitutionStoredAnswer> Answers);
    private sealed record ConstitutionJudgement(
        ConstitutionResultItem Main,
        List<ConstitutionResultItem> Mixed,
        List<ConstitutionResultItem> Tendency,
        List<ConstitutionResultItem> LightTendency,
        string ConfidenceLevel,
        string ConfidenceText);
}

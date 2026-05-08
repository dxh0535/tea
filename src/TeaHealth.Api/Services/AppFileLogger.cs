using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TeaHealth.Api.Services;

public sealed class AppFileLogger(IWebHostEnvironment environment, IConfiguration configuration)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private string LogRoot
    {
        get
        {
            var configured = configuration["Diagnostics:LogDirectory"];
            return Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(environment.ContentRootPath, "..", "..", "logs")
                : configured);
        }
    }

    public Task InfoAsync(string category, string message, IReadOnlyDictionary<string, object?>? fields = null)
        => WriteAsync(category, "Information", message, fields, null);

    public Task WarningAsync(string category, string message, IReadOnlyDictionary<string, object?>? fields = null, Exception? exception = null)
        => WriteAsync(category, "Warning", message, fields, exception);

    public Task ErrorAsync(string category, string message, IReadOnlyDictionary<string, object?>? fields = null, Exception? exception = null)
        => WriteAsync(category, "Error", message, fields, exception);

    private async Task WriteAsync(string category, string level, string message, IReadOnlyDictionary<string, object?>? fields, Exception? exception)
    {
        Directory.CreateDirectory(LogRoot);
        var safeCategory = string.Concat(category.Select(item => char.IsLetterOrDigit(item) || item is '-' or '_' ? item : '-'));
        var filePath = Path.Combine(LogRoot, $"{safeCategory}-{DateTimeOffset.Now:yyyyMMdd}.log");
        var payload = new Dictionary<string, object?>
        {
            ["timestamp"] = DateTimeOffset.Now.ToString("O"),
            ["level"] = level,
            ["message"] = message
        };

        if (fields is not null)
        {
            foreach (var field in fields)
            {
                payload[field.Key] = field.Value;
            }
        }

        if (exception is not null)
        {
            payload["exceptionType"] = exception.GetType().FullName;
            payload["exceptionMessage"] = exception.Message;
            payload["stackTrace"] = exception.ToString();
        }

        var line = JsonSerializer.Serialize(payload, _jsonOptions) + Environment.NewLine;
        await _gate.WaitAsync();
        try
        {
            await File.AppendAllTextAsync(filePath, line, Encoding.UTF8);
        }
        finally
        {
            _gate.Release();
        }
    }
}

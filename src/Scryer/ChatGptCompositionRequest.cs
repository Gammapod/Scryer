using System.Text.Json;

namespace Scryer;

// Request construction only: authentication and HTTP transport are not wired.
public static class ChatGptCompositionRequest
{
    public static string Create(string model, string instructions, string inquiry, bool deep,
        IReadOnlyList<CompositionEvidence> evidence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var input = JsonSerializer.Serialize(new
        {
            inquiry,
            profile = deep ? "deep" : "shallow",
            evidence = evidence.Select((item, index) =>
                new { id = index + 1, title = item.Title, heading = item.Heading, text = item.Text })
        });
        return JsonSerializer.Serialize(new
        {
            model,
            instructions,
            input = new[] { new { role = "user", content = input } },
            store = false,
            stream = true,
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "entry",
                    strict = true,
                    schema = new
                    {
                        type = "object",
                        properties = new
                        {
                            entry = new { type = "string" },
                            evidence_ids = new { type = "array", items = new { type = "integer" } }
                        },
                        required = new[] { "entry", "evidence_ids" },
                        additionalProperties = false
                    }
                }
            }
        });
    }
}

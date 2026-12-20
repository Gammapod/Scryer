using System.Text.Json;

namespace Scryer;

// Builds the Responses request; authentication and transport belong to the composer.
public static class ChatGptCompositionRequest
{
    public static string Create(string model, string instructions, string inquiry,
        IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange>? history = null, string? startLabel = null,
        bool includeGreeting = false, bool separateEvidence = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var projected = evidence.Select((item, index) =>
            new { id = index + 1, title = item.Title, heading = item.Heading, text = item.Text });
        var input = JsonSerializer.Serialize(separateEvidence
            ? (object)new { inquiry, start_label = startLabel, knowledge_evidence = SingleScryProtocol.Group(evidence, false, false), record_evidence = SingleScryProtocol.Group(evidence, true, false) }
            : includeGreeting
            ? (object)new { inquiry, interface_context = InterfaceContext.GreetingContext, history = Array.Empty<SessionExchange>(), start_label = startLabel, evidence = projected }
            : new { inquiry, start_label = startLabel, evidence = projected });
        return JsonSerializer.Serialize(new
        {
            model,
            instructions = includeGreeting ? instructions : instructions + CompositionConversation.Boundary,
            input = includeGreeting
                ? new object[] { new { role = "user", content = input } }
                : CompositionConversation.Messages(history ?? [], input),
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

using System.Text;
using AgentFrameworkTests.Helpers;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 10: Orchestration — Concurrent.
/// Demuestra el patrón fan-out / fan-in donde múltiples agentes expertos
/// procesan el mismo prompt en paralelo y sus respuestas se agregan al final.
/// </summary>
public class _10_OrchestrationConcurrent
{
    private readonly ITestOutputHelper _output;

    public _10_OrchestrationConcurrent(ITestOutputHelper output)
    {
        _output = output;
    }

    private static (AIAgent Researcher, AIAgent Marketer, AIAgent Legal) CreateDomainExperts()
    {
        AIAgent researcher = TestConfiguration.CreateAgent(
            name: "researcher",
            instructions:
                "Eres un investigador experto de mercado y productos. Dado un prompt, proporciona información concisa, " +
                "información factual, oportunidades y riesgos en máximo 3 oraciones. Responde en español.");

        AIAgent marketer = TestConfiguration.CreateAgent(
            name: "marketer",
            instructions:
                "Eres un estratega de marketing creativo. Elabora propuestas de valor convincentes y " +
                "mensajes dirigidos alineados al prompt en máximo 3 oraciones. Responde en español.");

        AIAgent legal = TestConfiguration.CreateAgent(
            name: "legal",
            instructions:
                "Eres un revisor cauteloso de aspectos legales y cumplimiento. Destaca restricciones, descargos de responsabilidad, " +
                "y preocupaciones de políticas basadas en el prompt en máximo 3 oraciones. Responde en español.");

        return (researcher, marketer, legal);
    }

    /// <summary>
    /// 1️⃣ Fan-out básico con 3 expertos (researcher, marketer, legal) ejecutándose en paralelo.
    /// </summary>
    [Fact]
    public async Task Should_Run_Concurrent_FanOut_With_Three_Experts()
    {
        var (researcher, marketer, legal) = CreateDomainExperts();

        Workflow workflow = AgentWorkflowBuilder.BuildConcurrent([researcher, marketer, legal]);

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "Estamos lanzando una nueva bicicleta eléctrica económica para viajeros urbanos.")
        };

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        List<ChatMessage>? finalMessages = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent or AgentResponseEvent)
            {
                continue;
            }
            if (evt is WorkflowOutputEvent outputEvt)
            {
                var msgs = outputEvt.As<List<ChatMessage>>();
                if (msgs is not null)
                {
                    finalMessages = msgs;
                }
            }
        }

        Assert.NotNull(finalMessages);
        var assistantMessages = finalMessages!
            .Where(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text))
            .ToList();

        Assert.Equal(3, assistantMessages.Count);

        _output.WriteLine("===== Final Aggregated Results =====");
        foreach (var msg in assistantMessages)
        {
            string name = msg.AuthorName ?? "assistant";
            _output.WriteLine($"{new string('-', 60)}\n[{name}]:\n{msg.Text}\n");
        }

        _output.WriteLine("✅ Fan-out concurrente con 3 expertos completado.");
    }

    /// <summary>
    /// 2️⃣ Agregador custom + síntesis con LLM (summarizer).
    /// Consolida las perspectivas de los 3 expertos en un resumen ejecutivo cohesivo.
    /// </summary>
    [Fact]
    public async Task Should_Consolidate_Concurrent_Results_With_Custom_Aggregator_LLM()
    {
        var (researcher, marketer, legal) = CreateDomainExperts();

        AIAgent summarizerAgent = TestConfiguration.CreateAgent(
            name: "summarizer",
            instructions:
                "Consolidas los resultados de múltiples expertos de dominio en un resumen cohesivo y conciso " +
                "con conclusiones claras. Mantenlo en menos de 200 palabras. Responde en español.");

        // Agregador personalizado que combina las salidas de cada rama en un único prompt estructurado
        Workflow workflow = AgentWorkflowBuilder.BuildConcurrent(
            [researcher, marketer, legal],
            aggregator: branchResults =>
            {
                var sections = new List<string>();
                foreach (var branch in branchResults)
                {
                    var lastMsg = branch.LastOrDefault(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text));
                    if (lastMsg is not null)
                    {
                        sections.Add($"{lastMsg.AuthorName ?? "experto"}:\n{lastMsg.Text}");
                    }
                }

                string combined = string.Join("\n\n", sections);
                return [new ChatMessage(ChatRole.Assistant, combined)];
            });

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "Estrategia de lanzamiento para una nueva bicicleta eléctrica")
        };

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        string? combinedExpertsText = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent or AgentResponseEvent)
            {
                continue;
            }
            if (evt is WorkflowOutputEvent outputEvt)
            {
                var msgs = outputEvt.As<List<ChatMessage>>();
                if (msgs is not null)
                {
                    combinedExpertsText = msgs.LastOrDefault()?.Text;
                }
            }
        }

        Assert.False(string.IsNullOrWhiteSpace(combinedExpertsText));

        // Síntesis con el agente summarizer
        AgentSession summarySession = await summarizerAgent.CreateSessionAsync();
        AgentResponse consolidated = await summarizerAgent.RunAsync(combinedExpertsText!, summarySession);

        Assert.False(string.IsNullOrWhiteSpace(consolidated.Text));
        _output.WriteLine("===== Final Consolidated Output =====\n");
        _output.WriteLine(consolidated.Text);
        _output.WriteLine("\n✅ Agregador custom + síntesis con LLM completado.");
    }

    /// <summary>
    /// 3️⃣ Streaming + intermediate outputs en ejecución concurrente.
    /// Muestra los fragmentos de cada experto a medida que llegan en paralelo.
    /// </summary>
    [Fact]
    public async Task Should_Stream_Concurrent_Intermediate_Outputs()
    {
        var (researcher, marketer, legal) = CreateDomainExperts();

        Workflow workflow = AgentWorkflowBuilder.BuildConcurrent([researcher, marketer, legal]);

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "Analiza nuestra nueva estrategia de lanzamiento de producto.")
        };

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        var byAuthor = new Dictionary<string, StringBuilder>();
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent updateEvt)
            {
                if (!string.IsNullOrEmpty(updateEvt.Update?.Text))
                {
                    string author = updateEvt.Update.AuthorName ?? updateEvt.ExecutorId;
                    if (!byAuthor.TryGetValue(author, out var sb))
                    {
                        sb = new StringBuilder();
                        byAuthor[author] = sb;
                    }
                    sb.Append(updateEvt.Update.Text);
                }
            }
        }

        Assert.Equal(3, byAuthor.Count);
        foreach (var (author, text) in byAuthor)
        {
            _output.WriteLine($"[{author}]: {text}\n");
        }

        _output.WriteLine("✅ Streaming concurrente de los 3 expertos completado.");
    }
}

using System.ComponentModel;
using System.Text;
using AgentFrameworkTests.Helpers;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 09: Orchestration — Sequential.
/// Demuestra el patrón de orquestación secuencial donde varios agentes se ejecutan
/// uno tras otro en un pipeline: la salida de cada agente alimenta al siguiente.
///
/// Escenario: Crear un anuncio publicitario para un producto (analista → writer → editor)
/// y cadena de traducción (español → inglés → francés).
/// </summary>
public class _09_OrchestrationSequential
{
    private readonly ITestOutputHelper _output;

    public _09_OrchestrationSequential(ITestOutputHelper output)
    {
        _output = output;
    }

    private static AIAgent CreateAnalista() =>
        TestConfiguration.CreateAgent(
            name: "analista",
            instructions:
                "Eres un analista de producto. Cuando recibes la descripción de un producto, " +
                "extrae los elementos clave en este formato:\n" +
                "- Producto: ...\n" +
                "- Material: ...\n" +
                "- Tamaño/Capacidad: ...\n" +
                "- Público objetivo: ...\n" +
                "- Beneficios principales: ...\n" +
                "- Diferenciador: ...\n" +
                "Sé conciso. Solo lista los elementos, sin texto extra.");

    private static AIAgent CreateWriter() =>
        TestConfiguration.CreateAgent(
            name: "writer",
            instructions:
                "Eres un redactor publicitario. Recibes una lista de elementos clave de un producto. " +
                "Escribe un texto publicitario corto (3-4 oraciones) que destaque los beneficios principales. " +
                "Tono: moderno, directo, aspiracional.");

    private static AIAgent CreateEditor() =>
        TestConfiguration.CreateAgent(
            name: "editor",
            instructions:
                "Eres un editor publicitario senior. Recibes un texto publicitario y lo mejoras:\n" +
                "- Hazlo más impactante y memorable\n" +
                "- Asegúrate de que sea claro y fluido\n" +
                "- Agrega un call-to-action al final\n" +
                "Devuelve SOLO el texto publicitario mejorado, nada más.");

    /// <summary>
    /// 1️⃣ Pipeline básico: analista → writer.
    /// El analista extrae los elementos clave del producto y su salida pasa al writer.
    /// </summary>
    [Fact]
    public async Task Should_Run_Basic_Sequential_Pipeline_Analista_To_Writer()
    {
        AIAgent analista = CreateAnalista();
        AIAgent writer = CreateWriter();

        Workflow workflow = AgentWorkflowBuilder.BuildSequential(analista, writer);

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "Botella de 500ml de metal, doble pared, mantiene bebidas frías 24h y calientes 12h.")
        };

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        List<ChatMessage>? conversation = null;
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
                    conversation = msgs;
                }
            }
        }

        Assert.NotNull(conversation);
        Assert.True(conversation!.Count >= 2, "La conversación debe incluir las respuestas de los agentes.");

        foreach (var msg in conversation.Where(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text)))
        {
            var author = msg.AuthorName ?? "assistant";
            var emoji = author == "analista" ? "🔍" : "✏️";
            _output.WriteLine($"{emoji} [{author}]:\n{msg.Text}\n");
        }

        _output.WriteLine("✅ Pipeline básico analista → writer completado.");
    }

    /// <summary>
    /// 2️⃣ Pipeline completo con streaming: analista → writer → editor.
    /// Muestra en tiempo real los tokens de cada agente conforme toman su turno.
    /// </summary>
    [Fact]
    public async Task Should_Stream_Three_Agent_Sequential_Pipeline_Analista_Writer_Editor()
    {
        AIAgent analista = CreateAnalista();
        AIAgent writer = CreateWriter();
        AIAgent editor = CreateEditor();

        Workflow workflow = AgentWorkflowBuilder.BuildSequential(analista, writer, editor);

        string producto = "Mochila urbana con panel solar integrado, carga tu celular mientras caminas, resistente al agua, 25 litros.";
        _output.WriteLine($"📦 PRODUCTO: {producto}");
        _output.WriteLine(new string('=', 60));

        var input = new List<ChatMessage> { new(ChatRole.User, producto) };
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        var byAuthor = new Dictionary<string, StringBuilder>();
        string? lastAuthor = null;

        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent updateEvt && updateEvt.Update is not null)
            {
                string author = updateEvt.Update.AuthorName ?? updateEvt.ExecutorId;
                if (!byAuthor.TryGetValue(author, out var sb))
                {
                    sb = new StringBuilder();
                    byAuthor[author] = sb;
                }

                if (!string.IsNullOrEmpty(updateEvt.Update.Text))
                {
                    sb.Append(updateEvt.Update.Text);
                }

                lastAuthor = author;
            }
            else if (evt is WorkflowOutputEvent)
            {
                break;
            }
        }

        var emojis = new Dictionary<string, string>
        {
            ["analista"] = "🔍",
            ["writer"] = "✏️",
            ["editor"] = "✨"
        };

        foreach (var (author, text) in byAuthor)
        {
            string emoji = emojis.GetValueOrDefault(author, "📝");
            _output.WriteLine($"\n{emoji} [{author}]:\n{text}");
        }

        Assert.True(byAuthor.Count >= 3, $"Se esperaban respuestas de los 3 agentes, se obtuvieron {byAuthor.Count}.");
        _output.WriteLine("\n✅ Analista extrajo elementos → Writer creó el anuncio → Editor lo pulió.");
    }

    /// <summary>
    /// 3️⃣ Cada agente solo ve la respuesta del agente inmediatamente anterior (chain_only_agent_responses).
    /// Cadena de traducción: Español → Inglés → Francés.
    /// </summary>
    [Fact]
    public async Task Should_Chain_Only_Agent_Responses_In_Translation_Pipeline()
    {
        AIAgent traductorIngles = TestConfiguration.CreateAgent(
            name: "traductor_ingles",
            instructions: "Traduce el texto al inglés. Responde SOLO con la traducción.");

        AIAgent traductorFrances = TestConfiguration.CreateAgent(
            name: "traductor_frances",
            instructions: "Traduce el texto al francés. Responde SOLO con la traducción.");

        // ForwardIncomingMessages = false hace que cada nodo solo envíe su propia respuesta
        // al siguiente agente, sin arrastrar el mensaje original en español.
        var hostOptions = new AIAgentHostOptions
        {
            ReassignOtherAgentsAsUsers = true,
            ForwardIncomingMessages = false
        };

        ExecutorBinding inglesNode = traductorIngles.BindAsExecutor(hostOptions);
        ExecutorBinding francesNode = traductorFrances.BindAsExecutor(hostOptions);

        Workflow workflow = new WorkflowBuilder(inglesNode)
            .AddEdge(inglesNode, francesNode)
            .WithOutputFrom(francesNode)
            .Build();

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "El futuro pertenece a quienes se preparan hoy.")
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

        Assert.True(byAuthor.Count >= 2, "Deben haber participado ambos traductores.");
        foreach (var (author, text) in byAuthor)
        {
            string emoji = author.Contains("ingles") ? "🇬🇧" : "🇫🇷";
            _output.WriteLine($"{emoji} [{author}]: {text}");
        }

        _output.WriteLine("\n✅ Español → Inglés → Francés (cada agente solo vio la respuesta del anterior).");
    }

    /// <summary>
    /// 4️⃣ Human-in-the-Loop — pausar el pipeline secuencial para revisión humana antes del editor.
    /// El writer registra el borrador con una herramienta que requiere aprobación humana;
    /// el workflow emite RequestInfoEvent, se aprueba y continúa con el editor.
    /// </summary>
    [Fact]
    public async Task Should_Pause_Sequential_Pipeline_For_Human_In_The_Loop_Review()
    {
        [Description("Envía el borrador publicitario a revisión humana antes de pasarlo al editor.")]
        static string SubmitDraftForReview(
            [Description("El borrador del anuncio publicitario")] string draft)
            => $"Borrador aprobado para edición: {draft}";

        var reviewTool = new ApprovalRequiredAIFunction(AIFunctionFactory.Create(SubmitDraftForReview));

        AIAgent analista = CreateAnalista();
        AIAgent writerWithReview = TestConfiguration.CreateAgent(
            name: "writer",
            instructions:
                "Eres un redactor publicitario. Escribe un borrador corto (2-3 oraciones) para el producto " +
                "y SIEMPRE llama a la herramienta SubmitDraftForReview con tu borrador antes de terminar.",
            tools: [reviewTool]);
        AIAgent editor = CreateEditor();

        Workflow workflow = AgentWorkflowBuilder.BuildSequential(analista, writerWithReview, editor);

        string producto = "Audífonos inalámbricos con cancelación de ruido activa, 40h de batería, carga rápida de 10 min para 3h de uso.";
        _output.WriteLine($"📦 PRODUCTO: {producto}");
        _output.WriteLine(new string('=', 60));

        var input = new List<ChatMessage> { new(ChatRole.User, producto) };
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        bool pausedForHumanReview = false;
        var finalOutput = new StringBuilder();

        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent updateEvt)
            {
                if (!string.IsNullOrEmpty(updateEvt.Update?.Text))
                {
                    finalOutput.Append(updateEvt.Update.Text);
                }
            }
            else if (evt is RequestInfoEvent requestInfo &&
                     requestInfo.Request.TryGetDataAs(out ToolApprovalRequestContent? approvalRequest) &&
                     approvalRequest is not null)
            {
                pausedForHumanReview = true;
                _output.WriteLine("\n⏸️  === PAUSA: El writer terminó su borrador. ¿Aprobamos para continuar con el editor? ===");
                _output.WriteLine("    ✅ Aprobando automáticamente para continuar...\n");

                await run.SendResponseAsync(
                    requestInfo.Request.CreateResponse(
                        approvalRequest.CreateResponse(approved: true)));
            }
        }

        Assert.True(pausedForHumanReview, "El workflow debió pausarse solicitando aprobación humana.");
        Assert.True(finalOutput.Length > 0, "El pipeline debió generar salida tras la aprobación.");

        _output.WriteLine($"📝 Salida acumulada:\n{finalOutput}");
        _output.WriteLine("\n✅ Pipeline con human-in-the-loop completado.");
    }
}

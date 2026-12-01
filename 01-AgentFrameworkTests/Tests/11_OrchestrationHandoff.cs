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
/// Módulo 11: Orchestration — Handoff.
/// Demuestra la delegación dinámica de control entre un agente de triaje
/// y agentes especialistas con herramientas propias (reembolsos, pedidos, devoluciones).
/// </summary>
public class _11_OrchestrationHandoff
{
    private readonly ITestOutputHelper _output;

    public _11_OrchestrationHandoff(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- Tools simuladas para los agentes especialistas ----------

    [Description("Función simulada para procesar un reembolso para un número de pedido dado.")]
    private static string ProcessRefund(
        [Description("Número de pedido para procesar el reembolso")] string orderNumber)
        => $"Reembolso procesado exitosamente para el pedido {orderNumber}.";

    [Description("Función simulada para verificar el estado de un número de pedido dado.")]
    private static string CheckOrderStatus(
        [Description("Número de pedido para verificar el estado")] string orderNumber)
        => $"El pedido {orderNumber} está siendo procesado y se enviará en 2 días hábiles.";

    [Description("Función simulada para procesar una devolución para un número de pedido dado.")]
    private static string ProcessReturn(
        [Description("Número de pedido para procesar la devolución")] string orderNumber)
        => $"Devolución iniciada para el pedido {orderNumber}. Instrucciones enviadas por correo.";

    private static (AIAgent Triage, AIAgent Refund, AIAgent Order, AIAgent Return) CreateSupportAgents()
    {
        AIAgent triageAgent = TestConfiguration.CreateAgent(
            name: "triage_agent",
            description: "Agente de triaje que maneja consultas generales y enruta al especialista.",
            instructions:
                "Eres el soporte de primera línea. Enruta los problemas de los clientes al agente " +
                "especialista apropiado según el problema descrito. Responde en español.");

        AIAgent refundAgent = TestConfiguration.CreateAgent(
            name: "refund_agent",
            description: "Agente que maneja solicitudes de reembolso.",
            instructions: "Procesas solicitudes de reembolso usando ProcessRefund. Responde en español.",
            tools: [AIFunctionFactory.Create(ProcessRefund)]);

        AIAgent orderAgent = TestConfiguration.CreateAgent(
            name: "order_agent",
            description: "Agente que maneja seguimiento de pedidos y envíos.",
            instructions: "Manejas consultas de pedidos y envíos usando CheckOrderStatus. Responde en español.",
            tools: [AIFunctionFactory.Create(CheckOrderStatus)]);

        AIAgent returnAgent = TestConfiguration.CreateAgent(
            name: "return_agent",
            description: "Agente que maneja procesamiento de devoluciones.",
            instructions:
                "Gestionas solicitudes de devolución de productos usando ProcessReturn. " +
                "Si el usuario solicita un reembolso, inicia primero la devolución y transfiere a refund_agent. Responde en español.",
            tools: [AIFunctionFactory.Create(ProcessReturn)]);

        return (triageAgent, refundAgent, orderAgent, returnAgent);
    }

    /// <summary>
    /// 1️⃣ y 2️⃣ Construye un workflow de handoff con rutas restringidas
    /// (triage → [order, return], return → [refund], especialistas → triage).
    /// </summary>
    [Fact]
    public void Should_Build_Handoff_Workflow_With_Restricted_Routes()
    {
        var (triageAgent, refundAgent, orderAgent, returnAgent) = CreateSupportAgents();

        Workflow workflow = AgentWorkflowBuilder
            .CreateHandoffBuilderWith(triageAgent)
            // Triage NO puede mandar directo a refund — primero debe pasar por return
            .WithHandoffs(triageAgent, [orderAgent, returnAgent])
            // Solo el agente de return puede delegar a refund (devoluciones → reembolso)
            .WithHandoffs(returnAgent, [refundAgent])
            // Todos los especialistas pueden volver a triage
            .WithHandoffs([orderAgent, returnAgent, refundAgent], triageAgent, "Regresar a soporte de primera línea")
            .EmitAgentResponseUpdateEvents(true)
            .Build();

        Assert.NotNull(workflow);
        _output.WriteLine("✅ Workflow de handoff construido con rutas restringidas:");
        _output.WriteLine("   triage_agent → [order_agent, return_agent]");
        _output.WriteLine("   return_agent → [refund_agent]");
        _output.WriteLine("   [order_agent, return_agent, refund_agent] → triage_agent");
    }

    /// <summary>
    /// 3️⃣ Modo autónomo — el agente de triaje recibe la solicitud de reembolso,
    /// hace handoff al especialista y el especialista ejecuta la herramienta ProcessRefund.
    /// </summary>
    [Fact]
    public async Task Should_Run_Autonomous_Handoff_For_Order_Refund()
    {
        var (triageAgent, refundAgent, orderAgent, returnAgent) = CreateSupportAgents();

        Workflow workflow = AgentWorkflowBuilder
            .CreateHandoffBuilderWith(triageAgent)
            .WithHandoffs(triageAgent, [refundAgent, orderAgent, returnAgent])
            .EmitAgentResponseUpdateEvents(true)
            .Build();

        var input = new List<ChatMessage>
        {
            new(ChatRole.User, "Procesa un reembolso para el pedido 12345")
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

        Assert.NotEmpty(byAuthor);
        foreach (var (author, text) in byAuthor)
        {
            _output.WriteLine($"🤖 [{author}]: {text}");
        }

        _output.WriteLine("\n✅ Demo de handoff autónomo completado.");
    }

    /// <summary>
    /// 4️⃣ Simulación multi-turno con handoffs entre distintos agentes especialistas:
    /// Turno 1: Reembolso del pedido 12345 → refund_agent
    /// Turno 2: Estado del pedido 67890 → order_agent
    /// Turno 3: Despedida → triage_agent
    /// </summary>
    [Fact]
    public async Task Should_Handle_Multi_Turn_Customer_Support_With_Handoffs()
    {
        var (triageAgent, refundAgent, orderAgent, returnAgent) = CreateSupportAgents();

        Workflow workflow = AgentWorkflowBuilder
            .CreateHandoffBuilderWith(triageAgent)
            .WithHandoffs(triageAgent, [refundAgent, orderAgent, returnAgent])
            .WithHandoffs([refundAgent, orderAgent, returnAgent], triageAgent, "Transferir de vuelta a triaje si el usuario cambia de tema")
            .EmitAgentResponseUpdateEvents(true)
            .Build();

        string[] userMessages =
        [
            "Necesito un reembolso para el pedido 12345",
            "Ahora revisa el estado de mi pedido 67890",
            "¡Eso es todo, gracias!"
        ];

        var conversationHistory = new List<ChatMessage>();

        foreach (string userMsg in userMessages)
        {
            _output.WriteLine($"\n👤 Usuario: {userMsg}");
            conversationHistory.Add(new ChatMessage(ChatRole.User, userMsg));

            await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
                workflow, new List<ChatMessage>(conversationHistory));
            await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

            var turnText = new StringBuilder();
            string? activeAgent = null;

            await foreach (WorkflowEvent evt in run.WatchStreamAsync())
            {
                if (evt is AgentResponseUpdateEvent updateEvt)
                {
                    if (!string.IsNullOrEmpty(updateEvt.Update?.Text))
                    {
                        activeAgent = updateEvt.Update.AuthorName ?? updateEvt.ExecutorId;
                        turnText.Append(updateEvt.Update.Text);
                    }
                }
                else if (evt is AgentResponseEvent)
                {
                    continue;
                }
                else if (evt is WorkflowOutputEvent outputEvt)
                {
                    var outMsgs = outputEvt.As<List<ChatMessage>>();
                    if (outMsgs is { Count: > 0 })
                    {
                        var lastAssistant = outMsgs.LastOrDefault(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text));
                        if (lastAssistant is not null)
                        {
                            conversationHistory.Add(lastAssistant);
                        }
                    }
                }
            }

            Assert.True(turnText.Length > 0, $"Se esperaba respuesta en el turno: {userMsg}");
            _output.WriteLine($"   🤖 [{activeAgent ?? "agente"}]: {turnText}");
        }

        _output.WriteLine("\n✅ Conversación multi-agente con handoffs completada.");
    }
}

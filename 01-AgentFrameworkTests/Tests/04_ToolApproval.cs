using AgentFrameworkTests.Helpers;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using System.ComponentModel;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 04: Aprobación de herramientas (Tool Approval / Human-in-the-Loop).
/// Demuestra cómo envolver herramientas con ApprovalRequiredAIFunction
/// para requerir aprobación humana antes de ejecutar acciones sensibles.
/// </summary>
public class _04_ToolApproval
{
    private readonly ITestOutputHelper _output;

    public _04_ToolApproval(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- Funciones sensibles que requieren aprobación ----------

    /// <summary>
    /// Simula enviar un correo electrónico (acción sensible que requiere confirmación).
    /// </summary>
    [Description("Envía un correo electrónico a un destinatario especificado.")]
    private static string SendEmail(
        [Description("Dirección de correo del destinatario")] string to,
        [Description("Asunto del correo")] string subject,
        [Description("Contenido del cuerpo del correo")] string body)
    {
        return $"Correo enviado exitosamente a {to} con asunto '{subject}'";
    }

    /// <summary>
    /// Simula eliminar un registro de la base de datos (acción destructiva).
    /// </summary>
    [Description("Elimina un registro de la base de datos por su ID.")]
    private static string DeleteRecord([Description("El ID del registro a eliminar")] int recordId)
    {
        return $"Registro {recordId} ha sido eliminado permanentemente";
    }

    /// <summary>
    /// Simula buscar registros en la base de datos (no requiere aprobación).
    /// </summary>
    [Description("Busca registros en la base de datos que coincidan con una consulta.")]
    private static string SearchDatabase([Description("Consulta de búsqueda")] string query)
    {
        return $"Se encontraron 5 resultados para: {query}";
    }

    /// <summary>
    /// Helper que aprueba (o rechaza) automáticamente todas las solicitudes de herramientas
    /// pendientes en un ciclo hasta obtener la respuesta final del agente.
    /// </summary>
    private async Task<(AgentResponse FinalResponse, int ApprovalCount)> AutoApproveAllAsync(
        AIAgent agent,
        AgentSession session,
        string query,
        bool approve = true)
    {
        int approvalCount = 0;
        AgentResponse result = await agent.RunAsync(query, session);

        while (true)
        {
            var approvalRequests = result.Messages
                .SelectMany(m => m.Contents)
                .OfType<ToolApprovalRequestContent>()
                .ToList();

            if (approvalRequests.Count == 0)
            {
                break;
            }

            var responseContents = new List<AIContent>();
            foreach (var req in approvalRequests)
            {
                approvalCount++;
                var fnCall = req.ToolCall as FunctionCallContent;
                _output.WriteLine(
                    $"   🔔 Solicitud de aprobación → función: {fnCall?.Name ?? req.ToolCall.CallId}" +
                    $" · args: {(fnCall?.Arguments is not null ? System.Text.Json.JsonSerializer.Serialize(fnCall.Arguments) : "{}")}");

                responseContents.Add(req.CreateResponse(approved: approve));
            }

            var approvalMessage = new ChatMessage(ChatRole.User, responseContents);
            result = await agent.RunAsync([approvalMessage], session);
        }

        return (result, approvalCount);
    }

    // ---------- Pruebas ----------

    /// <summary>
    /// Demuestra cómo ApprovalRequiredAIFunction intercepta la ejecución de una herramienta,
    /// requiere aprobación, y continúa tras aprobar manualmente.
    /// En un escenario real, la aprobación vendría de una interfaz de usuario.
    /// </summary>
    [Fact]
    public async Task Should_Require_Approval_Before_Sending_Email()
    {
        // Crear la función original y envolverla con ApprovalRequiredAIFunction
        AIFunction sendEmailFunction = AIFunctionFactory.Create(SendEmail);
        var approvalFunction = new ApprovalRequiredAIFunction(sendEmailFunction);

        AIAgent agent = TestConfiguration.CreateAgent(
            instructions: "Eres un asistente de correo electrónico. Cuando te pidan enviar un correo, usa la herramienta SendEmail.",
            tools: new List<AITool> { approvalFunction });

        AgentSession session = await agent.CreateSessionAsync();

        string query =
            "Envía un correo a workshop@example.com con asunto 'Recordatorio del Taller' " +
            "y cuerpo '¡No olvides el taller de Agent Framework mañana!'";

        var (result, approvalCount) = await AutoApproveAllAsync(agent, session, query, approve: true);

        Assert.True(approvalCount >= 1, "Se esperaba al menos una solicitud de aprobación de herramienta.");
        Assert.NotNull(result);
        Assert.False(string.IsNullOrWhiteSpace(result.Text));

        _output.WriteLine($"\n✅ Respuesta final tras aprobar ({approvalCount} aprobación(es)): {result.Text}");
    }

    /// <summary>
    /// Demuestra el uso de herramientas normales junto con herramientas que requieren aprobación.
    /// Solo las acciones sensibles piden aprobación; las demás se ejecutan directamente.
    /// </summary>
    [Fact]
    public async Task Should_Mix_Normal_And_Approval_Tools()
    {
        // Herramienta normal (no requiere aprobación)
        AIFunction searchTool = AIFunctionFactory.Create(SearchDatabase);

        // Herramienta que requiere aprobación (acción destructiva)
        AIFunction deleteFunction = AIFunctionFactory.Create(DeleteRecord);
        var approvalDelete = new ApprovalRequiredAIFunction(deleteFunction);

        AIAgent agent = TestConfiguration.CreateAgent(
            instructions: "Eres un asistente de base de datos. Usa SearchDatabase para consultas y DeleteRecord para eliminaciones. Cuando te pidan eliminar un registro por ID, llama directamente a DeleteRecord.",
            tools: new List<AITool> { searchTool, approvalDelete });

        AgentSession session = await agent.CreateSessionAsync();

        // Búsqueda normal → se ejecuta sin aprobación
        AgentResponse searchResponse = await agent.RunAsync("Busca usuarios llamados Juan", session);
        Assert.False(string.IsNullOrWhiteSpace(searchResponse.Text));
        _output.WriteLine($"✅ Búsqueda (sin aprobación): {searchResponse.Text}");

        // Eliminación → requiere aprobación
        _output.WriteLine("🔒 Solicitando eliminación (requiere aprobación)...");
        var (deleteResponse, approvalCount) = await AutoApproveAllAsync(agent, session, "Elimina el registro 42", approve: true);
        Assert.True(approvalCount >= 1, "DeleteRecord debió requerir aprobación.");
        Assert.False(string.IsNullOrWhiteSpace(deleteResponse.Text));
        _output.WriteLine($"✅ Eliminación (con aprobación): {deleteResponse.Text}");
    }
}

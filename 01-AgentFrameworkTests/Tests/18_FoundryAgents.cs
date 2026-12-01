using System.ComponentModel;
using AgentFrameworkTests.Helpers;
using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry;
using Microsoft.Extensions.AI;
using OpenAI.Responses;
using Xunit;
using Xunit.Abstractions;

#pragma warning disable OPENAI001 // Responses / Foundry tool APIs are experimental in this SDK.

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 18: Agentes con Microsoft Foundry.
/// Demuestra los dos patrones para trabajar con Microsoft Foundry desde Agent Framework:
/// 1. Inferencia directa con AIProjectClient.AsAIAgent(model, ...) — tú controlas instrucciones y tools en código
/// 2. Agente gestionado y versionado con FoundryAgent (CreateAgentVersion + AsAIAgent(agentRecord)) — vive en Foundry
/// </summary>
public class _18_FoundryAgents
{
    private readonly ITestOutputHelper _output;

    public _18_FoundryAgents(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- Herramienta local para la prueba 1.2 ----------

    [Description("Obtiene el clima actual de una ciudad (simulado).")]
    private static string ObtenerClima(
        [Description("Nombre de la ciudad")] string ciudad)
    {
        var climas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["madrid"] = "☀️ 28°C, soleado",
            ["cdmx"] = "🌧️ 18°C, lluvia ligera",
            ["bogota"] = "⛅ 15°C, parcialmente nublado",
            ["bogotá"] = "⛅ 15°C, parcialmente nublado"
        };

        return climas.TryGetValue(ciudad.Trim(), out var info)
            ? info
            : $"No tengo datos del clima para {ciudad}";
    }

    /// <summary>
    /// Crea o recupera el agente gestionado versionado en el proyecto de Microsoft Foundry.
    /// </summary>
    private static FoundryAgent EnsureManagedFoundryAgent(AIProjectClient projectClient)
    {
        string agentName = TestConfiguration.FoundryAgentName;
        string model = TestConfiguration.DeploymentName;
        var admin = projectClient.AgentAdministrationClient;

        var definition = new DeclarativeAgentDefinition(model: model)
        {
            Instructions =
                "Eres un asistente especializado en Azure y Microsoft Foundry. " +
                "Responde siempre en español de forma clara y concisa (máximo 2-3 oraciones)."
        };

        var options = new ProjectsAgentVersionCreationOptions(definition);
        var versionResponse = admin.CreateAgentVersion(agentName: agentName, options: options);
        ProjectsAgentRecord agentRecord = admin.GetAgent(agentName);

        return projectClient.AsAIAgent(agentRecord);
    }

    // ---------- Pruebas ----------

    /// <summary>
    /// 1️⃣ Inferencia directa con AIProjectClient.AsAIAgent(model, ...).
    /// Las instrucciones viven en el código local, pero la inferencia corre contra el proyecto de Foundry.
    /// </summary>
    [Fact]
    public async Task Should_Run_Direct_Inference_With_Foundry_Client()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();

        _output.WriteLine($"📌 Endpoint: {TestConfiguration.EndpointProject}");
        _output.WriteLine($"📌 Modelo:   {TestConfiguration.DeploymentName}");

        AIAgent agent = projectClient.AsAIAgent(
            model: TestConfiguration.DeploymentName,
            name: "AgenteFoundry",
            instructions: "Eres un asistente experto en Azure. Responde siempre en español y de forma concisa (máximo 2 oraciones).");

        AgentSession session = await agent.CreateSessionAsync();
        AgentResponse response = await agent.RunAsync("¿Qué es Microsoft Foundry y para qué sirve?", session);

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));

        _output.WriteLine($"🤖 [{agent.Name}]: {response.Text}");
    }

    /// <summary>
    /// 1.1️⃣ Agente de Foundry con herramientas integradas del servicio (Code Interpreter + Web Search).
    /// </summary>
    [Fact]
    public async Task Should_Use_Foundry_BuiltIn_Tools()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();

        AITool codeInterpreterTool = FoundryAITool.CreateCodeInterpreterTool(
            new CodeInterpreterToolContainer(
                CodeInterpreterToolContainerConfiguration.CreateAutomaticContainerConfiguration()));
        AITool webSearchTool = FoundryAITool.CreateWebSearchTool();

        AIAgent agentConTools = projectClient.AsAIAgent(
            model: TestConfiguration.DeploymentName,
            name: "AgenteConTools",
            instructions:
                "Eres un asistente de investigación. Usa el intérprete de código o búsqueda web " +
                "para responder cálculos de fechas cuando sea necesario. Responde en español en una oración.",
            tools: [codeInterpreterTool, webSearchTool]);

        AgentSession session = await agentConTools.CreateSessionAsync();
        AgentResponse response = await agentConTools.RunAsync("¿Cuántos días tiene un año bisiesto como 2028?", session);

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));

        _output.WriteLine($"🤖 [{agentConTools.Name}]: {response.Text}");
    }

    /// <summary>
    /// 1.2️⃣ Agente de Foundry combinado con tools locales (funciones C# en este proceso).
    /// </summary>
    [Fact]
    public async Task Should_Use_Foundry_Agent_With_Local_Function_Tools()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();
        AIFunction climaTool = AIFunctionFactory.Create(ObtenerClima);

        AIAgent agentMixto = projectClient.AsAIAgent(
            model: TestConfiguration.DeploymentName,
            name: "AgenteMixto",
            instructions: "Eres un asistente que ayuda con información del clima. Usa la herramienta ObtenerClima y responde en español.",
            tools: [climaTool]);

        AgentSession session = await agentMixto.CreateSessionAsync();
        AgentResponse response = await agentMixto.RunAsync("¿Cómo está el clima en Madrid?", session);

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));

        _output.WriteLine($"🤖 [{agentMixto.Name}]: {response.Text}");
    }

    /// <summary>
    /// 2️⃣ y 2.1️⃣ Crear un agente gestionado versionado en Foundry y consumirlo con FoundryAgent.
    /// </summary>
    [Fact]
    public async Task Should_Create_And_Run_Versioned_Foundry_Agent()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();
        FoundryAgent foundryAgent = EnsureManagedFoundryAgent(projectClient);

        _output.WriteLine($"✅ Conectado al agente '{foundryAgent.Name}' en Foundry");

        AgentSession session = await foundryAgent.CreateSessionAsync();
        AgentResponse response = await foundryAgent.RunAsync("¿Qué servicios de IA ofrece Microsoft Foundry?", session);

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));

        _output.WriteLine($"\n🤖 [{foundryAgent.Name}]: {response.Text}");
    }

    /// <summary>
    /// 2.2️⃣ Conversación multi-turno con sesiones sobre un agente gestionado en Foundry.
    /// </summary>
    [Fact]
    public async Task Should_Maintain_Multi_Turn_Session_With_Foundry_Agent()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();
        FoundryAgent foundryAgent = EnsureManagedFoundryAgent(projectClient);

        AgentSession session = await foundryAgent.CreateSessionAsync();

        string[] preguntas =
        [
            "¿Qué es un Prompt Agent en Foundry?",
            "¿Y cuál es la diferencia con un Hosted Agent?",
            "Dame un ejemplo práctico de cuándo usar cada uno."
        ];

        foreach (string pregunta in preguntas)
        {
            _output.WriteLine($"👤 Usuario: {pregunta}");
            AgentResponse response = await foundryAgent.RunAsync(pregunta, session);
            Assert.False(string.IsNullOrWhiteSpace(response.Text));

            string preview = response.Text!.Length > 200 ? response.Text[..200] + "..." : response.Text;
            _output.WriteLine($"🤖 [{foundryAgent.Name}]: {preview}\n");
        }

        _output.WriteLine("✅ Conversación multi-turno con FoundryAgent completada.");
    }

    /// <summary>
    /// 3️⃣ Comparación lado a lado: Inferencia directa (instrucciones en código) vs FoundryAgent (gestionado en Foundry).
    /// </summary>
    [Fact]
    public async Task Should_Compare_Direct_Foundry_Client_And_Managed_Foundry_Agent()
    {
        AIProjectClient projectClient = TestConfiguration.CreateFoundryProjectClient();
        const string pregunta = "Explica en una oración qué es un agente de IA.";

        // Patrón 1: Inferencia directa (instrucciones en código)
        AIAgent agenteLocal = projectClient.AsAIAgent(
            model: TestConfiguration.DeploymentName,
            name: "AgenteLocal",
            instructions: "Eres un profesor universitario. Responde de forma académica y en español en una oración.");

        AgentSession s1 = await agenteLocal.CreateSessionAsync();
        AgentResponse r1 = await agenteLocal.RunAsync(pregunta, s1);

        // Patrón 2: Agente gestionado (instrucciones en Foundry)
        FoundryAgent foundryAgent = EnsureManagedFoundryAgent(projectClient);
        AgentSession s2 = await foundryAgent.CreateSessionAsync();
        AgentResponse r2 = await foundryAgent.RunAsync(pregunta, s2);

        Assert.False(string.IsNullOrWhiteSpace(r1.Text));
        Assert.False(string.IsNullOrWhiteSpace(r2.Text));

        _output.WriteLine("📊 Comparación lado a lado:\n");
        _output.WriteLine($"🔧 Inferencia directa (local):\n   {r1.Text}\n");
        _output.WriteLine($"☁️  FoundryAgent (gestionado):\n   {r2.Text}");
    }
}

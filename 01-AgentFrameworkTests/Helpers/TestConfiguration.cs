using System.ClientModel;
using Azure.AI.OpenAI;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI.Chat;
using OpenAI.Responses;

#pragma warning disable OPENAI001 // Responses reasoning APIs are experimental in this SDK.

namespace AgentFrameworkTests.Helpers;

/// <summary>
/// Envuelve un <see cref="IChatClient"/> basado en la Responses API de OpenAI para
/// solicitar el resumen de razonamiento ("chain-of-thought summary") de los modelos
/// de razonamiento (serie GPT-5, o-series). El resumen llega como
/// <see cref="TextReasoningContent"/> en el streaming y en la respuesta.
/// </summary>
public sealed class ReasoningChatClient : DelegatingChatClient
{
    private readonly ResponseReasoningEffortLevel _effort;
    private readonly ResponseReasoningSummaryVerbosity _summary;
    private readonly bool? _storedOutputEnabled;

    public ReasoningChatClient(
        IChatClient innerClient,
        ResponseReasoningEffortLevel effort,
        ResponseReasoningSummaryVerbosity summary,
        bool? storedOutputEnabled = null)
        : base(innerClient)
    {
        _effort = effort;
        _summary = summary;
        _storedOutputEnabled = storedOutputEnabled;
    }

    private ChatOptions ApplyReasoning(ChatOptions? options)
    {
        options = options?.Clone() ?? new ChatOptions();

        // En modelos GPT-5.x con Responses API, 'temperature' solo se admite cuando
        // reasoning.effort es 'none'. Si el llamador pidió Temperature explícita,
        // usamos Effort = None para respetar la opción sin error HTTP 400.
        bool hasExplicitTemperature = options.Temperature.HasValue;
        var effort = hasExplicitTemperature ? ResponseReasoningEffortLevel.None : _effort;

        var previousFactory = options.RawRepresentationFactory;
        options.RawRepresentationFactory = client =>
        {
            var raw = previousFactory?.Invoke(client);
            if (raw is not CreateResponseOptions createOptions)
            {
                createOptions = new CreateResponseOptions();
            }

            if (_storedOutputEnabled.HasValue)
            {
                createOptions.StoredOutputEnabled = _storedOutputEnabled.Value;
            }

            createOptions.ReasoningOptions ??= new ResponseReasoningOptions();
            createOptions.ReasoningOptions.ReasoningEffortLevel ??= effort;
            if (!hasExplicitTemperature)
            {
                createOptions.ReasoningOptions.ReasoningSummaryVerbosity ??= _summary;
            }

            return createOptions;
        };

        return options;
    }

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => base.GetResponseAsync(messages, ApplyReasoning(options), cancellationToken);

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => base.GetStreamingResponseAsync(messages, ApplyReasoning(options), cancellationToken);
}

/// <summary>
/// Clase auxiliar para configuración compartida en las pruebas del workshop.
/// Proporciona métodos estáticos para crear clientes de Azure OpenAI (Responses API + razonamiento)
/// y de Microsoft Foundry (<see cref="AIProjectClient"/>).
/// </summary>
public static class TestConfiguration
{
    private static readonly Lazy<IConfiguration> _configuration = new(() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build());

    private static readonly Lazy<AzureOpenAIClient> _azureClient = new(() =>
    {
        var endpoint = Endpoint;
        var apiKey = ApiKey;

        if (!string.IsNullOrEmpty(apiKey))
        {
            return new AzureOpenAIClient(new Uri(endpoint), new ApiKeyCredential(apiKey));
        }

        return new AzureOpenAIClient(new Uri(endpoint), new DefaultAzureCredential());
    });

    /// <summary>
    /// Obtiene la configuración cargada desde appsettings.json / variables de entorno.
    /// </summary>
    public static IConfiguration Configuration => _configuration.Value;

    /// <summary>
    /// Endpoint del recurso Azure OpenAI / Microsoft Foundry.
    /// </summary>
    public static string Endpoint =>
        Configuration["AzureOpenAI:Endpoint"]
        ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT")
        ?? throw new InvalidOperationException("Falta la configuración AzureOpenAI:Endpoint");

    /// <summary>
    /// Endpoint del proyecto de Microsoft Foundry (formato https://&lt;recurso&gt;.services.ai.azure.com/api/projects/&lt;proyecto&gt;).
    /// </summary>
    public static string EndpointProject =>
        Configuration["AzureOpenAI:EndpointProject"]
        ?? Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT")
        ?? throw new InvalidOperationException("Falta la configuración AzureOpenAI:EndpointProject");

    /// <summary>
    /// API key opcional. Si está vacía se usa DefaultAzureCredential.
    /// </summary>
    public static string? ApiKey =>
        Configuration["AzureOpenAI:ApiKey"]
        ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY");

    /// <summary>
    /// Obtiene el nombre del despliegue (deployment) configurado.
    /// </summary>
    public static string DeploymentName =>
        Configuration["AzureOpenAI:DeploymentName"]
        ?? Configuration["AzureOpenAI:ChatDeployment"]
        ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_MODEL")
        ?? Environment.GetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT")
        ?? throw new InvalidOperationException("Falta la configuración AzureOpenAI:DeploymentName");

    /// <summary>
    /// Nombre del agente gestionado en Microsoft Foundry (Módulo 18).
    /// </summary>
    public static string FoundryAgentName =>
        Configuration["AzureOpenAI:FoundryAgentName"]
        ?? Environment.GetEnvironmentVariable("FOUNDRY_AGENT_NAME")
        ?? "mi-agente-taller";

    /// <summary>
    /// Indica si se usa Responses API con razonamiento por defecto (true).
    /// </summary>
    public static bool UseResponsesApi =>
        !bool.TryParse(Configuration["AzureOpenAI:UseResponsesApi"], out var value) || value;

    /// <summary>
    /// Nivel de esfuerzo de razonamiento configurado (low, medium, high, none).
    /// </summary>
    public static ResponseReasoningEffortLevel ReasoningEffort =>
        (Configuration["AzureOpenAI:ReasoningEffort"]?.Trim().ToLowerInvariant()) switch
        {
            "none" => ResponseReasoningEffortLevel.None,
            "medium" => ResponseReasoningEffortLevel.Medium,
            "high" => ResponseReasoningEffortLevel.High,
            _ => ResponseReasoningEffortLevel.Low
        };

    /// <summary>
    /// Verbosidad del resumen de razonamiento configurada (auto, concise, detailed).
    /// </summary>
    public static ResponseReasoningSummaryVerbosity ReasoningSummary =>
        (Configuration["AzureOpenAI:ReasoningSummary"]?.Trim().ToLowerInvariant()) switch
        {
            "concise" => ResponseReasoningSummaryVerbosity.Concise,
            "detailed" => ResponseReasoningSummaryVerbosity.Detailed,
            _ => ResponseReasoningSummaryVerbosity.Auto
        };

    /// <summary>
    /// Crea el cliente <see cref="IChatClient"/> por defecto (Responses API + razonamiento).
    /// </summary>
    public static IChatClient CreateChatClient(string? deployment = null, bool? storedOutputEnabled = null)
    {
        return UseResponsesApi
            ? CreateReasoningChatClient(deployment, storedOutputEnabled: storedOutputEnabled)
            : CreateChatCompletionsClient(deployment);
    }

    /// <summary>
    /// Crea un <see cref="IChatClient"/> basado en la Responses API con razonamiento habilitado.
    /// </summary>
    public static IChatClient CreateReasoningChatClient(
        string? deployment = null,
        ResponseReasoningEffortLevel? effort = null,
        ResponseReasoningSummaryVerbosity? summary = null,
        bool? storedOutputEnabled = null)
    {
        deployment ??= DeploymentName;
        var innerClient = _azureClient.Value.GetResponsesClient().AsIChatClient(deployment);
        return new ReasoningChatClient(
            innerClient,
            effort ?? ReasoningEffort,
            summary ?? ReasoningSummary,
            storedOutputEnabled);
    }

    /// <summary>
    /// Crea un <see cref="IChatClient"/> clásico basado en Chat Completions API.
    /// </summary>
    public static IChatClient CreateChatCompletionsClient(string? deployment = null)
    {
        return CreateOpenAIChatClient(deployment).AsIChatClient();
    }

    /// <summary>
    /// Crea el <see cref="ChatClient"/> nativo del SDK de OpenAI para un deployment dado.
    /// </summary>
    public static ChatClient CreateOpenAIChatClient(string? deployment = null)
    {
        deployment ??= DeploymentName;
        return _azureClient.Value.GetChatClient(deployment);
    }

    /// <summary>
    /// Crea un <see cref="AIProjectClient"/> apuntando al proyecto de Microsoft Foundry configurado.
    /// Requiere autenticación por token (DefaultAzureCredential / az login).
    /// </summary>
    public static AIProjectClient CreateFoundryProjectClient()
    {
        return new AIProjectClient(new Uri(EndpointProject), new DefaultAzureCredential());
    }

    /// <summary>
    /// Crea un AIAgent usando .AsAIAgent() configurado con Responses API + razonamiento.
    /// </summary>
    public static AIAgent CreateAgent(
        string? instructions = null,
        string? name = null,
        string? description = null,
        IList<AITool>? tools = null)
    {
        return CreateChatClient().AsAIAgent(
            instructions: instructions,
            name: name,
            description: description,
            tools: tools);
    }

    /// <summary>
    /// Crea un AIAgent usando .AsAIAgent() con opciones personalizadas.
    /// </summary>
    public static AIAgent CreateAgent(ChatClientAgentOptions options, bool? storedOutputEnabled = null)
    {
        return CreateChatClient(storedOutputEnabled: storedOutputEnabled).AsAIAgent(options);
    }
}

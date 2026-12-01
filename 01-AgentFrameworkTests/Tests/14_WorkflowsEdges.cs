using Microsoft.Agents.AI.Workflows;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

// ---------- Modelos y ejecutores para pruebas de enrutamiento ----------

/// <summary>
/// Resultado del análisis de sentimiento (simulado, sin IA).
/// </summary>
internal sealed class SentimentResult
{
    public bool IsPositive { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// Ejecutor que analiza el sentimiento del texto de forma determinística.
/// Retorna positivo si contiene palabras positivas, negativo en caso contrario.
/// No utiliza IA — ideal para pruebas predecibles.
/// </summary>
internal sealed class SentimentAnalyzerExecutor() : Executor<string, SentimentResult>("SentimentAnalyzer")
{
    private static readonly string[] PositiveWords =
        ["good", "great", "excellent", "happy", "love", "wonderful", "amazing"];

    public override ValueTask<SentimentResult> HandleAsync(
        string message, IWorkflowContext context, CancellationToken ct = default)
    {
        bool isPositive = PositiveWords.Any(w =>
            message.Contains(w, StringComparison.OrdinalIgnoreCase));
        return ValueTask.FromResult(new SentimentResult
        {
            IsPositive = isPositive,
            Text = message
        });
    }
}

/// <summary>
/// Ejecutor que procesa mensajes positivos y genera la salida del workflow.
/// </summary>
[YieldsOutput(typeof(string))]
internal sealed class PositiveHandlerExecutor() : Executor<SentimentResult>("PositiveHandler")
{
    public override async ValueTask HandleAsync(
        SentimentResult message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"POSITIVE: {message.Text}", ct);
}

/// <summary>
/// Ejecutor que procesa mensajes negativos y genera la salida del workflow.
/// </summary>
[YieldsOutput(typeof(string))]
internal sealed class NegativeHandlerExecutor() : Executor<SentimentResult>("NegativeHandler")
{
    public override async ValueTask HandleAsync(
        SentimentResult message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"NEGATIVE: {message.Text}", ct);
}

/// <summary>
/// Ejecutor que aplica formato al texto con corchetes.
/// </summary>
internal sealed class FormatterExecutor() : Executor<string, string>("Formatter")
{
    public override ValueTask<string> HandleAsync(
        string message, IWorkflowContext context, CancellationToken ct = default)
        => ValueTask.FromResult($"[{message}]");
}

/// <summary>
/// Ejecutor final que genera la salida del workflow con el texto procesado.
/// </summary>
[YieldsOutput(typeof(string))]
internal sealed class FinalOutputExecutor() : Executor<string>("FinalOutput")
{
    public override async ValueTask HandleAsync(
        string message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"Final: {message}", ct);
}

// ---------- Modelos y ejecutores para Switch-Case y Multi-Selection ----------

internal sealed class PriorityMessage
{
    public string Priority { get; set; } = "low";
    public string Text { get; set; } = string.Empty;
}

internal sealed class PriorityRouterExecutor() : Executor<string, PriorityMessage>("PriorityRouter")
{
    private static readonly string[] HighKeywords = ["urgent", "critical", "asap", "urgente"];
    private static readonly string[] MediumKeywords = ["important", "soon", "importante"];

    public override ValueTask<PriorityMessage> HandleAsync(
        string message, IWorkflowContext context, CancellationToken ct = default)
    {
        string priority = HighKeywords.Any(w => message.Contains(w, StringComparison.OrdinalIgnoreCase))
            ? "high"
            : MediumKeywords.Any(w => message.Contains(w, StringComparison.OrdinalIgnoreCase))
                ? "medium"
                : "low";

        return ValueTask.FromResult(new PriorityMessage { Priority = priority, Text = message });
    }
}

[YieldsOutput(typeof(string))]
internal sealed class HighPriorityHandlerExecutor() : Executor<PriorityMessage>("HighHandler")
{
    public override async ValueTask HandleAsync(
        PriorityMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"🔴 HIGH: {message.Text}", ct);
}

[YieldsOutput(typeof(string))]
internal sealed class MediumPriorityHandlerExecutor() : Executor<PriorityMessage>("MediumHandler")
{
    public override async ValueTask HandleAsync(
        PriorityMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"🟡 MEDIUM: {message.Text}", ct);
}

[YieldsOutput(typeof(string))]
internal sealed class DefaultPriorityHandlerExecutor() : Executor<PriorityMessage>("DefaultHandler")
{
    public override async ValueTask HandleAsync(
        PriorityMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"🟢 LOW (default): {message.Text}", ct);
}

internal sealed class ContentMessage
{
    public string Text { get; set; } = string.Empty;
    public bool HasAlert { get; set; }
    public bool IsLong { get; set; }
}

internal sealed class ContentAnalyzerExecutor() : Executor<string, ContentMessage>("ContentAnalyzer")
{
    public override ValueTask<ContentMessage> HandleAsync(
        string message, IWorkflowContext context, CancellationToken ct = default)
        => ValueTask.FromResult(new ContentMessage
        {
            Text = message,
            HasAlert = message.Contains("alert", StringComparison.OrdinalIgnoreCase),
            IsLong = message.Length > 50
        });
}

[YieldsOutput(typeof(string))]
internal sealed class LoggerTargetExecutor() : Executor<ContentMessage>("Logger")
{
    public override async ValueTask HandleAsync(
        ContentMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"📝 LOG: {message.Text}", ct);
}

[YieldsOutput(typeof(string))]
internal sealed class NotifierTargetExecutor() : Executor<ContentMessage>("Notifier")
{
    public override async ValueTask HandleAsync(
        ContentMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync($"🚨 ALERT NOTIFICATION: {message.Text}", ct);
}

[YieldsOutput(typeof(string))]
internal sealed class ArchiverTargetExecutor() : Executor<ContentMessage>("Archiver")
{
    public override async ValueTask HandleAsync(
        ContentMessage message, IWorkflowContext context, CancellationToken ct = default)
        => await context.YieldOutputAsync(
            $"🗄️ ARCHIVED ({message.Text.Length} chars): {message.Text[..Math.Min(30, message.Text.Length)]}...", ct);
}

/// <summary>
/// Módulo 14: Workflows — Edges y enrutamiento condicional.
/// Los edges definen cómo fluyen los datos entre ejecutores en un workflow.
///
/// Tipos de edges:
/// - Edge directo: AddEdge(from, to) — siempre se ejecuta
/// - Edge condicional: AddEdge&lt;T&gt;(from, to, condition: ...) — solo si la condición es verdadera
/// - Switch-Case: AddSwitch(source, sb =&gt; sb.AddCase&lt;T&gt;(...).WithDefault(...)) — evaluación en orden con catch-all
/// - Multi-Selection (Fan-Out): AddFanOutEdge&lt;T&gt;(source, targets, targetSelector) — activa un subconjunto dinámico de targets
/// </summary>
public class _14_WorkflowsEdges
{
    private readonly ITestOutputHelper _output;

    public _14_WorkflowsEdges(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- Pruebas ----------

    /// <summary>
    /// Edges directos en cadena: cada ejecutor se conecta al siguiente sin condiciones.
    /// El resultado fluye secuencialmente: Uppercase → Formatter → FinalOutput.
    /// Demuestra que con AddEdge(from, to) el flujo es automático e incondicional.
    /// </summary>
    [Fact]
    public async Task Should_Route_Through_Direct_Edges()
    {
        // Reutilizamos UppercaseExecutor del módulo 09 (mismo namespace)
        var uppercase = new UppercaseExecutor();
        var formatter = new FormatterExecutor();
        var finalOutput = new FinalOutputExecutor();

        var workflow = new WorkflowBuilder(uppercase)
            .AddEdge(uppercase, formatter)
            .AddEdge(formatter, finalOutput)
            .WithOutputFrom(finalOutput)
            .Build();

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            workflow, input: "test data");

        string? result = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is ExecutorCompletedEvent completed)
                _output.WriteLine($"  {completed.ExecutorId} → {completed.Data}");
            else if (evt is WorkflowOutputEvent outputEvent)
                result = outputEvent.Data?.ToString();
        }

        Assert.NotNull(result);
        Assert.Contains("TEST DATA", result!);
        _output.WriteLine($"\n✅ Enrutamiento directo completado: {result}");
    }

    /// <summary>
    /// Edges condicionales: el flujo se bifurca según el resultado del análisis.
    /// Si el texto contiene palabras positivas → PositiveHandler.
    /// Si no → NegativeHandler.
    ///
    /// La condición es una función Func&lt;object?, bool&gt; que recibe el resultado
    /// del ejecutor origen y determina si el edge debe activarse.
    /// </summary>
    [Fact]
    public async Task Should_Route_Conditionally_To_Positive_Handler()
    {
        var analyzer = new SentimentAnalyzerExecutor();
        var positiveHandler = new PositiveHandlerExecutor();
        var negativeHandler = new NegativeHandlerExecutor();

        // Los edges condicionales usan el parámetro condition:
        // El resultado del analyzer (SentimentResult) se pasa como object? a la condición
        var workflow = new WorkflowBuilder(analyzer)
            .AddEdge<SentimentResult>(analyzer, positiveHandler,
                condition: result => result is SentimentResult s && s.IsPositive)
            .AddEdge<SentimentResult>(analyzer, negativeHandler,
                condition: result => result is SentimentResult s && !s.IsPositive)
            .WithOutputFrom(positiveHandler, negativeHandler)
            .Build();

        // Texto positivo → debería ir al PositiveHandler
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            workflow, input: "This is a great day!");

        string? output = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is WorkflowOutputEvent outputEvent)
            {
                output = outputEvent.Data?.ToString();
                _output.WriteLine($"  Resultado: {output}");
            }
        }

        Assert.NotNull(output);
        Assert.Contains("POSITIVE", output!);
        _output.WriteLine("\n✅ Enrutamiento condicional ejecutó la ruta positiva correctamente.");
    }

    /// <summary>
    /// Verifica que el edge condicional dirige al camino negativo cuando corresponde.
    /// Texto sin palabras positivas → NegativeHandler.
    /// Complementa la prueba anterior para validar ambas ramas del flujo.
    /// </summary>
    [Fact]
    public async Task Should_Route_Conditionally_To_Negative_Handler()
    {
        var analyzer = new SentimentAnalyzerExecutor();
        var positiveHandler = new PositiveHandlerExecutor();
        var negativeHandler = new NegativeHandlerExecutor();

        var workflow = new WorkflowBuilder(analyzer)
            .AddEdge<SentimentResult>(analyzer, positiveHandler,
                condition: result => result is SentimentResult s && s.IsPositive)
            .AddEdge<SentimentResult>(analyzer, negativeHandler,
                condition: result => result is SentimentResult s && !s.IsPositive)
            .WithOutputFrom(positiveHandler, negativeHandler)
            .Build();

        // Texto negativo (sin palabras positivas) → debería ir al NegativeHandler
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            workflow, input: "This is terrible and awful");

        string? output = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is WorkflowOutputEvent outputEvent)
            {
                output = outputEvent.Data?.ToString();
                _output.WriteLine($"  Resultado: {output}");
            }
        }

        Assert.NotNull(output);
        Assert.Contains("NEGATIVE", output!);
        _output.WriteLine("\n✅ Enrutamiento condicional ejecutó la ruta negativa correctamente.");
    }

    /// <summary>
    /// 4️⃣ Switch-Case Edge Group — enrutamiento multi-rama con AddSwitch.
    /// Evalúa casos en orden (high, medium) y usa WithDefault como catch-all (low).
    /// </summary>
    [Fact]
    public async Task Should_Route_With_Switch_Case_Edge_Group()
    {
        string[] inputs =
        [
            "URGENT: server is down!",
            "Important meeting tomorrow",
            "Just a casual update"
        ];

        string[] expectedPrefixes = ["🔴 HIGH:", "🟡 MEDIUM:", "🟢 LOW (default):"];

        for (int i = 0; i < inputs.Length; i++)
        {
            var router = new PriorityRouterExecutor();
            var highHandler = new HighPriorityHandlerExecutor();
            var mediumHandler = new MediumPriorityHandlerExecutor();
            var defaultHandler = new DefaultPriorityHandlerExecutor();

            var workflow = new WorkflowBuilder(router)
                .AddSwitch(router, sb => sb
                    .AddCase<PriorityMessage>(m => m is not null && m.Priority == "high", highHandler)
                    .AddCase<PriorityMessage>(m => m is not null && m.Priority == "medium", mediumHandler)
                    .WithDefault(defaultHandler))
                .WithOutputFrom(highHandler, mediumHandler, defaultHandler)
                .Build();

            await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
                workflow, input: inputs[i]);

            string? output = null;
            await foreach (WorkflowEvent evt in run.WatchStreamAsync())
            {
                if (evt is WorkflowOutputEvent outputEvt)
                {
                    output = outputEvt.Data?.ToString();
                }
            }

            Assert.NotNull(output);
            Assert.StartsWith(expectedPrefixes[i], output!);
            _output.WriteLine($"  Input: {inputs[i],-35} → {output}");
        }

        _output.WriteLine("\n✅ Switch-case completado — 3 ramas probadas.");
    }

    /// <summary>
    /// 5️⃣ Multi-Selection Edge Group — fan-out dinámico con AddFanOutEdge.
    /// Activa múltiples ejecutores en paralelo según las propiedades del mensaje:
    /// - Logger (índice 0): siempre activo
    /// - Notifier (índice 1): solo si tiene alerta
    /// - Archiver (índice 2): solo si es largo (&gt; 50 chars)
    /// </summary>
    [Fact]
    public async Task Should_Fan_Out_With_Multi_Selection_Edge_Group()
    {
        static IEnumerable<int> SelectTargets(ContentMessage? msg, int targetCount)
        {
            var selected = new List<int> { 0 }; // 0 = Logger siempre activo
            if (msg?.HasAlert == true && targetCount > 1)
                selected.Add(1);                // 1 = Notifier
            if (msg?.IsLong == true && targetCount > 2)
                selected.Add(2);                // 2 = Archiver
            return selected;
        }

        async Task<List<string>> RunCaseAsync(string input)
        {
            var analyzer = new ContentAnalyzerExecutor();
            var logger = new LoggerTargetExecutor();
            var notifier = new NotifierTargetExecutor();
            var archiver = new ArchiverTargetExecutor();

            var workflow = new WorkflowBuilder(analyzer)
                .AddFanOutEdge<ContentMessage>(
                    analyzer,
                    [logger, notifier, archiver],
                    targetSelector: SelectTargets)
                .WithOutputFrom(logger, notifier, archiver)
                .Build();

            await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
            var outputs = new List<string>();
            await foreach (WorkflowEvent evt in run.WatchStreamAsync())
            {
                if (evt is WorkflowOutputEvent outputEvt && outputEvt.Data is not null)
                {
                    outputs.Add(outputEvt.Data.ToString()!);
                }
            }
            return outputs;
        }

        // Caso 1: Mensaje corto sin alerta → solo Logger (1 output)
        _output.WriteLine("─── Caso 1: Mensaje corto sin alerta ───");
        var outputs1 = await RunCaseAsync("Hello world");
        foreach (var o in outputs1) _output.WriteLine($"  {o}");
        Assert.Single(outputs1);

        // Caso 2: Mensaje corto CON alerta → Logger + Notifier (2 outputs)
        _output.WriteLine("\n─── Caso 2: Mensaje con alerta ───");
        var outputs2 = await RunCaseAsync("ALERT: disk usage critical");
        foreach (var o in outputs2) _output.WriteLine($"  {o}");
        Assert.Equal(2, outputs2.Count);

        // Caso 3: Mensaje largo CON alerta → Logger + Notifier + Archiver (3 outputs)
        _output.WriteLine("\n─── Caso 3: Mensaje largo con alerta → todos los targets ───");
        var outputs3 = await RunCaseAsync(
            "ALERT: The database connection pool has been exhausted and requests are timing out across all regions");
        foreach (var o in outputs3) _output.WriteLine($"  {o}");
        Assert.Equal(3, outputs3.Count);

        _output.WriteLine("\n✅ Multi-selection completado — fan-out dinámico según contenido.");
    }
}

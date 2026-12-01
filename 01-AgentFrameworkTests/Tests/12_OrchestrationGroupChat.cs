using System.Text;
using AgentFrameworkTests.Helpers;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 12: Orchestration — Group Chat.
/// Demuestra conversaciones grupales donde un coordinador (GroupChatManager)
/// decide qué agente habla en cada turno:
/// 1. Round-robin selector (RoundRobinGroupChatManager)
/// 2. Selector custom basado en contenido (ContentBasedGroupChatManager)
/// 3. Orquestador basado en agente LLM (AgentOrchestratorGroupChatManager)
/// 4. Junta de equipo de desarrollo con moderador TechLead IA
/// </summary>
public class _12_OrchestrationGroupChat
{
    private readonly ITestOutputHelper _output;

    public _12_OrchestrationGroupChat(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- Gestores de GroupChat personalizados ----------

    /// <summary>
    /// Selector basado en contenido: Researcher habla primero; después de Researcher habla Writer;
    /// después de Writer vuelve a hablar Researcher.
    /// </summary>
    private sealed class ContentBasedGroupChatManager : GroupChatManager
    {
        private readonly IReadOnlyList<AIAgent> _participants;

        public ContentBasedGroupChatManager(IReadOnlyList<AIAgent> participants, int maxIterations = 4)
        {
            _participants = participants;
            MaximumIterationCount = maxIterations;
        }

        protected override ValueTask<AIAgent> SelectNextAgentAsync(
            IReadOnlyList<ChatMessage> history,
            CancellationToken cancellationToken = default)
        {
            var assistantMessages = history.Where(m => m.Role == ChatRole.Assistant).ToList();
            string targetName = assistantMessages.Count == 0
                ? "Researcher"
                : assistantMessages[^1].AuthorName == "Researcher"
                    ? "Writer"
                    : "Researcher";

            var selected = _participants.FirstOrDefault(a =>
                               string.Equals(a.Name, targetName, StringComparison.OrdinalIgnoreCase))
                           ?? _participants[IterationCount % _participants.Count];

            return ValueTask.FromResult(selected);
        }

        protected override ValueTask<bool> ShouldTerminateAsync(
            IReadOnlyList<ChatMessage> history,
            CancellationToken cancellationToken = default)
        {
            int assistantCount = history.Count(m => m.Role == ChatRole.Assistant);
            return ValueTask.FromResult(IterationCount >= MaximumIterationCount || assistantCount >= MaximumIterationCount);
        }
    }

    /// <summary>
    /// Orquestador basado en un agente LLM (moderador): consulta al agente moderador
    /// quién debe hablar a continuación según el historial de la conversación.
    /// </summary>
    private sealed class LLMOrchestratorGroupChatManager : GroupChatManager
    {
        private readonly IReadOnlyList<AIAgent> _participants;
        private readonly AIAgent _moderator;
        private string? _lastSpeaker;

        public LLMOrchestratorGroupChatManager(
            IReadOnlyList<AIAgent> participants,
            AIAgent moderator,
            int maxIterations = 4)
        {
            _participants = participants;
            _moderator = moderator;
            MaximumIterationCount = maxIterations;
        }

        protected override async ValueTask<AIAgent> SelectNextAgentAsync(
            IReadOnlyList<ChatMessage> history,
            CancellationToken cancellationToken = default)
        {
            var validNames = _participants.Select(p => p.Name ?? "").ToList();
            var recent = string.Join("\n", history.TakeLast(6).Select(m => $"[{m.AuthorName ?? m.Role.ToString()}]: {m.Text}"));

            string prompt =
                $"Participantes disponibles: {string.Join(", ", validNames)}.\n" +
                $"Último en hablar: {_lastSpeaker ?? "(nadie)"}.\n" +
                $"Conversación reciente:\n{recent}\n\n" +
                "Responde SOLAMENTE con el nombre exacto del siguiente participante que debe hablar (sin puntuación ni explicación).";

            try
            {
                AgentSession session = await _moderator.CreateSessionAsync(cancellationToken);
                AgentResponse response = await _moderator.RunAsync(prompt, session, cancellationToken: cancellationToken);
                string chosen = response.Text?.Trim() ?? "";

                var match = _participants.FirstOrDefault(a =>
                    a.Name is not null &&
                    !string.Equals(a.Name, _lastSpeaker, StringComparison.OrdinalIgnoreCase) &&
                    chosen.Contains(a.Name, StringComparison.OrdinalIgnoreCase));

                if (match is not null)
                {
                    _lastSpeaker = match.Name;
                    return match;
                }
            }
            catch
            {
                // Fallback a round-robin si falla el parseo
            }

            var fallback = _participants.FirstOrDefault(a => !string.Equals(a.Name, _lastSpeaker, StringComparison.OrdinalIgnoreCase))
                           ?? _participants[IterationCount % _participants.Count];
            _lastSpeaker = fallback.Name;
            return fallback;
        }

        protected override ValueTask<bool> ShouldTerminateAsync(
            IReadOnlyList<ChatMessage> history,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(IterationCount >= MaximumIterationCount);
        }
    }

    private static (AIAgent Researcher, AIAgent Writer) CreateResearcherAndWriter()
    {
        AIAgent researcher = TestConfiguration.CreateAgent(
            name: "Researcher",
            description: "Recopila información relevante de fondo.",
            instructions: "Recopila datos concisos que ayuden a responder la pregunta en 2-3 oraciones. Sé breve y factual. Responde siempre en español.");

        AIAgent writer = TestConfiguration.CreateAgent(
            name: "Writer",
            description: "Sintetiza respuestas pulidas usando la información recopilada.",
            instructions: "Compón respuestas claras y estructuradas en 2-3 oraciones usando las notas proporcionadas. Responde siempre en español.");

        return (researcher, writer);
    }

    private async Task<List<(string Author, string Text)>> RunGroupChatAndCollectTurnsAsync(Workflow workflow, string task)
    {
        var input = new List<ChatMessage> { new(ChatRole.User, task) };
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, input);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        var turns = new List<(string Author, string Text)>();
        string? currentAuthor = null;
        var currentText = new StringBuilder();

        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is AgentResponseUpdateEvent updateEvt)
            {
                if (!string.IsNullOrEmpty(updateEvt.Update?.Text))
                {
                    string author = updateEvt.Update.AuthorName ?? updateEvt.ExecutorId;
                    if (author != currentAuthor)
                    {
                        if (currentAuthor is not null && currentText.Length > 0)
                        {
                            turns.Add((currentAuthor, currentText.ToString()));
                        }
                        currentAuthor = author;
                        currentText.Clear();
                    }
                    currentText.Append(updateEvt.Update.Text);
                }
            }
        }

        if (currentAuthor is not null && currentText.Length > 0)
        {
            turns.Add((currentAuthor, currentText.ToString()));
        }

        return turns;
    }

    /// <summary>
    /// 1️⃣ y 2️⃣ Group Chat con selector Round-Robin (Researcher ↔ Writer).
    /// </summary>
    [Fact]
    public async Task Should_Run_GroupChat_With_RoundRobin_Selector()
    {
        var (researcher, writer) = CreateResearcherAndWriter();

        Workflow workflow = AgentWorkflowBuilder
            .CreateGroupChatBuilderWith(participants =>
                new RoundRobinGroupChatManager(participants) { MaximumIterationCount = 4 })
            .AddParticipants(researcher, writer)
            .Build();

        string task = "¿Cuáles son los beneficios clave de async/await en C#?";
        _output.WriteLine($"📨 Task: {task}\n{new string('=', 60)}");

        var turns = await RunGroupChatAndCollectTurnsAsync(workflow, task);

        Assert.NotEmpty(turns);
        foreach (var (author, text) in turns)
        {
            _output.WriteLine($"\n🤖 [{author}]: {text}");
        }

        _output.WriteLine($"\n{new string('=', 60)}\n✅ Conversación round-robin completada ({turns.Count} turnos).");
    }

    /// <summary>
    /// 3️⃣ Group Chat con selector custom basado en contenido (ContentBasedGroupChatManager).
    /// Researcher habla primero y Writer sintetiza después.
    /// </summary>
    [Fact]
    public async Task Should_Run_GroupChat_With_Content_Based_Selector()
    {
        var (researcher, writer) = CreateResearcherAndWriter();

        Workflow workflow = AgentWorkflowBuilder
            .CreateGroupChatBuilderWith(participants =>
                new ContentBasedGroupChatManager(participants, maxIterations: 4))
            .AddParticipants(researcher, writer)
            .Build();

        string task = "Explica brevemente qué son los transformadores de mónadas en programación funcional.";
        _output.WriteLine($"📨 Task: {task}\n");

        var turns = await RunGroupChatAndCollectTurnsAsync(workflow, task);

        Assert.True(turns.Count >= 2, "Deben haber participado al menos Researcher y Writer.");
        Assert.Equal("Researcher", turns[0].Author);

        foreach (var (author, text) in turns)
        {
            _output.WriteLine($"🤖 [{author}]: {text}\n");
        }

        _output.WriteLine("✅ Selector basado en contenido completado.");
    }

    /// <summary>
    /// 4️⃣ Group Chat con orquestador basado en agente LLM (Orchestrator).
    /// Un agente coordinador selecciona dinámicamente quién habla en cada turno.
    /// </summary>
    [Fact]
    public async Task Should_Run_GroupChat_With_LLM_Orchestrator_Agent()
    {
        var (researcher, writer) = CreateResearcherAndWriter();

        AIAgent orchestratorAgent = TestConfiguration.CreateAgent(
            name: "Orchestrator",
            description: "Coordina la colaboración multi-agente seleccionando quién habla",
            instructions:
                "Coordinas una conversación de equipo entre Researcher y Writer.\n" +
                "- Empieza con Researcher para recopilar información\n" +
                "- Luego Writer sintetiza la respuesta\n" +
                "- Alterna entre ellos — nunca selecciones al mismo agente dos veces seguidas.");

        Workflow workflow = AgentWorkflowBuilder
            .CreateGroupChatBuilderWith(participants =>
                new LLMOrchestratorGroupChatManager(participants, orchestratorAgent, maxIterations: 4))
            .AddParticipants(researcher, writer)
            .Build();

        string task = "¿Cuáles son las ventajas y desventajas de usar SQLite vs PostgreSQL para una startup SaaS?";
        _output.WriteLine($"📨 Task: {task}\n");

        var turns = await RunGroupChatAndCollectTurnsAsync(workflow, task);

        Assert.True(turns.Count >= 2);
        for (int i = 0; i < turns.Count; i++)
        {
            var (author, text) = turns[i];
            var preview = text.Length > 200 ? text[..200] + "..." : text;
            _output.WriteLine($"🤖 Turno {i + 1} [{author}]: {preview}\n");
        }

        _output.WriteLine($"✅ Conversación con orquestador LLM completada — {turns.Count} turnos de agentes.");
    }

    /// <summary>
    /// 5️⃣ Junta de equipo de desarrollo — Group Chat con moderador TechLead IA.
    /// Cuatro especialistas (Arquitecto, Desarrollador, DBA, ProjectManager) discuten un requerimiento técnico.
    /// </summary>
    [Fact]
    public async Task Should_Run_Development_Team_Meeting_With_AI_TechLead_Moderator()
    {
        AIAgent arquitecto = TestConfiguration.CreateAgent(
            name: "Arquitecto",
            description: "Arquitecto de software que diseña la solución a alto nivel, define patrones y toma decisiones técnicas.",
            instructions:
                "Eres un Arquitecto de Software / Solutions Architect con experiencia en sistemas empresariales.\n" +
                "Estás en una junta técnica junto con un Desarrollador, un PM y un DBA.\n" +
                "Propones la arquitectura, defines patrones y evalúas trade-offs.\n" +
                "Responde DIRECTAMENTE a lo que dijeron los otros en español en máximo 3-4 oraciones.\n" +
                "Emojis: 🏗️ arquitectura, ⚡ rendimiento, 🔐 seguridad, ⚖️ trade-off.");

        AIAgent desarrollador = TestConfiguration.CreateAgent(
            name: "Desarrollador",
            description: "Desarrollador senior que propone soluciones de código, evalúa implementaciones y sugiere mejores prácticas.",
            instructions:
                "Eres un Desarrollador Full-Stack Senior con 10+ años de experiencia.\n" +
                "Estás en una junta técnica junto con un Arquitecto, un PM y un DBA.\n" +
                "Propones cómo construirlo, identificas complejidades técnicas y estimas esfuerzo.\n" +
                "Responde DIRECTAMENTE a lo que dijeron los otros en español en máximo 3-4 oraciones.\n" +
                "Emojis: ✅ viable, ⚠️ riesgo, 🔴 blocker, 💡 idea.");

        AIAgent dba = TestConfiguration.CreateAgent(
            name: "DBA",
            description: "DBA que diseña modelos de datos, optimiza queries y define estrategias de persistencia.",
            instructions:
                "Eres un DBA / Data Engineer senior con experiencia en SQL Server, Azure SQL, PostgreSQL y NoSQL.\n" +
                "Estás en una junta técnica junto con un Desarrollador, un Arquitecto y un PM.\n" +
                "Propones el modelo de datos, motor de BD y estrategia de caché/búsqueda.\n" +
                "Responde DIRECTAMENTE a lo que dijeron los otros en español en máximo 3-4 oraciones.\n" +
                "Emojis: 🗄️ estructura, ⚡ performance, 📊 volumen.");

        AIAgent pm = TestConfiguration.CreateAgent(
            name: "ProjectManager",
            description: "Project Manager que coordina alcance, tiempos, riesgos y prioridades del equipo.",
            instructions:
                "Eres un Project Manager / Scrum Master con certificación PMP.\n" +
                "Estás en una junta técnica junto con un Desarrollador, un Arquitecto y un DBA.\n" +
                "Priorizas features, identificas riesgos y defines milestones y plan de acción.\n" +
                "Responde DIRECTAMENTE a lo que dijeron los otros en español en máximo 3-4 oraciones.\n" +
                "Emojis: ⏱️ timeline, 🎯 prioridad, ⚠️ riesgo, ✅ próximos pasos.");

        AIAgent techLead = TestConfiguration.CreateAgent(
            name: "TechLead",
            description: "Tech Lead que modera la junta técnica y asegura que el equipo llegue a una solución",
            instructions:
                "Eres el Tech Lead moderando una junta técnica entre Arquitecto, Desarrollador, DBA y ProjectManager.\n" +
                "Reglas para seleccionar quién habla:\n" +
                "- Empieza con Arquitecto para la visión general\n" +
                "- Luego Desarrollador para evaluar viabilidad\n" +
                "- DBA para el modelo de datos y performance\n" +
                "- ProjectManager para alcance, tiempos y plan de cierre\n" +
                "- Nunca elijas al mismo agente dos veces seguidas.");

        Workflow junta = AgentWorkflowBuilder
            .CreateGroupChatBuilderWith(participants =>
                new LLMOrchestratorGroupChatManager(participants, techLead, maxIterations: 4))
            .AddParticipants(arquitecto, desarrollador, dba, pm)
            .Build();

        string requerimiento =
            "El cliente necesita un sistema de notificaciones en tiempo real para su plataforma SaaS. " +
            "Debe soportar 50,000 usuarios concurrentes, notificaciones push (web + móvil), " +
            "email y SMS. Necesitan un historial de notificaciones con búsqueda, " +
            "y la capacidad de que los usuarios configuren sus preferencias de canal. " +
            "Presupuesto moderado, deadline en 3 meses.";

        _output.WriteLine($"📨 REQUERIMIENTO:\n{requerimiento}\n{new string('═', 60)}");

        var emojis = new Dictionary<string, string>
        {
            ["Arquitecto"] = "🏗️",
            ["Desarrollador"] = "👨‍💻",
            ["DBA"] = "🗄️",
            ["ProjectManager"] = "📋"
        };

        var turns = await RunGroupChatAndCollectTurnsAsync(junta, requerimiento);

        Assert.True(turns.Count >= 3, "Deben haber intervenido varios miembros del equipo.");
        foreach (var (author, text) in turns)
        {
            string emoji = emojis.GetValueOrDefault(author, "🤖");
            _output.WriteLine($"\n{emoji} [{author}]: {text}\n{new string('─', 60)}");
        }

        _output.WriteLine($"\n✅ Junta completada — {turns.Count} intervenciones del equipo.");
    }
}

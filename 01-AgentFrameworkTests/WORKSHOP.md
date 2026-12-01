# 🧪 Workshop: Microsoft Agent Framework — Pruebas Unitarias (C#)

> Proyecto de demostración con pruebas unitarias xUnit que cubren las funcionalidades principales del **Microsoft Agent Framework** (`Microsoft.Agents.AI`, `Microsoft.Agents.AI.OpenAI`, `Microsoft.Agents.AI.Workflows` y `Microsoft.Agents.AI.Foundry`), alineado 1 a 1 con los **19 módulos (00→18)** del [workshop en Python](../01-AgentFrameworkTests-Python/).

## 📋 Requisitos previos

- **.NET 9.0 SDK**
- **Microsoft Foundry / Azure OpenAI** con un deployment con razonamiento (ej. `gpt-5.4`)
- Autenticación con `az login` (`DefaultAzureCredential`) o API Key opcional
- Configurar `appsettings.json` / `appsettings.Development.json`:

```json
{
  "AzureOpenAI": {
    "Endpoint": "https://demofroundryse.services.ai.azure.com/",
    "EndpointProject": "https://demofroundryse.services.ai.azure.com/api/projects/ProjectSE",
    "DeploymentName": "gpt-5.4",
    "UseResponsesApi": true,
    "ReasoningEffort": "low",
    "ReasoningSummary": "detailed",
    "FoundryAgentName": "mi-agente-taller"
  }
}
```

## 🚀 Ejecución

```bash
# Ejecutar todas las pruebas (Módulos 00 a 18)
dotnet test

# Ejecutar un módulo específico (ejemplo: módulo 09)
dotnet test --filter "FullyQualifiedName~_09_"

# Ejecutar una prueba específica
dotnet test --filter "Should_Use_Single_Function_Tool"

# Ver salida detallada con los logs de cada prueba
dotnet test --logger "console;verbosity=detailed"
```

---

## 🎓 Índice de los 19 Módulos (Paridad 1:1 con Python)

| # | Archivo C# | Notebook Python equivalente | Conceptos principales | ¿Requiere LLM? |
|---|------------|-----------------------------|-----------------------|----------------|
| 00 | `Tests/00_BasicAgentCreation.cs` | `00_basic_agent_creation.ipynb` | `CreateAgent`, `IChatClient.AsAIAgent()`, `RunAsync` | ✅ |
| 01 | `Tests/01_RunningAgents.cs` | `01_running_agents.ipynb` | `RunAsync`, `RunStreamingAsync` + `TextReasoningContent`, `ChatClientAgentRunOptions` | ✅ |
| 02 | `Tests/02_StructuredOutput.cs` | `02_structured_output.ipynb` | `RunAsync<T>()` con esquemas JSON tipados y objetos anidados | ✅ |
| 03 | `Tests/03_FunctionTools.cs` | `03_function_tools.ipynb` | `AIFunctionFactory.Create` + `[Description]`, lambdas y plugin `LightsPlugin` | ✅ |
| 04 | `Tests/04_ToolApproval.cs` | `04_tool_approval.ipynb` | `ApprovalRequiredAIFunction`, `ToolApprovalRequestContent` y ciclo completo HITL | ✅ |
| 05 | `Tests/05_Multimodal.cs` | `05_multimodal.ipynb` | `ChatMessage` con `UriContent` (URL) y `DataContent` (base64 inline) | ✅ |
| 06 | `Tests/06_ConversationsSessions.cs` | `06_conversations_sessions.ipynb` | `AgentSession`, `StateBag`, `InMemoryChatHistoryProvider`, serialización y compactación (`SlidingWindow`, `Summarization`, `Pipeline`) | ✅ |
| 07 | `Tests/07_ContextProviders.cs` | `07_context_providers.ipynb` | `AIContextProvider`, múltiples proveedores y estado por sesión | ✅ |
| 08 | `Tests/08_AgentPipelineMiddleware.cs` | `08_agent_pipeline_middleware.ipynb` | `agent.AsBuilder().Use(...)`, patrón cebolla y captura de metadatos | ✅ |
| **09** | `Tests/09_OrchestrationSequential.cs` | `09_orchestration_sequential.ipynb` | 🆕 `AgentWorkflowBuilder.BuildSequential`, streaming por autor, `ForwardIncomingMessages = false` y pausa HITL | ✅ |
| **10** | `Tests/10_OrchestrationConcurrent.cs` | `10_orchestration_concurrent.ipynb` | 🆕 `AgentWorkflowBuilder.BuildConcurrent`, agregador custom + síntesis LLM y streaming paralelo | ✅ |
| **11** | `Tests/11_OrchestrationHandoff.cs` | `11_orchestration_handoff.ipynb` | 🆕 `AgentWorkflowBuilder.CreateHandoffBuilderWith`, `.WithHandoffs` restringidos y conversación multi-turno | ✅ |
| **12** | `Tests/12_OrchestrationGroupChat.cs` | `12_orchestration_groupchat.ipynb` | 🆕 `CreateGroupChatBuilderWith`, `RoundRobinGroupChatManager`, selector por contenido, moderador LLM y junta de equipo | ✅ |
| 13 | `Tests/13_WorkflowsExecutors.cs` | `13_workflows_executors.ipynb` | `Executor<TIn, TOut>`, `[YieldsOutput]`, `WorkflowBuilder` y estado compartido | ❌ |
| 14 | `Tests/14_WorkflowsEdges.cs` | `14_workflows_edges.ipynb` | `AddEdge`, `AddEdge<T>(condition:)`, 🆕 `AddSwitch` (`SwitchBuilder`) y 🆕 `AddFanOutEdge<T>` (`targetSelector`) | ❌ |
| 15 | `Tests/15_WorkflowsEvents.cs` | `15_workflows_events.ipynb` | `ExecutorCompletedEvent`, `WorkflowOutputEvent` y loop convergente (`Guesser` ↔ `Judge`) | ❌ |
| 16 | `Tests/16_MultipleAgents.cs` | `16_multiple_agents.ipynb` | Coordinación manual de agentes en secuencia y en paralelo con `Task.WhenAll` | ✅ |
| 17 | `Tests/17_AgentsInWorkflows.cs` | `17_agents_in_workflows.ipynb` | Resumen de `AgentWorkflowBuilder` + grafo manual con `BindAsExecutor` y enrutamiento condicional | ✅ |
| **18** | `Tests/18_FoundryAgents.cs` | `18_foundry_agents.ipynb` | 🆕 `AIProjectClient.AsAIAgent`, `FoundryAITool` (Code Interpreter + Web Search), tools locales y `FoundryAgent` versionado | ✅ |

---

## 📚 Detalle por Módulo

### Módulo 00 — Creación Básica de Agentes (`Tests/00_BasicAgentCreation.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Create_Agent_With_Custom_Options` | Crea agente con nombre, instrucciones y descripción |
| `Should_Create_Agent_And_Get_Basic_Response` | Crea agente y verifica que responde correctamente |
| `Should_Create_Agent_With_AsAIAgent_Extension` | Crea `IChatClient` compartido y lo convierte con `.AsAIAgent()` |

### Módulo 01 — Ejecución de Agentes (`Tests/01_RunningAgents.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Agent_And_Get_Complete_Response` | Ejecución completa con `RunAsync` |
| `Should_Stream_Response_Token_By_Token` | Streaming token por token con `RunStreamingAsync` y captura de `TextReasoningContent` |
| `Should_Run_Agent_With_Custom_Run_Options` | Ejecución con opciones personalizadas (`Temperature`, `MaxOutputTokens`) |

### Módulo 02 — Salida Estructurada (`Tests/02_StructuredOutput.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Return_Structured_Sentiment_Analysis` | Extrae análisis de sentimiento como objeto tipado con `RunAsync<SentimentAnalysis>` |
| `Should_Return_Structured_Nested_Object` | Extrae objetos anidados complejos (`ExtractedPersonInfo` + `AddressInfo`) |

### Módulo 03 — Herramientas de Función (`Tests/03_FunctionTools.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Use_Single_Function_Tool` | Agente usa la herramienta `GetWeather` |
| `Should_Select_Appropriate_Tool_From_Multiple` | Agente selecciona entre clima, hora y búsqueda de productos |
| `Should_Use_Inline_Lambda_Tools` | Herramientas definidas como lambdas en línea |
| `Should_Use_Lights_Plugin_Tools` | Agente controla luces inteligentes con `LightsPlugin` |

### Módulo 04 — Aprobación de Herramientas / HITL (`Tests/04_ToolApproval.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Require_Approval_Before_Sending_Email` | Intercepta `ToolApprovalRequestContent`, aprueba y completa el envío de correo |
| `Should_Mix_Normal_And_Approval_Tools` | Combina búsqueda directa (`SearchDatabase`) y eliminación con aprobación (`DeleteRecord`) |

### Módulo 05 — Multimodal (`Tests/05_Multimodal.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Analyze_Image_From_Url` | Analiza una imagen pública con `UriContent` |
| `Should_Process_Text_And_Image_Together` | Analiza una imagen PNG en base64 inline con `DataContent` |

### Módulo 06 — Conversaciones, Sesiones y Compactación (`Tests/06_ConversationsSessions.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Not_Remember_Without_Session` | Demuestra aislamiento entre sesiones distintas |
| `Should_Maintain_Conversation_Context_With_Session` | Persistencia de contexto en 3 turnos |
| `Should_Use_StateBag_For_Custom_Session_State` | Almacena metadatos personalizados en `session.StateBag` |
| `Should_Store_History_With_InMemoryChatHistoryProvider` | Inspecciona el historial almacenado con `InMemoryChatHistoryProvider` |
| `Should_Serialize_And_Deserialize_Session` | Serializa y restaura una sesión con `SerializeSessionAsync` / `DeserializeSessionAsync` |
| `Should_Compact_History_With_SlidingWindowStrategy` | Compacta historial con ventana deslizante (`SlidingWindowCompactionStrategy`) |
| `Should_Compact_History_With_SummarizationStrategy` | Resume turnos antiguos con LLM (`SummarizationCompactionStrategy`) |
| `Should_Compact_History_With_PipelineStrategy` | Pipeline compuesto (`ToolResult` → `Summarization` → `SlidingWindow`) |

### Módulo 07 — Proveedores de Contexto (`Tests/07_ContextProviders.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Inject_System_Info_Via_Context_Provider` | Inyecta fecha/hora del sistema con `AIContextProvider` |
| `Should_Combine_Multiple_Context_Providers` | Combina información del sistema y guardrails de seguridad |
| `Should_Track_Session_State_In_Provider` | Mantiene contador de interacciones en `session.StateBag` |

### Módulo 08 — Pipeline y Middleware (`Tests/08_AgentPipelineMiddleware.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Execute_Middleware_Before_And_After` | Middleware de logging antes y después de la ejecución |
| `Should_Chain_Multiple_Middleware` | Cadena de 3 middlewares en patrón cebolla |
| `Should_Use_Middleware_To_Track_With_Metadata` | Captura metadatos del mensaje entrante |

### Módulo 09 — Orchestration: Sequential (`Tests/09_OrchestrationSequential.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Basic_Sequential_Pipeline_Analista_To_Writer` | Pipeline básico: `analista` → `writer` |
| `Should_Stream_Three_Agent_Sequential_Pipeline_Analista_Writer_Editor` | Streaming en tiempo real: `analista` → `writer` → `editor` |
| `Should_Chain_Only_Agent_Responses_In_Translation_Pipeline` | Cadena de traducción Español → Inglés → Francés donde cada agente solo ve al anterior |
| `Should_Pause_Sequential_Pipeline_For_Human_In_The_Loop_Review` | Pausa el pipeline secuencial tras `writer` con `RequestInfoEvent` y continúa tras aprobar |

### Módulo 10 — Orchestration: Concurrent (`Tests/10_OrchestrationConcurrent.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Concurrent_FanOut_With_Three_Experts` | Fan-out paralelo con 3 expertos (`researcher`, `marketer`, `legal`) |
| `Should_Consolidate_Concurrent_Results_With_Custom_Aggregator_LLM` | Agregador custom + síntesis ejecutiva con agente `summarizer` |
| `Should_Stream_Concurrent_Intermediate_Outputs` | Streaming concurrente agrupado por autor |

### Módulo 11 — Orchestration: Handoff (`Tests/11_OrchestrationHandoff.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Build_Handoff_Workflow_With_Restricted_Routes` | Configura rutas de handoff restringidas entre triaje y especialistas |
| `Should_Run_Autonomous_Handoff_For_Order_Refund` | Handoff autónomo desde triaje hacia `refund_agent` |
| `Should_Handle_Multi_Turn_Customer_Support_With_Handoffs` | Simulación multi-turno cambiando de especialista según la consulta |

### Módulo 12 — Orchestration: Group Chat (`Tests/12_OrchestrationGroupChat.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_GroupChat_With_RoundRobin_Selector` | Group chat con `RoundRobinGroupChatManager` (`Researcher` ↔ `Writer`) |
| `Should_Run_GroupChat_With_Content_Based_Selector` | Selector custom basado en el último autor (`ContentBasedGroupChatManager`) |
| `Should_Run_GroupChat_With_LLM_Orchestrator_Agent` | Orquestador basado en agente LLM (`Orchestrator`) |
| `Should_Run_Development_Team_Meeting_With_AI_TechLead_Moderator` | Junta técnica de 4 agentes (`Arquitecto`, `Desarrollador`, `DBA`, `ProjectManager`) moderada por `TechLead` |

### Módulo 13 — Workflows: Ejecutores (`Tests/13_WorkflowsExecutors.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Sequential_Workflow_With_Two_Executors` | Pipeline secuencial de 2 ejecutores |
| `Should_Run_Three_Executor_Pipeline` | Pipeline de 3 ejecutores encadenados |
| `Should_Share_State_Between_Executors` | Estado compartido vía `QueueStateUpdateAsync` / `ReadStateAsync` |

### Módulo 14 — Workflows: Edges Condicionales (`Tests/14_WorkflowsEdges.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Route_Through_Direct_Edges` | Enrutamiento directo secuencial |
| `Should_Route_Conditionally_To_Positive_Handler` | Bifurcación condicional → ruta positiva |
| `Should_Route_Conditionally_To_Negative_Handler` | Bifurcación condicional → ruta negativa |
| `Should_Route_With_Switch_Case_Edge_Group` | Enrutamiento multi-rama con `AddSwitch` (`high`, `medium`, `default`) |
| `Should_Fan_Out_With_Multi_Selection_Edge_Group` | Fan-out dinámico con `AddFanOutEdge<ContentMessage>` (`Logger`, `Notifier`, `Archiver`) |

### Módulo 15 — Workflows: Eventos y Loops (`Tests/15_WorkflowsEvents.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Capture_Executor_Completed_Events` | Captura eventos `ExecutorCompletedEvent` |
| `Should_Capture_Workflow_Output_Event` | Captura el evento `WorkflowOutputEvent` |
| `Should_Execute_Loop_Until_Number_Found` | Loop convergente de búsqueda binaria (`Guesser` ↔ `Judge`) |

### Módulo 16 — Múltiples Agentes Coordinados Manualmente (`Tests/16_MultipleAgents.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Writer_And_Critic_Sequentially` | Escritor genera, Crítico evalúa secuencialmente |
| `Should_Run_Three_Agent_Pipeline` | Pipeline manual: Redactor → Traductor → Resumidor |
| `Should_Run_Multiple_Agents_On_Same_Input` | Fan-out paralelo con `Task.WhenAll` |

### Módulo 17 — Agentes en Workflows (`Tests/17_AgentsInWorkflows.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Sequential_Agent_Workflow` | Pipeline secuencial con `AgentWorkflowBuilder.BuildSequential` |
| `Should_Run_Concurrent_Agent_Workflow` | Agentes concurrentes con `AgentWorkflowBuilder.BuildConcurrent` |
| `Should_Run_GroupChat_Agent_Workflow` | Group chat round-robin con `CreateGroupChatBuilderWith` |
| `Should_Run_Agent_Workflow_With_Manual_Edges` | Grafo manual con `BindAsExecutor` + `AddEdge` |
| `Should_Route_Conditionally_To_Negative_Agent` | Enrutamiento condicional con agentes AI |

### Módulo 18 — Agentes con Microsoft Foundry (`Tests/18_FoundryAgents.cs`)
| Prueba | Descripción |
|--------|-------------|
| `Should_Run_Direct_Inference_With_Foundry_Client` | Inferencia directa con `AIProjectClient.AsAIAgent(model, ...)` |
| `Should_Use_Foundry_BuiltIn_Tools` | Herramientas integradas de Foundry (`CreateCodeInterpreterTool`, `CreateWebSearchTool`) |
| `Should_Use_Foundry_Agent_With_Local_Function_Tools` | Agente de Foundry combinado con función local C# (`ObtenerClima`) |
| `Should_Create_And_Run_Versioned_Foundry_Agent` | Publica y ejecuta un `FoundryAgent` versionado en Foundry |
| `Should_Maintain_Multi_Turn_Session_With_Foundry_Agent` | Conversación multi-turno con sesión sobre `FoundryAgent` |
| `Should_Compare_Direct_Foundry_Client_And_Managed_Foundry_Agent` | Comparación lado a lado entre inferencia directa y agente gestionado |


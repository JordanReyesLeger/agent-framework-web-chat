using AgentFrameworkTests.Helpers;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Xunit;
using Xunit.Abstractions;

namespace AgentFrameworkTests.Tests;

/// <summary>
/// Módulo 05: Multimodal (análisis de imágenes).
/// Demuestra cómo enviar imágenes al agente para análisis visual
/// usando ChatMessage con UriContent y TextContent.
/// </summary>
public class _05_Multimodal
{
    private readonly ITestOutputHelper _output;

    public _05_Multimodal(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    /// Envía una imagen pública por URL para que el agente la analice.
    /// Usa UriContent para referenciar la imagen por URI sin descargarla localmente.
    /// </summary>
    [Fact]
    public async Task Should_Analyze_Image_From_Url()
    {
        AIAgent agent = TestConfiguration.CreateAgent(
            instructions: "Eres un asistente de análisis de imágenes. Describe las imágenes de forma clara y concisa.");

        // Crear sesión (requerida para RunAsync)
        AgentSession session = await agent.CreateSessionAsync();

        // Crear un mensaje multimodal que combina texto e imagen
        // UriContent permite referenciar una imagen por su URL
        var imageUrl = new Uri("https://gelsoftcom.azurewebsites.net/images/Soldados001.png");

        var message = new ChatMessage(ChatRole.User, [
            new TextContent("Describe esta imagen en una oración:"),
            new UriContent(imageUrl, "image/png")
        ]);

        // Enviar el mensaje multimodal al agente
        AgentResponse response = await agent.RunAsync(new[] { message }, session);

        Assert.NotNull(response);
        Assert.NotNull(response.Text);

        _output.WriteLine("✅ Análisis de imagen por URL:");
        _output.WriteLine($"   {response.Text}");
    }

    /// <summary>
    /// Envía una imagen codificada en base64 inline junto con texto.
    /// Usa DataContent para enviar bytes de imagen directamente sin necesidad de URL pública.
    /// </summary>
    [Fact]
    public async Task Should_Process_Text_And_Image_Together()
    {
        // Pixel amarillo 1x1 en PNG (solo para demo, en producción sería tu archivo real)
        const string tinyPngB64 =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlE" +
            "QVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==";

        byte[] imageBytes = Convert.FromBase64String(tinyPngB64);

        AIAgent agent = TestConfiguration.CreateAgent(
            instructions: "Describe lo que ves en una oración corta. Responde en español.");

        AgentSession session = await agent.CreateSessionAsync();

        var message = new ChatMessage(ChatRole.User, [
            new TextContent("¿Qué hay en esta imagen?"),
            new DataContent(imageBytes, "image/png")
        ]);

        AgentResponse response = await agent.RunAsync(new[] { message }, session);

        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Text));

        _output.WriteLine("✅ Análisis de imagen inline (base64):");
        _output.WriteLine($"   {response.Text}");
    }
}

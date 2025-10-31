using Azure;
using Azure.AI.OpenAI;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
//using ModelContextProtocol.Protocol;
using OpenAI.Chat;
using System.Text;
using System.Text.Json;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace AIChatApp.Pages;

public class IndexModel : PageModel
{
    private const string SessionKeyHistory = "ChatHistory";

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostChatAsync([FromBody] ChatRequest request)
    {
        try
        {
            // Get or create chat history
            var history = GetChatHistory();

            // Add user message to history
            history.Add(new ChatMessage(ChatRole.User, request.Message));

            // Create chat client based on configuration
            IChatClient chatClient = CreateChatClient(request.Config);

            // Add system prompt if provided
            var messages = new List<ChatMessage>();
            if (!string.IsNullOrEmpty(request.Config.SystemPrompt))
            {
                messages.Add(new ChatMessage(ChatRole.System, request.Config.SystemPrompt));
            }
            messages.AddRange(history);

            var options = new ChatOptions { 
                MaxOutputTokens = 1000
            };

            var mcpServer = request.Config.McpServers.FirstOrDefault();
            if (mcpServer != null)
            {
                IClientTransport clientTransport = new HttpClientTransport(new() {
                    Endpoint = new Uri(mcpServer)
                });
                var mcpClient = await McpClient.CreateAsync(clientTransport);
                var tools = await mcpClient.ListToolsAsync();

                foreach (var tool in tools)
                {
                    Console.WriteLine($"Connected to server with tools: {tool.Name}");
                }

                options = new ChatOptions {
                    MaxOutputTokens = 1000,
                    Tools = [.. tools]
                };

            }

            // Setup streaming response
            Response.ContentType = "text/plain; charset=utf-8";
            Response.Headers.Append("Cache-Control", "no-cache");
            Response.Headers.Append("X-Accel-Buffering", "no");

            var responseBuilder = new StringBuilder();

            // Stream the response
            await foreach (var update in chatClient.GetStreamingResponseAsync(messages, options))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    responseBuilder.Append(update.Text);
                    var bytes = Encoding.UTF8.GetBytes(update.Text);
                    await Response.Body.WriteAsync(bytes);
                    await Response.Body.FlushAsync();
                }
            }

            // Add assistant response to history
            history.Add(new ChatMessage(ChatRole.Assistant, responseBuilder.ToString()));
            SaveChatHistory(history);

            return new Microsoft.AspNetCore.Mvc.EmptyResult();
        }
        catch (Exception ex)
        {
            var errorMessage = $"Errore: {ex.Message}";
            var bytes = Encoding.UTF8.GetBytes(errorMessage);
            await Response.Body.WriteAsync(bytes);
            await Response.Body.FlushAsync();
            return new Microsoft.AspNetCore.Mvc.EmptyResult();
        }
    }

    public IActionResult OnPostClearHistory()
    {
        HttpContext.Session.Remove(SessionKeyHistory);
        return new JsonResult(new { success = true });
    }

    private IChatClient CreateChatClient(ChatConfig config)
    {
        var parts = config.Model.Split('|');
        var modelName = parts[0];
        var provider = parts.Length > 1 ? parts[1] : "openai";

        return provider.ToLower() switch {
            "openai" => CreateOpenAIClient(modelName, config.ApiKey),
            "ollama" => CreateOllamaClient(modelName, config.OllamaEndpoint ?? "http://localhost:11434"),
            "azureopenai" => CreateAzureOpenAIClient(modelName, config.ApiKey, config.AzureEndpoint),
            _ => throw new ArgumentException($"Provider non supportato: {provider}")
        };
    }

    private IChatClient CreateOpenAIClient(string modelName, string apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("API Key richiesta per OpenAI");

        /*
        IChatClient client = new ChatClient(modelName, apiKey).AsIChatClient();
        return client;
        */

        
        var client = new ChatClient(modelName, apiKey).AsIChatClient()
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();

        return client;

    }

    private IChatClient CreateOllamaClient(string modelName, string endpoint)
    {
        var uri = new Uri(endpoint);
        var client = new OllamaApiClient(uri);
        return client.AsChatClient(modelName);
    }

    private IChatClient CreateAzureOpenAIClient(string modelName, string apiKey, string? endpoint)
    {
        throw new NotImplementedException("AzureOpenAI client implementation required");
        /*
                if (string.IsNullOrEmpty(apiKey))
                    throw new ArgumentException("API Key richiesta per Azure OpenAI");

                if (string.IsNullOrEmpty(endpoint))
                    throw new ArgumentException("Endpoint richiesto per Azure OpenAI");

                var client = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
                return client.AsChatClient(modelName);
        */
    }

    private List<ChatMessage> GetChatHistory()
    {
        var json = HttpContext.Session.GetString(SessionKeyHistory);
        if (string.IsNullOrEmpty(json))
            return new List<ChatMessage>();

        try
        {
            var history = JsonSerializer.Deserialize<List<SerializableChatMessage>>(json);
            return history?.Select(m => new ChatMessage(
                m.Role == "user" ? ChatRole.User :
                m.Role == "assistant" ? ChatRole.Assistant :
                ChatRole.System,
                m.Content)).ToList() ?? new List<ChatMessage>();
        }
        catch
        {
            return new List<ChatMessage>();
        }
    }

    private void SaveChatHistory(List<ChatMessage> history)
    {
        var serializableHistory = history.Select(m => new SerializableChatMessage {
            Role = m.Role.Value,
            Content = m.Text ?? string.Empty
        }).ToList();

        var json = JsonSerializer.Serialize(serializableHistory);
        HttpContext.Session.SetString(SessionKeyHistory, json);
    }
}

public class ChatRequest
{
    public string Message { get; set; } = string.Empty;
    public ChatConfig Config { get; set; } = new();
}

public class ChatConfig
{
    public string Model { get; set; } = "gpt-4o-mini|openai";
    public string ApiKey { get; set; } = string.Empty;
    public string SystemPrompt { get; set; } = string.Empty;
    public string? AzureEndpoint { get; set; }
    public string? OllamaEndpoint { get; set; }
    public List<string> McpServers { get; set; } = new();
}

public class SerializableChatMessage
{
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

// Placeholder for Ollama client - to be replaced with actual Ollama implementation
public class OllamaApiClient
{
    private readonly Uri _baseUri;

    public OllamaApiClient(Uri baseUri)
    {
        _baseUri = baseUri;
    }

    public IChatClient AsChatClient(string modelName)
    {
        // This would need the actual Ollama client implementation
        // For now, returning a placeholder
        throw new NotImplementedException("Ollama client implementation required");
    }
}